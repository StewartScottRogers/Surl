using Surl.Http3;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// Answers every request that is not an extended <c>CONNECT</c> for <c>connect-udp</c> (ADR-0216 decision 3), in the same
/// order as one that is: <c>400</c> for a <c>:scheme</c> other than <c>https</c>, the login, then <c>404</c> for a path outside
/// the templates, <c>400</c> for a malformed variable and <c>405</c> with <c>allow: CONNECT</c> for a path of the templates.
/// The answer has no body.
/// </summary>
/// <param name="judge">Judges each request.</param>
internal sealed class MasqueRequestStreamHandler(MasqueRequestJudge judge) : IHttp3RequestStreamHandler
{
    /// <inheritdoc />
    public async Task ServeRequestStreamAsync(Http3RequestStream stream, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var verdict = await judge.JudgeAsync(stream.Head, isConnectUdp: false, cancellationToken);
        await stream.WriteHeadersAsync(verdict.Refusal!, endStream: true, cancellationToken);
    }
}
