using System.Net;
using System.Reflection;
using System.Text;
using System.Threading.Channels;
using Surl.Cli;
using Surl.Core;
using Surl.Extended.Protocol.Syslog;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// What the composition does for <c>syslog</c> and <c>syslogs</c> (ADR-0232 decisions 1 to 3): the carriers
/// <c>--syslog-transport</c> leaves, the refusals, the two registrations over the one message bus, and the
/// idle timeout through the serving engine. The message is the shared syslog specification's case S2.
/// </summary>
[TestClass]
public sealed class SyslogCompositionTests
{
    private const string AnonymousRefusal = "(2) syslog:// needs --allow-anonymous: nobody can log in over it";
    private const string IdentityRefusal = "(2) syslogs:// needs --cacert or --allow-anonymous";
    private const string S2 = "<131>1 2026-12-25T10:00:00Z web1 backup 42 DISK - disk full";
    private const string S2Topic = "syslog/local0/error";
    private static readonly TimeSpan Tick = TimeSpan.FromTicks(1);

    public TestContext TestContext { get; set; } = null!;

    private static SurlCommandLine Parse(params string[] args) =>
        CommandLineParser.Parse(args, ["syslog", "syslogs"]).CommandLine ?? throw new AssertFailedException("The command line was refused.");

    [TestMethod]
    public void FindRefusal_NullCommandLine_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => SyslogTransportComposition.FindRefusal(null!));

    [TestMethod]
    public void ExpandSyslogListenUrls_NullCommandLine_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => SyslogTransportComposition.ExpandSyslogListenUrls(null!));

    [TestMethod]
    [DataRow("udp,tcp", null)]
    [DataRow("tcp,udp", null)]
    [DataRow("udp", ListenTransport.Datagrams)]
    [DataRow("tcp", ListenTransport.Connections)]
    public void ExpandSyslogListenUrls_EachTransportList_LeavesTheSyslogListenUrlOnlyThoseCarriers(string transports, ListenTransport? only)
    {
        var listenUrls = SyslogTransportComposition.ExpandSyslogListenUrls(
            Parse("--syslog-transport", transports, "syslog://127.0.0.1:0", "syslogs://127.0.0.1:0", "http://127.0.0.1:0")).ListenUrls;

        CollectionAssert.AreEqual(new ListenTransport?[] { only, null, null }, listenUrls.Select(listenUrl => listenUrl.OnlyTransport).ToArray());
    }

    [TestMethod]
    [DataRow(AnonymousRefusal, new[] { "syslog://127.0.0.1:0" })]
    [DataRow(AnonymousRefusal, new[] { "--user", "alice:secret", "syslog://127.0.0.1:0" })]
    [DataRow(AnonymousRefusal, new[] { "--cacert", "ca.pem", "syslog://127.0.0.1:0" })]
    [DataRow(AnonymousRefusal, new[] { "--syslog-transport", "tcp", "syslog://127.0.0.1:0" })]
    [DataRow(IdentityRefusal, new[] { "--self-signed", "syslogs://127.0.0.1:0" })]
    [DataRow(IdentityRefusal, new[] { "--self-signed", "--user", "alice:secret", "http://127.0.0.1:0", "syslogs://127.0.0.1:0" })]
    [DataRow(AnonymousRefusal, new[] { "--self-signed", "syslog://127.0.0.1:0", "syslogs://127.0.0.1:0" })]
    [DataRow(IdentityRefusal, new[] { "--self-signed", "syslogs://127.0.0.1:0", "syslog://127.0.0.1:0" })]
    public async Task ComposeAsync_ASyslogListenUrlNobodyMaySendTo_IsRefusedFailedInitNamingTheOption(string refusal, string[] args)
    {
        var start = await ComposeAsync(args);

        Assert.IsNull(start.Serving);
        Assert.AreEqual(SurlExitCode.FailedInit, start.Failure!.ExitCode);
        CollectionAssert.AreEqual(new[] { refusal }, start.Failure.Lines.ToArray());
    }

    [TestMethod]
    [DataRow(new[] { "syslogs://127.0.0.1:0" })]
    [DataRow(new[] { "--allow-anonymous", "syslogs://127.0.0.1:0" })]
    public async Task ComposeAsync_SyslogsWithoutACertificate_IsRefusedCertificateProblemFirst(string[] args)
    {
        var start = await ComposeAsync(args);

        Assert.AreEqual(SurlExitCode.CertificateProblem, start.Failure!.ExitCode);
        StringAssert.StartsWith(start.Failure.Lines[0], "(58) ");
    }

    [TestMethod]
    public async Task ComposeAsync_SyslogsWithACaCertificateAndNoAllowAnonymous_Starts()
    {
        using var files = TestCertificateFiles.Create();

        var start = await ComposeAsync("--cert", files.CertificateFile, "--key", files.KeyFile, "--cacert", files.CertificateFile, "syslogs://127.0.0.1:0");

        Assert.IsNull(start.Failure);
        await start.Serving!.DisposeAsync();
    }

    [TestMethod]
    [DataRow(new[] { "--allow-anonymous", "syslog://127.0.0.1:0" }, 1, 1)]
    [DataRow(new[] { "--allow-anonymous", "--syslog-transport", "udp", "syslog://127.0.0.1:0" }, 1, 0)]
    [DataRow(new[] { "--allow-anonymous", "--syslog-transport", "tcp", "syslog://127.0.0.1:0" }, 0, 1)]
    [DataRow(new[] { "--allow-anonymous", "--self-signed", "syslogs://127.0.0.1:0" }, 0, 1)]
    [DataRow(new[] { "--allow-anonymous", "--self-signed", "--syslog-transport", "udp", "syslogs://127.0.0.1:0" }, 0, 1)]
    public async Task ComposeAsync_EachTransportChoice_StartsThoseListeners(string[] args, int datagramListeners, int connectionListeners)
    {
        var factory = new CountingListenerFactory();
        var seams = new StartTestSeams().Seams with { AreExtensionsTurnedOn = true, CreateListenerFactory = _ => factory };
        var start = await SurlServerComposition.ComposeAsync(Parse(args), seams, TestContext.CancellationToken);
        await using var serving = start.Serving!;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var bound = new TaskCompletionSource<IReadOnlyList<ListenUrl>>(TaskCreationOptions.RunContinuationsAsynchronously);

        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null, bound.SetResult), stop.Token);
        await bound.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;

        Assert.AreEqual(datagramListeners, factory.DatagramStarts);
        Assert.AreEqual(connectionListeners, factory.ConnectionStarts);
    }

    [TestMethod]
    public void ComposeExtendedProtocolServers_SwitchOnOrOff_RegistersTheSyslogServersOnlyWhenOnOverTheOneBus()
    {
        var services = SurlServerComposition.ComposeUnservedExtendedServices(TimeProvider.System);

        var on = SurlServerComposition.ComposeExtendedProtocolServers(true, null, services);
        var off = SurlServerComposition.ComposeExtendedProtocolServers(false, null, services);

        var datagrams = on.OfType<SyslogDatagramProtocolServer>().Single();
        var connections = on.OfType<SyslogConnectionProtocolServer>().Single();
        CollectionAssert.AreEqual(new[] { "syslog" }, datagrams.Schemes.ToArray());
        CollectionAssert.AreEqual(new[] { "syslog", "syslogs" }, connections.Schemes.ToArray());
        Assert.IsFalse(off.Any(server => server.Schemes.Contains("syslog") || server.Schemes.Contains("syslogs")));
        var bus = services.ComposedServices.GetStore<MessageBus.MessageBus>();
        foreach (var server in new IProtocolServer[] { datagrams, connections })
        {
            var publisher = server.GetType().GetField("publisher", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(server)!;
            Assert.AreSame(bus, ComposedServerFields.Single<MessageBus.MessageBus>(publisher));
        }

        Assert.IsTrue(ExtendedProtocolServers.Registrations
            .Where(registration => registration.Schemes.Contains("syslog"))
            .All(registration => !registration.MakesLogin));
    }

    [TestMethod]
    [Timeout(30000)]
    public async Task ServeAsync_IdleTimeoutSevenSeconds_EndsASilentTcpSenderAndASilentUdpFlowAndKeepsTheirMessages()
    {
        var time = new ManualTimeProvider();
        var flows = Channel.CreateUnbounded<IDatagramFlow>();
        var factory = new FakeListenerFactory { DatagramFlows = flows };
        var seams = new StartTestSeams(factory).Seams with { AreExtensionsTurnedOn = true, TimeProvider = time };
        var start = await SurlServerComposition.ComposeAsync(
            Parse("--allow-anonymous", "--idle-timeout", "7", "--max-time", "0", "syslog://127.0.0.1:5140"), seams, TestContext.CancellationToken);
        await using var serving = start.Serving!;
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        var sender = new FakeConnection(Encoding.ASCII.GetBytes(S2 + "\n"), holdsOpen: true);
        var flow = new InMemoryDatagramFlow(Encoding.ASCII.GetBytes(S2), remoteEndPoint: new IPEndPoint(IPAddress.Loopback, 50002));

        await factory.ConnectionsFor("syslog://127.0.0.1:5140").WriteAsync(sender, TestContext.CancellationToken);
        await flows.Writer.WriteAsync(flow, TestContext.CancellationToken);
        var published = 0;
        await foreach (var surlEvent in subscription.ReadAllAsync(TestContext.CancellationToken))
        {
            if (surlEvent is StoreChangedEvent { Change: var change } && change == StoreChange.Published && ++published == 2)
            {
                break;
            }
        }

        time.Advance(TimeSpan.FromSeconds(7) - Tick);

        Assert.IsFalse(sender.Disposed.Task.IsCompleted);
        Assert.IsFalse(flow.Disposed);

        time.Advance(Tick);
        await sender.Disposed.Task.WaitAsync(TestContext.CancellationToken);
        while (!flow.Disposed)
        {
            TestContext.CancellationToken.ThrowIfCancellationRequested();
            await Task.Yield();
        }

        var log = serving.Stores.ReadLog(S2Topic).Value!;
        CollectionAssert.AreEqual(new[] { S2, S2 }, log.Records.Select(record => Encoding.ASCII.GetString(record.Message.Payload.Span)).ToArray());
        Assert.IsEmpty(sender.WrittenBytes);
        Assert.IsEmpty(flow.SentDatagrams);
        await stop.CancelAsync();
        while (!serve.IsCompleted)
        {
            time.Advance(ServingEngine.DefaultShutdownGracePeriod);
            await Task.Yield();
        }

        await serve;
    }

    private Task<SurlServerStart> ComposeAsync(params string[] args) =>
        SurlServerComposition.ComposeAsync(
            Parse(args), new StartTestSeams().Seams with { AreExtensionsTurnedOn = true }, TestContext.CancellationToken);

    // A FakeListenerFactory that counts what each start asks it for.
    private sealed class CountingListenerFactory : IListenerFactory
    {
        private readonly FakeListenerFactory inner = new();
        private int connectionStarts;
        private int datagramStarts;

        public int ConnectionStarts => Volatile.Read(ref connectionStarts);

        public int DatagramStarts => Volatile.Read(ref datagramStarts);

        public ValueTask<IConnectionListener> StartConnectionListenerAsync(ListenUrl listenUrl, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref connectionStarts);
            return inner.StartConnectionListenerAsync(listenUrl, cancellationToken);
        }

        public ValueTask<IDatagramListener> StartDatagramListenerAsync(ListenUrl listenUrl, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref datagramStarts);
            return inner.StartDatagramListenerAsync(listenUrl, cancellationToken);
        }
    }
}
