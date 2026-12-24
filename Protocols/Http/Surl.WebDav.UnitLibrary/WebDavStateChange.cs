namespace Surl.WebDav;

/// <summary>
/// One change to <see cref="WebDavState"/>, for the <c>webdav</c> store to publish (ADR-0213 decision 6). It names the
/// resource and nothing else: never a lock token and never a property value.
/// </summary>
/// <param name="Kind">What happened.</param>
/// <param name="Path">The resource key, as <see cref="WebDavState"/> keys it.</param>
/// <param name="ExchangeId">The exchange whose request made the change; <see langword="null"/> for a change the test or a lock's
/// expiry made.</param>
public sealed record WebDavStateChange(WebDavChangeKind Kind, string Path, long? ExchangeId = null);
