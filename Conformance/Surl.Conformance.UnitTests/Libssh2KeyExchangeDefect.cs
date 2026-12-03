namespace Surl.Conformance;

/// <summary>
/// Recognises the one failure ADR-0062 explains: the Windows reference curl's libssh2 1.11.1 on WinCNG
/// hashes a shared secret with a zero top byte wrongly, so about 1 SSH key exchange in 256 ends with
/// exit 2 and <c>-8, Unable to exchange encryption keys</c>. The run plays such a case once more.
/// </summary>
internal static class Libssh2KeyExchangeDefect
{
    /// <summary>curl's exit code for a failed SSH session setup (<c>CURLE_FAILED_INIT</c> is 2).</summary>
    public const int ExitCode = 2;

    /// <summary>The text of libssh2's <c>LIBSSH2_ERROR_KEY_EXCHANGE_FAILURE</c> in curl's message.</summary>
    public const string Message = "-8, Unable to exchange encryption keys";

    /// <summary>
    /// Whether a curl run ended with this defect: only on Windows, exit 2, and its stderr naming the message.
    /// </summary>
    /// <param name="isWindows">Whether the reference curl is the Windows pin.</param>
    /// <param name="exitCode">curl's exit code, or null when it has none.</param>
    /// <param name="standardError">What curl wrote to stderr.</param>
    /// <returns>True when the case should be run once more.</returns>
    public static bool Matches(bool isWindows, int? exitCode, string standardError) =>
        isWindows && exitCode == ExitCode && standardError.Contains(Message, StringComparison.Ordinal);
}
