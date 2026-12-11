using System.Text;
using Surl.Content;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Ssh.SftpTestPackets;
using static Surl.Protocol.Ssh.SshTestExchange;

namespace Surl.Protocol.Ssh;

/// <summary>
/// NFR-019, ADR-0207 layer 2: the planted path, user name, exception message and version string reach no
/// byte the SSH server sends a peer (scp and sftp share it), in the clear opening (the identification line
/// and the refusals before encryption), after the key exchange (login refusals, channel refusals and a
/// handler that throws, read as the client decrypts them) and inside the channels (the SFTP subsystem and
/// both SCP directions over a content store whose disk fails with the planted text). The server's banner,
/// <c>SSH-2.0-surl</c>, names no version. The account the peer logs in as is the planted user name.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const uint ClientChannel = 7;

    private const uint CurlUpload = 0x1A;

    private static readonly string PlantedFailureText =
        $"{PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.VersionString}";

    private static readonly ContentExposureOptions UploadsOn = new() { AllowUploads = true };

    private readonly ManualTimeProvider clock = new();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ClearOpening_HoldsNoPlantedValue()
    {
        var refusedLine = Connection(Ascii("SSH-1.5-" + PlantedPeerSecrets.UserName + "\r\n"));
        var noCommonAlgorithm = Connection(Ascii(ClientLine), Packet(ClientKexInitPayload(cipher: "3des-cbc,arcfour")));
        var tooLong = new InMemoryConnection([Ascii("SSH-2.0-" + new string('a', 300))], peerHalfClosesWhenExhausted: false);

        foreach (var connection in new[] { refusedLine, noCommonAlgorithm, tooLong })
        {
            await Server().ServeAsync(connection, Context(TimeProvider.System, TestContext.CancellationToken));

            Assert.StartsWith(ServerLine, Encoding.ASCII.GetString(connection.WrittenBytes));
            AssertNothingPlanted(connection.WrittenBytes);
        }
    }

    [TestMethod]
    public async Task RefusedLogins_HoldNoPlantedValue()
    {
        var policy = new SshTestAuthenticationPolicy { AccountName = PlantedPeerSecrets.UserName };
        var (client, serving) = await OpenAsync(policy);

        client.Send(Concat([50], String(PlantedPeerSecrets.UserName), String("ssh-connection"), String("none")));
        AssertNothingPlanted(await client.ReceiveAsync());
        for (var refusal = 0; refusal < SshUserAuthentication.MaxRefusals; refusal++)
        {
            client.Send(Concat([50], String(PlantedPeerSecrets.UserName), String("ssh-connection"), String("password"), [0], String("wrong")));
            AssertNothingPlanted(await client.ReceiveAsync());
        }

        AssertNothingPlanted(await client.ReceiveAsync());
        await serving;
    }

    [TestMethod]
    public async Task AcceptedLoginOfThePlantedUser_HoldsNoPlantedValue()
    {
        var policy = new SshTestAuthenticationPolicy { AccountName = PlantedPeerSecrets.UserName };
        var (client, serving) = await OpenAsync(policy);

        client.Send(Concat([50], String(PlantedPeerSecrets.UserName), String("ssh-connection"), String("password"), [0], String("secret")));
        AssertNothingPlanted(await client.ReceiveAsync());

        client.Connection.CloseClientWrites();
        await serving;
    }

    [TestMethod]
    public async Task RefusedChannelsAndCommands_HoldNoPlantedValue()
    {
        var handlers = new SshTestChannelHandlers { ServesSftp = false };
        var (client, serving) = await OpenSessionAsync(handlers);

        client.Send(Concat([90], String("direct-tcpip"), UInt32(ClientChannel), UInt32(2097152), UInt32(32768)));
        AssertNothingPlanted(await client.ReceiveAsync());
        client.Send(Concat([98], UInt32(0), String("exec"), [1], String("ls " + PlantedPeerSecrets.UserName)));
        AssertNothingPlanted(await client.ReceiveAsync());
        AssertNothingPlanted(await client.ReceiveAsync());

        client.Connection.CloseClientWrites();
        await serving;
    }

    [TestMethod]
    [DataRow(typeof(IOException))]
    [DataRow(typeof(UnauthorizedAccessException))]
    [DataRow(typeof(InvalidOperationException))]
    public async Task HandlerThatThrows_HoldsNoPlantedValue(Type failureType)
    {
        var failure = (Exception)Activator.CreateInstance(failureType, PlantedFailureText)!;
        var handlers = new SshTestChannelHandlers { Run = (_, _) => throw failure };
        var (client, serving) = await OpenSessionAsync(handlers);

        client.Send(Concat([98], UInt32(0), String("exec"), [0], String("scp -f /x")));
        for (var message = 0; message < 3; message++)
        {
            AssertNothingPlanted(await client.ReceiveAsync());
        }

        client.Connection.CloseClientWrites();
        await serving;
    }

    [TestMethod]
    public async Task SftpMissingAndRefusedObjects_HoldNoPlantedValue()
    {
        var store = Store(new(), clock);

        var sent = await RunSftpAsync(
            store,
            Request(17, 1, Text("/missing")),
            Open(2, "/missing"),
            Open(3, "/.hidden.txt"),
            Open(4, "/dir"),
            Open(5, "/new.txt", CurlUpload),
            Request(11, 6, Text("/dir/")),
            Read(7, 99, 0, 1),
            Request(13, 8, Text("/missing")),
            Request(18, 9, Text("/a.txt"), Text("/c.txt")),
            Request(14, 10, Text("/newdir"), UInt32(0)),
            Request(15, 11, Text("/dir")),
            Request(19, 12, Text("/a.txt")),
            Request(20, 13, Text("/l"), Text("/a.txt")),
            Request(200, 14));

        AssertNothingPlanted(sent);
    }

    [TestMethod]
    [DataRow(typeof(IOException))]
    [DataRow(typeof(UnauthorizedAccessException))]
    public async Task SftpUnreadableFile_HoldsNoPlantedValue(Type failureType)
    {
        var store = new ContentStore(InMemoryContentFileSystem.RootPath, new UnitTestThrowingContentFileSystem(clock, Failure(failureType)), new());

        var sent = await RunSftpAsync(store, Open(1, "/a.txt"), Read(2, 0, 0, 10), Request(17, 3, Text("/a.txt")));

        AssertNothingPlanted(sent);
    }

    [TestMethod]
    [DataRow(typeof(IOException))]
    [DataRow(typeof(UnauthorizedAccessException))]
    public async Task SftpUploadThatFailsToOpenOrCommit_HoldsNoPlantedValue(Type failureType)
    {
        var cannotOpen = new UnitTestWriteFailingContentFileSystem(StandardFiles(), Failure(failureType));
        var cannotCommit = new UnitTestChangeFailingContentFileSystem(StandardFiles(), Failure(failureType));

        var opened = await RunSftpAsync(new ContentStore(InMemoryContentFileSystem.RootPath, cannotOpen, UploadsOn), Open(1, "/new.txt", CurlUpload), Request(9, 2, Text("/a.txt"), UInt32(1), UInt64(3)));
        var committed = await RunSftpAsync(
            new ContentStore(InMemoryContentFileSystem.RootPath, cannotCommit, UploadsOn),
            Open(1, "/new.txt", CurlUpload),
            Request(6, 2, Handle(0), UInt64(0), Text("x")),
            Request(4, 3, Handle(0)),
            Request(18, 4, Text("/a.txt"), Text("/c.txt")),
            Request(14, 5, Text("/newdir"), UInt32(0)));

        AssertNothingPlanted(opened);
        AssertNothingPlanted(committed);
    }

    [TestMethod]
    public async Task SftpUploadOverTheLimit_HoldsNoPlantedValue()
    {
        var store = new ContentStore(InMemoryContentFileSystem.RootPath, StandardFiles(), new ContentExposureOptions { AllowUploads = true, MaxUploadBytes = 3 });

        var sent = await RunSftpAsync(store, Open(1, "/new.txt", CurlUpload), Request(6, 2, Handle(0), UInt64(0), Text("more than three bytes")), Request(4, 3, Handle(0)));

        AssertNothingPlanted(sent);
    }

    [TestMethod]
    [DataRow("/missing")]
    [DataRow("/.hidden.txt")]
    [DataRow("/dir")]
    [DataRow("/../outside")]
    public async Task ScpDownloadOfARefusedOrMissingObject_HoldsNoPlantedValue(string path)
    {
        var sent = await RunScpDownloadAsync(Store(new(), clock), path);

        AssertNothingPlanted(sent);
    }

    [TestMethod]
    [DataRow(typeof(IOException))]
    [DataRow(typeof(UnauthorizedAccessException))]
    public async Task ScpDownloadOfAnUnreadableFile_HoldsNoPlantedValue(Type failureType)
    {
        var store = new ContentStore(InMemoryContentFileSystem.RootPath, new UnitTestThrowingContentFileSystem(clock, Failure(failureType)), new());

        var sent = await RunScpDownloadAsync(store, "/a.txt");

        AssertNothingPlanted(sent);
    }

    [TestMethod]
    [DataRow(typeof(IOException))]
    [DataRow(typeof(UnauthorizedAccessException))]
    public async Task ScpUploadThatFails_HoldsNoPlantedValue(Type failureType)
    {
        var cannotWrite = new UnitTestWriteFailingContentFileSystem(StandardFiles(), Failure(failureType));
        var cannotCommit = new UnitTestChangeFailingContentFileSystem(StandardFiles(), Failure(failureType));

        var written = await RunScpUploadAsync(new ContentStore(InMemoryContentFileSystem.RootPath, cannotWrite, UploadsOn), "/new.txt");
        var committed = await RunScpUploadAsync(new ContentStore(InMemoryContentFileSystem.RootPath, cannotCommit, UploadsOn), "/new.txt");

        AssertNothingPlanted(written);
        AssertNothingPlanted(committed);
    }

    [TestMethod]
    [DataRow("/new.txt", false, 100L)]
    [DataRow("/new.txt", true, 3L)]
    [DataRow("/.hidden.txt", true, 100L)]
    [DataRow("/dir", true, 100L)]
    public async Task ScpUploadRefused_HoldsNoPlantedValue(string path, bool uploadsAllowed, long maxUploadBytes)
    {
        var options = new ContentExposureOptions { AllowUploads = uploadsAllowed, MaxUploadBytes = maxUploadBytes };

        var sent = await RunScpUploadAsync(Store(options, clock), path);

        AssertNothingPlanted(sent);
    }

    private static Exception Failure(Type failureType) => (Exception)Activator.CreateInstance(failureType, PlantedFailureText)!;

    private static InMemoryContentFileSystem StandardFiles()
    {
        var fileSystem = new InMemoryContentFileSystem(new ManualTimeProvider());
        Store(new(), fileSystem);

        return fileSystem;
    }

    private static void AssertNothingPlanted(byte[] sent) =>
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(sent), "A byte sent to the peer held a planted value: " + Encoding.UTF8.GetString(sent));

    private async Task<byte[]> RunSftpAsync(ContentStore store, params byte[][] requests)
    {
        var channel = new SftpTestChannel([Init3, .. requests]);
        var session = new SftpSession(store, ContentCaller.Anonymous("sftp"), Context(clock, TestContext.CancellationToken));

        await session.RunAsync(channel, TestContext.CancellationToken);

        Assert.IsNotEmpty(channel.Written, "The session sent nothing.");
        return [.. channel.Written];
    }

    private async Task<byte[]> RunScpDownloadAsync(ContentStore store, string path)
    {
        var channel = new SftpTestChannel([0], [0], [0]);
        var handler = new ScpDownloadHandler(store, ContentCaller.Anonymous("scp"), new SshScpCommand(true, false, false, path), Context(clock, TestContext.CancellationToken));

        await handler.RunAsync(channel, TestContext.CancellationToken);

        Assert.IsNotEmpty(channel.Written, "The handler sent nothing.");
        return [.. channel.Written];
    }

    private async Task<byte[]> RunScpUploadAsync(ContentStore store, string path)
    {
        var channel = new SftpTestChannel(Ascii("C0644 5 " + Path.GetFileName(path) + "\n"), Ascii("hello"), [0]);
        var handler = new ScpUploadHandler(store, ContentCaller.Anonymous("scp"), new SshScpCommand(false, false, false, path), Context(clock, TestContext.CancellationToken));

        await handler.RunAsync(channel, TestContext.CancellationToken);

        Assert.IsNotEmpty(channel.Written, "The handler sent nothing.");
        return [.. channel.Written];
    }

    private async Task<(SshTestTransportClient Client, Task Serving)> OpenAsync(ISshAuthenticationPolicy policy, bool requestService = true)
    {
        var client = new SshTestTransportClient("aes128-ctr", "hmac-sha2-256", TestContext.CancellationToken);
        var serving = await client.OpenAsync(Server(null, policy), TimeProvider.System);
        if (requestService)
        {
            client.Send(Concat([5], String("ssh-userauth")));
            Assert.AreEqual(6, (await client.ReceiveAsync())[0]);
        }

        return (client, serving);
    }

    private async Task<(SshTestTransportClient Client, Task Serving)> OpenSessionAsync(SshTestChannelHandlers handlers)
    {
        var client = new SshTestTransportClient("aes128-ctr", "hmac-sha2-256", TestContext.CancellationToken);
        var server = new SshProtocolServer(RsaHostKeys, RsaOffer, new AnonymousAuthenticationPolicy(), new FixedRandomSource(), SshReExchangeLimits.Default, handlers);
        var serving = await client.OpenAsync(server, TimeProvider.System);
        client.Send(Concat([5], String("ssh-userauth")));
        Assert.AreEqual(6, (await client.ReceiveAsync())[0]);
        client.Send(Concat([50], String(PlantedPeerSecrets.UserName), String("ssh-connection"), String("none")));
        Assert.AreEqual(52, (await client.ReceiveAsync())[0]);
        client.Send(Concat([90], String("session"), UInt32(ClientChannel), UInt32(2097152), UInt32(32768)));
        Assert.AreEqual(91, (await client.ReceiveAsync())[0]);

        return (client, serving);
    }
}
