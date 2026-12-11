using Surl.MailStore;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Imap.ImapTestExchange;

namespace Surl.Protocol.Imap;

/// <summary>
/// NFR-019, ADR-0207 layer 2: the planted path, user name, exception message and version string reach no
/// byte the IMAP server sends a peer (imap and imaps are answered alike), on a refused login, a refused or
/// missing mailbox, a mail store that fails, a message the store refuses as too large, and a line over the
/// limit. The account the peer logs in as, and the store's only account, is the planted user name, so a
/// reply that echoed an account would hold it.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private static readonly string LoginAsPlantedUser = $"a LOGIN {PlantedPeerSecrets.UserName} secret\r\n";

    private static readonly string PlantedFailureText =
        $"{PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.VersionString}";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task RefusedLogin_HoldsNoPlantedValue()
    {
        var policy = new ScriptedLoginPolicy(PasswordLoginVerdict.RefusedCredentials);

        var sent = await SentAsync(LoginAsPlantedUser + "b SELECT INBOX\r\n", policy: policy);

        AssertNothingPlanted(sent, "a NO ");
    }

    [TestMethod]
    public async Task AcceptedLoginOfThePlantedUser_HoldsNoPlantedValue()
    {
        var clock = new ManualTimeProvider();
        var store = AccountStore(clock, PlantedPeerSecrets.UserName);
        Deliver(store, PlantedPeerSecrets.UserName, 1);

        var sent = await SentAsync(
            LoginAsPlantedUser + "b LIST \"\" *\r\nc SELECT INBOX\r\nd FETCH 1 (ENVELOPE FLAGS)\r\ne NAMESPACE\r\nf ID NIL\r\ng CAPABILITY\r\nh STATUS INBOX (MESSAGES)\r\ni LOGOUT\r\n",
            store: store,
            clock: clock,
            policy: new ScriptedLoginPolicy(PasswordLoginVerdict.Accepted));

        AssertNothingPlanted(sent, "a OK ");
    }

    [TestMethod]
    public async Task RefusedAndMissingObjects_HoldNoPlantedValue()
    {
        var sent = await SentAsync(
            "a LOGIN u p\r\nb SELECT Missing\r\nc FETCH 1 FLAGS\r\nd NOSUCH\r\ne DELETE Missing\r\nf RENAME Missing Other\r\ng STATUS Missing (MESSAGES)\r\nh COPY 1 Missing\r\ni CREATE a//b\r\nj STARTTLS\r\nk UID FETCH 9 FLAGS\r\nl LOGOUT\r\n");

        AssertNothingPlanted(sent, "b NO ");
    }

    [TestMethod]
    [DataRow(typeof(IOException))]
    [DataRow(typeof(UnauthorizedAccessException))]
    [DataRow(typeof(InvalidOperationException))]
    public async Task MailStoreThatFails_HoldsNoPlantedValue(Type failureType)
    {
        var clock = new ManualTimeProvider();
        var failure = (Exception)Activator.CreateInstance(failureType, PlantedFailureText)!;
        var store = await MailboxStore.LoadAsync(
            new MailStoreFiles(new UnitTestUnwritableContentFileSystem(failure), "state"), [], allowAnonymous: true, clock, cancellationToken: TestContext.CancellationToken);

        var sent = await SentAsync("a LOGIN u p\r\nb APPEND INBOX {5}\r\nhello\r\nc CREATE Archive\r\nd LOGOUT\r\n", store: store, clock: clock);

        AssertNothingPlanted(sent, "b OK ");
    }

    [TestMethod]
    public async Task MessageTooLargeForTheStore_HoldsNoPlantedValue()
    {
        var clock = new ManualTimeProvider();
        var store = new MailboxStore([], allowAnonymous: true, clock, maxMessageBytes: 3);

        var sent = await SentAsync("a LOGIN u p\r\nb APPEND INBOX {5}\r\nhello\r\nc LOGOUT\r\n", store: store, clock: clock);

        AssertNothingPlanted(sent, "b NO ");
    }

    [TestMethod]
    public async Task LineOverTheLimit_HoldsNoPlantedValue()
    {
        var sent = await SentAsync("a LOGIN u p\r\nb SELECT " + new string('x', 9000) + "\r\n", limits: ExchangeLimits.Default with { MaxLineBytes = 64 });

        AssertNothingPlanted(sent, "BYE");
    }

    [TestMethod]
    [DataRow(ConnectionRefusal.TooManyConnections)]
    [DataRow(ConnectionRefusal.TooManyConnectionsFromAddress)]
    public async Task ConnectionRefusal_HoldsNoPlantedValue(ConnectionRefusal refusal)
    {
        var connection = new InMemoryConnection([]);

        await Server(AnonymousStore(new ManualTimeProvider())).WriteRefusalAsync(connection, refusal, TestContext.CancellationToken);

        AssertNothingPlanted(connection.WrittenBytes, "BYE");
    }

    private async Task<byte[]> SentAsync(
        string request,
        MailboxStore? store = null,
        ManualTimeProvider? clock = null,
        ScriptedLoginPolicy? policy = null,
        ExchangeLimits? limits = null)
    {
        clock ??= new ManualTimeProvider();

        var connection = await ServeAsync(
            Server(store ?? AnonymousStore(clock), policy ?? new ScriptedLoginPolicy(PasswordLoginVerdict.AcceptedUnchecked, PasswordLoginVerdict.AcceptedUnchecked)),
            request,
            clock,
            TestContext.CancellationToken,
            limits);

        return connection.WrittenBytes;
    }

    private static void AssertNothingPlanted(byte[] sent, string expectedReply)
    {
        Assert.Contains(expectedReply, Utf8(sent), "The scenario did not reach the reply under test.");
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(sent), "A byte sent to the peer held a planted value: " + Utf8(sent));
    }
}
