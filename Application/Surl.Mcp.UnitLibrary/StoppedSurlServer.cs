using Surl.Protocol.Abstractions;

namespace Surl.Mcp;

/// <summary>How one stopped server ended (ADR-0103 decision 3, BL-2529).</summary>
/// <param name="ExitCode">The exit code <c>surl</c> would have exited with.</param>
/// <param name="Failure">
/// Why the stop was not clean, as <c>SurlServer.StopFailure</c> says (serving crashed, or a store could not be saved), or
/// <see langword="null"/> when it was clean.
/// </param>
public sealed record StoppedSurlServer(SurlExitCode ExitCode, string? Failure);
