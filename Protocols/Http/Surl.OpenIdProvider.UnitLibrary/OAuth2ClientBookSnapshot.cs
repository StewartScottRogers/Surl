namespace Surl.OpenIdProvider;

/// <summary>
/// The client book as it stood, for <see cref="OAuth2ClientBook.Restore"/>.
/// </summary>
/// <param name="Clients">Every client held, those given at start and those added since.</param>
public sealed record OAuth2ClientBookSnapshot(IReadOnlyList<OAuth2ClientRecord> Clients);
