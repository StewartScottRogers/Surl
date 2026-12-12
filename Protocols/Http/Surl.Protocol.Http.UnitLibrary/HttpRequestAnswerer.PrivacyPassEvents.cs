using Surl.HttpServing;
using Surl.PrivacyPass;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

/// <summary>
/// Publishes what the Privacy Pass issuer and origin did (ADR-0224 decision 6 item 2) on the instance's event stream. The event holds the
/// request path and the public key ID, never a nonce, token, signature or private key.
/// </summary>
internal sealed partial class HttpRequestAnswerer
{
    private void PublishPrivacyPass(HttpRequest request, PrivacyPassAction action, TokenKey key, string reason) =>
        context.Events.Publish(new PrivacyPassEvent(context.ExchangeId, action, RequestPath(request.Target), Convert.ToHexString(key.KeyId), reason));
}
