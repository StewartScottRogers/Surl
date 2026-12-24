namespace Surl.Core;

/// <summary>
/// What the operator's log says about a failure (ADR-0207, Amendment 6). Surl's transports give an
/// <see cref="IOException"/> a fixed message a protocol server may read, and keep the reason as the
/// inner exception; only the log is told that reason.
/// </summary>
internal static class LoggedFailure
{
    /// <summary>
    /// The failure's message, followed for an <see cref="IOException"/> by <c>Cause:</c> and its
    /// innermost exception's message when the message does not already hold it. An innermost
    /// <see cref="ObjectDisposedException"/>, which only says the connection was closed, is left out.
    /// </summary>
    /// <param name="failure">The failure to note; the result is for the operator's log alone.</param>
    /// <returns>The text to put in the note.</returns>
    public static string Describe(Exception failure)
    {
        Exception cause = failure.GetBaseException();

        return failure is IOException && cause is not ObjectDisposedException
            && !failure.Message.Contains(cause.Message, StringComparison.Ordinal)
                ? $"{failure.Message} Cause: {cause.Message}"
                : failure.Message;
    }
}
