using Surl.Protocol.Abstractions;

namespace Surl.Protocol.HttpProxy;

/// <summary>
/// A hand-written <see cref="IOriginConnector"/> whose every connection attempt throws the exception it was given,
/// as a connector that failed on a path, a user or a message of its own would.
/// </summary>
internal sealed class UnitTestThrowingOriginConnector(Exception failure) : IOriginConnector
{
    public ValueTask<IConnection> ConnectAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken) =>
        throw failure;
}
