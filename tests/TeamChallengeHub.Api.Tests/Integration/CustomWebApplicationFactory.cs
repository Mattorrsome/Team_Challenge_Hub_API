namespace TeamChallengeHub.Api.Tests.Integration;

// Never construct a real AnthropicClient under test: no key on CI, no
// network call, deterministic draft output. All wiring lives in the shared
// SqliteWebApplicationFactory base.
public class CustomWebApplicationFactory : SqliteWebApplicationFactory
{
}
