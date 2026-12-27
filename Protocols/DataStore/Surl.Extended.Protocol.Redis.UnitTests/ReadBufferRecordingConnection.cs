using System.Net;
using System.Runtime.InteropServices;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Redis;

/// <summary>
/// A connection that hands over <paramref name="bytes"/> and records the length of each array it
/// is asked to read into, one entry each time the array changes, so a test can see how a reader's
/// buffer grew without timing it. It supports reading only.
/// </summary>
internal sealed class ReadBufferRecordingConnection(byte[] bytes) : IConnection
{
    private readonly InMemoryConnection source = new([bytes]);
    private readonly List<int> bufferLengths = [];
    private byte[]? lastBuffer;

    /// <summary>The lengths of the arrays read into, in order.</summary>
    public IReadOnlyList<int> BufferLengths => bufferLengths;

    public EndPoint LocalEndPoint => source.LocalEndPoint;

    public EndPoint RemoteEndPoint => source.RemoteEndPoint;

    public TlsSession? TlsSession => null;

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        Assert.IsTrue(MemoryMarshal.TryGetArray<byte>(buffer, out var segment));

        if (!ReferenceEquals(segment.Array, lastBuffer))
        {
            lastBuffer = segment.Array;
            bufferLengths.Add(segment.Array!.Length);
        }

        return source.ReadAsync(buffer, cancellationToken);
    }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public void Abort() => throw new NotSupportedException();

    public ValueTask DisposeAsync() => source.DisposeAsync();
}
