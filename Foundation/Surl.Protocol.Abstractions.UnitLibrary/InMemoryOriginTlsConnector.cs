namespace Surl.Protocol.Abstractions;

/// <summary>
/// An <see cref="IOriginTlsConnector"/> that hands out connections and failures a test scripted per
/// origin and records every request with its server name and verification choice, so a server that
/// forwards over TLS is tested with no network (ADR-0222, decision 4). It resolves no name, applies no
/// allowed-origin rule, runs no handshake and constructs no transport type: the scripted connection
/// stands for the already secured one, and a refused origin is scripted as
/// <see cref="OriginConnectionFailure.NotAllowed"/> or <see cref="OriginConnectionFailure.TlsHandshakeFailed"/>.
/// </summary>
/// <remarks>
/// Each origin, a host compared without regard to case and a port, takes the next entry of its own
/// script, in the order it was written. A request for an origin with no script left is
/// <see cref="OriginConnectionFailure.Refused"/>. Calls are safe from different threads.
/// </remarks>
public sealed class InMemoryOriginTlsConnector : IOriginTlsConnector
{
    private readonly Dictionary<(string Host, int Port), Queue<ScriptedOrigin>> scripts = [];
    private readonly List<OriginTlsConnectionRequest> requests = [];
    private readonly Lock gate = new();

    /// <summary>
    /// Every <see cref="ConnectAsync"/> call, in order, failed or not.
    /// </summary>
    public IReadOnlyList<OriginTlsConnectionRequest> Requests
    {
        get
        {
            lock (gate)
            {
                return [.. requests];
            }
        }
    }

    /// <summary>
    /// Scripts the next request for <paramref name="host"/> and <paramref name="port"/> to hand out
    /// <paramref name="connection"/>.
    /// </summary>
    /// <param name="host">The host the server will name.</param>
    /// <param name="port">The port the server will name.</param>
    /// <param name="connection">The secured connection to the origin; the test plays the origin's end.</param>
    /// <returns>This instance, so a script is written in one expression.</returns>
    public InMemoryOriginTlsConnector ScriptConnection(string host, int port, IConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        return Script(host, port, new ScriptedOrigin(connection, OriginConnectionFailure.Refused));
    }

    /// <summary>
    /// Scripts the next request for <paramref name="host"/> and <paramref name="port"/> to fail with
    /// <paramref name="failure"/>.
    /// </summary>
    /// <param name="host">The host the server will name.</param>
    /// <param name="port">The port the server will name.</param>
    /// <param name="failure">Why the connection cannot be opened.</param>
    /// <returns>This instance, so a script is written in one expression.</returns>
    public InMemoryOriginTlsConnector ScriptFailure(string host, int port, OriginConnectionFailure failure) =>
        Script(host, port, new ScriptedOrigin(null, failure));

    /// <inheritdoc/>
    public ValueTask<IConnection> ConnectAsync(
        string host, int port, string serverName, bool verifyCertificate, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(host);
        ArgumentException.ThrowIfNullOrEmpty(serverName);
        cancellationToken.ThrowIfCancellationRequested();

        lock (gate)
        {
            requests.Add(new OriginTlsConnectionRequest(host, port, serverName, verifyCertificate, timeout));

            var scripted = scripts.TryGetValue(Key(host, port), out var script) && script.TryDequeue(out var next)
                ? next
                : new ScriptedOrigin(null, OriginConnectionFailure.Refused);
            var connection = scripted.Connection
                ?? throw new OriginConnectionException(scripted.Failure, $"The scripted TLS connection to {host}:{port} failed: {scripted.Failure}.");

            return ValueTask.FromResult(connection);
        }
    }

    private InMemoryOriginTlsConnector Script(string host, int port, ScriptedOrigin scripted)
    {
        ArgumentException.ThrowIfNullOrEmpty(host);

        lock (gate)
        {
            var key = Key(host, port);

            if (!scripts.TryGetValue(key, out var script))
            {
                script = new Queue<ScriptedOrigin>();
                scripts.Add(key, script);
            }

            script.Enqueue(scripted);
        }

        return this;
    }

    private static (string Host, int Port) Key(string host, int port) => (host.ToLowerInvariant(), port);

    private sealed record ScriptedOrigin(IConnection? Connection, OriginConnectionFailure Failure);
}
