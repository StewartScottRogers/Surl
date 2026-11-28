using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Core;

/// <summary>
/// An <see cref="IConnection"/> that passes reads, writes, aborts, the TLS upgrade and disposal
/// to <paramref name="connection"/>, answers <see cref="CompleteWritesAsync"/> as
/// <paramref name="completeWrites"/> scripts it when one is given, and records the order of
/// completions and disposals.
/// </summary>
internal sealed class WriteCompletionScriptedConnection(
    InMemoryConnection connection, Func<CancellationToken, ValueTask>? completeWrites = null) : IConnection
{
    private readonly TaskCompletionSource<CancellationToken> completionAsked =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// <c>complete writes</c> and <c>dispose</c>, in the order the calls were made.
    /// </summary>
    public List<string> Calls { get; } = [];

    /// <summary>
    /// The token <see cref="CompleteWritesAsync"/> was first called with, once it has been.
    /// </summary>
    public Task<CancellationToken> CompletionAsked => completionAsked.Task.WaitAsync(Patience.Timeout);

    public EndPoint LocalEndPoint => connection.LocalEndPoint;

    public EndPoint RemoteEndPoint => connection.RemoteEndPoint;

    public TlsSession? TlsSession => connection.TlsSession;

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) =>
        connection.ReadAsync(buffer, cancellationToken);

    public ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
        connection.WriteAsync(bytes, cancellationToken);

    public ValueTask CompleteWritesAsync(CancellationToken cancellationToken)
    {
        Calls.Add("complete writes");
        completionAsked.TrySetResult(cancellationToken);

        return completeWrites?.Invoke(cancellationToken) ?? connection.CompleteWritesAsync(cancellationToken);
    }

    public void Abort() => connection.Abort();

    public ValueTask<TlsSession> UpgradeToTlsAsync(CancellationToken cancellationToken) =>
        connection.UpgradeToTlsAsync(cancellationToken);

    public ValueTask DisposeAsync()
    {
        Calls.Add("dispose");

        return connection.DisposeAsync();
    }
}
