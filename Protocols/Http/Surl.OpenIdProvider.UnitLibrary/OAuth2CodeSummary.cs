namespace Surl.OpenIdProvider;

/// <summary>
/// What the code book shows of one authorization code: never its value, only an id that is safe to publish.
/// </summary>
/// <param name="Id">The code's id in the book, such as <c>code-1</c>.</param>
/// <param name="ClientId">The client the code was issued to.</param>
/// <param name="Subject">The user who authorized.</param>
/// <param name="Scope">The scope granted, or <see langword="null"/>.</param>
/// <param name="State">Whether the code is pending, used or expired.</param>
public sealed record OAuth2CodeSummary(string Id, string ClientId, string Subject, string? Scope, OAuth2CodeState State);
