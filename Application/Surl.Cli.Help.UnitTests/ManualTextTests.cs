namespace Surl.Cli.Help;

[TestClass]
public sealed partial class ManualTextTests
{
    private static readonly string NewLine = Environment.NewLine;

    // ADR-0034 decision 6's sections, in its order.
    private static readonly string[] Headings =
    [
        "NAME", "SYNOPSIS", "DESCRIPTION", "CONFIG FILES", "LISTEN URLS", "DEPLOYMENT CHECKLIST", "DATA DIRECTORY",
        "IN-MEMORY MODE", "SHARES AND BUCKETS", "TOPICS AND QUEUES", "ACCOUNTS", "MAIL", "AMQP OPTIONS", "AMQP 1.0 OPTIONS", "DNS OPTIONS", "ECH OPTIONS", "HTTP OPTIONS", "KAFKA OPTIONS", "LDAP OPTIONS", "MCP OPTIONS", "MEMCACHED OPTIONS", "MQTT OPTIONS", "MQTT 5 OPTIONS", "NATS OPTIONS", "OCI OPTIONS", "PROXY OPTIONS", "RTSP OPTIONS", "S3 OPTIONS", "SMB OPTIONS", "SSH OPTIONS", "STOMP OPTIONS", "SYSLOG OPTIONS", "TLS-SRP OPTIONS", "WEBSOCKET OPTIONS", "LOOSENING OPTIONS", "CONTROL ENDPOINT", "LOG LEVELS", "LIMITS",
        "EXIT CODES", "SEE ALSO",
    ];

    [TestMethod]
    public void Text_IsTheWholeManual()
    {
        string[] lines =
        [
            .. NameSectionLines,
            .. SynopsisSectionLines,
            .. DescriptionSectionLines,
            .. ConfigFilesSectionLines,
            .. ListenUrlsSectionLines,
            .. DeploymentChecklistSectionLines,
            .. DataDirectorySectionLines,
            .. InMemoryModeSectionLines,
            .. SharesAndBucketsSectionLines,
            .. TopicsAndQueuesSectionLines,
            .. AccountsSectionLines,
            .. MailSectionLines,
            .. AmqpOptionsSectionLines,
            .. Amqp1OptionsSectionLines,
            .. DnsOptionsSectionLines,
            .. EchOptionsSectionLines,
            .. HttpOptionsSectionLines,
            .. KafkaOptionsSectionLines,
            .. LdapOptionsSectionLines,
            .. McpOptionsSectionLines,
            .. MemcachedOptionsSectionLines,
            .. MqttOptionsSectionLines,
            .. Mqtt5OptionsSectionLines,
            .. NatsOptionsSectionLines,
            .. OciOptionsSectionLines,
            .. ProxyOptionsSectionLines,
            .. RtspOptionsSectionLines,
            .. S3OptionsSectionLines,
            .. SmbOptionsSectionLines,
            .. SshOptionsSectionLines,
            .. StompOptionsSectionLines,
            .. SyslogOptionsSectionLines,
            .. TlsSrpOptionsSectionLines,
            .. WebsocketOptionsSectionLines,
            .. LooseningOptionsSectionLines,
            .. ControlEndpointSectionLines,
            .. LogLevelsSectionLines,
            .. LimitsSectionLines,
            .. ExitCodesSectionLines,
            .. SeeAlsoSectionLines,
        ];

        Assert.AreEqual(string.Concat(lines.Select(line => line + NewLine)), ManualText.Text);
    }

    [TestMethod]
    public void Text_SaysTheAmqpServersUseTheKeytabForTheServiceAmqpWithinTheirFrameLimits()
    {
        var words = string.Join(' ', ManualText.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        StringAssert.Contains(words, "amqp for the schemes amqp, amqps, amqp1 and amqp1s,");
        StringAssert.Contains(words, "the SASL GSSAPI logins of the SMTP, IMAP, POP3, LDAP, AMQP 0-9-1 and AMQP 1.0 servers use them too,");
        StringAssert.Contains(words, "The AMQP servers' service is amqp, and a ticket is checked only when its frame fits: at most 4096 bytes on AMQP 0-9-1 before connection.tune-ok, and 65536 for an AMQP 1.0 SASL frame (--max-message when smaller, never below 512; --max-message 0 leaves 65536), so a larger one closes the connection unchecked.");
    }

    [TestMethod]
    public void Text_SaysHowLongADirectoryUsersOciOrMcpTokenIsHonoured()
    {
        var words = string.Join(' ', ManualText.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        StringAssert.Contains(words, "An OCI or MCP token issued to a directory user is honoured, within the token's own lifetime, for at most one hour after the name's last directory login that server accepted: refreshing an MCP token is not a login, so it never extends the hour, and a refused login neither ends nor renews it.");
        StringAssert.Contains(words, "Disabling or deleting the user in the directory ends no token already issued.");
        StringAssert.Contains(words, "A reset of the sessions ends them all, and so does a restore: on the --control endpoint POST /v1/reset?stores=sessions ends them, with --directory or --share too, while a POST /v1/reset that names no stores is refused with either and ends none.");
        StringAssert.Contains(words, "A name the accounts have held, on any scheme, while surl runs is refused such tokens: its token is honoured only while the accounts name it for that server's scheme, so removing the account refuses its tokens even when the directory knows the name too.");
    }

    [TestMethod]
    public void Text_HasTheSectionsInOrderEachFollowedByAnEmptyLineAndAnIndentedBody()
    {
        var lines = Lines();
        var headings = lines.Where(line => line.Length > 0 && line[0] != ' ').ToArray();

        CollectionAssert.AreEqual(Headings, headings);
        foreach (var heading in headings)
        {
            var index = Array.IndexOf(lines, heading);
            Assert.AreEqual(string.Empty, lines[index + 1], heading);
            StringAssert.StartsWith(lines[index + 2], "    ", heading);
            Assert.IsTrue(index == 0 || lines[index - 1].Length == 0, heading);
        }
    }

    [TestMethod]
    public void Text_HasNoTabNoTrailingSpaceAndNoLinePast79Columns()
    {
        foreach (var line in Lines())
        {
            Assert.AreEqual(line.TrimEnd(), line);
            Assert.DoesNotContain("\t", line);
            Assert.IsLessThanOrEqualTo(79, line.Length, line);
        }
    }

    [TestMethod]
    public void Text_NamesOnlyOptionsThatExist() =>
        OptionNames.AssertEveryNamedOptionExists(ManualText.Text);

    [TestMethod]
    public void Text_NamesEveryLooseningOptionAndPointsToHelpTesting()
    {
        var looseningSection = Section("LOOSENING OPTIONS");

        foreach (var looseningOption in new[] { "--allow-anonymous", "--allow-plaintext-auth", "--auth", "--az-plaintext", "--gs-plaintext", "--oci-plaintext", "--s3-plaintext", "--self-signed", "--throwaway-hostkey" })
        {
            StringAssert.Contains(looseningSection, looseningOption);
        }

        StringAssert.Contains(looseningSection, "surl --help testing");
    }

    private static string[] Lines() => ManualText.Text.Split(NewLine)[..^1];

    private static string Section(string heading)
    {
        var lines = Lines();
        var start = Array.IndexOf(lines, heading);
        var end = Array.FindIndex(lines, start + 1, line => line.Length > 0 && line[0] != ' ');
        return string.Join(" ", lines[start..end]);
    }
}
