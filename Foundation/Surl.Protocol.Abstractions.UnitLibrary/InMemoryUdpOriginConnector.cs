namespace Surl.Protocol.Abstractions;

/// <summary>
/// An <see cref="IUdpOriginConnector"/> that hands out <see cref="InMemoryUdpOriginFlow"/>s and
/// records every request, so a server that relays UDP is tested with no network (ADR-0216,
/// decision 4). It resolves no name, applies no allowed-origin rule and constructs no transport
/// type. A destination is reachable unless a test refused it with <see cref="Refuse"/>.
/// </summary>
/// <remarks>
/// Hosts are compared without regard to case. Calls are safe from different threads.
/// </remarks>
public sealed class InMemoryUdpOriginConnector : IUdpOriginConnector
{
    private readonly Dictionary<(string Host, int Port), OriginConnectionFailure> refusals = [];
    private readonly List<OriginConnectionRequest> requests = [];
    private readonly List<InMemoryUdpOriginFlow> flows = [];
    private readonly Lock gate = new();

    /// <summary>
    /// Every <see cref="ConnectAsync"/> call, in order, refused or not.
    /// </summary>
    public IReadOnlyList<OriginConnectionRequest> Requests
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
    /// Every flow handed out, in order.
    /// </summary>
    public IReadOnlyList<InMemoryUdpOriginFlow> Flows
    {
        get
        {
            lock (gate)
            {
                return [.. flows];
            }
        }
    }

    /// <summary>
    /// Makes every later request for <paramref name="host"/> and <paramref name="port"/> fail with
    /// <paramref name="failure"/>.
    /// </summary>
    /// <param name="host">The host the server will name.</param>
    /// <param name="port">The port the server will name.</param>
    /// <param name="failure">Why the flow cannot be opened.</param>
    /// <returns>This instance, so a script is written in one expression.</returns>
    public InMemoryUdpOriginConnector Refuse(string host, int port, OriginConnectionFailure failure)
    {
        ArgumentException.ThrowIfNullOrEmpty(host);

        lock (gate)
        {
            refusals[Key(host, port)] = failure;
        }

        return this;
    }

    /// <inheritdoc/>
    public ValueTask<IUdpOriginFlow> ConnectAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(host);
        cancellationToken.ThrowIfCancellationRequested();

        lock (gate)
        {
            requests.Add(new OriginConnectionRequest(host, port, timeout));

            if (refusals.TryGetValue(Key(host, port), out var failure))
            {
                throw new OriginConnectionException(failure, $"The scripted UDP flow to {host}:{port} failed: {failure}.");
            }

            var flow = new InMemoryUdpOriginFlow(host, port);
            flows.Add(flow);
            return ValueTask.FromResult<IUdpOriginFlow>(flow);
        }
    }

    private static (string Host, int Port) Key(string host, int port) => (host.ToLowerInvariant(), port);
}
