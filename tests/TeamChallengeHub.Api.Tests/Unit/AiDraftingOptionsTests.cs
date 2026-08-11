using Microsoft.Extensions.Configuration;
using TeamChallengeHub.Api.Services;
using Xunit;

namespace TeamChallengeHub.Api.Tests.Unit;

public class AiDraftingOptionsTests
{
    [Fact]
    public void Defaults_to_the_mock_provider_and_sonnet_4_6()
    {
        var options = new AiDraftingOptions();

        Assert.Equal(AiDraftingProvider.Mock, options.Provider);
        Assert.Equal("claude-sonnet-4-6", options.Model);
        Assert.Null(options.ApiKey);
    }

    [Fact]
    public void Binds_provider_from_configuration_case_insensitively()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AiDrafting:Provider"] = "claude",
                ["AiDrafting:ApiKey"] = "sk-test",
            })
            .Build();

        var options = config.GetSection("AiDrafting").Get<AiDraftingOptions>()!;

        Assert.Equal(AiDraftingProvider.Claude, options.Provider);
        Assert.Equal("sk-test", options.ApiKey);
        // Not present in configuration, so the property default survives binding.
        Assert.Equal("claude-sonnet-4-6", options.Model);
    }
}
