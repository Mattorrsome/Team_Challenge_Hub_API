namespace TeamChallengeHub.Api.Services;

public enum AiDraftingProvider
{
    Mock,
    Claude,
}

/// <summary>
/// Bound from the "AiDrafting" configuration section. The API key is expected
/// from user-secrets (local) or the AiDrafting__ApiKey environment variable
/// (deployed) — never from a tracked appsettings file.
/// </summary>
public class AiDraftingOptions
{
    public AiDraftingProvider Provider { get; set; } = AiDraftingProvider.Mock;

    public string? ApiKey { get; set; }

    public string Model { get; set; } = "claude-sonnet-4-6";
}
