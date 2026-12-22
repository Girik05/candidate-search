namespace CandidateSearch.Api.Common;

/// <summary>
/// A token passed signature/lifetime validation but is unusable — for example
/// it lacks a claim the API depends on. That is the caller's fault (401), not a
/// server fault (500). A dedicated type, rather than the BCL's
/// UnauthorizedAccessException, means an unrelated failure such as a file
/// permission error can never be mistaken for a bad token.
/// </summary>
public sealed class InvalidTokenException(string message) : Exception(message);
