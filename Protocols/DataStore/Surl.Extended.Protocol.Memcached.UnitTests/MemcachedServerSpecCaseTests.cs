using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>The cases of the shared specification (Memcached.md version 4), byte for byte.</summary>
[TestClass]
public sealed class MemcachedServerSpecCaseTests
{
    private const string Login = "set auth 0 0 12\r\nalice s3cret\r\n";

    private static readonly (string Request, string Reply)[] OrderedCases =
    [
        ("set greeting 0 0 5\r\nhello\r\n", "STORED\r\n"),
        ("get greeting\r\n", "VALUE greeting 0 5\r\nhello\r\nEND\r\n"),
        ("get missing\r\n", "END\r\n"),
        ("add greeting 0 0 5\r\nagain\r\n", "NOT_STORED\r\n"),
        ("set café 7 60 0\r\n\r\n", "STORED\r\n"),
        ("get café\r\n", "VALUE café 7 0\r\n\r\nEND\r\n"),
        ("append greeting 0 0 4\r\n\nEND\r\n", "STORED\r\n"),
        ("get greeting\r\n", "VALUE greeting 0 9\r\nhello\nEND\r\nEND\r\n"),
        ("set visits 0 0 1\r\n9\r\n", "STORED\r\n"),
        ("incr visits 1\r\n", "10\r\n"),
        ("decr visits 50\r\n", "0\r\n"),
        ("incr greeting 1\r\n", "CLIENT_ERROR cannot increment or decrement non-numeric value\r\n"),
        ("touch greeting -1\r\n", "TOUCHED\r\n"),
        ("get greeting\r\n", "END\r\n"),
        ("delete visits\r\n", "DELETED\r\n"),
        ("delete visits\r\n", "NOT_FOUND\r\n"),
        ("flush_all\r\n", "OK\r\n"),
    ];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task M1ToM17_InOrderOnOneEmptyCache_AreAnsweredByteForByte()
    {
        var server = new MemcachedTestServer();

        for (var index = 0; index < OrderedCases.Length; index++)
        {
            var written = await server.SendAsync(OrderedCases[index].Request, TestContext.CancellationToken);

            Assert.AreEqual(OrderedCases[index].Reply, written, $"M{index + 1}");
        }

        Assert.AreEqual(0, server.Items.ItemCount);
    }

    [TestMethod]
    public async Task M1ToM17_SentTogetherOnOneConnection_AreAnsweredInOrder()
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync(string.Concat(OrderedCases.Select(c => c.Request)), TestContext.CancellationToken);

        Assert.AreEqual(string.Concat(OrderedCases.Select(c => c.Reply)), written);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task L1_VersionThenLoginThenCommand_IsUnauthenticatedThenStored(bool overTls)
    {
        var server = new MemcachedTestServer(anonymous: false, plaintext: !overTls);

        var written = await server.SendAsync(
            "version\r\n" + Login + "set greeting 0 0 5\r\nhello\r\nget greeting\r\n",
            TestContext.CancellationToken,
            overTls ? InMemoryConnection.DefaultUpgradeTlsSession : null);

        Assert.AreEqual("CLIENT_ERROR unauthenticated\r\nSTORED\r\nSTORED\r\nVALUE greeting 0 5\r\nhello\r\nEND\r\n", written);
        Assert.IsNull(server.Items.Get("auth"u8));
    }

    [TestMethod]
    public async Task L2_WrongPassword_IsAnAuthenticationFailureAndTheConnectionMayTryAgain()
    {
        var server = new MemcachedTestServer(anonymous: false);

        var written = await server.SendAsync(
            "version\r\nset auth 0 0 11\r\nalice wrong\r\n" + Login + "version\r\n", TestContext.CancellationToken);

        Assert.AreEqual(
            "CLIENT_ERROR unauthenticated\r\nCLIENT_ERROR authentication failure\r\nSTORED\r\nVERSION 1.6.39\r\n", written);
        Assert.AreEqual(0, server.Items.ItemCount);
    }

    [TestMethod]
    public async Task L3_CommandWithNoLogin_IsUnauthenticated()
    {
        var server = new MemcachedTestServer(anonymous: false);

        Assert.AreEqual("CLIENT_ERROR unauthenticated\r\n", await server.SendAsync("get greeting\r\n", TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task L4_NoLoginNeeded_VersionIsAnsweredAndTheCommandRuns()
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync("version\r\nget greeting\r\n", TestContext.CancellationToken);

        Assert.AreEqual("VERSION 1.6.39\r\nEND\r\n", written);
    }

    [TestMethod]
    public async Task R1_GetOfThreeKeys_AnswersTheTwoStored()
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync(
            "set a 0 0 1\r\n1\r\nset c 0 0 1\r\n3\r\nget a b c\r\n", TestContext.CancellationToken);

        Assert.AreEqual("STORED\r\nSTORED\r\nVALUE a 0 1\r\n1\r\nVALUE c 0 1\r\n3\r\nEND\r\n", written);
    }

    [TestMethod]
    public async Task R2_NoReplyStorageAndGet_AnswersTheGetOnly()
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync("set greeting 0 0 5 noreply\r\nhello\r\nget greeting\r\n", TestContext.CancellationToken);

        Assert.AreEqual("VALUE greeting 0 5\r\nhello\r\nEND\r\n", written);
    }

    [TestMethod]
    public async Task R3AndR4_CasWithTheNumberGetsGave_StoresOnceAndAMissingKeyIsNotFound()
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync(
            "set k 0 0 1\r\na\r\ngets k\r\ncas k 0 0 1 1\r\nb\r\ncas k 0 0 1 1\r\nc\r\ncas none 0 0 1 1\r\nd\r\n",
            TestContext.CancellationToken);

        Assert.AreEqual("STORED\r\nVALUE k 0 1 1\r\na\r\nEND\r\nSTORED\r\nEXISTS\r\nNOT_FOUND\r\n", written);
    }

    [TestMethod]
    public async Task R5_KeyOf251Bytes_IsAnsweredAloneByABadCommandLine()
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync(
            $"set k 0 0 1\r\na\r\nget k {new string('k', 251)}\r\n", TestContext.CancellationToken);

        Assert.AreEqual("STORED\r\nCLIENT_ERROR bad command line format\r\n", written);
    }

    [TestMethod]
    public async Task R6_DataNotEndedByCrLf_IsABadDataChunkAndNothingIsStored()
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync("set greeting 0 0 5\r\nhelloXX", TestContext.CancellationToken);

        Assert.AreEqual("CLIENT_ERROR bad data chunk\r\n", written);
        Assert.AreEqual(0, server.Items.ItemCount);
    }

    [TestMethod]
    public async Task R7_UpperCaseName_IsAnErrorAndTheNextCommandIsAnswered()
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync("GET greeting\r\nget greeting\r\n", TestContext.CancellationToken);

        Assert.AreEqual("ERROR\r\nEND\r\n", written);
    }

    [TestMethod]
    public async Task R8_M1OneByteAtATime_IsStored()
    {
        var server = new MemcachedTestServer();
        var connection = new InMemoryConnection(
            Encoding.ASCII.GetBytes("set greeting 0 0 5\r\nhello\r\n").Select(b => (ReadOnlyMemory<byte>)new[] { b }));

        await server.Server.ServeAsync(connection, server.Context(TestContext.CancellationToken));

        Assert.AreEqual("STORED\r\n", MemcachedTestServer.Written(connection));
    }

    [TestMethod]
    public async Task R9_DataOfARefusedStorageLine_IsReadAsALine()
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync(
            $"set {new string('k', 251)} 0 0 5\r\nhello\r\n", TestContext.CancellationToken);

        Assert.AreEqual("CLIENT_ERROR bad command line format\r\nERROR\r\n", written);
    }

    [TestMethod]
    public async Task R10_ShorterNumberAfterDecr_IsReadPaddedWithASpace()
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync(
            "set visits 0 0 1\r\n9\r\nincr visits 1\r\ndecr visits 50\r\nget visits\r\n", TestContext.CancellationToken);

        Assert.AreEqual("STORED\r\n10\r\n0\r\nVALUE visits 0 2\r\n0 \r\nEND\r\n", written);
    }

    [TestMethod]
    public async Task R11_AddBeforeLogin_IsUnauthenticatedForTheLineAndForItsData()
    {
        var server = new MemcachedTestServer(anonymous: false);

        var written = await server.SendAsync("add k 0 0 5\r\nhello\r\n", TestContext.CancellationToken);

        Assert.AreEqual("CLIENT_ERROR unauthenticated\r\nCLIENT_ERROR unauthenticated\r\n", written);
    }

    [TestMethod]
    public async Task R12_OneWordLoginData_IsABadAuthenticationToken()
    {
        var server = new MemcachedTestServer(anonymous: false);

        var written = await server.SendAsync("set k 0 0 5\r\nhello\r\n", TestContext.CancellationToken);

        Assert.AreEqual("CLIENT_ERROR bad authentication token format\r\n", written);
        Assert.IsEmpty(server.Policy.Logins);
    }

    [TestMethod]
    public async Task R13_ValueOf1048577Bytes_KeepsTheOldValueAfterReplaceAndRemovesItAfterSet()
    {
        var server = new MemcachedTestServer();
        var data = new string('x', 1048577) + "\r\n";

        var written = await server.SendAsync(
            $"set k 0 0 3\r\nold\r\nreplace k 0 0 1048577\r\n{data}get k\r\nset k 0 0 1048577\r\n{data}get k\r\n",
            TestContext.CancellationToken);

        Assert.AreEqual(
            "STORED\r\nSERVER_ERROR object too large for cache\r\nVALUE k 0 3\r\nold\r\nEND\r\n"
            + "SERVER_ERROR object too large for cache\r\nEND\r\n",
            written);
    }

    [TestMethod]
    [DataRow(false, true)]
    [DataRow(true, false)]
    public async Task R14_LoginUnderAuthWhereNoneIsNeeded_IsStoredNowhere(bool overTls, bool plaintext)
    {
        var server = new MemcachedTestServer(plaintext: plaintext);

        var written = await server.SendAsync(
            Login + "get auth\r\n", TestContext.CancellationToken, overTls ? InMemoryConnection.DefaultUpgradeTlsSession : null);

        Assert.AreEqual("STORED\r\nEND\r\n", written);
        Assert.AreEqual(0, server.Items.ItemCount);
        Assert.IsEmpty(server.Policy.Logins);
    }

    [TestMethod]
    public async Task R15_RightPasswordInClearTextWhereNoneIsNeeded_IsRefusedAndStoredNowhere()
    {
        var server = new MemcachedTestServer(plaintext: false);

        var written = await server.SendAsync(Login + "get auth\r\n", TestContext.CancellationToken);

        Assert.AreEqual("CLIENT_ERROR authentication failure\r\nEND\r\n", written);
        Assert.AreEqual(0, server.Items.ItemCount);
    }

    [TestMethod]
    public async Task R16_AppendPastOneMebibyte_IsNotStoredAndTheValueStays()
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync(
            $"set k 0 0 1048576\r\n{new string('x', 1048576)}\r\nappend k 0 0 1\r\ny\r\n", TestContext.CancellationToken);

        Assert.AreEqual("STORED\r\nNOT_STORED\r\n", written);
        Assert.AreEqual(1048576, server.Items.Get("k"u8)!.Value.Length);
    }

    [TestMethod]
    public async Task R17_LoginWithMoreThanTwoWords_UsesTheFirstTwo()
    {
        var server = new MemcachedTestServer(anonymous: false);

        var written = await server.SendAsync("set auth 0 0 18\r\nalice s3cret extra\r\n", TestContext.CancellationToken);

        Assert.AreEqual("STORED\r\n", written);
    }

    [TestMethod]
    public async Task OptionalLoginWithMoreThanTwoWords_IsStoredNowhere()
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync("set auth 0 0 18\r\nalice s3cret extra\r\n", TestContext.CancellationToken);

        Assert.AreEqual("STORED\r\n", written);
        Assert.AreEqual(0, server.Items.ItemCount);
    }

    [TestMethod]
    public async Task R18_LoginBlockNotEndedByCrLf_IsABadCommandLineTermination()
    {
        var server = new MemcachedTestServer(anonymous: false);

        var written = await server.SendAsync("set auth 0 0 12\r\nalice s3cretXX", TestContext.CancellationToken);

        Assert.AreEqual("CLIENT_ERROR bad command line termination\r\n", written);
        Assert.IsEmpty(server.Policy.Logins);
    }

    [TestMethod]
    public async Task R19_HttpRequestLineWhereNoLoginIsNeeded_ClosesWithNoReply()
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync("POST / HTTP/1.1\r\nflush_all\r\n", TestContext.CancellationToken);

        Assert.AreEqual(string.Empty, written);
        Assert.Contains("An HTTP request line arrived; closed with no reply.", server.Log.Notes);
    }

    [TestMethod]
    public async Task R20_ExptimePast32Bits_CountsItsLow32BitsAsASignedNumber()
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync(
            "set greeting 0 0 5\r\nhello\r\ntouch greeting 4294967296\r\nget greeting\r\n"
            + "touch greeting 2147483648\r\nget greeting\r\n",
            TestContext.CancellationToken);

        Assert.AreEqual("STORED\r\nTOUCHED\r\nVALUE greeting 0 5\r\nhello\r\nEND\r\nTOUCHED\r\nEND\r\n", written);
    }

    [TestMethod]
    public async Task R21_ExptimePast64Bits_IsAnInvalidExptimeArgument()
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync("touch greeting 9223372036854775808\r\n", TestContext.CancellationToken);

        Assert.AreEqual("CLIENT_ERROR invalid exptime argument\r\n", written);
    }

    [TestMethod]
    public async Task R22_LineEndingLeftAfterABadDataChunk_IsAnEmptyLineAndAnError()
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync("set greeting 0 0 5\r\nhelloXX\r\n", TestContext.CancellationToken);

        Assert.AreEqual("CLIENT_ERROR bad data chunk\r\nERROR\r\n", written);
        Assert.AreEqual(0, server.Items.ItemCount);
    }
}
