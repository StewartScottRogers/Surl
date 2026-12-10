using Surl.Protocol.Abstractions;

namespace Surl.Api;

/// <summary>
/// What a <see cref="SurlEventQuery"/> reads off one kept event: its kind, its exchange, its scheme, listen URL
/// and account, and whether it matches.
/// </summary>
internal static class SurlEventFacts
{
    /// <summary>The kind of <paramref name="surlEvent"/>.</summary>
    /// <param name="surlEvent">An event.</param>
    /// <returns>Its kind, or <see langword="null"/> for exchange bytes and any event kind not kept.</returns>
    public static SurlEventKind? KindOf(SurlEvent surlEvent) =>
        Enum.TryParse<SurlEventKind>(surlEvent.KindName.Replace("_", string.Empty, StringComparison.Ordinal), ignoreCase: true, out var kind)
            ? kind
            : null;

    /// <summary>The exchange an event belongs to, or <see langword="null"/> when it belongs to none.</summary>
    /// <param name="surlEvent">An event.</param>
    /// <returns>Its exchange ID.</returns>
    public static long? ExchangeIdOf(SurlEvent surlEvent) => surlEvent.ExchangeId;

    /// <summary>Whether <paramref name="at"/> lies in the query's window, <c>Since</c> inclusive, <c>Until</c> exclusive.</summary>
    /// <param name="at">A time.</param>
    /// <param name="query">The query.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool IsWithin(DateTimeOffset at, SurlEventQuery query) =>
        (query.Since is not { } since || at >= since) && (query.Until is not { } until || at < until);

    /// <summary>Whether <paramref name="scheme"/> is the query's, case-insensitive; any scheme when it names none.</summary>
    /// <param name="scheme">A scheme, or <see langword="null"/> when unknown.</param>
    /// <param name="query">The query.</param>
    /// <returns><see langword="true"/> when it matches.</returns>
    public static bool IsScheme(string? scheme, SurlEventQuery query) =>
        query.Scheme is null || string.Equals(query.Scheme, scheme, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether <paramref name="surlEvent"/> is one <paramref name="query"/> asks for.</summary>
    /// <param name="surlEvent">A kept event.</param>
    /// <param name="exchange">The recorded exchange it belongs to, or <see langword="null"/> when none is held.</param>
    /// <param name="query">The query.</param>
    /// <returns><see langword="true"/> when every given property matches.</returns>
    public static bool Matches(SurlEvent surlEvent, ExchangeFacts? exchange, SurlEventQuery query) =>
        surlEvent.Sequence > query.AfterSequence
        && IsWithin(surlEvent.At, query)
        && IsOfKindAndStore(surlEvent, query)
        && IsChange(surlEvent, query)
        && IsNamed(surlEvent, query)
        && IsOfSchemeAndListenUrl(surlEvent, exchange, query)
        && (query.Account is null || NamesAccount(surlEvent, exchange, query.Account));

    private static bool IsOfKindAndStore(SurlEvent surlEvent, SurlEventQuery query) =>
        (query.Kind is null || KindOf(surlEvent) == query.Kind)
        && IsOfStore(surlEvent, query);

    private static bool IsOfStore(SurlEvent surlEvent, SurlEventQuery query) =>
        surlEvent is StoreChangedEvent change
            ? IsStore(change.Store, query)
            : query.Store is null && query.StoreName is null;

    private static bool IsStore(StoreName changed, SurlEventQuery query) =>
        (query.Store is not { } kind || changed == kind)
        && (query.StoreName is not { } name || changed == name);

    private static bool IsChange(SurlEvent surlEvent, SurlEventQuery query) =>
        query.Change is not { } wanted || (surlEvent is StoreChangedEvent change && change.Change == wanted);

    private static bool IsNamed(SurlEvent surlEvent, SurlEventQuery query) =>
        query.Name is not { } name
        || (surlEvent is StoreChangedEvent change && IsNameOrSegmentPrefix(name, change.Name))
        || (surlEvent is CookieReceivedEvent cookie && string.Equals(name, cookie.Name, StringComparison.Ordinal));

    /// <summary>Whether <paramref name="name"/> is <paramref name="prefix"/> or lies under it as a path segment.</summary>
    /// <param name="prefix">The queried name.</param>
    /// <param name="name">A changed name.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool IsNameOrSegmentPrefix(string prefix, string name) =>
        name == prefix || name.StartsWith(prefix.EndsWith('/') ? prefix : prefix + '/', StringComparison.Ordinal);

    private static bool IsOfSchemeAndListenUrl(SurlEvent surlEvent, ExchangeFacts? exchange, SurlEventQuery query) =>
        IsScheme(surlEvent.Scheme ?? exchange?.Scheme, query)
        && (query.ListenUrl is null || query.ListenUrl == exchange?.ListenUrl);

    private static bool NamesAccount(SurlEvent surlEvent, ExchangeFacts? exchange, string account) =>
        surlEvent.Account is { } own ? own == account : exchange?.HasJudgedLoginFor(account) == true;
}
