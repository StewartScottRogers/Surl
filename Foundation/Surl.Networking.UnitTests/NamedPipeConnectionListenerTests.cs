using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// <see cref="NamedPipeConnectionListener"/> (ADR-0217). The refusals that need no pipe are fast
/// tests on every platform; the tests that bind a real pipe are Windows-only, and the answer
/// everywhere else is pinned under the opposite condition.
/// </summary>
[TestClass]
public sealed class NamedPipeConnectionListenerTests
{
    public TestContext TestContext { get; set; } = null!;

    private static ListenUrl PipeListenUrl(string name) =>
        new("http", "localhost", 80) { NamedPipe = new NamedPipeAddress(name) };

    private static string NewPipeName() => "surl-test-" + Guid.NewGuid().ToString("N");

    private static NamedPipeServerStream NeverCreated(string name, bool first) =>
        throw new InvalidOperationException("No pipe should have been made.");

    // ---- every platform ----

    [TestMethod]
    public async Task StartAsync_NoListenUrl_IsRefused()
    {
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(
            async () => await NamedPipeConnectionListener.StartAsync(null!, null, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task StartAsync_ListenUrlWithoutAPipe_IsRefused()
    {
        await Assert.ThrowsExactlyAsync<ArgumentException>(
            async () => await NamedPipeConnectionListener.StartAsync(new ListenUrl("http", "localhost", 80), null, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task StartAsync_CancelledToken_IsCancelledBeforeAnyPipeIsMade()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            async () => await NamedPipeConnectionListener.StartAsync(
                PipeListenUrl("a"), null, cancelled.Token, null, null, true, NeverCreated));
    }

    [TestMethod]
    public async Task StartAsync_NotWindows_IsNamedPipeUnsupportedAndMakesNoPipe()
    {
        var exception = await Assert.ThrowsExactlyAsync<ListenerBindException>(
            async () => await NamedPipeConnectionListener.StartAsync(
                PipeListenUrl("a"), null, TestContext.CancellationToken, null, null, false, NeverCreated));

        Assert.AreEqual(ListenerBindFailure.NamedPipeUnsupported, exception.Failure);
        StringAssert.Contains(exception.Message, "npipe:////./pipe/a");
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public async Task StartAsync_ThisPlatformIsNotWindows_IsNamedPipeUnsupported()
    {
        var exception = await Assert.ThrowsExactlyAsync<ListenerBindException>(
            async () => await NamedPipeConnectionListener.StartAsync(PipeListenUrl(NewPipeName()), null, TestContext.CancellationToken));

        Assert.AreEqual(ListenerBindFailure.NamedPipeUnsupported, exception.Failure);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task StartConnectionListenerAsync_PipeListenUrl_ListensOnThePipe()
    {
        var name = NewPipeName();
        await using var listener = await new SocketListenerFactory(null).StartConnectionListenerAsync(PipeListenUrl(name), TestContext.CancellationToken);
        using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(TestContext.CancellationToken);

        await using var connection = await listener.AcceptAsync(TestContext.CancellationToken);

        Assert.IsInstanceOfType<NamedPipeConnectionListener>(listener);
        Assert.IsInstanceOfType<NamedPipePeer>(connection.RemoteEndPoint);
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public async Task StartConnectionListenerAsync_ThisPlatformIsNotWindows_RefusesAPipeListenUrl()
    {
        var exception = await Assert.ThrowsExactlyAsync<ListenerBindException>(
            async () => await new SocketListenerFactory(null).StartConnectionListenerAsync(PipeListenUrl(NewPipeName()), TestContext.CancellationToken));

        Assert.AreEqual(ListenerBindFailure.NamedPipeUnsupported, exception.Failure);
    }

    [TestMethod]
    [DataRow(typeof(UnauthorizedAccessException))]
    [DataRow(typeof(IOException))]
    public async Task StartAsync_FixedNameFirstInstanceRefused_IsAddressInUseAfterOneAttempt(Type exceptionType)
    {
        var attempts = 0;
        NamedPipeServerStream Refuse(string name, bool first)
        {
            attempts++;
            throw (Exception)Activator.CreateInstance(exceptionType)!;
        }

        var exception = await Assert.ThrowsExactlyAsync<ListenerBindException>(
            async () => await NamedPipeConnectionListener.StartAsync(
                PipeListenUrl("taken"), null, TestContext.CancellationToken, null, null, true, Refuse));

        Assert.AreEqual(ListenerBindFailure.AddressInUse, exception.Failure);
        Assert.AreEqual(1, attempts);
    }

    [TestMethod]
    public async Task StartAsync_ChosenNameAlwaysTaken_TriesFiveDifferentNamesThenIsAddressInUse()
    {
        var names = new List<string>();
        NamedPipeServerStream Refuse(string name, bool first)
        {
            names.Add(name);
            throw new UnauthorizedAccessException();
        }

        var exception = await Assert.ThrowsExactlyAsync<ListenerBindException>(
            async () => await NamedPipeConnectionListener.StartAsync(
                PipeListenUrl(NamedPipeAddress.ChosenName), null, TestContext.CancellationToken, null, new Random(3), true, Refuse));

        Assert.AreEqual(ListenerBindFailure.AddressInUse, exception.Failure);
        Assert.HasCount(5, names);
        Assert.HasCount(5, names.Distinct());
    }

    [TestMethod]
    public async Task StartAsync_NameTheSystemRefusesAsInvalid_IsNamedPipeNameInvalidWithoutRetry()
    {
        var attempts = 0;
        NamedPipeServerStream Refuse(string name, bool first)
        {
            attempts++;
            throw new ArgumentException("bad");
        }

        var exception = await Assert.ThrowsExactlyAsync<ListenerBindException>(
            async () => await NamedPipeConnectionListener.StartAsync(
                PipeListenUrl(NamedPipeAddress.ChosenName), null, TestContext.CancellationToken, null, null, true, Refuse));

        Assert.AreEqual(ListenerBindFailure.NamedPipeNameInvalid, exception.Failure);
        Assert.AreEqual(1, attempts);
    }

    // ---- Windows only: real pipes ----

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task AcceptAsync_RealPipe_ExchangesBytesBothWaysAndClosesCleanly()
    {
        var name = NewPipeName();
        var listenUrl = PipeListenUrl(name);
        await using var listener = await NamedPipeConnectionListener.StartAsync(listenUrl, null, TestContext.CancellationToken);
        using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(TestContext.CancellationToken);

        await using var connection = await listener.AcceptAsync(TestContext.CancellationToken);
        await client.WriteAsync(Encoding.ASCII.GetBytes("ping"), TestContext.CancellationToken);
        var received = await ReadExactlyAsync(connection, 4);
        await connection.WriteAsync(Encoding.ASCII.GetBytes("pong"), TestContext.CancellationToken);
        await connection.CompleteWritesAsync(TestContext.CancellationToken);
        var answered = new byte[4];
        await client.ReadExactlyAsync(answered, TestContext.CancellationToken);

        Assert.AreEqual("ping", Encoding.ASCII.GetString(received));
        Assert.AreEqual("pong", Encoding.ASCII.GetString(answered));
        var peer = Assert.IsInstanceOfType<NamedPipePeer>(connection.RemoteEndPoint);
        Assert.AreEqual(name, peer.PipeName);
        Assert.AreEqual(name, listener.ListenUrl.NamedPipe!.Name);
        Assert.AreEqual(name, ((NamedPipePeer)listener.BoundEndPoints[0]).PipeName);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task AcceptAsync_ClientClosesLast_ServerEndSeesTheEnd()
    {
        var name = NewPipeName();
        await using var listener = await NamedPipeConnectionListener.StartAsync(PipeListenUrl(name), null, TestContext.CancellationToken);
        var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(TestContext.CancellationToken);
        await using var connection = await listener.AcceptAsync(TestContext.CancellationToken);

        await client.DisposeAsync();

        Assert.AreEqual(0, await connection.ReadAsync(new byte[4], TestContext.CancellationToken));
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task AcceptAsync_AbortedConnection_IsClosedAndTheClientSeesTheEnd()
    {
        var name = NewPipeName();
        await using var listener = await NamedPipeConnectionListener.StartAsync(PipeListenUrl(name), null, TestContext.CancellationToken);
        using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(TestContext.CancellationToken);
        var connection = await listener.AcceptAsync(TestContext.CancellationToken);

        connection.Abort();

        Assert.AreEqual(0, await client.ReadAsync(new byte[4], TestContext.CancellationToken));
        await connection.DisposeAsync();
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task StartAsync_ChosenName_ResolvesToTheSeededNameInTheListenUrl()
    {
        var expected = NamedPipeBindRules.ChooseName(new Random(11));
        await using var listener = await NamedPipeConnectionListener.StartAsync(
            PipeListenUrl(NamedPipeAddress.ChosenName), null, TestContext.CancellationToken, null, new Random(11));

        Assert.AreEqual(expected, listener.ListenUrl.NamedPipe!.Name);
        Assert.IsFalse(listener.ListenUrl.NamedPipe.IsChosenName);
        using var client = new NamedPipeClientStream(".", expected, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(TestContext.CancellationToken);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task StartAsync_TwentyChosenNamesSideBySide_EachListenerServesItsOwnClient()
    {
        var listeners = new List<NamedPipeConnectionListener>();

        try
        {
            for (var index = 0; index < 20; index++)
            {
                listeners.Add(await NamedPipeConnectionListener.StartAsync(
                    PipeListenUrl(NamedPipeAddress.ChosenName), null, TestContext.CancellationToken));
            }

            Assert.HasCount(20, listeners.Select(listener => listener.ListenUrl.NamedPipe!.Name).Distinct());

            foreach (var listener in listeners)
            {
                using var client = new NamedPipeClientStream(".", listener.ListenUrl.NamedPipe!.Name, PipeDirection.InOut, PipeOptions.Asynchronous);
                await client.ConnectAsync(TestContext.CancellationToken);
                await using var accepted = await listener.AcceptAsync(TestContext.CancellationToken);
            }
        }
        finally
        {
            foreach (var listener in listeners)
            {
                await listener.DisposeAsync();
            }
        }
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task StartAsync_ChosenNameCollides_ChoosesAnotherName()
    {
        await using var first = await NamedPipeConnectionListener.StartAsync(
            PipeListenUrl(NamedPipeAddress.ChosenName), null, TestContext.CancellationToken, null, new Random(5));

        await using var second = await NamedPipeConnectionListener.StartAsync(
            PipeListenUrl(NamedPipeAddress.ChosenName), null, TestContext.CancellationToken, null, new Random(5));

        Assert.AreNotEqual(first.ListenUrl.NamedPipe!.Name, second.ListenUrl.NamedPipe!.Name);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task StartAsync_NameInUse_IsAddressInUse()
    {
        var name = NewPipeName();
        await using var first = await NamedPipeConnectionListener.StartAsync(PipeListenUrl(name), null, TestContext.CancellationToken);

        var exception = await Assert.ThrowsExactlyAsync<ListenerBindException>(
            async () => await NamedPipeConnectionListener.StartAsync(PipeListenUrl(name), null, TestContext.CancellationToken));

        Assert.AreEqual(ListenerBindFailure.AddressInUse, exception.Failure);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task StartAsync_NameInUseByAnotherProgramsPipe_IsAddressInUse()
    {
        var name = NewPipeName();
        await using var foreign = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

        var exception = await Assert.ThrowsExactlyAsync<ListenerBindException>(
            async () => await NamedPipeConnectionListener.StartAsync(PipeListenUrl(name), null, TestContext.CancellationToken));

        Assert.AreEqual(ListenerBindFailure.AddressInUse, exception.Failure);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    [SupportedOSPlatform("windows")]
    public async Task StartAsync_RealPipe_AccessRuleAdmitsOnlyTheTokensOwner()
    {
        var name = NewPipeName();
        await using var listener = await NamedPipeConnectionListener.StartAsync(PipeListenUrl(name), null, TestContext.CancellationToken);
        using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(TestContext.CancellationToken);

        var rules = client.GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier));

        // CurrentUserOnly grants the token's owner: the user, or BUILTIN\Administrators when the
        // process is elevated (as on the CI runner).
        var tokensOwner = WindowsIdentity.GetCurrent().Owner;
        Assert.IsNotEmpty(rules);
        foreach (AuthorizationRule rule in rules)
        {
            Assert.AreEqual(tokensOwner, rule.IdentityReference, $"The pipe's access rule names {rule.IdentityReference}.");
        }
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task AcceptAsync_TwoClientsConnectBeforeAnyAccept_BothAreServed()
    {
        var name = NewPipeName();
        await using var listener = await NamedPipeConnectionListener.StartAsync(PipeListenUrl(name), null, TestContext.CancellationToken);
        using var firstClient = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        using var secondClient = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        var firstAccepting = listener.AcceptAsync(TestContext.CancellationToken).AsTask();
        await firstClient.ConnectAsync(TestContext.CancellationToken);
        await using var first = await firstAccepting;
        await secondClient.ConnectAsync(5000, TestContext.CancellationToken);
        await using var second = await listener.AcceptAsync(TestContext.CancellationToken);
        await firstClient.WriteAsync("1"u8.ToArray(), TestContext.CancellationToken);
        await secondClient.WriteAsync("2"u8.ToArray(), TestContext.CancellationToken);

        Assert.AreEqual("1", Encoding.ASCII.GetString(await ReadExactlyAsync(first, 1)));
        Assert.AreEqual("2", Encoding.ASCII.GetString(await ReadExactlyAsync(second, 1)));
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task AcceptAsync_CancelledWhileWaiting_ThrowsAndTheNextAcceptStillServes()
    {
        var name = NewPipeName();
        await using var listener = await NamedPipeConnectionListener.StartAsync(PipeListenUrl(name), null, TestContext.CancellationToken);
        using var cancelling = new CancellationTokenSource();
        var waiting = listener.AcceptAsync(cancelling.Token).AsTask();
        await Task.Delay(100, TestContext.CancellationToken);

        await cancelling.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => waiting);
        using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(TestContext.CancellationToken);
        await using var connection = await listener.AcceptAsync(TestContext.CancellationToken);
        Assert.IsNotNull(connection);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task AcceptAsync_AlreadyCancelled_Throws()
    {
        await using var listener = await NamedPipeConnectionListener.StartAsync(PipeListenUrl(NewPipeName()), null, TestContext.CancellationToken);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => await listener.AcceptAsync(cancelled.Token));
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task DisposeAsync_WhileAnAcceptIsWaiting_EndsItWithObjectDisposed()
    {
        var listener = await NamedPipeConnectionListener.StartAsync(PipeListenUrl(NewPipeName()), null, TestContext.CancellationToken);
        var waiting = listener.AcceptAsync(TestContext.CancellationToken).AsTask();
        await Task.Delay(100, TestContext.CancellationToken);

        await listener.DisposeAsync();
        await listener.DisposeAsync();

        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => waiting);
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () => await listener.AcceptAsync(TestContext.CancellationToken));
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task DisposeAsync_RemovesThePipeButKeepsAcceptedConnectionsWorking()
    {
        var name = NewPipeName();
        var listener = await NamedPipeConnectionListener.StartAsync(PipeListenUrl(name), null, TestContext.CancellationToken);
        using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(TestContext.CancellationToken);
        await using var connection = await listener.AcceptAsync(TestContext.CancellationToken);

        await listener.DisposeAsync();

        await client.WriteAsync("x"u8.ToArray(), TestContext.CancellationToken);
        Assert.AreEqual("x", Encoding.ASCII.GetString(await ReadExactlyAsync(connection, 1)));
        using var late = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await Assert.ThrowsAsync<TimeoutException>(() => late.ConnectAsync(200, TestContext.CancellationToken));
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task AcceptAsync_WaitingInstanceDiedByItself_IsIOExceptionAndTheNextAcceptMakesAnotherInstance()
    {
        var name = NewPipeName();
        var made = new List<NamedPipeServerStream>();
        await using var listener = await NamedPipeConnectionListener.StartAsync(
            PipeListenUrl(name), null, TestContext.CancellationToken, null, null, true, (pipeName, first) => Track(made, pipeName, first));
        var waiting = listener.AcceptAsync(TestContext.CancellationToken).AsTask();
        await Task.Delay(100, TestContext.CancellationToken);

        await made[0].DisposeAsync();

        await Assert.ThrowsExactlyAsync<IOException>(() => waiting);
        var accepting = listener.AcceptAsync(TestContext.CancellationToken).AsTask();
        using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(TestContext.CancellationToken);
        await using var connection = await accepting;
        Assert.HasCount(3, made);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task AcceptAsync_SystemRefusesAnotherInstance_WaitsAndRetriesUntilItAllows()
    {
        var name = NewPipeName();
        var refusals = 2;
        var made = new List<NamedPipeServerStream>();
        NamedPipeServerStream RefuseTwice(string pipeName, bool first)
        {
            if (!first && refusals-- > 0)
            {
                throw new IOException("All pipe instances are busy.");
            }

            return Track(made, pipeName, first);
        }

        await using var listener = await NamedPipeConnectionListener.StartAsync(
            PipeListenUrl(name), null, TestContext.CancellationToken, null, null, true, RefuseTwice);
        using var firstClient = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await firstClient.ConnectAsync(TestContext.CancellationToken);
        await using var first = await listener.AcceptAsync(TestContext.CancellationToken);

        var next = listener.AcceptAsync(TestContext.CancellationToken).AsTask();
        using var secondClient = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await secondClient.ConnectAsync(TestContext.CancellationToken);

        await using var second = await next;
        Assert.IsNotNull(second);
        Assert.AreEqual(-2, refusals, "Both refusals were met, then every later creation was let through.");
        Assert.HasCount(3, made);
    }

    private static NamedPipeServerStream Track(List<NamedPipeServerStream> made, string name, bool first)
    {
        var instance = new NamedPipeServerStream(
            name,
            PipeDirection.InOut,
            NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | (first ? PipeOptions.FirstPipeInstance : PipeOptions.None),
            65536,
            65536);
        made.Add(instance);

        return instance;
    }

    private async Task<byte[]> ReadExactlyAsync(IConnection connection, int count)
    {
        var buffer = new byte[count];
        var filled = 0;

        while (filled < count)
        {
            var read = await connection.ReadAsync(buffer.AsMemory(filled), TestContext.CancellationToken);
            Assert.AreNotEqual(0, read, "The connection ended early.");
            filled += read;
        }

        return buffer;
    }
}
