using System.Security.Cryptography;
using Surl.Authentication;
using Surl.Cli;
using Surl.Content;
using Surl.Core;
using Surl.Extended.Protocol.S3;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;

namespace Surl.Composition;

/// <summary>
/// The instance's one resumable uploads book (ADR-0221 decision 8, BL-2863): the HTTP and HTTP/3 servers are given it, and
/// the <c>uploads</c> store is held over it, joined to the extended servers' entry of the same name, only when the book exists.
/// </summary>
[TestClass]
public sealed class ResumableUploadsCompositionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<ProtocolServerRegistration> HttpRegistration =
        [ProtocolServerRegistrations.Original.First(registration => registration.Schemes.Contains("http"))];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void ControlledUploads_WithoutABookAndWithoutExtendedServers_HoldsNoUploadsStore()
    {
        var services = ComposeServices(null);

        var stores = SurlServerComposition.ControlledUploads([], services.GetStore<ContentStore>(), new SurlEventStream(TimeProvider.System), services);

        Assert.IsEmpty(stores);
    }

    [TestMethod]
    public async Task ControlledUploads_WithABookAndWithoutExtendedServers_HoldsTheUploadsStoreOverTheBook()
    {
        var book = new ResumableUploads(TimeSpan.FromMinutes(5));
        var services = ComposeServices(book);
        book.Create("u1", "/a.bin", 10, null, Now);

        var stores = SurlServerComposition.ControlledUploads([], services.GetStore<ContentStore>(), new SurlEventStream(TimeProvider.System), services);
        await stores.Single().ResetAsync(TestContext.CancellationToken);

        Assert.AreEqual(StoreKind.Uploads, stores.Single().Name);
        Assert.IsEmpty(book.Ids);
    }

    [TestMethod]
    public async Task ControlledUploads_WithABookAndAnS3Server_JoinsBothUnderTheOneUploadsName()
    {
        var book = new ResumableUploads(TimeSpan.FromMinutes(5));
        var services = ComposeServices(book);
        var content = services.GetStore<ContentStore>();
        var index = new ObjectMetadataIndex(new InMemoryContentFileSystem(TimeProvider.System), InMemoryContentFileSystem.RootPath, false);
        var s3 = new S3ProtocolServer(content, index, services.AuthenticationPolicyFor("s3"), TimeProvider.System);
        book.Create("u1", "/a.bin", 10, null, Now);

        var stores = SurlServerComposition.ControlledUploads([s3], content, new SurlEventStream(TimeProvider.System), services);
        await stores.Single().ResetAsync(TestContext.CancellationToken);

        Assert.AreEqual(StoreKind.Uploads, stores.Single().Name);
        Assert.IsEmpty(book.Ids);
    }

    [TestMethod]
    public void ComposeProtocolServers_WithABook_GivesTheHttpServerThatBook()
    {
        var book = new ResumableUploads(TimeSpan.FromMinutes(5));

        var servers = SurlServerComposition.ComposeProtocolServers(HttpRegistration, ComposeServices(book));

        Assert.AreSame(book, servers.OfType<HttpProtocolServer>().Single().ResumableUploads);
    }

    [TestMethod]
    public void ComposeProtocolServers_WithoutABook_GivesTheHttpServerNone()
    {
        var servers = SurlServerComposition.ComposeProtocolServers(HttpRegistration, ComposeServices(null));

        Assert.IsNull(servers.OfType<HttpProtocolServer>().Single().ResumableUploads);
    }

    [TestMethod]
    public void ComposeHttp3ProtocolServer_WithABook_GivesTheHttp3ServerThatBook()
    {
        var book = new ResumableUploads(TimeSpan.FromMinutes(5));
        var services = ComposeServices(book);
        using var key = ECDsa.Create();

        var server = SurlServerComposition.ComposeHttp3ProtocolServer(
            new SurlCommandLine(),
            services.GetStore<ContentStore>(),
            services.AuthenticationPolicyFor("https"),
            new QuicServerCertificate([new byte[] { 1 }], key),
            [],
            TimeProvider.System,
            null,
            null,
            null,
            null,
            book);

        Assert.AreSame(book, server.ResumableUploads);
    }

    private static ComposedProtocolServices ComposeServices(ResumableUploads? book)
    {
        var unserved = SurlServerComposition.ComposeUnservedProtocolServices(
            SurlServerComposition.ComposeContentStore(new SurlCommandLine(), TimeProvider.System), TimeProvider.System);
        var policy = new AuthenticationPolicy(
            new AuthenticationSettings(new AccountBook([]), true, AllowPlaintextAuthentication: false, AuthenticationMethods.DefaultAccepted),
            [],
            TimeProvider.System);

        return new ComposedProtocolServices(
            unserved.GetStore<ContentStore>(),
            ServiceState.Of(unserved.GetStore<MessageBus.MessageBus>(), unserved.GetStore<Surl.MailStore.MailboxStore>(), unserved.GetStore<Surl.Protocol.Ldap.LdapProtocolServer>(), unserved.ObjectMetadataIndex),
            policy,
            TimeProvider.System,
            unserved.SshHostKeys,
            unserved.SshAlgorithms,
            isTlsUpgradeAvailable: false,
            echoesWebSocketMessages: false,
            advertisesHttp3: false)
        {
            AuthenticationPolicyForScheme = new SchemeAuthenticationPolicies(policy, TimeProvider.System).For,
            ResumableUploads = book,
        };
    }
}
