using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>Commands, logins and limits beyond the specification's numbered cases (ADR-0234).</summary>
[TestClass]
public sealed class MemcachedServerTests
{
    private const string Login = "set auth 0 0 12\r\nalice s3cret\r\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Schemes_AreMemcachedAndMemcacheds() =>
        CollectionAssert.AreEqual(new[] { "memcached", "memcacheds" }, new MemcachedTestServer().Server.Schemes.ToArray());

    [TestMethod]
    public async Task Stats_GivesEveryLineInOrder()
    {
        var server = new MemcachedTestServer();
        server.Clock.Advance(TimeSpan.FromSeconds(5));

        var written = await server.SendAsync(
            "set a 0 0 2\r\nxy\r\nget a b\r\ngat 0 a\r\nstats\r\n", TestContext.CancellationToken);

        Assert.AreEqual(
            "STORED\r\nVALUE a 0 2\r\nxy\r\nEND\r\nVALUE a 0 2\r\nxy\r\nEND\r\n"
            + "STAT pid 1\r\nSTAT uptime 5\r\n"
            + $"STAT time {server.Clock.GetUtcNow().ToUnixTimeSeconds()}\r\n"
            + "STAT version 1.6.39\r\nSTAT curr_connections 1\r\nSTAT total_connections 1\r\n"
            + "STAT cmd_get 2\r\nSTAT cmd_set 1\r\nSTAT get_hits 1\r\nSTAT get_misses 1\r\n"
            + "STAT curr_items 1\r\nSTAT total_items 1\r\nSTAT bytes 3\r\nSTAT limit_maxbytes 67108864\r\nEND\r\n",
            written);
    }

    [TestMethod]
    public async Task StatsReset_ZeroesTheRunningTotals()
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync(
            "set a 0 0 1\r\nx\r\nappend a 0 0 1\r\ny\r\nget a b\r\nstats reset\r\nstats\r\n", TestContext.CancellationToken);

        StringAssert.Contains(written, "RESET\r\nSTAT pid 1\r\n");
        StringAssert.Contains(written, "STAT total_connections 0\r\nSTAT cmd_get 0\r\nSTAT cmd_set 0\r\nSTAT get_hits 0\r\nSTAT get_misses 0\r\n");
        StringAssert.Contains(written, "STAT curr_items 1\r\nSTAT total_items 0\r\nSTAT bytes 3\r\n");
    }

    [TestMethod]
    [DataRow("items", "END\r\n")]
    [DataRow("slabs", "END\r\n")]
    [DataRow("sizes", "END\r\n")]
    [DataRow("settings", "END\r\n")]
    [DataRow("conns", "END\r\n")]
    [DataRow("detail", "ERROR\r\n")]
    [DataRow("items slabs", "ERROR\r\n")]
    public async Task StatsWithAnArgument_AnswersAnEmptyReportOrAnError(string argument, string reply)
    {
        var server = new MemcachedTestServer();

        Assert.AreEqual(reply, await server.SendAsync($"stats {argument}\r\n", TestContext.CancellationToken));
    }

    [TestMethod]
    [DataRow("version\r\n", "VERSION 1.6.39\r\n")]
    [DataRow("verbosity 2\r\n", "OK\r\n")]
    [DataRow("verbosity 2 noreply\r\n", "")]
    [DataRow("mg k v\r\nversion\r\n", "ERROR\r\nVERSION 1.6.39\r\n")]
    [DataRow("\r\nversion\r\n", "ERROR\r\nVERSION 1.6.39\r\n")]
    [DataRow("quit\r\nversion\r\n", "")]
    [DataRow("replace k 0 0 1\r\nx\r\nprepend k 0 0 1\r\nx\r\n", "NOT_STORED\r\nNOT_STORED\r\n")]
    [DataRow("set k 0 0 1\r\nb\r\nprepend k 0 0 1\r\na\r\nreplace k 3 0 2\r\ncd\r\nget k\r\n", "STORED\r\nSTORED\r\nSTORED\r\nVALUE k 3 2\r\ncd\r\nEND\r\n")]
    [DataRow("set k 0 0 1\r\nb\r\ngats 0 k\r\ngat 0\r\n", "STORED\r\nVALUE k 0 1 1\r\nb\r\nEND\r\nEND\r\n")]
    [DataRow("touch k 1\r\nincr k 1\r\ndecr k 1\r\n", "NOT_FOUND\r\nNOT_FOUND\r\nNOT_FOUND\r\n")]
    public async Task Command_IsAnswered(string request, string reply)
    {
        var server = new MemcachedTestServer();

        Assert.AreEqual(reply, await server.SendAsync(request, TestContext.CancellationToken));
    }

    [TestMethod]
    [DataRow("set k x 0 1 noreply\r\nz\r\n", "ERROR\r\n")]
    [DataRow("set k 0 0 1 noreply\r\nzXX", "")]
    [DataRow("set k 0 0 6 noreply\r\nabcdef\r\n", "")]
    [DataRow("delete k 1 noreply\r\nincr k 1 noreply\r\nflush_all noreply\r\n", "")]
    public async Task NoReply_SilencesEveryReplyOfItsCommand(string request, string reply)
    {
        var server = new MemcachedTestServer(maxUploadBytes: 5);

        Assert.AreEqual(reply, await server.SendAsync(request, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task ValueTooLargeForMaxFilesize_IsRefusedAndTheConnectionReadsOn()
    {
        var server = new MemcachedTestServer(maxUploadBytes: 5);

        var written = await server.SendAsync("add k 0 0 6\r\nabcdef\r\nversion\r\nset k 0 0 6\r\nabc", TestContext.CancellationToken);

        Assert.AreEqual("SERVER_ERROR object too large for cache\r\nVERSION 1.6.39\r\nSERVER_ERROR object too large for cache\r\n", written);
    }

    [TestMethod]
    public async Task ValuePastTheBoundOnBytesHeld_IsOutOfMemory()
    {
        var server = new MemcachedTestServer();
        var value = new byte[1048576];

        for (var index = 0; index < 63; index++)
        {
            server.Items.Set(Encoding.ASCII.GetBytes($"k{index}"), 0, 0, value);
        }

        var written = await server.SendAsync(
            $"set big 0 0 1048576\r\n{new string('x', 1048576)}\r\n", TestContext.CancellationToken);

        Assert.AreEqual("SERVER_ERROR out of memory storing object\r\n", written);
    }

    [TestMethod]
    public async Task IncrToALongerNumberWhenTheCacheIsFull_IsOutOfMemoryAndTheNumberStays()
    {
        var server = new MemcachedTestServer();
        server.Items.Set("k"u8, 0, 0, "9"u8);

        for (var index = 0; index < 63; index++)
        {
            server.Items.Set(Encoding.ASCII.GetBytes($"k{index}"), 0, 0, new byte[1048576]);
        }

        server.Items.Set("f"u8, 0, 0, new byte[MemcachedItems.MaxByteCount - server.Items.ByteCount - 1]);

        var written = await server.SendAsync("incr k 1\r\nget k\r\n", TestContext.CancellationToken);

        Assert.AreEqual("SERVER_ERROR out of memory\r\nVALUE k 0 1\r\n9\r\nEND\r\n", written);
    }

    [TestMethod]
    [DataRow("set k 0 0 5\r\nab")]
    [DataRow("set k 0 0 5")]
    public async Task ConnectionEndingInsideACommand_IsAnsweredWithNothing(string request)
    {
        var server = new MemcachedTestServer();

        Assert.AreEqual(string.Empty, await server.SendAsync(request, TestContext.CancellationToken));
        Assert.AreEqual(0, server.Items.ItemCount);
    }

    [TestMethod]
    public async Task ConnectionEndingInsideALoginBlock_JudgesNoLogin()
    {
        var server = new MemcachedTestServer(anonymous: false);

        Assert.AreEqual(string.Empty, await server.SendAsync("set auth 0 0 12\r\nalice s3c", TestContext.CancellationToken));
        Assert.IsEmpty(server.Policy.Logins);
    }

    [TestMethod]
    [DataRow("\r\n")]
    [DataRow("quit\r\n")]
    [DataRow("set k 0 0\r\n")]
    [DataRow("set k 0 0 x\r\n")]
    [DataRow("add k 0 0 5 noreply\r\n")]
    [DataRow("GET / HTTP/1.1\r\n")]
    public async Task LineBeforeLoginThatIsNotALogin_IsUnauthenticated(string line)
    {
        var server = new MemcachedTestServer(anonymous: false);

        Assert.AreEqual("CLIENT_ERROR unauthenticated\r\n", await server.SendAsync(line, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task LoginWithNoReply_IsAnsweredAllTheSame()
    {
        var server = new MemcachedTestServer(anonymous: false);

        var written = await server.SendAsync("set x 9 9 12 noreply\r\nalice s3cret\r\n", TestContext.CancellationToken);

        Assert.AreEqual("STORED\r\n", written);
        Assert.AreEqual("memcached", server.Policy.Logins[0].Scheme);
        Assert.AreEqual(7, server.Policy.Logins[0].Exchange!.ExchangeId);
    }

    [TestMethod]
    public async Task RightPasswordInClearTextWhereALoginIsNeeded_IsRefused()
    {
        var server = new MemcachedTestServer(anonymous: false, plaintext: false);

        var written = await server.SendAsync(Login, TestContext.CancellationToken);

        Assert.AreEqual("CLIENT_ERROR authentication failure\r\n", written);
        Assert.Contains("A login was refused (RefusedPlaintext); answered CLIENT_ERROR authentication failure.", server.Log.Notes);
    }

    [TestMethod]
    public async Task LoginDeclaringOver16384Bytes_IsABadTokenAndCloses()
    {
        var server = new MemcachedTestServer(anonymous: false);
        var connection = MemcachedTestServer.Connection("set auth 0 0 16385\r\n" + Login);

        await server.Server.ServeAsync(connection, server.Context(TestContext.CancellationToken));

        Assert.AreEqual("CLIENT_ERROR bad authentication token format\r\n", MemcachedTestServer.Written(connection));
        Assert.IsTrue(connection.WritesCompleted);
    }

    [TestMethod]
    [DataRow("set auth 0 0 11\r\nalice wrong\r\n", true)]
    [DataRow("set auth 0 0 5\r\nalice\r\n", true)]
    [DataRow("set auth 0 0 12\r\nalice s3cret\r\n", false)]
    [DataRow("set other 0 0 12\r\nalice s3cret\r\n", true)]
    [DataRow("add auth 0 0 12\r\nalice s3cret\r\n", true)]
    public async Task SetThatIsNoRightLoginUnderAuth_IsAnOrdinaryOne(string request, bool hasAccounts)
    {
        var server = new MemcachedTestServer(accounts: hasAccounts);

        Assert.AreEqual("STORED\r\n", await server.SendAsync(request, TestContext.CancellationToken));
        Assert.AreEqual(1, server.Items.ItemCount);
    }

    [TestMethod]
    public async Task LoginUnderAuthAfterTheConnectionLoggedIn_IsStoredNowhereAndNotCounted()
    {
        var server = new MemcachedTestServer(anonymous: false);

        var written = await server.SendAsync(Login + Login + "stats\r\n", TestContext.CancellationToken);

        StringAssert.StartsWith(written, "STORED\r\nSTORED\r\nSTAT ");
        StringAssert.Contains(written, "STAT cmd_set 0\r\n");
        Assert.AreEqual(0, server.Items.ItemCount);
    }

    [TestMethod]
    public async Task LineWithNoEndPastMaxLine_ClosesWithNoBytes()
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync(new string('x', 8192), TestContext.CancellationToken);

        Assert.AreEqual(string.Empty, written);
        Assert.Contains("A line passed its bound (--max-line); closed with no reply.", server.Log.Notes);
    }

    [TestMethod]
    public async Task LongRetrievalLine_IsAllowedOnlyOnceNoLoginIsAwaited()
    {
        var keys = string.Concat(Enumerable.Repeat(" k", 5000));
        var anonymous = new MemcachedTestServer();
        var secured = new MemcachedTestServer(anonymous: false);

        Assert.AreEqual("END\r\n", await anonymous.SendAsync($"get{keys}\r\n", TestContext.CancellationToken));
        Assert.AreEqual(string.Empty, await secured.SendAsync($"get{keys}\r\n", TestContext.CancellationToken));
        Assert.AreEqual("STORED\r\nEND\r\n", await secured.SendAsync($"{Login}get{keys}\r\n", TestContext.CancellationToken));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("get")]
    [DataRow("set k 0 0 5\r\nab")]
    public async Task NoCompleteFirstCommandWithinTheHeadTimeout_ClosesWithNoBytes(string sent)
    {
        var server = new MemcachedTestServer();
        var connection = MemcachedTestServer.Connection(sent, peerHalfCloses: false);
        var serving = server.Server.ServeAsync(connection, server.Context(TestContext.CancellationToken));

        server.Clock.Advance(TimeSpan.FromSeconds(30));
        await serving;

        Assert.AreEqual(string.Empty, MemcachedTestServer.Written(connection));
        Assert.Contains("No complete command within the head timeout; closed with no reply.", server.Log.Notes);
    }

    [TestMethod]
    public async Task LaterCommand_HasTheHeadTimeoutFromItsFirstByte()
    {
        var server = new MemcachedTestServer();
        var connection = MemcachedTestServer.Connection("version\r\nget", peerHalfCloses: false);
        var serving = server.Server.ServeAsync(connection, server.Context(TestContext.CancellationToken));

        server.Clock.Advance(TimeSpan.FromSeconds(29));
        Assert.IsFalse(serving.IsCompleted);
        server.Clock.Advance(TimeSpan.FromSeconds(1));
        await serving;

        Assert.AreEqual("VERSION 1.6.39\r\n", MemcachedTestServer.Written(connection));
    }

    [TestMethod]
    public async Task IdleTimeout_EndsTheWaitForTheNextCommandWithNoMoreBytes()
    {
        var server = new MemcachedTestServer();
        var connection = MemcachedTestServer.Connection("version\r\n", peerHalfCloses: false);
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serving = server.Server.ServeAsync(connection, server.Context(exchange.Token));

        server.Clock.Advance(TimeSpan.FromHours(1));
        Assert.IsFalse(serving.IsCompleted, "Waiting for a command is the idle timeout's, not the head timeout's.");
        await exchange.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
        Assert.AreEqual("VERSION 1.6.39\r\n", MemcachedTestServer.Written(connection));
    }

    [TestMethod]
    public async Task ResetConnection_LeavesTheServerServing()
    {
        var server = new MemcachedTestServer();
        var broken = MemcachedTestServer.Connection("set k 0 0 5\r\n", peerHalfCloses: false);
        var serving = server.Server.ServeAsync(broken, server.Context(TestContext.CancellationToken));

        broken.Abort();
        await Assert.ThrowsAsync<IOException>(() => serving);
        var written = await server.SendAsync("stats\r\n", TestContext.CancellationToken);

        StringAssert.Contains(written, "STAT curr_connections 1\r\nSTAT total_connections 2\r\n");
    }

    [TestMethod]
    [DataRow("0", true)]
    [DataRow("4294967296", true)]
    [DataRow("4294967356", true)]
    [DataRow("2147483648", false)]
    [DataRow("-2147483649", true)]
    [DataRow("9223372036854775807", false)]
    [DataRow("-9223372036854775808", true)]
    public async Task SetWithAnExptimeOfUpTo64Bits_ExpiresByItsLow32Bits(string expTime, bool isThere)
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync($"set k 0 {expTime} 1\r\na\r\nget k\r\n", TestContext.CancellationToken);

        Assert.AreEqual(isThere ? "STORED\r\nVALUE k 0 1\r\na\r\nEND\r\n" : "STORED\r\nEND\r\n", written);
    }

    [TestMethod]
    [DataRow("4294967296", true)]
    [DataRow("2147483648", false)]
    [DataRow("9223372036854775807", false)]
    [DataRow("-9223372036854775808", true)]
    public async Task GatWithAnExptimeOfUpTo64Bits_AnswersTheValueAndExpiresItByItsLow32Bits(string expTime, bool isThereAfter)
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync($"set k 0 0 1\r\na\r\ngat {expTime} k\r\nget k\r\n", TestContext.CancellationToken);

        const string found = "VALUE k 0 1\r\na\r\nEND\r\n";
        Assert.AreEqual("STORED\r\n" + found + (isThereAfter ? found : "END\r\n"), written);
    }

    [TestMethod]
    [DataRow("4294967296")]
    [DataRow("2147483648")]
    [DataRow("9223372036854775807")]
    [DataRow("-9223372036854775808")]
    public async Task FlushAllWithADelayWhoseLow32BitsAreNotPositive_FlushesAtOnce(string delay)
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync($"set k 0 0 1\r\na\r\nflush_all {delay}\r\nget k\r\n", TestContext.CancellationToken);

        Assert.AreEqual("STORED\r\nOK\r\nEND\r\n", written);
    }

    [TestMethod]
    public async Task FlushAllWithADelayPast32Bits_FlushesAfterTheSecondsOfItsLow32Bits()
    {
        var server = new MemcachedTestServer();

        var before = await server.SendAsync("set k 0 0 1\r\na\r\nflush_all 4294967356\r\nget k\r\n", TestContext.CancellationToken);
        server.Clock.Advance(TimeSpan.FromSeconds(60));
        var after = await server.SendAsync("get k\r\n", TestContext.CancellationToken);

        Assert.AreEqual("STORED\r\nOK\r\nVALUE k 0 1\r\na\r\nEND\r\n", before);
        Assert.AreEqual("END\r\n", after);
    }

    [TestMethod]
    [DataRow("9223372036854775808")]
    [DataRow("-9223372036854775809")]
    public async Task ExptimePast64Bits_IsRefusedAndARefusedSetLeavesItsDataAsACommand(string expTime)
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync(
            $"set k 0 0 1\r\na\r\nset k 0 {expTime} 5\r\nhello\r\ngat {expTime} k\r\nflush_all {expTime}\r\nget k\r\n",
            TestContext.CancellationToken);

        Assert.AreEqual(
            "STORED\r\nCLIENT_ERROR bad command line format\r\nERROR\r\n"
            + "CLIENT_ERROR invalid exptime argument\r\nCLIENT_ERROR invalid exptime argument\r\n"
            + "VALUE k 0 1\r\na\r\nEND\r\n",
            written);
    }

    [TestMethod]
    [DataRow("4294967296", "0")]
    [DataRow("4294967303", "7")]
    [DataRow("18446744073709551615", "4294967295")]
    [DataRow("-0", "0")]
    [DataRow("-9223372036854775809", "4294967295")]
    [DataRow("-18446744073709551615", "1")]
    public async Task FlagsOfUpTo64Bits_AreReadBackAsTheirLow32Bits(string flags, string readBack)
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync($"set k {flags} 0 1\r\na\r\nget k\r\n", TestContext.CancellationToken);

        Assert.AreEqual($"STORED\r\nVALUE k {readBack} 1\r\na\r\nEND\r\n", written);
    }

    [TestMethod]
    [DataRow("18446744073709551616")]
    [DataRow("-18446744073709551616")]
    [DataRow("-1")]
    [DataRow("-9223372036854775808")]
    public async Task FlagsMemcachedRefuses_AreABadCommandLineAndTheDataIsReadAsACommand(string flags)
    {
        var server = new MemcachedTestServer();

        var written = await server.SendAsync($"set k {flags} 0 5\r\nhello\r\n", TestContext.CancellationToken);

        Assert.AreEqual("CLIENT_ERROR bad command line format\r\nERROR\r\n", written);
        Assert.AreEqual(0, server.Items.ItemCount);
    }
    [TestMethod]
    public async Task RefusedConnection_IsToldThereAreTooManyAndClosed()
    {
        var connection = MemcachedTestServer.Connection(string.Empty);

        await new MemcachedTestServer().Server.WriteRefusalAsync(connection, ConnectionRefusal.TooManyConnections, TestContext.CancellationToken);

        Assert.AreEqual("ERROR Too many open connections\r\n", MemcachedTestServer.Written(connection));
        Assert.IsTrue(connection.WritesCompleted);
    }
}
