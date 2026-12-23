using System.Net;
using Surl.Content;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Ftp.FtpTestExchange;

namespace Surl.Protocol.Ftp;

/// <summary>
/// NFR-019, ADR-0207 layer 2: the planted path, user name, exception message and version string reach no
/// byte the FTP server sends a peer, on the control connection or the data connection (ftp and ftps are
/// answered alike), on a refused login, a refused or missing object, a file that fails to read or to write,
/// and a limit refusal. The user name the peer logs in with is the planted one, so a reply that echoed the
/// account would hold it.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private static readonly IPEndPoint PassiveEndPoint = new(IPAddress.Loopback, 50100);

    private static readonly string PlantedFailureText =
        $"{PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.VersionString}";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("ftp")]
    [DataRow("ftps")]
    public async Task RefusedLogin_HoldsNoPlantedValue(string scheme)
    {
        var policy = new UnitTestRecordingAuthenticationPolicy(PasswordLoginVerdict.RefusedCredentials);

        var sent = await SentAsync($"USER {PlantedPeerSecrets.UserName}\r\nPASS wrong\r\nPWD\r\nRETR a.txt\r\nQUIT\r\n", policy: policy, scheme: scheme);

        AssertNothingPlanted(sent, "530 ");
    }

    [TestMethod]
    public async Task AcceptedLoginOfThePlantedUser_HoldsNoPlantedValue()
    {
        var policy = new UnitTestRecordingAuthenticationPolicy(PasswordLoginVerdict.Accepted);

        var sent = await SentAsync($"USER {PlantedPeerSecrets.UserName}\r\nPASS secret\r\nPWD\r\nSYST\r\nFEAT\r\nSTAT\r\nQUIT\r\n", policy: policy);

        AssertNothingPlanted(sent, "230 ");
    }

    [TestMethod]
    public async Task RefusedAndMissingObjects_HoldNoPlantedValue()
    {
        var commands = "NOSUCH\r\nCWD missing\r\nSIZE missing.txt\r\nMDTM missing.txt\r\nDELE missing.txt\r\nRMD missing\r\nRNFR missing.txt\r\nLIST missing\r\nAUTH TLS\r\nSTOR b.txt\r\nMKD newdir\r\nQUIT\r\n";

        var sent = await SentAsync(AnonymousLogin + commands);

        AssertNothingPlanted(sent, "550 ");
    }

    [TestMethod]
    public async Task FailedDataConnectionHandshake_KeepsItsOperatorReasonInTheLogAndOffBothConnections()
    {
        var log = new RecordingExchangeLog();
        var data = new UnitTestPlantedHandshakeFailureConnection(new TlsHandshakeException("The TLS handshake failed.", null, PlantedFailureText));
        var control = new InMemoryConnection(
            Ascii(AnonymousLogin + "PBSZ 0\r\nPROT P\r\nEPSV\r\nRETR a.txt\r\nQUIT\r\n"),
            initialTlsSession: InMemoryConnection.DefaultUpgradeTlsSession);

        await Server().ServeAsync(control, Context(new ManualTimeProvider(), TestContext.CancellationToken, log: log, dataConnections: new InMemoryDataConnections().ScriptPassiveListener(PassiveEndPoint, data), scheme: "ftps"));

        CollectionAssert.Contains(log.Notes.ToList(), $"The TLS handshake on the data connection failed ({PlantedFailureText}); answered 425.");
        AssertNothingPlanted([.. control.WrittenBytes, .. data.Written.WrittenBytes], "425 ");
    }

    [TestMethod]
    public async Task RetrOfAMissingFile_HoldsNoPlantedValueOnEitherConnection()
    {
        var data = new InMemoryConnection([]);

        var sent = await SentAsync(AnonymousLogin + "EPSV\r\nRETR missing.txt\r\n", data);

        AssertNothingPlanted(sent, "550 ");
    }

    [TestMethod]
    [DataRow(typeof(IOException))]
    [DataRow(typeof(UnauthorizedAccessException))]
    public async Task UnreadableFile_HoldsNoPlantedValueOnEitherConnection(Type failureType)
    {
        var fileSystem = new UnitTestPlantedFailureContentFileSystem(Failure(failureType)) { ReadFails = true };

        var sent = await SentAsync(AnonymousLogin + "EPSV\r\nRETR a.txt\r\n", new InMemoryConnection([]), fileSystem);

        AssertNothingPlanted(sent, "451 ");
    }

    [TestMethod]
    [DataRow(typeof(IOException))]
    [DataRow(typeof(UnauthorizedAccessException))]
    public async Task FileWhoseStatusFails_HoldsNoPlantedValue(Type failureType)
    {
        var fileSystem = new UnitTestPlantedFailureContentFileSystem(Failure(failureType)) { StatusFails = true };

        var sent = await SentAsync(AnonymousLogin + "SIZE a.txt\r\nMDTM a.txt\r\nEPSV\r\nRETR a.txt\r\nQUIT\r\n", new InMemoryConnection([]), fileSystem);

        AssertNothingPlanted(sent, "550 ");
    }

    [TestMethod]
    [DataRow(typeof(IOException))]
    [DataRow(typeof(UnauthorizedAccessException))]
    public async Task FileOrDirectoryThatCannotBeCreated_HoldsNoPlantedValue(Type failureType)
    {
        var fileSystem = new UnitTestPlantedFailureContentFileSystem(Failure(failureType)) { CreateFails = true };

        var sent = await SentAsync(AnonymousLogin + "EPSV\r\nSTOR b.txt\r\nMKD newdir\r\nQUIT\r\n", new InMemoryConnection(Ascii("upload\r\n")), fileSystem);

        AssertNothingPlanted(sent, "451 ");
    }

    [TestMethod]
    public async Task LineOverTheLimit_HoldsNoPlantedValue()
    {
        var sent = await SentAsync(AnonymousLogin + "CWD " + new string('x', 9000) + "\r\n");

        AssertNothingPlanted(sent, "500 ");
    }

    [TestMethod]
    [DataRow(ConnectionRefusal.TooManyConnections)]
    [DataRow(ConnectionRefusal.TooManyConnectionsFromAddress)]
    public async Task ConnectionRefusal_HoldsNoPlantedValue(ConnectionRefusal refusal)
    {
        var connection = new InMemoryConnection([]);

        await Server().WriteRefusalAsync(connection, refusal, TestContext.CancellationToken);

        AssertNothingPlanted(connection.WrittenBytes, "421 ");
    }

    private static Exception Failure(Type failureType) => (Exception)Activator.CreateInstance(failureType, PlantedFailureText)!;

    // Everything the peer was sent: the control connection's bytes, then the data connection's.
    private async Task<byte[]> SentAsync(
        string request,
        InMemoryConnection? data = null,
        UnitTestPlantedFailureContentFileSystem? fileSystem = null,
        IAuthenticationPolicy? policy = null,
        string scheme = "ftp")
    {
        var control = new InMemoryConnection(Ascii(request));
        var dataConnections = new InMemoryDataConnections().ScriptPassiveListener(PassiveEndPoint, data ?? new InMemoryConnection([]));
        var context = Context(new ManualTimeProvider(), TestContext.CancellationToken, dataConnections: dataConnections, scheme: scheme);

        await Server(policy, fileSystem?.ContentStore()).ServeAsync(control, context);

        return [.. control.WrittenBytes, .. data?.WrittenBytes ?? []];
    }

    private static void AssertNothingPlanted(byte[] sent, string expectedReplyStart)
    {
        Assert.Contains(expectedReplyStart, Text(sent), "The scenario did not reach the reply under test.");
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(sent), "A byte sent to the peer held a planted value: " + Text(sent));
    }
}
