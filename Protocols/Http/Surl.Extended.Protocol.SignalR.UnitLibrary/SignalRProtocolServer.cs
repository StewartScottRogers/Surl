using Surl.HttpServing;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.SignalR;

/// <summary>
/// The SignalR server: one hub per listener, answering the <c>signalr</c> and <c>signalrs</c>
/// schemes the Curl port adds over HTTP/1.1 (ADR-0119; ADR-0083). It is judged by ASP.NET Core
/// SignalR's TransportProtocols.md and HubProtocol.md, not by upstream curl, which has no SignalR.
/// </summary>
/// <remarks>
/// It answers negotiate and judges every request's login through the
/// <see cref="IAuthenticationPolicy"/>'s HTTP session, and serves the hub over the WebSocket
/// transport. <c>signalrs</c> is <c>signalr</c> inside the TLS the listener seam provides.
/// HTTP/1.1 framing, the head limit and timeouts are <see cref="Http1ConnectionServer"/>'s.
/// </remarks>
public sealed class SignalRProtocolServer : IConnectionProtocolServer, IExchangeBytesRedactingServer
{
    /// <summary>
    /// The plain scheme.
    /// </summary>
    public const string PlainScheme = "signalr";

    /// <summary>
    /// The scheme served inside TLS.
    /// </summary>
    public const string TlsScheme = "signalrs";

    private readonly SignalRHubPath hubPath;
    private readonly SignalRHubConnections connections;
    private readonly IAuthenticationPolicy authenticationPolicy;

    /// <summary>
    /// Creates the server.
    /// </summary>
    /// <param name="hubPath">Where the hub is served, from the listen URL's path.</param>
    /// <param name="connections">The hub's connections, shared by every connection the server serves.</param>
    /// <param name="authenticationPolicy">The policy whose HTTP session judges each request's login.</param>
    public SignalRProtocolServer(SignalRHubPath hubPath, SignalRHubConnections connections, IAuthenticationPolicy authenticationPolicy)
    {
        ArgumentNullException.ThrowIfNull(hubPath);
        ArgumentNullException.ThrowIfNull(connections);
        ArgumentNullException.ThrowIfNull(authenticationPolicy);

        this.hubPath = hubPath;
        this.connections = connections;
        this.authenticationPolicy = authenticationPolicy;
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> Schemes { get; } = [PlainScheme, TlsScheme];

    /// <summary>
    /// Creates the redactor that masks the <c>Authorization</c>, <c>Proxy-Authorization</c> and API-key
    /// fields of the HTTP/1.1 request heads on one connection, so the exchange log never holds them
    /// (ADR-0182, decision 7; BL-1465).
    /// </summary>
    /// <param name="context">The exchange the redactor is for.</param>
    /// <returns>A redactor for that exchange alone.</returns>
    public IReceivedBytesRedactor CreateRedactor(ExchangeRedactionContext context) => HttpExchangeRedaction.CreateRedactor();

    /// <summary>
    /// Ends every connection of the hub, so a broadcast afterwards reaches none of them.
    /// </summary>
    public void EndAllConnections() => connections.EndAll();

    /// <inheritdoc/>
    public Task ServeAsync(IConnection connection, ExchangeContext context)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(context);

        var authentication = authenticationPolicy.StartHttpConnection(connection.TlsSession, LoginExchange.Of(context));
        var answerer = new SignalRRequestAnswerer(hubPath, connections, authentication, context);

        return ServeUntilClosedAsync(new Http1ConnectionServer(answerer, context), connection);
    }

    private static async Task ServeUntilClosedAsync(Http1ConnectionServer server, IConnection connection)
    {
        try
        {
            await server.ServeAsync(connection);
        }
        catch (SignalREventStreamAbandonedException)
        {
            // The session noted why. Returning leaves the close to the engine's dispose, never an abort.
        }
    }
}
