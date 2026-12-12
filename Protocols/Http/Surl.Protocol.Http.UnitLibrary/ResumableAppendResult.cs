namespace Surl.Protocol.Http;

/// <summary>What an append did.</summary>
/// <param name="Outcome">How the append ended.</param>
/// <param name="State">The upload as it stands, or <see langword="null"/> for <see cref="ResumableAppendOutcome.Missing"/>.</param>
/// <param name="CompletedBytes">The whole file for <see cref="ResumableAppendOutcome.Completed"/>, otherwise <see langword="null"/>.</param>
public sealed record ResumableAppendResult(ResumableAppendOutcome Outcome, ResumableUploadState? State, byte[]? CompletedBytes);
