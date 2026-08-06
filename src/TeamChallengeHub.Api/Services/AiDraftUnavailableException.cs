namespace TeamChallengeHub.Api.Services;

/// <summary>
/// The AI provider could not produce a draft. The message is user-facing: the
/// controller returns it as the body of a 503, and the frontend shows it inline
/// next to the draft button.
/// </summary>
public class AiDraftUnavailableException : Exception
{
    public AiDraftUnavailableException(string message) : base(message) { }

    public AiDraftUnavailableException(string message, Exception innerException)
        : base(message, innerException) { }
}
