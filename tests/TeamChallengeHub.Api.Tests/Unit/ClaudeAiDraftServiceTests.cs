using TeamChallengeHub.Api.Services;
using Xunit;

namespace TeamChallengeHub.Api.Tests.Unit;

/// <summary>
/// Covers the two pure helpers. The HTTP path is SDK code and is verified
/// manually — see the spec's "Manual verification" section.
/// </summary>
public class ClaudeAiDraftServiceTests
{
    [Fact]
    public void ParseOptions_returns_the_options_in_order()
    {
        var result = ClaudeAiDraftService.ParseOptions(
            """{"options":["Automate the gates.","Split the pipeline."]}""");

        Assert.Equal(new[] { "Automate the gates.", "Split the pipeline." }, result);
    }

    [Fact]
    public void ParseOptions_keeps_at_most_three_options()
    {
        var result = ClaudeAiDraftService.ParseOptions(
            """{"options":["One","Two","Three","Four"]}""");

        Assert.Equal(new[] { "One", "Two", "Three" }, result);
    }

    [Fact]
    public void ParseOptions_throws_when_the_options_array_is_empty()
    {
        var ex = Assert.Throws<AiDraftUnavailableException>(
            () => ClaudeAiDraftService.ParseOptions("""{"options":[]}"""));

        Assert.Contains("no solution options", ex.Message);
    }

    [Fact]
    public void ParseOptions_throws_on_malformed_json()
    {
        var ex = Assert.Throws<AiDraftUnavailableException>(
            () => ClaudeAiDraftService.ParseOptions("not json at all"));

        Assert.Contains("unexpected response", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ParseOptions_throws_when_the_options_key_is_missing()
    {
        var ex = Assert.Throws<AiDraftUnavailableException>(
            () => ClaudeAiDraftService.ParseOptions("""{}"""));

        Assert.Contains("no solution options", ex.Message);
    }

    [Fact]
    public void ParseOptions_throws_when_the_options_value_is_null()
    {
        var ex = Assert.Throws<AiDraftUnavailableException>(
            () => ClaudeAiDraftService.ParseOptions("""{"options":null}"""));

        Assert.Contains("no solution options", ex.Message);
    }

    [Fact]
    public void Truncate_leaves_short_text_untouched()
    {
        Assert.Equal("Deploys are slow.", ClaudeAiDraftService.Truncate("Deploys are slow."));
    }

    [Fact]
    public void Truncate_caps_long_text_at_the_limit()
    {
        var result = ClaudeAiDraftService.Truncate(new string('x', 5000));

        Assert.Equal(4000, result.Length);
    }
}
