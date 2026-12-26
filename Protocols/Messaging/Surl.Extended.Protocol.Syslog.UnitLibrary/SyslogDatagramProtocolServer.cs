using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Syslog;

/// <summary>
/// Receives syslog over UDP (RFC 5426): each datagram of a flow is one message, published to the
/// message bus. One flow is one exchange (ADR-0232 decision 4). Nothing is ever sent back.
/// </summary>
public sealed class SyslogDatagramProtocolServer : IDatagramProtocolServer
{
    private readonly SyslogPublisher publisher;

    /// <summary>Creates a server publishing to <paramref name="bus"/>.</summary>
    /// <param name="bus">The message bus every broker shares.</param>
    public SyslogDatagramProtocolServer(MessageBus.MessageBus bus) => publisher = new SyslogPublisher(bus);

    /// <inheritdoc/>
    public IReadOnlyList<string> Schemes { get; } = Array.AsReadOnly(["syslog"]);

    /// <summary>Publishes the flow's datagrams until the exchange is cancelled.</summary>
    /// <param name="flow">The datagrams of one sender.</param>
    /// <param name="context">The exchange.</param>
    /// <returns>A task that ends only by an exception, cancellation included.</returns>
    public async Task ServeAsync(IDatagramFlow flow, ExchangeContext context)
    {
        ArgumentNullException.ThrowIfNull(flow);
        ArgumentNullException.ThrowIfNull(context);

        var datagram = flow.FirstDatagram;
        while (true)
        {
            // A dropped datagram has no connection to close: the next one is served.
            await publisher.PublishAsync(SyslogMessageReader.Read(datagram), context, connection: null);
            datagram = await flow.ReceiveAsync(context.CancellationToken);
        }
    }
}
