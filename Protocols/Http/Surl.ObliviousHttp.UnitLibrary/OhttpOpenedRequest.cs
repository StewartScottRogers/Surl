namespace Surl.ObliviousHttp;

/// <summary>What <see cref="OhttpGatewayKey.OpenRequest" /> gave: the named outcome and, when it opened, the request and the means to seal the answer.</summary>
/// <param name="Outcome">What was found.</param>
/// <param name="BinaryHttpBytes">The opened Binary HTTP request message, or empty when it did not open.</param>
/// <param name="Request">The decoded request, or <see langword="null"/> unless <paramref name="Outcome" /> is <see cref="OhttpOpenOutcome.Opened" />.</param>
/// <param name="ResponseSealer">Seals the response to this request, or <see langword="null"/> unless the request opened.</param>
public sealed record OhttpOpenedRequest(
    OhttpOpenOutcome Outcome, byte[] BinaryHttpBytes, BinaryHttpRequest? Request, OhttpResponseSealer? ResponseSealer);
