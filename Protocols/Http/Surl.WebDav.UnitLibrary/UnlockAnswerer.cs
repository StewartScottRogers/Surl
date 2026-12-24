using System.Xml.Linq;
using Surl.Content;

namespace Surl.WebDav;

/// <summary>
/// Answers an <c>UNLOCK</c> by releasing the lock its <c>Lock-Token</c> field names (RFC 4918 section 9.11).
/// </summary>
/// <remarks>
/// <c>204</c> when the lock was on the resource, or reached it from a folder above, and was made by the caller's account.
/// A token that is no lock of the resource (never made, expired, released, or the lock is elsewhere) is <c>409</c> with the
/// <c>lock-token-matches-request-uri</c> precondition; a lock made by another account is <c>403</c>; a missing or malformed
/// <c>Lock-Token</c> field is <c>400</c>. A path the store refuses is as for the other writes. A plain error has no body.
/// </remarks>
/// <param name="store">The content store the path is checked against.</param>
/// <param name="state">The locks.</param>
public sealed class UnlockAnswerer(ContentStore store, WebDavState state)
{
    private readonly ContentStore store = store ?? throw new ArgumentNullException(nameof(store));
    private readonly WebDavState state = state ?? throw new ArgumentNullException(nameof(state));

    /// <summary>
    /// Answers an <c>UNLOCK</c>.
    /// </summary>
    /// <param name="request">The path, <c>Lock-Token</c> field and caller.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
    public WebDavAnswer Answer(WebDavRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (WebDavWriteTarget.RefusalOf(store, request, out _) is { } refusal)
        {
            return refusal;
        }

        if (TokenOf(request.LockTokenField) is not { } token)
        {
            return WebDavWriteTarget.Plain(400);
        }

        string key = WebDavHref.KeyOf(WebDavHref.Of(request.RequestPath, false));
        return state.Locks.Release(key, token, request.Caller.AccountName, request.Caller.ExchangeId) switch
        {
            WebDavUnlock.Released => WebDavWriteTarget.Plain(204),
            WebDavUnlock.NotYours => WebDavWriteTarget.Plain(403),
            _ => WebDavWriteTarget.Xml(409, MultistatusWriter.WriteError(new XElement(WebDavNames.LockTokenMatchesRequestUri))),
        };
    }

    // Coded-URL (section 10.5): the token in angle brackets.
    private static string? TokenOf(string? field)
    {
        string? trimmed = field?.Trim();
        return trimmed is { Length: > 2 } && trimmed[0] == '<' && trimmed[^1] == '>' ? trimmed[1..^1] : null;
    }
}
