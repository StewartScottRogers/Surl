namespace Surl.Protocol.Http;

/// <summary>What joining partial uploads did.</summary>
/// <param name="Outcome">How it ended.</param>
/// <param name="Bytes">The joined bytes for <see cref="ResumableConcatenationOutcome.Joined"/>, otherwise <see langword="null"/>.</param>
public sealed record ResumableConcatenation(ResumableConcatenationOutcome Outcome, byte[]? Bytes);
