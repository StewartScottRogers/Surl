using System.Text.RegularExpressions;
using Surl.Composition;

namespace Surl.Composition.UnitTests;

/// <summary>
/// The check that spans every registered protocol server (NFR-019, ADR-0207 layer 2): each scheme of
/// <see cref="ProtocolServerRegistrations.Original"/> and <see cref="ExtendedProtocolServers.Registrations"/>
/// is in the tables below with the test projects whose <c>PeerDisclosureTests</c> class plants a path, a user
/// name, an exception message and a version string behind its failure paths and proves none reaches the peer,
/// or with the reason it has no peer to tell, or with the task that adds its check. A server added later has no
/// row, so these tests fail until its author gives it one. A class is found by project and name together
/// (ADR-0207 amendment 3), so deleting it from one project fails even while another project still has one.
/// </summary>
[TestClass]
public sealed class PeerDisclosureCoverageTests
{
    private const string PlantedValuesClass = "PlantedPeerSecrets";

    private const string DisclosureTestClass = "PeerDisclosureTests";

    /// <summary>Servers proven to tell a peer none of the planted values, with the test projects whose <c>PeerDisclosureTests</c> class proves it.</summary>
    private static readonly (string[] Schemes, string[] TestProjects)[] Checked =
    [
        (["http", "https", "ws", "wss", "rtsp"], ["Surl.Protocol.Http.UnitTests", "Surl.Protocol.HttpProxy.UnitTests", "Surl.Protocol.Ws.UnitTests", "Surl.Protocol.Rtsp.UnitTests"]),
        (["amqp", "amqps", "amqp1", "amqp1s", "kafka", "kafkas", "mqtt5", "mqtt5s", "mqtt5+ws", "nats", "natss", "stomp", "stomps", "xmpp", "xmpps", "redis", "rediss"],
            ["Surl.Extended.Protocol.Amqp0.UnitTests", "Surl.Extended.Protocol.Amqp1.UnitTests", "Surl.Extended.Protocol.Kafka.UnitTests", "Surl.Extended.Protocol.Mqtt5.UnitTests", "Surl.Extended.Protocol.Nats.UnitTests", "Surl.Extended.Protocol.Stomp.UnitTests", "Surl.Extended.Protocol.Xmpp.UnitTests", "Surl.Extended.Protocol.Redis.UnitTests"]),
        (["s3", "az", "abfs", "abfss", "gs", "oci", "dns"],
            ["Surl.Extended.Protocol.S3.UnitTests", "Surl.Extended.Protocol.AzureStorage.UnitTests", "Surl.Extended.Protocol.GoogleCloudStorage.UnitTests", "Surl.Extended.Protocol.OciRegistry.UnitTests", "Surl.Extended.Protocol.DnsQuery.UnitTests"]),
        (["ldap", "ldaps"], ["Surl.Protocol.Ldap.UnitTests"]),
        (["mqtt", "mqtts"], ["Surl.Protocol.Mqtt.UnitTests"]),
        (["socks4", "socks4a", "socks5", "socks5h"], ["Surl.Protocol.Socks.UnitTests"]),
        (["telnet"], ["Surl.Protocol.Telnet.UnitTests"]),
        (["ftp", "ftps"], ["Surl.Protocol.Ftp.UnitTests"]),
        (["smtp", "smtps"], ["Surl.Protocol.Smtp.UnitTests"]),
        (["imap", "imaps"], ["Surl.Protocol.Imap.UnitTests"]),
        (["pop3", "pop3s"], ["Surl.Protocol.Pop3.UnitTests"]),
        (["dict"], ["Surl.Protocol.Dict.UnitTests"]),
        (["gopher", "gophers"], ["Surl.Protocol.Gopher.UnitTests"]),
        (["tftp"], ["Surl.Protocol.Tftp.UnitTests"]),
        (["smb", "smbs"], ["Surl.Protocol.Smb.UnitTests"]),
        (["scp", "sftp"], ["Surl.Protocol.Ssh.UnitTests"]),
        (["grpc", "grpcs"], ["Surl.Extended.Protocol.Grpc.UnitTests"]),
        (["signalr", "signalrs"], ["Surl.Extended.Protocol.SignalR.UnitTests"]),
        (["socketio", "socketios"], ["Surl.Extended.Protocol.SocketIo.UnitTests"]),
        (["mcp", "mcps"], ["Surl.Extended.Protocol.McpServer.UnitTests"]),
        (["webtransport"], ["Surl.Extended.Protocol.WebTransport.UnitTests"]),
        (["coap", "coaps"], ["Surl.Extended.Protocol.Coap.UnitTests"]),
        (["masque"], ["Surl.Extended.Protocol.Masque.UnitTests"]),
        (["wireguard"], ["Surl.Extended.Protocol.WireGuard.UnitTests"]),
        (["syslog", "syslogs"], ["Surl.Extended.Protocol.Syslog.UnitTests"]),
        (["memcached", "memcacheds"], ["Surl.Extended.Protocol.Memcached.UnitTests"]),
    ];

    /// <summary>Servers with no peer to tell anything to, each with why.</summary>
    private static readonly (string[] Schemes, string Reason)[] NothingToSend =
    [
        (["mcp+stdio"], "it speaks on standard input and output to the agent that started it, not to a peer"),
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
            .Concat(NothingToSend.SelectMany(row => row.Schemes))
            .Concat(KnownGaps.SelectMany(row => row.Schemes));

    [TestMethod]
    public void EveryRegisteredScheme_IsCheckedHasNothingToSendOrIsAKnownGap()
    {
        var table = TableSchemes.ToHashSet(StringComparer.Ordinal);

        var missing = RegisteredSchemes.Where(scheme => !table.Contains(scheme)).ToArray();

        Assert.IsEmpty(missing, "Registered with no peer-disclosure row (NFR-019): " + string.Join(", ", missing));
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
    public void EveryCheckedTestProject_DeclaresTheDisclosureTestClass()
    {
        var problems = ProjectsWithoutTheDisclosureClass(FindRepositoryRoot(), CheckedTestProjects());

        Assert.IsEmpty(problems, "Named in Checked but without a " + DisclosureTestClass + " class: " + string.Join(", ", problems));
    }

    [TestMethod]
    public void EveryCheckedTestProject_MentionsThePlantedValues()
    {
        var problems = ProjectsWhoseClassIgnoresThePlantedValues(FindRepositoryRoot(), CheckedTestProjects());

        Assert.IsEmpty(problems, $"Named in Checked but its {DisclosureTestClass} source does not mention {PlantedValuesClass}: " + string.Join(", ", problems));
    }

    [TestMethod]
    public void EveryDisclosureTestClassInTheRepository_IsNamedInChecked()
    {
        var named = CheckedTestProjects().ToHashSet(StringComparer.Ordinal);

        var unnamed = ProjectsDeclaringTheDisclosureClass(FindRepositoryRoot()).Where(project => !named.Contains(project)).ToArray();

        Assert.IsEmpty(unnamed, "Declares " + DisclosureTestClass + " but is in no Checked row: " + string.Join(", ", unnamed));
    }

    [TestMethod]
    public void ProjectsWithoutTheDisclosureClass_NamesAProjectThatLostItsClassWhileAnotherKeepsOne()
    {
        var root = Directory.CreateTempSubdirectory("peer-disclosure-coverage-").FullName;
        try
        {
            WriteTestProject(root, "Kept.UnitTests", "public sealed class PeerDisclosureTests { PlantedPeerSecrets x; }");
            WriteTestProject(root, "Lost.UnitTests", "public sealed class SomethingElseTests { }");
            WriteTestProject(root, "Silent.UnitTests", "public sealed class PeerDisclosureTests { }");

            CollectionAssert.AreEqual(
                new[] { "Lost.UnitTests", "Missing.UnitTests" },
                ProjectsWithoutTheDisclosureClass(root, ["Kept.UnitTests", "Lost.UnitTests", "Missing.UnitTests", "Silent.UnitTests"]));
            CollectionAssert.AreEqual(
                new[] { "Lost.UnitTests", "Missing.UnitTests", "Silent.UnitTests" },
                ProjectsWhoseClassIgnoresThePlantedValues(root, ["Kept.UnitTests", "Lost.UnitTests", "Missing.UnitTests", "Silent.UnitTests"]));
            CollectionAssert.AreEqual(new[] { "Kept.UnitTests", "Silent.UnitTests" }, ProjectsDeclaringTheDisclosureClass(root).ToArray());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    public void TestProjectDirectories_FolderWithItsOwnGit_IsSkipped()
    {
        var root = Directory.CreateTempSubdirectory("peer-disclosure-nested-").FullName;
        try
        {
            WriteTestProject(root, "Own.UnitTests", "public sealed class PeerDisclosureTests { }");
            var nested = Directory.CreateDirectory(Path.Combine(root, "Nested", "Worktree")).FullName;
            File.WriteAllText(Path.Combine(nested, ".git"), "gitdir: elsewhere");
            Directory.CreateDirectory(Path.Combine(nested, "Category", "Copy.UnitTests"));

            CollectionAssert.AreEqual(new[] { "Own.UnitTests" }, ProjectsDeclaringTheDisclosureClass(root).ToArray());
            CollectionAssert.AreEqual(new[] { "Own.UnitTests" }, TestProjectDirectories(root).Select(Path.GetFileName).ToArray());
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

    private static void WriteTestProject(string root, string project, string source)
    {
        var directory = Directory.CreateDirectory(Path.Combine(root, "Category", project)).FullName;
        File.WriteAllText(Path.Combine(directory, "PeerDisclosureTests.cs"), source);
    }

    private static string[] CheckedTestProjects() =>
        Checked.SelectMany(row => row.TestProjects).Distinct(StringComparer.Ordinal).ToArray();

    private static string[] ProjectsWithoutTheDisclosureClass(string root, IEnumerable<string> projects) =>
        projects.Where(project => !DisclosureSources(root, project).Any()).Order(StringComparer.Ordinal).ToArray();

    private static string[] ProjectsWhoseClassIgnoresThePlantedValues(string root, IEnumerable<string> projects) =>
        projects
            .Where(project => !DisclosureSources(root, project).Any(source => source.Contains(PlantedValuesClass, StringComparison.Ordinal)))
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static IEnumerable<string> ProjectsDeclaringTheDisclosureClass(string root) =>
        TestProjectDirectories(root)
            .Where(directory => DisclosureSourcesIn(directory).Any())
            .Select(directory => Path.GetFileName(directory))
            .Order(StringComparer.Ordinal);

    private static IEnumerable<string> DisclosureSources(string root, string project) =>
        TestProjectDirectories(root)
            .Where(directory => string.Equals(Path.GetFileName(directory), project, StringComparison.Ordinal))
            .SelectMany(DisclosureSourcesIn);

    private static IEnumerable<string> DisclosureSourcesIn(string projectDirectory) =>
        Directory.EnumerateFiles(projectDirectory, "*.cs", SearchOption.TopDirectoryOnly)
            .Select(File.ReadAllText)
            .Where(source => Regex.IsMatch(source, @"^[ \t]*(\w+[ \t]+)*class " + DisclosureTestClass + @"\b", RegexOptions.Multiline));

    private static IEnumerable<string> TestProjectDirectories(string root) =>
        Directory.EnumerateDirectories(root, "*.UnitTests", SearchOption.AllDirectories)
            .Where(directory => !directory.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !directory.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !IsInsideNestedGitWorktree(root, directory));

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
