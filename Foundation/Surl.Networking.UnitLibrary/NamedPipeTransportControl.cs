using System.IO.Pipes;

namespace Surl.Networking;

/// <summary>
/// <see cref="IConnectionTransportControl"/> for an accepted named pipe instance (ADR-0217). A pipe
/// has no half-close, and no reset that could destroy a reply, so a send shutdown changes nothing and
/// the client sees the end of the stream when the instance is closed.
/// </summary>
internal sealed class NamedPipeTransportControl : IConnectionTransportControl
{
    private readonly NamedPipeServerStream instance;

    // Keeps the accepted instance; only constructed beside a real pipe, in NamedPipeConnectionListener.
    public NamedPipeTransportControl(NamedPipeServerStream instance) => this.instance = instance;

    // A pipe cannot close one direction; the data written stays readable by the client until the instance is closed.
    public void ShutdownSend()
    {
    }

    // Closing the server's handle (not DisconnectNamedPipe) ends the connection and keeps nothing waiting.
    public void ResetAndClose() => instance.Dispose();
}
