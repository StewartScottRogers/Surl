namespace Surl.HttpMessage;

/// <summary>
/// What <see cref="HttpConnectionReader.ReadRequestHeadAsync"/> read: a request head, or the
/// named reason there is none; when the head failed after its request line was read, also that
/// line's method, as <see cref="RequestMethod"/>.
/// </summary>
public sealed class HttpRequestHeadReadResult
{
    private HttpRequestHeadReadResult(HttpRequestHeadReadOutcome outcome, HttpRequestHead? head, string? method)
    {
        Outcome = outcome;
        Head = head;
        RequestMethod = method;
    }

    /// <summary>
    /// How the read ended.
    /// </summary>
    public HttpRequestHeadReadOutcome Outcome { get; }

    /// <summary>
    /// The head read, when <see cref="Outcome"/> is
    /// <see cref="HttpRequestHeadReadOutcome.HeadRead"/>; otherwise <see langword="null"/>.
    /// </summary>
    public HttpRequestHead? Head { get; }

    /// <summary>
    /// The method of the request line when it was read, even if the head failed after it
    /// (a malformed field line); <see langword="null"/> when the request line itself was not read.
    /// </summary>
    public string? RequestMethod { get; }

    /// <summary>
    /// A result carrying a head that was read.
    /// </summary>
    /// <param name="head">The head.</param>
    /// <returns>A result whose outcome is <see cref="HttpRequestHeadReadOutcome.HeadRead"/>.</returns>
    public static HttpRequestHeadReadResult Read(HttpRequestHead head)
    {
        ArgumentNullException.ThrowIfNull(head);

        return new HttpRequestHeadReadResult(HttpRequestHeadReadOutcome.HeadRead, head, head.Method);
    }

    /// <summary>
    /// A result carrying no head, for the reason given.
    /// </summary>
    /// <param name="outcome">Why there is no head; anything but <see cref="HttpRequestHeadReadOutcome.HeadRead"/>.</param>
    /// <param name="requestMethod">The method of the request line, when it was read before the head failed; otherwise <see langword="null"/>.</param>
    /// <returns>A result with that outcome and no head.</returns>
    /// <exception cref="ArgumentException"><paramref name="outcome"/> is <see cref="HttpRequestHeadReadOutcome.HeadRead"/>.</exception>
    public static HttpRequestHeadReadResult NoHead(HttpRequestHeadReadOutcome outcome, string? requestMethod = null)
    {
        if (outcome == HttpRequestHeadReadOutcome.HeadRead)
        {
            throw new ArgumentException("A result without a head needs the reason there is none.", nameof(outcome));
        }

        return new HttpRequestHeadReadResult(outcome, null, requestMethod);
    }
}
