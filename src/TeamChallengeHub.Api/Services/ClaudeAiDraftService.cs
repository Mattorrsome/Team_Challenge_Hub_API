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
        var response = await SendAsync(
            operation: nameof(DraftProblemStatementAsync),
            systemPrompt: ProblemStatementSystemPrompt,
            userContent: Truncate(rawNotes),
            maxTokens: 2048,
            format: null);

        var text = ReadText(response);
        return text.Trim();
    }

    public async Task<IReadOnlyList<string>> DraftSolutionOptionsAsync(string problemStatement)
    {
        var response = await SendAsync(
            operation: nameof(DraftSolutionOptionsAsync),
            systemPrompt: SolutionOptionsSystemPrompt,
            userContent: Truncate(problemStatement),
            maxTokens: 4096,
            format: OptionsFormat());

        return ParseOptions(ReadText(response));
    }

    private async Task<Message> SendAsync(
        string operation,
        string systemPrompt,
        string userContent,
        long maxTokens,
        JsonOutputFormat? format)
    {
        // OutputConfig.Format is init-only, so it must be set in the
        // initializer rather than assigned afterward.
        var outputConfig = format is null
            ? new OutputConfig { Effort = Effort.Low }
            : new OutputConfig { Effort = Effort.Low, Format = format };

        try
        {
            // No Thinking parameter: adaptive is the Claude Opus 5 default.
            return await _client.Messages.Create(new MessageCreateParams
            {
                Model = _options.Model,
                MaxTokens = maxTokens,
                System = systemPrompt,
                OutputConfig = outputConfig,
                Messages = [new() { Role = Role.User, Content = userContent }],
            });
        }
        catch (AnthropicApiException ex)
        {
            // Never log prompt content — RawNotes/ProblemStatement are
            // business-sensitive per the design spec.
            _logger.LogError(ex, "Claude drafting call failed during {Operation}.", operation);
            throw new AiDraftUnavailableException(UnavailableMessage, ex);
        }
        catch (AnthropicIOException ex)
        {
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
        if (response.StopReason == "refusal")
        {
            _logger.LogWarning(
                "Claude declined a drafting request. Category: {Category}.",
                response.StopDetails?.Category);
            throw new AiDraftUnavailableException(RefusedMessage);
        }

        var text = string.Concat(response.Content
            .Select(block => block.Value)
            .OfType<TextBlock>()
            .Select(block => block.Text));

        if (string.IsNullOrWhiteSpace(text))
        {
            _logger.LogError(
                "Claude returned no text content. StopReason: {StopReason}.",
                response.StopReason);
            throw new AiDraftUnavailableException(UnexpectedResponseMessage);
        }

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

        if (payload?.Options is null || payload.Options.Count == 0)
            throw new AiDraftUnavailableException(
                "The AI returned no solution options. Please try again.");

        // Hold the documented 2-3 contract even if the model returns more.
        return payload.Options.Take(3).ToList();
    }

    internal static string Truncate(string text) =>
        text.Length <= MaxPromptCharacters ? text : text[..MaxPromptCharacters];
}
