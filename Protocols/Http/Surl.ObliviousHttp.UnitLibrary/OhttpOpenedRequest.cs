namespace Surl.ObliviousHttp;

/// <summary>What <see cref="OhttpGatewayKey.OpenRequest" /> gave: the named outcome and, when it opened, the request and the means to seal the answer.</summary>
/// <param name="Outcome">What was found.</param>
/// <param name="BinaryHttpBytes">The opened Binary HTTP request message, or empty when it did not open.</param>
/// <param name="Request">The decoded request, or <see langword="null"/> unless <paramref name="Outcome" /> is <see cref="OhttpOpenOutcome.Opened" />.</param>
/// <param name="ResponseSealer">Seals the response to this request: given once the encapsulation was removed (<see cref="OhttpOpenOutcome.Opened" />, and <see cref="OhttpOpenOutcome.MalformedBinaryHttp" /> or <see cref="OhttpOpenOutcome.TooLarge" /> for the Binary HTTP inside, RFC 9458 section 5.2), otherwise <see langword="null"/>.</param>
public sealed record OhttpOpenedRequest(
    OhttpOpenOutcome Outcome, byte[] BinaryHttpBytes, BinaryHttpRequest? Request, OhttpResponseSealer? ResponseSealer);
