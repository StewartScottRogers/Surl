using System.Net;
using System.Text;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Ftp.FtpTestExchange;

namespace Surl.Protocol.Ftp;

/// <summary>
/// The FTP server half of upstream test cases (ADR-0080 decision 2), driven with inline cases
/// through <see cref="InMemoryConnection"/> and <see cref="InMemoryDataConnections"/>: Surl's own
/// replies, the case's content and <c>&lt;servercmd&gt;</c> lines, and the bytes it records.
/// </summary>
[TestClass]
public sealed class FtpUpstreamTestCaseServerTests
{
    private const string PassiveReply = "229 Entering Extended Passive Mode (|||50100|)\r\n";
    private const string TransferComplete = "226 Transfer complete\r\n";
    private const string Data = "0123456789abcdef\n";

    private static readonly IPEndPoint PassiveEndPoint = new(IPAddress.Loopback, 50100);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task NoServerCommands_GreetsAsSurlAnswersWithoutALoginAndRecordsEveryByte()
    {
        const string commands = "PWD\r\nUSER anonymous\r\nPASS ftp@example.com\r\nQUIT\r\n";
        var replies = Replies([]);

        var (written, _) = await ServeAsync(replies, commands);

        Assert.AreEqual(
            Greeting + "257 \"/\" is the current directory\r\n331 Password required\r\n230 Welcome you silly person\r\n221 Goodbye\r\n",
            written);
        Assert.AreEqual(commands, Latin1(replies.ReceivedBytes));
    }

    [TestMethod]
    [DataRow("REPLY welcome 230 Welcome", "", "230 Welcome\r\n", DisplayName = "REPLY welcome replaces the greeting")]
    [DataRow("REPLY EPSV 500 no such command", "EPSV\r\n", Greeting + "500 no such command\r\n", DisplayName = "REPLY answers in place of the command")]
    [DataRow("REPLY pwd 257 \"/\"", "PWD\r\n", Greeting + "257 \"/\"\r\n", DisplayName = "REPLY's command matches in any case")]
    [DataRow("REPLYLF PWD 257 \"/\"", "PWD\r\n", Greeting + "257 \"/\"\n", DisplayName = "REPLYLF ends the answer with LF")]
    [DataRow("REPLY AUTH 500 one\\r\\n331 two", "AUTH SSL\r\n", Greeting + "500 one\r\n331 two\r\n", DisplayName = "REPLY reads Perl escapes")]
    [DataRow("REPLY PASS 230 logged\\x00 in", "PASS x\r\n", Greeting + "230 logged\0 in\r\n", DisplayName = "REPLY sends any byte")]
    [DataRow("REPLY SYST 215  OS/400 runs this server", "SYST\r\n", Greeting + "215  OS/400 runs this server\r\n", DisplayName = "REPLY keeps the response's spaces")]
    public async Task Reply_IsSentInPlaceOfTheServersAnswer(string serverCommand, string commands, string expected)
    {
        var (written, _) = await ServeAsync(Replies([serverCommand]), commands);

        Assert.AreEqual(expected, written);
    }

    [TestMethod]
    public async Task Reply_EpsvIsNotRun_NoPassiveListenerIsStarted()
    {
        var dataConnections = Passive(new InMemoryConnection([]));

        await ServeAsync(Replies(["REPLY EPSV 500 no such command"]), "EPSV\r\n", dataConnections);

        Assert.IsEmpty(dataConnections.PassiveRequests);
    }

    [TestMethod]
    [DataRow("1", "550 nope\r\n250 Directory changed\r\n250 Directory changed\r\n", DisplayName = "COUNT 1")]
    [DataRow("2", "550 nope\r\n550 nope\r\n250 Directory changed\r\n", DisplayName = "COUNT 2")]
    public async Task Count_KeepsTheReplyForThatManyAnswers(string count, string expected)
    {
        var (written, _) = await ServeAsync(Replies(["REPLY CWD 550 nope", $"COUNT CWD {count}"]), "CWD a\r\nCWD b\r\nCWD c\r\n");

        Assert.AreEqual(Greeting + expected, written);
    }

    [TestMethod]
    [DataRow("CWD any/where", "250 Directory changed", DisplayName = "CWD enters any directory")]
    [DataRow("XCWD test-1", "250 Directory changed", DisplayName = "XCWD enters any directory")]
    [DataRow("CWD", "501 Syntax error in arguments", DisplayName = "CWD with no directory")]
    [DataRow("DELE file", "250 File deleted", DisplayName = "DELE deletes any file")]
    [DataRow("DELE", "501 Syntax error in arguments", DisplayName = "DELE with no file")]
    [DataRow("SIZE 135", "213 17", DisplayName = "SIZE with no size part is data's length")]
    [DataRow("SIZE", "501 Syntax error in arguments", DisplayName = "SIZE with no file")]
    [DataRow("MDTM 135", "550 No such file", DisplayName = "MDTM with no mdtm part")]
    [DataRow("MDTM", "501 Syntax error in arguments", DisplayName = "MDTM with no file")]
    [DataRow("RETR", "501 Syntax error in arguments", DisplayName = "RETR with no file")]
    [DataRow("RETR 135", "425 Use PASV or PORT first", DisplayName = "RETR with no data connection")]
    [DataRow("STOR", "501 Syntax error in arguments", DisplayName = "STOR with no file")]
    [DataRow("APPE", "501 Syntax error in arguments", DisplayName = "APPE with no file")]
    public async Task Command_WithTheCasesData_IsAnsweredWithoutADataConnection(string command, string reply)
    {
        var (written, _) = await ServeAsync(Replies([], ("data", Data)), command + "\r\n");

        Assert.AreEqual(Greeting + reply + "\r\n", written);
    }

    [TestMethod]
    [DataRow("size", "64\n", "SIZE 135", "213 64", DisplayName = "SIZE answers the size part")]
    [DataRow("size", "-1\n", "SIZE 135", "550 No such file", DisplayName = "SIZE -1 is a missing file")]
    [DataRow("mdtm", "213 20030409102659\n", "MDTM 135", "213 20030409102659", DisplayName = "MDTM answers the mdtm part as written")]
    [DataRow("mdtm", "-1\n", "MDTM 135", "550 No such file", DisplayName = "MDTM -1 is a missing file")]
    [DataRow("data2", Data, "SIZE 135", "550 No such file", DisplayName = "SIZE of a file the case lacks")]
    public async Task FileStatus_IsAnsweredFromTheCasesParts(string part, string text, string command, string reply)
    {
        var (written, _) = await ServeAsync(Replies([], (part, text)), command + "\r\n");

        Assert.AreEqual(Greeting + reply + "\r\n", written);
    }

    [TestMethod]
    [DataRow("RETR 135", "data", DisplayName = "A test number picks data")]
    [DataRow("RETR file.txt", "data", DisplayName = "A name with no digits picks data")]
    [DataRow("RETR 99999999999999999999999", "data", DisplayName = "A number too long to read picks data")]
    [DataRow("RETR 10350002", "data2", DisplayName = "A number over 10000 picks its remainder's part")]
    public async Task Retr_SendsThePartTheNamesNumberPicks(string command, string expectedPart)
    {
        var parts = new[] { ("data", Data), ("data2", "second\n") };
        var expected = parts.Single(part => part.Item1 == expectedPart).Item2;
        var dataConnection = new InMemoryConnection([]);
        var name = command["RETR ".Length..];

        var (written, _) = await ServeAsync(Replies([], parts), $"EPSV\r\n{command}\r\n", Passive(dataConnection));

        Assert.AreEqual(Greeting + PassiveReply + $"150 Opening data connection for {name} ({expected.Length} bytes)\r\n" + TransferComplete, written);
        Assert.AreEqual(expected, Latin1(dataConnection.WrittenBytes));
        Assert.IsTrue(dataConnection.WritesCompleted);
    }

    [TestMethod]
    public async Task Retr_AfterRest_SendsAllOfData()
    {
        var dataConnection = new InMemoryConnection([]);

        var (written, _) = await ServeAsync(Replies([], ("data", Data)), "EPSV\r\nREST 4\r\nRETR 135\r\n", Passive(dataConnection));

        Assert.AreEqual(Greeting + PassiveReply + "350 Restarting at 4\r\n150 Opening data connection for 135 (17 bytes)\r\n" + TransferComplete, written);
        Assert.AreEqual(Data, Latin1(dataConnection.WrittenBytes));
    }

    [TestMethod]
    public async Task Retr_FileTheCaseLacks_Answers550()
    {
        var (written, _) = await ServeAsync(Replies([]), "EPSV\r\nRETR 135\r\n", Passive(new InMemoryConnection([])));

        Assert.AreEqual(Greeting + PassiveReply + "550 No such file\r\n", written);
    }

    [TestMethod]
    [DataRow("RETRNOSIZE", "150 Opening data connection for 135", DisplayName = "RETRNOSIZE names no size")]
    [DataRow("RETRSIZE 7", "150 Opening data connection for 135 (7 bytes)", DisplayName = "RETRSIZE names its size")]
    public async Task Retr_SizeServerCommands_ChangeThe150(string serverCommand, string opening)
    {
        var (written, _) = await ServeAsync(Replies([serverCommand], ("data", Data)), "EPSV\r\nRETR 135\r\n", Passive(new InMemoryConnection([])));

        Assert.AreEqual(Greeting + PassiveReply + opening + "\r\n" + TransferComplete, written);
    }

    [TestMethod]
    public async Task Retr_ClientClosesTheDataConnection_Answers426()
    {
        var log = new RecordingExchangeLog();
        var dataConnection = new InMemoryConnection([]);
        dataConnection.Abort();

        var (written, _) = await ServeAsync(Replies([], ("data", Data)), "EPSV\r\nRETR 135\r\n", Passive(dataConnection), log);

        Assert.EndsWith("426 Connection closed; transfer aborted\r\n", written);
        Assert.Contains("before the whole file was sent", string.Join('\n', log.Notes));
    }

    [TestMethod]
    [DataRow("LIST")]
    [DataRow("NLST")]
    [DataRow("LIST -la test-135")]
    public async Task Listing_SendsData(string command)
    {
        var dataConnection = new InMemoryConnection([]);

        var (written, _) = await ServeAsync(Replies([], ("data", "total 0\r\n")), $"EPSV\r\n{command}\r\n", Passive(dataConnection));

        Assert.AreEqual(Greeting + PassiveReply + "150 Opening data connection for directory listing\r\n" + TransferComplete, written);
        Assert.AreEqual("total 0\r\n", Latin1(dataConnection.WrittenBytes));
    }

    [TestMethod]
    public async Task Listing_NoData_SendsAnEmptyListing()
    {
        var dataConnection = new InMemoryConnection([]);

        await ServeAsync(Replies([]), "EPSV\r\nLIST\r\n", Passive(dataConnection));

        Assert.IsEmpty(dataConnection.WrittenBytes);
        Assert.IsTrue(dataConnection.WritesCompleted);
    }

    [TestMethod]
    [DataRow("STOR", new string[0], "226 Transfer complete", "upload one\nupload two\n", DisplayName = "STOR keeps the upload")]
    [DataRow("APPE", new string[0], "226 Transfer complete", "upload one\nupload two\n", DisplayName = "APPE keeps the upload")]
    [DataRow("STOR", new[] { "STOR 552 disk full" }, "552 disk full", "upload one\nupload two\n", DisplayName = "STOR [msg] ends the upload")]
    [DataRow("STOR", new[] { "NOSAVE" }, "226 Transfer complete", "", DisplayName = "NOSAVE keeps nothing")]
    public async Task Upload_ReadsTheDataConnectionToItsEnd(string command, string[] serverCommands, string finalReply, string kept)
    {
        var replies = Replies(serverCommands);
        var dataConnection = new InMemoryConnection(Ascii("upload one\n", "upload two\n"));

        var (written, _) = await ServeAsync(replies, $"EPSV\r\n{command} 135\r\n", Passive(dataConnection));

        Assert.AreEqual(Greeting + PassiveReply + "150 Opening data connection for 135\r\n" + finalReply + "\r\n", written);
        Assert.AreEqual(kept, Latin1(replies.UploadedBytes));
    }

    [TestMethod]
    public async Task Upload_DataConnectionFails_Answers426AndResetsIt()
    {
        var replies = Replies([]);
        var log = new RecordingExchangeLog();
        var dataConnection = new ReadFailingConnection(Ascii("part"));

        var (written, _) = await ServeAsync(replies, "EPSV\r\nSTOR 135\r\n", Passive(dataConnection), log);

        Assert.EndsWith("150 Opening data connection for 135\r\n426 Connection closed; transfer aborted\r\n", written);
        Assert.AreEqual("part", Latin1(replies.UploadedBytes));
        Assert.IsTrue(dataConnection.Aborted);
        Assert.Contains("before the whole upload arrived", string.Join('\n', log.Notes));
    }

    [TestMethod]
    public async Task Delay_HoldsTheNamedCommandsAnswerUntilTheSecondsHavePassed()
    {
        var clock = new ManualTimeProvider();
        var connection = new InMemoryConnection(Ascii("PWD\r\nCWD a\r\n"));
        var serving = StartServing(Replies(["DELAY CWD 60"]), connection, clock);

        await WaitForTimerAsync(clock, serving);
        clock.Advance(TimeSpan.FromSeconds(59));
        await Task.Yield();

        Assert.IsFalse(serving.IsCompleted);
        Assert.IsFalse(Latin1(connection.WrittenBytes).Contains("250", StringComparison.Ordinal));

        clock.Advance(TimeSpan.FromSeconds(1));
        await serving;

        Assert.AreEqual(Greeting + "257 \"/\" is the current directory\r\n250 Directory changed\r\n", Latin1(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task Slowdown_WritesAControlReplyOneBytePerTenMilliseconds()
    {
        const string reply = "257 \"/\" is the current directory\r\n";
        var clock = new ManualTimeProvider();
        var connection = new InMemoryConnection(Ascii("PWD\r\n"));
        var serving = StartServing(Replies(["SLOWDOWN"]), connection, clock);

        for (var written = 1; written <= reply.Length; written++)
        {
            await WaitForTimerAsync(clock, serving);
            Assert.AreEqual(Greeting + reply[..written], Latin1(connection.WrittenBytes));
            clock.Advance(TimeSpan.FromMilliseconds(10));
        }

        await serving;
        Assert.AreEqual(Greeting + reply, Latin1(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task SlowdownData_WritesDataBytesOnePerTenMillisecondsAndLeavesTheControlReplyWhole()
    {
        var clock = new ManualTimeProvider();
        var dataConnection = new InMemoryConnection([]);
        var connection = new InMemoryConnection(Ascii("EPSV\r\nRETR 135\r\n"));
        var serving = StartServing(Replies(["SLOWDOWNDATA"], ("data", Data)), connection, clock, Passive(dataConnection));

        for (var written = 1; written <= Data.Length; written++)
        {
            await WaitForTimerAsync(clock, serving);
            Assert.AreEqual(Data[..written], Latin1(dataConnection.WrittenBytes));
            clock.Advance(TimeSpan.FromMilliseconds(10));
        }

        await serving;
        Assert.AreEqual(Data, Latin1(dataConnection.WrittenBytes));
        Assert.AreEqual(Greeting + PassiveReply + $"150 Opening data connection for 135 ({Data.Length} bytes)\r\n" + TransferComplete, Latin1(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task Slowdown_AScriptedReply_IsAlsoWrittenOneBytePerTenMilliseconds()
    {
        var clock = new ManualTimeProvider();
        var connection = new InMemoryConnection(Ascii("PWD\r\n"));
        var serving = StartServing(Replies(["SLOWDOWN", "REPLY PWD 257 x"]), connection, clock);

        await WaitForTimerAsync(clock, serving);
        Assert.AreEqual(Greeting + "2", Latin1(connection.WrittenBytes));
        while (!serving.IsCompleted)
        {
            clock.Advance(TimeSpan.FromMilliseconds(10));
            await Task.Yield();
        }

        Assert.AreEqual(Greeting + "257 x\r\n", Latin1(connection.WrittenBytes));
    }

    [TestMethod]
    [DataRow("NODATACONN425", "425 Can't open data connection\r\n", DisplayName = "425")]
    [DataRow("NODATACONN421", "421 Connection timed out\r\n", DisplayName = "421")]
    [DataRow("NODATACONN150", "", DisplayName = "150 only")]
    public async Task NoDataConnection_ARetrIsAnsweredOnTheControlConnectionAlone(string word, string secondReply)
    {
        var dataConnection = new InMemoryConnection([]);
        var connection = new InMemoryConnection(Ascii("EPSV\r\nRETR 135\r\nQUIT\r\n"));
        var serving = StartServing(Replies([word], ("data", Data)), connection, new ManualTimeProvider(), Passive(dataConnection));

        await serving;

        Assert.AreEqual(Greeting + PassiveReply + "150 Opening data connection\r\n" + secondReply + "221 Goodbye\r\n", Latin1(connection.WrittenBytes));
        Assert.IsEmpty(dataConnection.WrittenBytes);
    }

    [TestMethod]
    public async Task NoDataConnection_AlsoAppliesToAListing()
    {
        var connection = new InMemoryConnection(Ascii("EPSV\r\nNLST\r\n"));

        await StartServing(Replies(["NODATACONN425"]), connection, new ManualTimeProvider(), Passive(new InMemoryConnection([])));

        Assert.AreEqual(Greeting + PassiveReply + "150 Opening data connection\r\n425 Can't open data connection\r\n", Latin1(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task PassiveBadIp_PasvNamesOneTwoThreeFourAndTheRealPort()
    {
        var connection = new InMemoryConnection(Ascii("PASV\r\nRETR 270\r\n"));
        var dataConnection = new InMemoryConnection([]);

        await StartServing(Replies(["PASVBADIP"], ("data", Data)), connection, new ManualTimeProvider(), Passive(dataConnection));

        Assert.AreEqual(
            Greeting + "227 Entering Passive Mode (1,2,3,4,195,180)\r\n" + $"150 Opening data connection for 270 ({Data.Length} bytes)\r\n" + TransferComplete,
            Latin1(connection.WrittenBytes));
        Assert.AreEqual(Data, Latin1(dataConnection.WrittenBytes));
    }

    [TestMethod]
    public async Task RetrWeirdo_SendsTheFirstRetrsRepliesInOneWriteAndNoLaterTransferComplete()
    {
        var connection = new InMemoryConnection(Ascii("EPSV\r\nRETR 126\r\nEPSV\r\nRETR 126\r\n"));
        var first = new InMemoryConnection([]);
        var second = new InMemoryConnection([]);
        var opener = new InMemoryDataConnections().ScriptPassiveListener(PassiveEndPoint, first).ScriptPassiveListener(PassiveEndPoint, second);

        await StartServing(Replies(["Testnum 126", "RETRWEIRDO"], ("data", Data)), connection, new ManualTimeProvider(), opener);

        Assert.AreEqual(
            Greeting + PassiveReply + $"150 Binary data connection for 126 () ({Data.Length} bytes).\r\n226 File transfer complete\r\n"
            + PassiveReply + $"150 Opening data connection for 126 ({Data.Length} bytes)\r\n" + TransferComplete,
            Latin1(connection.WrittenBytes));
        Assert.AreEqual(Data, Latin1(first.WrittenBytes));
        Assert.AreEqual(Data, Latin1(second.WrittenBytes));
    }

    // Upstream case 505: RNFR and RNTO succeed although the case holds no such file.
    [TestMethod]
    public async Task RenameCommands_WithNoSuchFile_SucceedAsUpstreamsTestServerAnswersThem()
    {
        var (written, _) = await ServeAsync(Replies([]), "RNFR 505\r\nRNTO 505-forreal\r\nRNFR\r\nRNTO\r\n");

        Assert.AreEqual(
            Greeting + "350 Ready for RNTO\r\n250 Renamed\r\n501 Syntax error in arguments\r\n501 Syntax error in arguments\r\n",
            written);
    }

    // Upstream case 1599: its netrc file gives an empty user name, and upstream's test server takes any USER.
    [TestMethod]
    [DataRow("USER \r\n", DisplayName = "USER with an empty name")]
    [DataRow("USER\r\n", DisplayName = "USER with no space")]
    public async Task UserWithoutAName_IsAskedForAPasswordAndLogsIn(string command)
    {
        var (written, _) = await ServeAsync(Replies([]), command + "PASS secret\r\n");

        Assert.AreEqual(Greeting + "331 Password required\r\n230 Welcome you silly person\r\n", written);
    }

    // Upstream case 766: its test server connects as soon as it is told where, so curl can refuse the
    // connection before it ever sends SIZE.
    [TestMethod]
    [DataRow("EPRT |1|127.0.0.1|50200|", "200 EPRT command successful")]
    [DataRow("PORT 127,0,0,1,195,200", "200 PORT command successful")]
    public async Task ActiveCommand_DialsAtOnce_BeforeAnyTransferCommand(string command, string reply)
    {
        var dataConnections = new InMemoryDataConnections().ScriptActiveConnection(new InMemoryConnection([]));

        var (written, _) = await ServeAsync(Replies([]), command + "\r\n", dataConnections);

        Assert.AreEqual(Greeting + reply + "\r\n", written);
        Assert.ContainsSingle(dataConnections.ActiveRequests);
    }

    [TestMethod]
    public async Task ActiveCommand_ThenRetr_SendsTheFileOnTheConnectionAlreadyDialled()
    {
        var dataConnection = new InMemoryConnection([]);
        var dataConnections = new InMemoryDataConnections().ScriptActiveConnection(dataConnection);

        var (written, _) = await ServeAsync(Replies([], ("data", Data)), "PORT 127,0,0,1,195,200\r\nRETR 135\r\n", dataConnections);

        StringAssert.EndsWith(written, TransferComplete);
        Assert.ContainsSingle(dataConnections.ActiveRequests);
        Assert.AreEqual(Data, Latin1(dataConnection.WrittenBytes));
    }

    [TestMethod]
    public async Task ActiveCommand_ASecondTime_DialsTheNewTargetAndSendsOnIt()
    {
        var first = new InMemoryConnection([]);
        var second = new InMemoryConnection([]);
        var dataConnections = new InMemoryDataConnections().ScriptActiveConnection(first).ScriptActiveConnection(second);

        await ServeAsync(
            Replies([], ("data", Data)), "PORT 127,0,0,1,195,200\r\nPORT 127,0,0,1,195,201\r\nRETR 135\r\n", dataConnections);

        Assert.AreEqual(2, dataConnections.ActiveRequests.Count);
        Assert.AreEqual(string.Empty, Latin1(first.WrittenBytes));
        Assert.AreEqual(Data, Latin1(second.WrittenBytes));
    }

    [TestMethod]
    public async Task ActiveCommand_WhoseEarlyDialFails_IsStillAnswered200AndTheTransferDialsAgain()
    {
        var dataConnection = new InMemoryConnection([]);
        var dataConnections = new InMemoryDataConnections()
            .ScriptActiveFailure(DataConnectionFailure.Unreachable)
            .ScriptActiveConnection(dataConnection);

        var (written, _) = await ServeAsync(Replies([], ("data", Data)), "PORT 127,0,0,1,195,200\r\nRETR 135\r\n", dataConnections);

        StringAssert.StartsWith(written, Greeting + "200 PORT command successful\r\n150 ");
        Assert.AreEqual(Data, Latin1(dataConnection.WrittenBytes));
    }

    [TestMethod]
    public async Task ActiveCommand_WithNoDataConnectionScripted_DialsNothing()
    {
        var dataConnections = new InMemoryDataConnections();

        await ServeAsync(Replies(["NODATACONN425"]), "PORT 127,0,0,1,195,200\r\n", dataConnections);

        Assert.IsEmpty(dataConnections.ActiveRequests);
    }

    [TestMethod]
    public void Schemes_AreFtpAndFtps()
    {
        var server = new FtpUpstreamTestCaseServer(Replies([]), new AnonymousAuthenticationPolicy());

        CollectionAssert.AreEqual(new[] { "ftp", "ftps" }, server.Schemes.ToArray());
    }

    [TestMethod]
    public async Task NullArguments_Throw()
    {
        var replies = Replies([]);
        var server = new FtpUpstreamTestCaseServer(replies, new AnonymousAuthenticationPolicy());

        Assert.ThrowsExactly<ArgumentNullException>(() => new FtpUpstreamTestCaseServer(null!, new AnonymousAuthenticationPolicy()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new FtpUpstreamTestCaseServer(replies, null!));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(
            () => server.ServeAsync(null!, Context(new ManualTimeProvider(), TestContext.CancellationToken)));
    }

    private static FtpUpstreamTestCaseReplies Replies(string[] serverCommands, params (string Name, string Text)[] parts) =>
        new(parts.ToDictionary(part => part.Name, part => Encoding.Latin1.GetBytes(part.Text)), serverCommands);

    private static InMemoryDataConnections Passive(IConnection dataConnection) =>
        new InMemoryDataConnections().ScriptPassiveListener(PassiveEndPoint, dataConnection);

    // The shipped server dials only for a transfer; only the upstream test case server dials at EPRT or PORT.
    [TestMethod]
    public async Task ShippedServer_ActiveCommandWithNoTransfer_DialsNothing()
    {
        var dataConnections = new InMemoryDataConnections().ScriptActiveConnection(new InMemoryConnection([]));

        await ServeLoggedInAsync("PORT 127,0,0,1,195,200\r\n", TestContext.CancellationToken, dataConnections);

        Assert.IsEmpty(dataConnections.ActiveRequests);
    }

    private static string Latin1(byte[] bytes) => Encoding.Latin1.GetString(bytes);

    // No head timeout, so the only timers on the clock are the ones the paced writes wait on.
    private Task StartServing(
        FtpUpstreamTestCaseReplies replies, InMemoryConnection connection, ManualTimeProvider clock, IDataConnectionOpener? dataConnections = null)
    {
        var context = Context(clock, TestContext.CancellationToken, new ExchangeLimits(Timeout.InfiniteTimeSpan, 102400, 8192, 1048576, 104857600), dataConnections: dataConnections);

        return Task.Run(() => new FtpUpstreamTestCaseServer(replies, new AnonymousAuthenticationPolicy()).ServeAsync(connection, context), TestContext.CancellationToken);
    }

    private static async Task WaitForTimerAsync(ManualTimeProvider clock, Task serving)
    {
        while (clock.PendingTimerCount == 0 && !serving.IsCompleted)
        {
            await Task.Yield();
        }

        Assert.IsFalse(serving.IsCompleted, "The server finished without waiting on the clock.");
    }

    private async Task<(string Written, InMemoryConnection Connection)> ServeAsync(
        FtpUpstreamTestCaseReplies replies, string commands, IDataConnectionOpener? dataConnections = null, IExchangeLog? log = null)
    {
        var connection = new InMemoryConnection(Ascii(commands));
        var context = Context(new ManualTimeProvider(), TestContext.CancellationToken, log: log, dataConnections: dataConnections);

        await new FtpUpstreamTestCaseServer(replies, new AnonymousAuthenticationPolicy()).ServeAsync(connection, context);

        return (Latin1(connection.WrittenBytes), connection);
    }
}
