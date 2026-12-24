using System.Net.Sockets;
using Surl.Protocol.Abstractions;

namespace Surl.Core;

/// <summary>
/// ADR-0207, Amendment 6: the recording wrappers note why a transport call failed, so the reason is
/// in the operator's log even when the protocol server catches the failure and notes only its message.
/// </summary>
[TestClass]
public sealed class TransportFailureCauseNoteTests
{
    private static readonly SocketException Cause = new((int)SocketError.NetworkDown);

    [TestMethod]
    public async Task CompleteWritesAsync_HalfCloseThatFails_NotesWhyAndRethrows()
    {
        var log = new RecordingExchangeLog();
        var failure = new IOException("The send side could not be shut down.", Cause);
        var recording = new RecordingConnection(
            new WriteCompletionScriptedConnection(new InMemoryConnection([]), _ => ValueTask.FromException(failure)), log);

        var thrown = await Assert.ThrowsExactlyAsync<IOException>(
            () => recording.CompleteWritesAsync(CancellationToken.None).AsTask());

        Assert.AreSame(failure, thrown);
        Assert.AreEqual($"The send side could not be shut down. Cause: {Cause.Message}", log.Notes.Single());
    }

    [TestMethod]
    public async Task CompleteWritesAsync_HalfCloseThatCompletesLater_CompletesWhenItDoesAndNotesNothing()
    {
        var log = new RecordingExchangeLog();
        var halfClose = new TaskCompletionSource();
        var recording = new RecordingConnection(
            new WriteCompletionScriptedConnection(new InMemoryConnection([]), _ => new ValueTask(halfClose.Task)), log);

        var completing = recording.CompleteWritesAsync(CancellationToken.None).AsTask();
        Assert.IsFalse(completing.IsCompleted);
        halfClose.SetResult();
        await completing.WaitAsync(Patience.Timeout);

        Assert.IsEmpty(log.Notes);
    }

    [TestMethod]
    public async Task CompleteWritesAsync_Cancelled_NotesNothing()
    {
        var log = new RecordingExchangeLog();
        var recording = new RecordingConnection(
            new WriteCompletionScriptedConnection(
                new InMemoryConnection([]), _ => ValueTask.FromException(new OperationCanceledException())),
            log);

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            () => recording.CompleteWritesAsync(CancellationToken.None).AsTask());

        Assert.IsEmpty(log.Notes);
    }

    [TestMethod]
    public async Task CompleteWritesAsync_AbortedConnection_NotesNothing()
    {
        var log = new RecordingExchangeLog();
        var failure = new IOException("The connection was aborted.", new ObjectDisposedException("connection"));
        var recording = new RecordingConnection(
            new WriteCompletionScriptedConnection(new InMemoryConnection([]), _ => ValueTask.FromException(failure)), log);

        await Assert.ThrowsExactlyAsync<IOException>(() => recording.CompleteWritesAsync(CancellationToken.None).AsTask());

        Assert.IsEmpty(log.Notes);
    }

    [TestMethod]
    [DataRow("receive", "The datagram could not be received.")]
    [DataRow("send", "The datagram could not be sent.")]
    [DataRow("move", "The datagram socket could not be bound.")]
    public async Task DatagramFlow_CallThatFails_NotesWhyAndRethrows(string call, string message)
    {
        var log = new RecordingExchangeLog();
        var failure = new IOException(message, Cause);
        var recording = new RecordingDatagramFlow(new FailingDatagramFlow(failure), log);

        var thrown = await Assert.ThrowsExactlyAsync<IOException>(() => CallAsync(recording, call));

        Assert.AreSame(failure, thrown);
        Assert.AreEqual($"{message} Cause: {Cause.Message}", log.Notes.Single());
    }

    [TestMethod]
    public void Describe_MessageThatAlreadyHoldsTheCause_IsLeftAsItIs()
    {
        var failure = new IOException($"Unable to write: {Cause.Message}.", Cause);

        Assert.AreEqual(failure.Message, LoggedFailure.Describe(failure));
    }

    [TestMethod]
    public void Describe_FailureThatIsNotAnIOException_IsItsMessageAlone()
    {
        var failure = new InvalidOperationException("Own failure.", Cause);

        Assert.AreEqual("Own failure.", LoggedFailure.Describe(failure));
    }

    private static Task CallAsync(IDatagramFlow flow, string call) => call switch
    {
        "receive" => flow.ReceiveAsync(CancellationToken.None).AsTask(),
        "send" => flow.SendAsync(new byte[1], CancellationToken.None).AsTask(),
        _ => flow.MoveToNewLocalPortAsync(CancellationToken.None).AsTask(),
    };

    private sealed class FailingDatagramFlow(IOException failure) : IDatagramFlow
    {
        private readonly FakeDatagramFlow flow = new([]);

        public System.Net.EndPoint LocalEndPoint => flow.LocalEndPoint;

        public System.Net.EndPoint RemoteEndPoint => flow.RemoteEndPoint;

        public ReadOnlyMemory<byte> FirstDatagram => flow.FirstDatagram;

        public ValueTask<ReadOnlyMemory<byte>> ReceiveAsync(CancellationToken cancellationToken) =>
            ValueTask.FromException<ReadOnlyMemory<byte>>(failure);

        public ValueTask SendAsync(ReadOnlyMemory<byte> datagram, CancellationToken cancellationToken) =>
            ValueTask.FromException(failure);

        public ValueTask MoveToNewLocalPortAsync(CancellationToken cancellationToken) => ValueTask.FromException(failure);

        public ValueTask DisposeAsync() => flow.DisposeAsync();
    }
}
