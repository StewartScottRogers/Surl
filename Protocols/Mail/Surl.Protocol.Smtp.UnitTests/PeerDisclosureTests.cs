using Surl.Content;
using Surl.MailStore;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Smtp.ScriptedMailAuthenticationPolicy;
using static Surl.Protocol.Smtp.SmtpTestExchange;

namespace Surl.Protocol.Smtp;

/// <summary>
/// NFR-019, ADR-0207 layer 2: the planted path, user name, exception message and version string reach no
/// byte the SMTP server sends a peer (smtp and smtps are answered alike), on a refused login, a refused
/// command, a mail store that fails, a store that is full or refuses a message as too large, and a line over
/// the limit. The login's account and the mail store's only account are the planted user name, so a reply
/// that echoed an account would hold it.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const string PlainResponse = "AHVzZXIAc2VjcmV0";

    private const string Message = "MAIL FROM:<a@x>\r\nRCPT TO:<b@y>\r\nDATA\r\nhello\r\n.\r\n";

    private static readonly string PlantedFailureText =
        $"{PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.VersionString}";

    private static readonly string StateFolder = Path.Join(InMemoryContentFileSystem.RootPath, "state");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task RefusedLogin_HoldsNoPlantedValue()
    {
        var mailPolicy = new ScriptedMailAuthenticationPolicy(["PLAIN"], null, Ended(SaslLoginOutcome.RefusedCredentials, new CheckedLogin("PLAIN", PlantedPeerSecrets.UserName, false)));

        var sent = await SentAsync($"EHLO c\r\nAUTH PLAIN {PlainResponse}\r\nMAIL FROM:<a@x>\r\n", mailPolicy: mailPolicy, policy: new UnitTestRefusingPolicy());

        AssertNothingPlanted(sent, "535 ");
    }

    [TestMethod]
    public async Task AcceptedLoginOfThePlantedUser_HoldsNoPlantedValue()
    {
        var mailPolicy = new ScriptedMailAuthenticationPolicy(["PLAIN"], null, Ended(SaslLoginOutcome.Accepted, new CheckedLogin("PLAIN", PlantedPeerSecrets.UserName, true)));

        var sent = await SentAsync($"EHLO c\r\nAUTH PLAIN {PlainResponse}\r\n{Message}QUIT\r\n", mailPolicy: mailPolicy, policy: new UnitTestRefusingPolicy());

        AssertNothingPlanted(sent, "235 ");
    }

    [TestMethod]
    public async Task RefusedCommands_HoldNoPlantedValue()
    {
        var sent = await SentAsync("NOSUCH\r\nMAIL FROM:<a@x>\r\nEHLO c\r\nRCPT TO:<b@y>\r\nDATA\r\nMAIL FROM a@x\r\nVRFY someone\r\nEXPN list\r\nSTARTTLS\r\nRSET\r\nQUIT\r\n");

        AssertNothingPlanted(sent, "503 ");
    }

    [TestMethod]
    public async Task MessageToAnAccountStore_HoldsNoPlantedValue()
    {
        var store = AccountStore(new ManualTimeProvider(), PlantedPeerSecrets.UserName);

        var sent = await SentAsync($"EHLO c\r\nMAIL FROM:<a@x>\r\nRCPT TO:<{PlantedPeerSecrets.UserName}@y>\r\nRCPT TO:<nobody@y>\r\nDATA\r\nhello\r\n.\r\nQUIT\r\n", store: store);

        AssertNothingPlanted(sent, "250 ");
    }

    [TestMethod]
    [DataRow(typeof(IOException), false)]
    [DataRow(typeof(UnauthorizedAccessException), false)]
    [DataRow(typeof(IOException), true)]
    [DataRow(typeof(InvalidOperationException), true)]
    public async Task MailStoreThatFails_HoldsNoPlantedValue(Type failureType, bool keepsMessageFiles)
    {
        var clock = new ManualTimeProvider();
        var failure = (Exception)Activator.CreateInstance(failureType, PlantedFailureText)!;
        var fileSystem = new UnitTestUnwritableContentFileSystem(failure, keepsMessageFiles);
        var store = await MailboxStore.LoadAsync(new MailStoreFiles(fileSystem, StateFolder), [], allowAnonymous: true, clock);

        var sent = await SentAsync($"EHLO c\r\n{Message}MAIL FROM:<a@x>\r\nQUIT\r\n", store: store, clock: clock);

        AssertNothingPlanted(sent, keepsMessageFiles ? "250 2.0.0 Message accepted" : "451 ");
    }

    [TestMethod]
    public async Task StoreFull_HoldsNoPlantedValue()
    {
        var clock = new ManualTimeProvider();

        var sent = await SentAsync($"EHLO c\r\n{Message}{Message}QUIT\r\n", store: AnonymousStore(clock, maxMessages: 1), clock: clock);

        AssertNothingPlanted(sent, "452 ");
    }

    [TestMethod]
    public async Task MessageTooLargeForTheStore_HoldsNoPlantedValue()
    {
        var clock = new ManualTimeProvider();

        var sent = await SentAsync($"EHLO c\r\n{Message}QUIT\r\n", store: AnonymousStore(clock, maxMessageBytes: 20), clock: clock);

        AssertNothingPlanted(sent, "552 ");
    }

    [TestMethod]
    public async Task LineOverTheLimit_HoldsNoPlantedValue()
    {
        var sent = await SentAsync("EHLO " + new string('x', 9000) + "\r\n", limits: ExchangeLimits.Default with { MaxLineBytes = 64 });

        AssertNothingPlanted(sent, "500 ");
    }

    [TestMethod]
    [DataRow(ConnectionRefusal.TooManyConnections)]
    [DataRow(ConnectionRefusal.TooManyConnectionsFromAddress)]
    public async Task ConnectionRefusal_HoldsNoPlantedValue(ConnectionRefusal refusal)
    {
        var connection = new InMemoryConnection([]);

        await Server(AnonymousStore(new ManualTimeProvider())).WriteRefusalAsync(connection, refusal, TestContext.CancellationToken);

        AssertNothingPlanted(connection.WrittenBytes, "421 ");
    }

    private async Task<byte[]> SentAsync(
        string request,
        MailboxStore? store = null,
        ManualTimeProvider? clock = null,
        ScriptedMailAuthenticationPolicy? mailPolicy = null,
        IAuthenticationPolicy? policy = null,
        ExchangeLimits? limits = null)
    {
        clock ??= new ManualTimeProvider();
        var connection = new InMemoryConnection(Ascii(request));

        await new SmtpProtocolServer(policy ?? new AnonymousAuthenticationPolicy(), mailPolicy ?? NoSaslMechanisms(), store ?? AnonymousStore(clock))
            .ServeAsync(connection, Context(clock, TestContext.CancellationToken, limits));

        return connection.WrittenBytes;
    }

    private static void AssertNothingPlanted(byte[] sent, string expectedReply)
    {
        Assert.Contains(expectedReply, Utf8(sent), "The scenario did not reach the reply under test.");
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(sent), "A byte sent to the peer held a planted value: " + Utf8(sent));
    }
}
