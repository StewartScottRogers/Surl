using Surl.MailStore;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Pop3.Pop3TestExchange;

namespace Surl.Protocol.Pop3;

/// <summary>
/// NFR-019, ADR-0207 layer 2: the planted path, user name, exception message and version string reach no
/// byte the POP3 server sends a peer (pop3 and pop3s are answered alike), on a refused login, a refused or
/// missing message, a mail store that fails to save a deletion, and a line over the limit. The account the
/// peer logs in as, and the store's only account, is the planted user name, so a reply that echoed an
/// account would hold it.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private static readonly string PlantedFailureText =
        $"{PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.VersionString}";

    private static readonly string LoginAsPlantedUser = $"USER {PlantedPeerSecrets.UserName}\r\nPASS secret\r\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task RefusedLogin_HoldsNoPlantedValue()
    {
        var clock = new ManualTimeProvider();
        var store = PlantedUserStore(clock);

        var sent = await SentAsync(store, LoginAsPlantedUser + "STAT\r\nQUIT\r\n", clock, new Pop3TestPolicy());

        AssertNothingPlanted(sent, "-ERR");
    }

    [TestMethod]
    public async Task AcceptedLoginOfThePlantedUser_HoldsNoPlantedValue()
    {
        var clock = new ManualTimeProvider();
        var store = PlantedUserStore(clock);

        var sent = await SentAsync(store, LoginAsPlantedUser + "STAT\r\nLIST\r\nUIDL\r\nRETR 1\r\nTOP 1 1\r\nCAPA\r\nNOOP\r\nDELE 1\r\nQUIT\r\n", clock, new Pop3TestPolicy { Verdict = PasswordLoginVerdict.Accepted });

        AssertNothingPlanted(sent, "+OK Logged in");
    }

    [TestMethod]
    public async Task RefusedAndMissingObjects_HoldNoPlantedValue()
    {
        var clock = new ManualTimeProvider();
        var store = PlantedUserStore(clock);

        var sent = await SentAsync(store, "NOSUCH\r\nRETR 1\r\nPASS p\r\nSTLS\r\nAPOP a b\r\n" + LoginAsPlantedUser + "RETR 99\r\nDELE 99\r\nTOP 99 1\r\nLIST 99\r\nUIDL 99\r\nQUIT\r\n", clock, new Pop3TestPolicy { Verdict = PasswordLoginVerdict.Accepted });

        AssertNothingPlanted(sent, "-ERR");
    }

    [TestMethod]
    [DataRow(typeof(IOException))]
    [DataRow(typeof(UnauthorizedAccessException))]
    [DataRow(typeof(InvalidOperationException))]
    public async Task MailStoreThatFailsToSaveADeletion_HoldsNoPlantedValue(Type failureType)
    {
        var clock = new ManualTimeProvider();
        var failure = (Exception)Activator.CreateInstance(failureType, PlantedFailureText)!;
        var fileSystem = new UnitTestWriteFailingContentFileSystem(failure);
        var store = await MailboxStore.LoadAsync(new MailStoreFiles(fileSystem, "state"), [PlantedPeerSecrets.UserName], allowAnonymous: false, clock);
        Seed(store, $"{PlantedPeerSecrets.UserName}@x", [Message]);
        fileSystem.FailsWrites = true;

        var sent = await SentAsync(store, LoginAsPlantedUser + "DELE 1\r\nQUIT\r\n", clock, new Pop3TestPolicy { Verdict = PasswordLoginVerdict.Accepted });

        AssertNothingPlanted(sent, "+OK Logged in");
    }

    [TestMethod]
    public async Task LineOverTheLimit_HoldsNoPlantedValue()
    {
        var clock = new ManualTimeProvider();

        var sent = await SentAsync(PlantedUserStore(clock), "USER " + new string('x', 9000) + "\r\n", clock, new Pop3TestPolicy(), ExchangeLimits.Default with { MaxLineBytes = 64 });

        AssertNothingPlanted(sent, "-ERR");
    }

    [TestMethod]
    [DataRow(ConnectionRefusal.TooManyConnections)]
    [DataRow(ConnectionRefusal.TooManyConnectionsFromAddress)]
    public async Task ConnectionRefusal_HoldsNoPlantedValue(ConnectionRefusal refusal)
    {
        var connection = new InMemoryConnection([]);

        await Server(PlantedUserStore(new ManualTimeProvider())).WriteRefusalAsync(connection, refusal, TestContext.CancellationToken);

        AssertNothingPlanted(connection.WrittenBytes, "-ERR");
    }

    private static MailboxStore PlantedUserStore(TimeProvider clock) =>
        Seed(new MailboxStore([PlantedPeerSecrets.UserName], allowAnonymous: false, clock), $"{PlantedPeerSecrets.UserName}@x", [Message]);

    private async Task<byte[]> SentAsync(MailboxStore store, string request, ManualTimeProvider clock, Pop3TestPolicy policy, ExchangeLimits? limits = null)
    {
        var connection = await ServeAsync(store, request, clock, TestContext.CancellationToken, policy, limits);

        return connection.WrittenBytes;
    }

    private static void AssertNothingPlanted(byte[] sent, string expectedReply)
    {
        Assert.Contains(expectedReply, Utf8(sent), "The scenario did not reach the reply under test.");
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(sent), "A byte sent to the peer held a planted value: " + Utf8(sent));
    }
}
