using System.Net;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Xmpp;

/// <summary>
/// The XMPP client-to-server service for the <c>xmpp</c> scheme the Curl port adds (ADR-0083;
/// ADR-0114), judged by RFC 6120, never by the Curl port.
/// </summary>
/// <remarks>
/// <para>
/// Each connection must send its first stream header within what the first head clock has left
/// (<see cref="ExchangeContext.GetFirstHeadTimeLeft"/>, ADR-0006 amendment 6): the head timeout
/// counted from <see cref="ExchangeContext.FirstHeadClockStartTimestamp"/>, so time spent before
/// the server was called counts, or a whole head timeout when the exchange has no start. A stream
/// with no resource bound within twice the head timeout of that same start (of when the server
/// takes the connection, when there is none) is <c>policy-violation</c> (ADR-0114 decision 7). An
/// infinite head timeout sets neither deadline.
/// </para>
/// <para>
/// The header is checked in this order (decision 1): the stream namespace and the default
/// namespace <c>jabber:client</c> (else <c>invalid-namespace</c>), the <c>to</c> domain (else
/// <c>host-unknown</c>; none opens a stream for the first domain served), and a major version of 1
/// (else <c>unsupported-version</c>). The answer is <c>&lt;?xml version='1.0'?&gt;</c> and a response
/// header with <c>from</c> the stream's domain, a new 32-hex-digit <c>id</c>, <c>version='1.0'</c>
/// and the client's <c>xml:lang</c> or <c>en</c>, then the features of the connection's phase
/// (decision 2): when a TLS upgrade is available
/// (<see cref="XmppServerOptions.IsTlsUpgradeAvailable"/>: a certificate is configured or TLS-SRP
/// is served) and before TLS, <c>&lt;starttls&gt;&lt;required/&gt;&lt;/starttls&gt;</c> alone, or under
/// <see cref="XmppServerOptions.AllowPlaintextAuthentication"/> a voluntary <c>&lt;starttls/&gt;</c>
/// beside the plain-text SASL mechanisms; with no upgrade available, or once the connection is TLS,
/// the SASL mechanisms the policy offers for that TLS state, never STARTTLS.
/// <c>&lt;/stream:stream&gt;</c> from the client is answered with the server's, then the connection
/// is closed.
/// </para>
/// <para>
/// <c>&lt;starttls/&gt;</c> is answered <c>&lt;proceed/&gt;</c>, then the upgrade through the listener
/// seam; any byte sent after it before the handshake is thrown away, a failed or unfinished
/// handshake closes with no more bytes, and the client's new stream header must arrive within a
/// whole head timeout of <c>&lt;proceed/&gt;</c>, handshake included, and is answered with a new
/// <c>id</c>. With no TLS upgrade available, or on a connection already TLS, <c>&lt;starttls/&gt;</c>
/// is answered with the TLS <c>&lt;failure/&gt;</c>, <c>&lt;/stream:stream&gt;</c> and a close. While
/// TLS is required, a SASL <c>&lt;auth/&gt;</c> is answered
/// <c>&lt;failure&gt;&lt;encryption-required/&gt;&lt;/failure&gt;</c> and the stream kept.
/// </para>
/// <para>
/// SASL (decision 3, <see cref="XmppSaslLogin"/>): <c>&lt;auth/&gt;</c> naming an offered mechanism
/// runs the policy's exchange through <c>&lt;challenge/&gt;</c> and <c>&lt;response/&gt;</c> to
/// <c>&lt;success/&gt;</c>, SCRAM's server-final message inside it, or a <c>&lt;failure/&gt;</c>
/// (<c>not-authorized</c>, <c>invalid-mechanism</c>, <c>malformed-request</c>,
/// <c>incorrect-encoding</c>, <c>encryption-required</c>, or <c>aborted</c> for <c>&lt;abort/&gt;</c>);
/// the third failure but <c>aborted</c> ends the stream with <c>policy-violation</c>. After success
/// the client's new stream header, within a whole head timeout, is answered with <c>&lt;bind/&gt;</c>
/// alone. Binding (decision 4, <see cref="XmppResourceBinding"/>): an IQ <c>set</c> of
/// <c>&lt;bind/&gt;</c> is answered with the full JID, the client's resource or a generated
/// <c>surl-</c> one; a stanza before it is <c>not-authorized</c>.
/// </para>
/// <para>
/// Stanzas (decision 5, <see cref="XmppStanzaRouter"/>): the streams one server instance has
/// bound are routed between, messages to a full or bare JID, with <c>from</c> stamped; IQs to a
/// served domain or an account are answered with service discovery (XEP-0030), ping (XEP-0199)
/// and an empty roster, any other <c>get</c> or <c>set</c> with <c>service-unavailable</c>, and a
/// malformed stanza with the stanza error RFC 6120 8.3 names; a <c>from</c> not the stream's own
/// is <c>invalid-from</c>.
/// </para>
/// <para>
/// Every refusal is a stream error with no text, then <c>&lt;/stream:stream&gt;</c> and a close,
/// preceded by a response header when none was sent (decision 6); <see cref="XmppStreamReader"/>
/// lists what the XML itself is refused for. No header within its time (above), or a limit
/// cancelling the exchange, is <c>connection-timeout</c>; shutdown is <c>system-shutdown</c>.
/// Before login a stanza is <c>not-authorized</c>, another element in <c>jabber:client</c> is
/// <c>unsupported-stanza-type</c>, and any other element but SASL's is <c>policy-violation</c>.
/// BL-540 serves <c>xmpps</c> by wrapping this server
/// in the implicit-TLS seam; a connection that is TLS from its first byte starts at the post-TLS
/// features.
/// </para>
/// </remarks>
/// <param name="options">The mail domains and the random source; <see cref="XmppServerOptions.Default"/> when null.</param>
public sealed class XmppServer(XmppServerOptions? options = null)
    : IConnectionProtocolServer, IConnectionRefusalWriter, IExchangeBytesRedactingServer
{
    private readonly XmppServerOptions options = options ?? XmppServerOptions.Default;

    // The streams this instance has bound, which its stanzas are routed between (decision 5).
    private readonly XmppSessionRegistry sessions = new(options?.AccountBook ?? new XmppAccountBook(TimeProvider.System));

    /// <inheritdoc/>
    public IReadOnlyList<string> Schemes { get; } = Array.AsReadOnly(["xmpp"]);

    /// <summary>
    /// Creates the redactor that logs the text of a SASL PLAIN <c>&lt;auth/&gt;</c> (or its <c>&lt;response/&gt;</c>)
    /// as <c>****</c> and every other byte as it arrived (ADR-0182, decision 6).
    /// </summary>
    /// <param name="context">The exchange the redactor is for.</param>
    /// <returns>A redactor for the connection, used by that exchange alone.</returns>
    public IReceivedBytesRedactor CreateRedactor(ExchangeRedactionContext context) => new XmppSaslPlainRedactor();

    /// <inheritdoc/>
    public Task ServeAsync(IConnection connection, ExchangeContext context)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(context);

        return new XmppServerConnection(connection, context, options, sessions).ServeAsync();
    }

    /// <summary>
    /// Answers a connection past <c>--max-connections</c> or <c>--max-connections-per-address</c>
    /// with a response header, the stream error <c>resource-constraint</c> and the close, before
    /// the client's header is read (ADR-0114 decisions 6 and 7). The header's <c>from</c> is the
    /// local address the connection arrived on, as an IP literal, and is left out on a Unix socket.
    /// </summary>
    /// <param name="connection">The refused connection.</param>
    /// <param name="refusal">Which limit refused it; both are answered alike.</param>
    /// <param name="cancellationToken">Ends the write.</param>
    /// <returns>A task that completes when the refusal is written.</returns>
    public async ValueTask WriteRefusalAsync(IConnection connection, ConnectionRefusal refusal, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);

        var from = connection.LocalEndPoint is IPEndPoint local ? XmppDomains.Literal(local.Address) : null;
        var id = options.RandomSource.NextHexDigits(XmppStreamText.StreamIdHexDigits);
        var text = XmppStreamText.ResponseHeader(from, id, XmppStreamText.DefaultLanguage) +
            XmppStreamText.ErrorAndClose(XmppStreamErrors.ResourceConstraint);
        await connection.WriteAsync(Encoding.UTF8.GetBytes(text), cancellationToken);
        await connection.CompleteWritesAsync(cancellationToken);
    }
}
