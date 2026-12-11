using System.Text.RegularExpressions;
using Surl.Composition;

namespace Surl.Composition.UnitTests;

/// <summary>
/// The check that spans every registered protocol server (NFR-019, ADR-0207 layer 2): each scheme of
/// <see cref="ProtocolServerRegistrations.Original"/> and <see cref="ExtendedProtocolServers.Registrations"/>
/// is in the tables below with the test classes that plant a path, a user name, an exception message and a
/// version string behind its failure paths and prove none reaches the peer, or with the reason it has no peer
/// to tell, or with the task that adds its check. A server added later has no row, so these tests fail until
/// its author gives it one.
/// </summary>
[TestClass]
public sealed class PeerDisclosureCoverageTests
{
    private const string PlantedValuesClass = "PlantedPeerSecrets";

    /// <summary>Servers proven to tell a peer none of the planted values, with the test classes that prove it.</summary>
    private static readonly (string[] Schemes, string[] TestClasses)[] Checked =
    [
        (["http", "https", "ws", "wss", "rtsp"], ["PeerDisclosureTests"]),
        (["amqp", "amqps", "amqp1", "amqp1s", "kafka", "kafkas", "mqtt5", "mqtt5s", "mqtt5+ws", "nats", "natss", "stomp", "stomps", "xmpp", "xmpps", "redis", "rediss"], ["PeerDisclosureTests"]),
        (["s3", "az", "abfs", "abfss", "gs", "oci", "dns"], ["PeerDisclosureTests"]),
        (["ldap", "ldaps"], ["PeerDisclosureTests"]),
        (["mqtt", "mqtts"], ["PeerDisclosureTests"]),
        (["socks4", "socks4a", "socks5", "socks5h"], ["PeerDisclosureTests"]),
        (["telnet"], ["PeerDisclosureTests"]),
        (["ftp", "ftps"], ["PeerDisclosureTests"]),
        (["smtp", "smtps"], ["PeerDisclosureTests"]),
        (["imap", "imaps"], ["PeerDisclosureTests"]),
        (["pop3", "pop3s"], ["PeerDisclosureTests"]),
        (["dict"], ["PeerDisclosureTests"]),
        (["gopher", "gophers"], ["PeerDisclosureTests"]),
        (["tftp"], ["PeerDisclosureTests"]),
        (["smb", "smbs"], ["PeerDisclosureTests"]),
        (["scp", "sftp"], ["PeerDisclosureTests"]),
    ];

    /// <summary>Servers with no peer to tell anything to, each with why.</summary>
    private static readonly (string[] Schemes, string Reason)[] NothingToSend =
    [
        (["mcp+stdio"], "it speaks on standard input and output to the agent that started it, not to a peer"),
    ];

    /// <summary>Servers with no check yet, each with the task that adds it. Remove a row when its task is done.</summary>
    private static readonly (string[] Schemes, string Task)[] KnownGaps =
    [
        (["ftp", "ftps", "smtp", "smtps", "imap", "imaps", "pop3", "pop3s", "dict", "gopher", "gophers", "tftp", "smb", "smbs", "scp", "sftp"], "BL-2580"),
        (["ldap", "ldaps", "mqtt", "mqtts", "socks4", "socks4a", "socks5", "socks5h", "telnet"], "BL-2581"),
        (["grpc", "grpcs", "signalr", "signalrs", "socketio", "socketios", "mcp", "mcps", "webtransport", "coap", "coaps"], "BL-2585"),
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
    public void EveryCheckedTestClass_ExistsInATestProject()
    {
        var sources = TestSourceFiles().Select(File.ReadAllText).ToArray();

        foreach (var name in CheckedTestClassNames())
        {
            Assert.IsTrue(sources.Any(DeclaresClass(name).IsMatch), $"No test class {name} exists in any .UnitTests project.");
        }
    }

    [TestMethod]
    public void EveryCheckedTestClass_MentionsThePlantedValues()
    {
        var sources = TestSourceFiles().Select(File.ReadAllText).ToArray();

        foreach (var name in CheckedTestClassNames())
        {
            var declaration = DeclaresClass(name);
            var source = sources.FirstOrDefault(declaration.IsMatch);

            Assert.IsTrue(
                source is not null && source.Contains(PlantedValuesClass, StringComparison.Ordinal),
                $"{name} is named in Checked but its source does not mention {PlantedValuesClass}.");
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

    private static IEnumerable<string> CheckedTestClassNames() =>
        Checked.SelectMany(row => row.TestClasses).Distinct(StringComparer.Ordinal);

    private static Regex DeclaresClass(string name) => new(@"\bclass " + name + @"\b");

    private static IEnumerable<string> TestSourceFiles() =>
        Directory.EnumerateDirectories(FindRepositoryRoot(), "*.UnitTests", SearchOption.AllDirectories)
            .Where(directory => !directory.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !directory.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(directory => Directory.EnumerateFiles(directory, "*.cs", SearchOption.TopDirectoryOnly));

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
