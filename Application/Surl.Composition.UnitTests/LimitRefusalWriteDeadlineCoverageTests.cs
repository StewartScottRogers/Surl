using Surl.Composition;

namespace Surl.Composition.UnitTests;

/// <summary>
/// The check that spans every registered protocol server (NFR-017): each scheme of
/// <see cref="ProtocolServerRegistrations.Original"/> and <see cref="ExtendedProtocolServers.Registrations"/>
/// is in the table below with the test classes that bound its limit-refusal write by one second
/// (ADR-0006 section 5), or with the reason it has no write to bound, or with the task that adds its
/// check. A server added later has no row, so these tests fail until its author gives it one.
/// </summary>
[TestClass]
public sealed class LimitRefusalWriteDeadlineCoverageTests
{
    private const string Datagram = "its refusal is a datagram: nothing queues or waits on a write of the client's";

    /// <summary>Servers whose refusal write is bounded, with the test classes that stall the write and expect the one second.</summary>
    private static readonly (string[] Schemes, string[] TestClasses)[] Checked =
    [
        (["http", "https"], ["ServingEngineTests", "Http1AnswerWriteDeadlineTests", "Http2LimitCloseDeadlineTests"]),
        (["dict"], ["ServingEngineTests"]),
        (["ftp", "ftps"], ["ServingEngineTests", "FtpUploadTests"]),
        (["gopher", "gophers"], ["ServingEngineTests"]),
        (["imap", "imaps"], ["ServingEngineTests", "ImapLimitTests"]),
        (["ldap", "ldaps"], ["ServingEngineTests", "LdapProtocolServerLimitTests"]),
        (["mqtt", "mqtts"], ["ServingEngineTests"]),
        (["pop3", "pop3s"], ["ServingEngineTests", "Pop3LimitTests"]),
        (["rtsp"], ["ServingEngineTests", "Http1AnswerWriteDeadlineTests"]),
        (["smb", "smbs"], ["ServingEngineTests", "SmbLimitTests"]),
        (["smtp", "smtps"], ["ServingEngineTests", "SmtpLimitTests"]),
        (["scp", "sftp"], ["ServingEngineTests", "SshConnectionProtocolTests"]),
        (["socks4", "socks4a", "socks5", "socks5h"], ["ServingEngineTests", "SocksExchangeTests"]),
        (["telnet"], ["ServingEngineTests", "TelnetProtocolServerTests"]),
        (["ws", "wss"], ["ServingEngineTests", "WsMessageTooBigDeadlineTests", "WsClosingTests"]),
        (["amqp", "amqps"], ["Amqp0BrokerConnectionTests"]),
        (["amqp1", "amqp1s"], ["Amqp1ContainerConnectionTests"]),
        (["az", "abfs", "abfss"], ["AzureTooLargeWriteDeadlineTests"]),
        (["s3"], ["ServingEngineTests", "S3LimitRefusalDeadlineTests"]),
        (["dns"], ["DnsOverHttpsHandlerTests"]),
        (["gs"], ["GcsReplyTests"]),
        (["grpc", "grpcs"], ["GrpcLimitRefusalDeadlineTests"]),
        (["kafka", "kafkas"], ["KafkaLimitRefusalDeadlineTests"]),
        (["mcp", "mcps"], ["McpLimitRefusalDeadlineTests"]),
        (["memcached", "memcacheds"], ["MemcachedLimitRefusalDeadlineTests"]),
        (["mqtt5", "mqtt5s"], ["Mqtt5BrokerTests"]),
        (["mqtt5+ws"], ["Mqtt5WebSocketServerTests"]),
        (["nats", "natss"], ["NatsServerConnectionTests"]),
        (["oci"], ["OciSizeRefusalTests"]),
        (["redis", "rediss"], ["RedisServerTests"]),
        (["signalr", "signalrs"], ["SignalRHubSessionTests", "SignalRInvocationFaultsTests"]),
        (["socketio", "socketios"], ["SocketIoWebSocketTransportTests", "SocketIoSessionTests", "SocketIoPollingAnswererTests"]),
        (["stomp", "stomps"], ["StompServerConnectionTests"]),
        (["webtransport"], ["WebTransportSessionTests"]),
        (["xmpp", "xmpps"], ["XmppClosingDeadlineTests"]),
    ];

    /// <summary>Servers with no write to bound, each with why.</summary>
    private static readonly (string[] Schemes, string Reason)[] NothingToBound =
    [
        (["tftp"], Datagram),
        (["coap", "coaps"], Datagram),
        (["masque"], Datagram),
        (["wireguard"], Datagram),
        (["syslog", "syslogs"], "nothing is ever written to the sender, a limit's close included (ADR-0232 decision 4)"),
        (["mcp+stdio"], "it listens on standard input and output, not on a connection a peer can stall"),
    ];

    /// <summary>Servers with no check yet, each with the task that adds it. Remove a row when its task is done.</summary>
    private static readonly (string[] Schemes, string Task)[] KnownGaps =
    [
    ];

    private static IEnumerable<string> RegisteredSchemes =>
        ProtocolServerRegistrations.Original.Concat(ExtendedProtocolServers.Registrations)
            .SelectMany(registration => registration.Schemes)
            .Distinct(StringComparer.Ordinal);

    private static IEnumerable<string> TableSchemes =>
        Checked.SelectMany(row => row.Schemes)
            .Concat(NothingToBound.SelectMany(row => row.Schemes))
            .Concat(KnownGaps.SelectMany(row => row.Schemes));

    [TestMethod]
    public void EveryRegisteredScheme_IsCheckedHasNothingToBoundOrIsAKnownGap()
    {
        var table = TableSchemes.ToHashSet(StringComparer.Ordinal);

        var missing = RegisteredSchemes.Where(scheme => !table.Contains(scheme)).ToArray();

        Assert.IsEmpty(missing, "Registered with no limit-refusal write-deadline row (NFR-017): " + string.Join(", ", missing));
    }

    [TestMethod]
    public void EveryTableScheme_IsRegisteredAndInOneRowOnly()
    {
        var registered = RegisteredSchemes.ToHashSet(StringComparer.Ordinal);
        var all = TableSchemes.ToArray();

        Assert.IsEmpty(all.Where(scheme => !registered.Contains(scheme)).ToArray(), "A row names a scheme no server registers.");
        Assert.IsEmpty(all.GroupBy(scheme => scheme, StringComparer.Ordinal).Where(group => group.Count() > 1).Select(group => group.Key).ToArray(), "A scheme is in two rows.");
    }

    [TestMethod]
    public void EveryCheckedTestClass_ExistsInATestProject()
    {
        var sources = TestSourceFiles().Select(File.ReadAllText).ToArray();

        foreach (var name in Checked.SelectMany(row => row.TestClasses).Distinct(StringComparer.Ordinal))
        {
            var declaration = new System.Text.RegularExpressions.Regex(@"\bclass " + name + @"\b");
            Assert.IsTrue(sources.Any(declaration.IsMatch), $"No test class {name} exists in any .UnitTests project.");
        }
    }

    [TestMethod]
    public void TestSourceFiles_FolderWithItsOwnGit_IsSkipped()
    {
        var root = Directory.CreateTempSubdirectory("limit-refusal-nested-").FullName;
        try
        {
            var own = Directory.CreateDirectory(Path.Combine(root, "Category", "Own.UnitTests")).FullName;
            File.WriteAllText(Path.Combine(own, "OwnTests.cs"), "class OwnTests { }");
            var nested = Directory.CreateDirectory(Path.Combine(root, "Nested", "Worktree")).FullName;
            File.WriteAllText(Path.Combine(nested, ".git"), "gitdir: elsewhere");
            var copy = Directory.CreateDirectory(Path.Combine(nested, "Category", "Copy.UnitTests")).FullName;
            File.WriteAllText(Path.Combine(copy, "CopyTests.cs"), "class CopyTests { }");

            CollectionAssert.AreEqual(new[] { "OwnTests.cs" }, TestSourceFiles(root).Select(Path.GetFileName).ToArray());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    public void EveryKnownGap_NamesATaskOnTheBoard()
    {
        var tasks = Path.Combine(FindRepositoryRoot(), "Tasks");

        foreach (var (_, task) in KnownGaps)
        {
            Assert.IsTrue(
                Directory.EnumerateFiles(tasks, task + "-*.md", SearchOption.AllDirectories).Any(),
                $"{task} is not a task file under Tasks.");
        }
    }

    private static IEnumerable<string> TestSourceFiles() => TestSourceFiles(FindRepositoryRoot());

    private static IEnumerable<string> TestSourceFiles(string root) =>
        Directory.EnumerateDirectories(root, "*.UnitTests", SearchOption.AllDirectories)
            .Where(directory => !directory.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !directory.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !IsInsideNestedGitWorktree(root, directory))
            .SelectMany(directory => Directory.EnumerateFiles(directory, "*.cs", SearchOption.TopDirectoryOnly));

    // BL-2853's rule: skip any folder below the repository root that has a .git (file or folder) of its own,
    // so a lane's worktree copy or any other nested checkout is never read as part of this one.
    private static bool IsInsideNestedGitWorktree(string root, string directory)
    {
        var current = new DirectoryInfo(directory);
        var rootFullName = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        while (current is not null && !string.Equals(current.FullName.TrimEnd(Path.DirectorySeparatorChar), rootFullName, StringComparison.Ordinal))
        {
            var gitPath = Path.Combine(current.FullName, ".git");
            if (File.Exists(gitPath) || Directory.Exists(gitPath))
            {
                return true;
            }

            current = current.Parent;
        }

        return false;
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Surl.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Surl.slnx was not found above the test output directory.");
    }
}
