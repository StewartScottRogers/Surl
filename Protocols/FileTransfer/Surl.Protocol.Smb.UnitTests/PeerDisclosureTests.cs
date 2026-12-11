using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Smb.SmbTestExchange;

namespace Surl.Protocol.Smb;

/// <summary>
/// NFR-019, ADR-0207 layer 2: the planted path, user name, exception message and version string reach no
/// byte the SMB server sends a peer (smb and smbs are answered alike), on a refused login, a missing file, a
/// file that fails to read or to commit, and a message over the limit. The account name the policy hands back
/// is the planted user name, so a reply that echoed the session's account would hold it.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private static readonly string PlantedFailureText =
        $"{PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.VersionString}";

    private static readonly byte[] Upload = "upload me\n"u8.ToArray();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("smb")]
    [DataRow("smbs")]
    public async Task RefusedLogin_HoldsNoPlantedValue(string scheme)
    {
        var policy = new FixedVerdictPolicy(new SmbLoginVerdict(SmbLoginOutcome.Refused, PlantedPeerSecrets.UserName, new CheckedLogin("ntlmv1", PlantedPeerSecrets.UserName, false)));

        var written = await ServeAsync(TestContext.CancellationToken, [NegotiateHex, SessionSetupHex, TreeConnectHex("share")], policy, scheme: scheme);

        AssertNothingPlanted(written);
    }

    [TestMethod]
    public async Task AcceptedLoginOfThePlantedUser_HoldsNoPlantedValue()
    {
        var policy = new FixedVerdictPolicy(new SmbLoginVerdict(SmbLoginOutcome.Accepted, PlantedPeerSecrets.UserName, new CheckedLogin("ntlmv1", PlantedPeerSecrets.UserName, true)));

        var written = await ServeAsync(TestContext.CancellationToken, [NegotiateHex, SessionSetupHex, TreeConnectHex("share"), NtCreateHex(1, "file.txt"), ReadHex(1, 1, 0)], policy);

        AssertNothingPlanted(written);
    }

    [TestMethod]
    public async Task RefusedCommands_HoldNoPlantedValue()
    {
        var written = await ServeAsync(
            TestContext.CancellationToken,
            [NegotiateHex, NegotiateHex, SessionSetupHex, TreeConnectHex("absent-share"), TreeConnectHex("share"), NtCreateHex(1, "absent.txt"), NtCreateHex(1, ".secret"), ReadHex(1, 9, 0), CloseHex(1, 9)]);

        AssertNothingPlanted(written);
    }

    [TestMethod]
    [DataRow(typeof(IOException))]
    [DataRow(typeof(UnauthorizedAccessException))]
    [DataRow(typeof(InvalidOperationException))]
    public async Task UnreadableFile_HoldsNoPlantedValue(Type failureType)
    {
        var fileSystem = new UnitTestPlantedFailureContentFileSystem(Failure(failureType)) { ReadFails = true };

        var written = await ServeConnectedBytesAsync(fileSystem, NtCreateHex(1, "file.txt"), ReadHex(1, 1, 0), CloseHex(1, 1));

        AssertNothingPlanted(written);
    }

    [TestMethod]
    [DataRow(typeof(IOException))]
    [DataRow(typeof(UnauthorizedAccessException))]
    [DataRow(typeof(InvalidOperationException))]
    public async Task UploadThatCannotBeOpenedOrCommitted_HoldsNoPlantedValue(Type failureType)
    {
        var cannotOpen = new UnitTestPlantedFailureContentFileSystem(Failure(failureType)) { UploadOpenFails = true };
        var cannotCommit = new UnitTestPlantedFailureContentFileSystem(Failure(failureType)) { RenameFails = true };

        var opened = await ServeConnectedBytesAsync(cannotOpen, UploadNtCreateHex("up.txt"), WriteHex(1, 0, Upload), CloseHex(1, 1));
        var committed = await ServeConnectedBytesAsync(cannotCommit, UploadNtCreateHex("up.txt"), WriteHex(1, 0, Upload), CloseHex(1, 1));

        AssertNothingPlanted(opened);
        AssertNothingPlanted(committed);
    }

    [TestMethod]
    public async Task MessageOverTheLimit_HoldsNoPlantedValue()
    {
        var limits = ExchangeLimits.Default with { MaxMessageBytes = 200 };
        var tooLarge = RequestHex(SmbCommand.WriteAndX, 1, SmbSession.UserId, new string('0', 2 * 300));

        var written = await ServeAsync(TestContext.CancellationToken, [NegotiateHex, SessionSetupHex, TreeConnectHex("share"), tooLarge, TreeDisconnectHex(1)], limits: limits);

        AssertNothingPlanted(written);
    }

    private static Exception Failure(Type failureType) => (Exception)Activator.CreateInstance(failureType, PlantedFailureText)!;

    // A failure the server does not answer ends the exchange with an exception for the engine, which closes
    // the connection; what matters is every byte the peer was sent before it.
    private async Task<string> ServeConnectedBytesAsync(UnitTestPlantedFailureContentFileSystem fileSystem, params string[] requestsHex)
    {
        var connection = new InMemoryConnection([Hex(string.Concat([NegotiateHex, SessionSetupHex, TreeConnectHex("share"), .. requestsHex]))]);

        try
        {
            await Server(contentStore: fileSystem.ContentStore()).ServeAsync(connection, Context(new ManualTimeProvider(), TestContext.CancellationToken));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // Nothing more is sent.
        }

        return Convert.ToHexString(connection.WrittenBytes);
    }
    private static void AssertNothingPlanted(string writtenHex)
    {
        Assert.IsNotEmpty(writtenHex, "The scenario sent nothing.");
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(Hex(writtenHex)), "A byte sent to the peer held a planted value.");
    }
}
