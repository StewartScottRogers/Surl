using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Ssh;

/// <summary>
/// The relay of one confirmed <c>direct-tcpip</c> channel (RFC 4254, sections 5.2, 5.3 and 7.2):
/// the client's channel data to the connection to the destination and its bytes back as channel
/// data, each within the other side's window. The client's <c>EOF</c> shuts the destination's
/// write side; the destination closing, or the client's <c>CLOSE</c>, ends the relay, which then
/// sends <c>EOF</c> and <c>CLOSE</c> unless the client's <c>CLOSE</c> has been answered and
/// closes the destination's connection.
/// </summary>
/// <param name="connection">The SSH connection the channel's messages are written on.</param>
/// <param name="channel">The channel, confirmed already.</param>
/// <param name="origin">The open connection to the destination.</param>
internal sealed class SshForwardedChannelRun(SshConnectionProtocol connection, SshSessionChannel channel, IConnection origin)
{
    private const int BufferBytes = 16384;

    private readonly CancellationTokenSource stop = new();
    private readonly Lock endGate = new();
    private SshForwardedChannelEnd? closedBy;

    /// <summary>
    /// The bytes the client sent to the destination so far.
    /// </summary>
    public long BytesToOrigin { get; private set; }

    /// <summary>
    /// The bytes the destination sent to the client so far.
    /// </summary>
    public long BytesFromOrigin { get; private set; }

    /// <summary>
    /// Which side ended the relay; the client's side until the destination ends it.
    /// </summary>
    public SshForwardedChannelEnd ClosedBy
    {
        get
        {
            lock (endGate)
            {
                return closedBy ?? SshForwardedChannelEnd.Client;
            }
        }
    }

    /// <summary>
    /// Relays until one side ends it, then sends the server's <c>EOF</c> and <c>CLOSE</c> and closes
    /// the destination's connection.
    /// </summary>
    /// <param name="cancellationToken">Cuts the relay and the final writes off.</param>
    /// <returns>A task that completes when the relay is over.</returns>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, stop.Token))
        {
            // The relays and the watch end only by catching what they meet, so this never throws.
            await Task.WhenAll(RelayToOriginAsync(linked.Token), RelayFromOriginAsync(linked.Token), EndWhenChannelEndsAsync(linked.Token));
        }

        stop.Dispose();
        await origin.DisposeAsync();
        await connection.WriteOnChannelAsync(channel, channel.Message(SshMessageNumber.ChannelEof), closes: false, cancellationToken);
        await connection.WriteOnChannelAsync(channel, channel.Message(SshMessageNumber.ChannelClose), closes: true, cancellationToken);
    }

    // The client's CLOSE, or the connection ending, ends the relay even when the client's data is
    // finished and only the destination's is still being waited for.
    private async Task EndWhenChannelEndsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await channel.WhenEnded.WaitAsync(cancellationToken);
            End(SshForwardedChannelEnd.Client);
        }
        catch (OperationCanceledException)
        {
            // The relay ended some other way.
        }
    }

    private async Task RelayToOriginAsync(CancellationToken cancellationToken)
    {
        var buffer = new byte[BufferBytes];
        try
        {
            int read;
            while ((read = await channel.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await origin.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                BytesToOrigin += read;
            }

            // The client's EOF, or its CLOSE, which EndWhenChannelEndsAsync reports as the end.
            await origin.CompleteWritesAsync(cancellationToken);
        }
        catch (Exception)
        {
            End(SshForwardedChannelEnd.Origin);
        }
    }

    private async Task RelayFromOriginAsync(CancellationToken cancellationToken)
    {
        var buffer = new byte[BufferBytes];
        try
        {
            int read;
            while ((read = await origin.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await channel.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                BytesFromOrigin += read;
            }

            End(SshForwardedChannelEnd.Origin);
        }
        catch (Exception)
        {
            End(channel.IsEnded ? SshForwardedChannelEnd.Client : SshForwardedChannelEnd.Origin);
        }
    }

    // The first side to end the relay is the one reported; either way both directions stop and
    // the destination's connection is cut.
    private void End(SshForwardedChannelEnd side)
    {
        lock (endGate)
        {
            closedBy ??= side;
        }

        stop.Cancel();
        origin.Abort();
    }
}
