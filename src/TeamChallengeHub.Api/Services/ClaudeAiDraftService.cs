using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using Microsoft.Extensions.Options;

namespace TeamChallengeHub.Api.Services;

public class ClaudeAiDraftService : IAiDraftService
{
    /// <summary>
    /// Prompt input cap. Also enforced as DTO validation on new input; this is
    /// the backstop for rows created before that validation existed.
    /// </summary>
    private const int MaxPromptCharacters = 4000;

    private const string ProblemStatementSystemPrompt =
        "You turn rough delivery-challenge notes into a concise problem statement " +
        "for a team review. Output exactly three labelled sections: 'Problem:', " +
        "'Impact:', 'Context:' — one short paragraph each. Use only information " +
        "present in the notes; if the notes don't cover impact or context, write " +
        "'Not specified'. Output the statement only: no preamble, no markdown.";

    private const string SolutionOptionsSystemPrompt =
        "You propose distinct solution options for a delivery challenge. Return " +
        "2-3 options. Each is one self-contained paragraph naming the approach and " +
        "its main trade-off. Options must be materially different from one another, " +
        "not rewordings. Base them only on the problem statement.";

    private const string UnavailableMessage =
        "AI drafting is unavailable right now. Please try again.";

    private const string UnexpectedResponseMessage =
        "The AI returned an unexpected response. Please try again.";

    private const string RefusedMessage =
        "The AI declined to draft this content. Try rewording the notes.";

    private readonly AnthropicClient _client;
    private readonly AiDraftingOptions _options;
    private readonly ILogger<ClaudeAiDraftService> _logger;

    public ClaudeAiDraftService(
        AnthropicClient client,
        IOptions<AiDraftingOptions> options,
        ILogger<ClaudeAiDraftService> logger)
    {
        _client = client;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<string> DraftProblemStatementAsync(string rawNotes)
    {
        var text = await SendAsync(
            operation: nameof(DraftProblemStatementAsync),
            systemPrompt: ProblemStatementSystemPrompt,
            userContent: Truncate(rawNotes),
            // Above what the text needs: MaxTokens caps thinking plus response
            // text, and adaptive thinking (no Thinking parameter below) shares
            // this same budget. 2048 was too tight and risked a silent
            // truncation; see the max_tokens branch in ReadText.
            maxTokens: 8192,
            format: null,
            readResponse: ReadText);

        return text.Trim();
    }

    public async Task<IReadOnlyList<string>> DraftSolutionOptionsAsync(string problemStatement)
    {
        return await SendAsync(
            operation: nameof(DraftSolutionOptionsAsync),
            systemPrompt: SolutionOptionsSystemPrompt,
            userContent: Truncate(problemStatement),
            maxTokens: 4096,
            format: OptionsFormat(),
            readResponse: response => ParseOptions(ReadText(response)));
    }

    /// <summary>
    /// Calls the SDK and hands the response to <paramref name="readResponse"/>
    /// inside the same try. ClientOptions.ResponseValidation defaults to false,
    /// so the SDK validates response shape lazily — only when a member such as
    /// StopReason/Content/TextBlock.Text is accessed. Reading (and, for options,
    /// parsing) must happen in here rather than after SendAsync returns, or a
    /// malformed response throws uncaught instead of becoming a 503.
    /// </summary>
    private async Task<TResult> SendAsync<TResult>(
        string operation,
        string systemPrompt,
        string userContent,
        long maxTokens,
        JsonOutputFormat? format,
        Func<Message, TResult> readResponse)
    {
        // OutputConfig.Format is init-only, so it must be set in the
        // initializer rather than assigned afterward.
        var outputConfig = format is null
            ? new OutputConfig { Effort = Effort.Low }
            : new OutputConfig { Effort = Effort.Low, Format = format };

        try
        {
            // No Thinking parameter: adaptive is the Claude Opus 5 default.
            var response = await _client.Messages.Create(new MessageCreateParams
            {
                Model = _options.Model,
                MaxTokens = maxTokens,
                System = systemPrompt,
                OutputConfig = outputConfig,
                Messages = [new() { Role = Role.User, Content = userContent }],
            });

            return readResponse(response);
        }
        // AnthropicException covers AnthropicInvalidDataException (lazy response
        // validation, see above), AnthropicIOException, AnthropicApiException,
        // and any future subclass in one clause. readResponse (ReadText/
        // ParseOptions) throws AiDraftUnavailableException from inside this
        // try; no `when` filter is needed to keep it passing through unwrapped
        // because AiDraftUnavailableException : Exception directly, not
        // AnthropicException — the type system already guarantees this catch
        // can't intercept it (the compiler rejects an `is not
        // AiDraftUnavailableException` pattern here as statically impossible).
        catch (AnthropicException ex)
        {
            // Never log prompt content — RawNotes/ProblemStatement are
            // business-sensitive per the design spec.
            _logger.LogError(ex, "Claude drafting call failed during {Operation}.", operation);
            throw new AiDraftUnavailableException(UnavailableMessage, ex);
        }
        catch (TaskCanceledException ex)
        {
            _logger.LogError(ex, "Claude drafting call timed out during {Operation}.", operation);
            throw new AiDraftUnavailableException(UnavailableMessage, ex);
        }
    }

    private string ReadText(Message response)
    {
        // Implicit conversions on ApiEnum<string, StopReason>: pulling out the
        // TEnum form here means every comparison below is against the SDK enum,
        // never a hand-typed wire string. The SDK annotates StopReason as
        // nullable for streaming partial messages; a completed, non-streaming
        // response (the only kind this service makes) always has one.
        StopReason stopReason = response.StopReason!;
        var text = string.Concat(response.Content
            .Select(block => block.Value)
            .OfType<TextBlock>()
            .Select(block => block.Text));

        if (stopReason == StopReason.Refusal)
        {
            // Category, not Explanation — Explanation can paraphrase the input
            // and is not safe to log.
            _logger.LogWarning(
                "Claude declined a drafting request. Category: {Category}.",
                response.StopDetails?.Category);
        }
        else if (stopReason == StopReason.MaxTokens)
        {
            _logger.LogWarning(
                "Claude drafting call hit the token limit before finishing. StopReason: {StopReason}.",
                stopReason);
        }
        else if (string.IsNullOrWhiteSpace(text))
        {
            _logger.LogError(
                "Claude returned no text content. StopReason: {StopReason}.",
                stopReason);
        }

        return DecideText(stopReason, text);
    }

    /// <summary>
    /// Pure decision logic pulled out of ReadText so it's unit-testable without
    /// constructing the SDK's Message/ApiEnum types, which have no public
    /// constructor. StopReason is a plain enum, so it's usable directly in
    /// tests with no SDK setup.
    /// </summary>
    internal static string DecideText(StopReason stopReason, string text)
    {
        if (stopReason == StopReason.Refusal)
            throw new AiDraftUnavailableException(RefusedMessage);

        // MaxTokens caps thinking plus response text: a truncated draft comes
        // back as HTTP 200 with non-empty text, so this must be checked before
        // the empty-text case below or a truncated answer would slip through.
        if (stopReason == StopReason.MaxTokens)
            throw new AiDraftUnavailableException(UnexpectedResponseMessage);

        if (string.IsNullOrWhiteSpace(text))
            throw new AiDraftUnavailableException(UnexpectedResponseMessage);

        return text;
    }

    /// <summary>
    /// Structured output: guarantees a { "options": [...] } payload so no prose
    /// parsing is needed. The 2-3 count lives in the prompt, not here —
    /// structured outputs ignore array constraints such as minItems.
    /// </summary>
    private static JsonOutputFormat OptionsFormat() => new()
    {
        Schema = new Dictionary<string, JsonElement>
        {
            ["type"] = JsonSerializer.SerializeToElement("object"),
            ["properties"] = JsonSerializer.SerializeToElement(new
            {
                options = new { type = "array", items = new { type = "string" } }
            }),
            ["required"] = JsonSerializer.SerializeToElement(new[] { "options" }),
            ["additionalProperties"] = JsonSerializer.SerializeToElement(false),
        },
    };

    private sealed record OptionsPayload(List<string> Options);

    internal static IReadOnlyList<string> ParseOptions(string json)
    {
        OptionsPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<OptionsPayload>(
                json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException ex)
        {
            throw new AiDraftUnavailableException(UnexpectedResponseMessage, ex);
        }

        // Drop null/whitespace-only entries and trim survivors before capping
        // at three, so a partially-blank array never leaks a null or blank
        // string to the client. An all-blank array falls through to the same
        // "no options" error as a genuinely empty one.
        var options = (payload?.Options ?? [])
            .Where(option => !string.IsNullOrWhiteSpace(option))
            .Select(option => option.Trim())
            .Take(3)
            .ToList();

        if (options.Count == 0)
            throw new AiDraftUnavailableException(
                "The AI returned no solution options. Please try again.");

        return options;
    }

    internal static string Truncate(string text) =>
        text.Length <= MaxPromptCharacters ? text : text[..MaxPromptCharacters];
}
