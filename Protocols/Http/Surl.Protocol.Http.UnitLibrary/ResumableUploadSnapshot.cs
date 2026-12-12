namespace Surl.Protocol.Http;

/// <summary>One resumable upload together with the bytes staged for it, as a snapshot of the book keeps it.</summary>
/// <param name="State">The upload as it stood.</param>
/// <param name="StagedBytes">The bytes staged so far: <see cref="ResumableUploadState.Offset"/> of them.</param>
public sealed record ResumableUploadSnapshot(ResumableUploadState State, byte[] StagedBytes);
