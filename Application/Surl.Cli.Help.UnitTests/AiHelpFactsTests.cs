using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

/// <summary>ADR-0046 decision 9's completeness tests for the facts <c>--aihelp</c> reads.</summary>
[TestClass]
public sealed class AiHelpFactsTests
{
    // The topics ADR-0046 decision 3 and ADR-0083 decision 8 add beside the help categories.
    private static readonly string[] TopicsAddedBesideTheCategories = ["control", "exit-codes", "extended", "listen-urls"];

    [TestMethod]
    public void EveryOption_HasAnArgumentTypeAndAllowedValues()
    {
        foreach (var option in CommandLineOptions.All)
        {
            Assert.IsNotNull(option.ArgumentType, option.LongName);
            Assert.IsFalse(string.IsNullOrWhiteSpace(option.ArgumentType.Name), option.LongName);
            Assert.IsFalse(string.IsNullOrWhiteSpace(option.ArgumentType.AllowedValues), option.LongName);
        }
    }

    [TestMethod]
    public void EveryOption_HasTheArgumentTypeOfItsKind()
    {
        foreach (var option in CommandLineOptions.All)
        {
            var expected = option.Kind switch
            {
                CommandLineOptionKind.Help => OptionArgumentType.OptionalSubject,
                CommandLineOptionKind.Version or CommandLineOptionKind.Manual => OptionArgumentType.None,
                CommandLineOptionKind.Flag when option.Negatable => new("flag", $"--no-{option.LongName} turns it off"),
                CommandLineOptionKind.Flag => new("flag", "no --no- form"),
                _ => null,
            };

            if (expected is null)
            {
                Assert.IsNotNull(option.Help.ArgumentName, option.LongName);
                Assert.AreNotEqual("flag", option.ArgumentType.Name, option.LongName);
            }
            else
            {
                Assert.AreEqual(expected, option.ArgumentType, option.LongName);
            }
        }
    }

    [TestMethod]
    [DataRow("log-level", "word")]
    [DataRow("tls-max", "TLS version")]
    [DataRow("auth", "word list")]
    [DataRow("max-time", "seconds")]
    [DataRow("idle-timeout", "seconds")]
    [DataRow("head-timeout", "seconds")]
    [DataRow("max-connections", "number")]
    [DataRow("random-seed", "number")]
    [DataRow("max-connections-per-address", "number")]
    [DataRow("max-request-head", "bytes")]
    [DataRow("max-line", "bytes")]
    [DataRow("max-message", "bytes")]
    [DataRow("max-filesize", "bytes")]
    [DataRow("trace", "path")]
    [DataRow("directory", "path")]
    [DataRow("pass", "text")]
    [DataRow("user", "user:password")]
    [DataRow("authorized-keys", "user:file")]
    [DataRow("hostkey", "path")]
    [DataRow("hostcert", "path")]
    [DataRow("cert-type", "word")]
    [DataRow("key-type", "word")]
    public void ArgumentOption_HasTheArgumentTypeOfItsReader(string longName, string argumentType)
    {
        Assert.IsTrue(CommandLineOptions.TryFindLong(longName, out var option));

        Assert.AreEqual(argumentType, option.ArgumentType.Name);
    }

    [TestMethod]
    public void ItemArgumentType_IsNamedByItsShapeAndEndsWithTheSharedSentence()
    {
        var type = OptionArgumentType.Item("<name>=<path>[;readonly]", "keys and flags readonly");

        Assert.AreEqual("<name>=<path>[;readonly]", type.Name);
        Assert.AreEqual(
            "keys and flags readonly; fields percent-encode %, ; and the separator, and , inside a list; an unknown key or flag is refused",
            type.AllowedValues);
    }

    [TestMethod]
    public void TestingOptionsLoosenNothing_AreExactlyRandomSeedAndSeed()
    {
        var loosensNothing = CommandLineOptions.All
            .Where(option => option.Help.Categories.Contains("testing") && !option.Help.Categories.Contains("security"))
            .ToArray();

        CollectionAssert.AreEqual(new[] { "seed", "sse", "compression-dictionary", "wireguard-private-key", "wireguard-peer", "wireguard-preshared-key", "wireguard-address", "wireguard-mtu", "odoh-target", "odoh-proxy", "odoh-key", "ohttp-gateway", "ohttp-relay", "ohttp-key", "otlp-receiver", "otlp-path-prefix", "resumable-uploads", "resumable-upload-lifetime", "random-seed" }, loosensNothing.Select(option => option.LongName).ToArray());
        Assert.IsTrue(loosensNothing.All(option => option.Help.Explanation is null));
        StringAssert.Contains(AiHelpText.Answer("testing").Output, "| no | testing |");
    }

    [TestMethod]
    public void LoosensSecurityForTestsOnly_IsExactlyTheTwentyFourTestingOptions()
    {
        var testing = CommandLineOptions.All
            .Where(option => option.Help.Categories.Contains("testing") && option.Help.Categories.Contains("security"))
            .ToArray();

        CollectionAssert.AreEquivalent(
            new[] { "allow-anonymous", "allow-plaintext-auth", "auth", "az-plaintext", "control", "control-token-file", "dpop-seed", "fault", "gs-plaintext", "oci-plaintext", "oauth2-seed", "s3-plaintext", "self-signed", "throwaway-ech-key", "throwaway-hostkey", "haproxy-protocol", "webdav", "wireguard-accept-any-peer", "wireguard-seed", "odoh-seed", "odoh-proxy-insecure", "privacy-pass-seed", "ohttp-seed", "ohttp-relay-insecure" },
            testing.Select(option => option.LongName).ToArray());
        foreach (var option in testing)
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(option.Help.Explanation), option.LongName);
            CollectionAssert.Contains(option.Help.Categories.ToArray(), "security", option.LongName);
        }
    }

    [TestMethod]
    public void WidensWhatAPeerMayDo_IsExactlyTheSecurityOptionsOutsideTesting()
    {
        var widening = CommandLineOptions.All
            .Where(option => option.Help.Categories.Contains("security") && !option.Help.Categories.Contains("testing"))
            .Select(option => option.LongName)
            .ToArray();

        CollectionAssert.AreEquivalent(
            new[] { "allow-uploads", "list-directories", "follow-symlinks", "allow-peer-links", "serve-dot-files", "allow-zone-transfer", "tlsv1.0", "tlsv1.1", "allow-weak-ssh-algorithms", "proxy-allow-origin", "masque-address", "masque-client-address", "allow-tcp-forwarding", "tcp-forwarding-destination", "oauth2-allow-http", "oauth2-allow-plain-pkce", "vm-socket" },
            widening);
    }

    [TestMethod]
    public void ExitCodeGuidance_HasExactlyOneRowPerSurlExitCodeMember()
    {
        var codes = ExitCodeGuidanceTable.All.Select(row => row.Code).ToArray();

        CollectionAssert.AreEqual(Enum.GetValues<SurlExitCode>().OrderBy(code => (int)code).ToArray(), codes);
        foreach (var row in ExitCodeGuidanceTable.All)
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(row.Meaning), row.Code.ToString());
            Assert.IsFalse(string.IsNullOrWhiteSpace(row.NextStep), row.Code.ToString());
        }
    }

    [TestMethod]
    public void ExitCodeGuidance_EveryRowNamesOnlyTopicsThatExist()
    {
        var topics = HelpCategories.All.Select(category => category.Name).Concat(TopicsAddedBesideTheCategories).ToArray();

        foreach (var row in ExitCodeGuidanceTable.All)
        {
            Assert.IsNotEmpty(row.Topics, row.Code.ToString());
            foreach (var topic in row.Topics)
            {
                CollectionAssert.Contains(topics, topic, row.Code.ToString());
            }
        }
    }

    [TestMethod]
    public void EveryProtocolCategoryScheme_HasADefaultPort()
    {
        var schemes = HelpCategories.All.SelectMany(category => category.Schemes).ToArray();

        CollectionAssert.AllItemsAreUnique(schemes);
        // mcp+stdio names no port: it is served on standard input and output (ADR-0111 decision 5).
        foreach (var scheme in schemes.Where(scheme => scheme != ListenUrlParser.StdioScheme))
        {
            Assert.IsTrue(SchemeDefaultPorts.TryGetDefaultPort(scheme, out _) || ExtendedSchemeDefaultPorts.TryGetDefaultPort(scheme, out _), scheme);
        }
    }

    [TestMethod]
    [DataRow("amqp", new[] { "amqp", "amqps" })]
    [DataRow("amqp1", new[] { "amqp1", "amqp1s" })]
    [DataRow("azure-storage", new[] { "az", "abfs", "abfss" })]
    [DataRow("coap", new[] { "coap", "coaps" })]
    [DataRow("dict", new[] { "dict" })]
    [DataRow("gs", new[] { "gs" })]
    [DataRow("dns", new[] { "dns" })]
    [DataRow("gopher", new[] { "gopher", "gophers" })]
    [DataRow("grpc", new[] { "grpc", "grpcs" })]
    [DataRow("http", new[] { "http", "https" })]
    [DataRow("imap", new[] { "imap", "imaps" })]
    [DataRow("kafka", new[] { "kafka", "kafkas" })]
    [DataRow("memcached", new[] { "memcached", "memcacheds" })]
    [DataRow("mqtt", new[] { "mqtt", "mqtts" })]
    [DataRow("mqtt5", new[] { "mqtt5", "mqtt5s", "mqtt5+ws" })]
    [DataRow("nats", new[] { "nats", "natss" })]
    [DataRow("oci", new[] { "oci" })]
    [DataRow("pop3", new[] { "pop3", "pop3s" })]
    [DataRow("s3", new[] { "s3" })]
    [DataRow("redis", new[] { "redis", "rediss" })]
    [DataRow("smb", new[] { "smb", "smbs" })]
    [DataRow("stomp", new[] { "stomp", "stomps" })]
    [DataRow("syslog", new[] { "syslog", "syslogs" })]
    [DataRow("smtp", new[] { "smtp", "smtps" })]
    [DataRow("signalr", new[] { "signalr", "signalrs" })]
    [DataRow("socketio", new[] { "socketio", "socketios" })]
    [DataRow("socks", new[] { "socks4", "socks4a", "socks5", "socks5h" })]
    [DataRow("telnet", new[] { "telnet" })]
    [DataRow("tftp", new[] { "tftp" })]
    [DataRow("masque", new[] { "masque" })]
    [DataRow("webtransport", new[] { "webtransport" })]
    [DataRow("wireguard", new[] { "wireguard" })]
    [DataRow("xmpp", new[] { "xmpp", "xmpps" })]
    public void ProtocolCategory_ClaimsItsSchemes(string name, string[] schemes)
    {
        Assert.IsTrue(HelpCategories.TryFind(name, out var category));

        CollectionAssert.AreEqual(schemes, category.Schemes.ToArray());
    }

    [TestMethod]
    public void OnlyTheProtocolCategories_HaveSchemes()
    {
        var withSchemes = HelpCategories.All.Where(category => category.Schemes.Count > 0).Select(category => category.Name);

        CollectionAssert.AreEqual(new[] { "amqp", "amqp1", "azure-storage", "coap", "dict", "dns", "ftp", "gopher", "grpc", "gs", "http", "imap", "kafka", "ldap", "masque", "mcp", "memcached", "mqtt", "mqtt5", "nats", "oci", "pop3", "redis", "rtsp", "s3", "signalr", "smb", "smtp", "socketio", "socks", "ssh", "stomp", "syslog", "telnet", "tftp", "websocket", "webtransport", "wireguard", "xmpp" }, withSchemes.ToArray());
    }

    [TestMethod]
    public void FactTexts_HoldNoBacktickPipeOrLineBreak()
    {
        var texts = CommandLineOptions.All
            .SelectMany(option => new[]
            {
                option.Help.ArgumentName,
                option.Help.Description,
                option.Help.Default,
                option.Help.Explanation,
                option.ArgumentType.Name,
                option.ArgumentType.AllowedValues,
            }.Concat(option.Help.Categories))
            .Concat(HelpCategories.All.SelectMany(category => new[] { category.Name, category.Description }.Concat(category.Schemes)))
            .Concat(ExitCodeGuidanceTable.All.SelectMany(row => new[] { row.Meaning, row.NextStep }.Concat(row.Topics)))
            .OfType<string>();

        foreach (var text in texts)
        {
            Assert.AreEqual(-1, text.AsSpan().IndexOfAny("`|\r\n"), text);
        }
    }

    // Allowed-values texts, pinned and checked against the reader at their edges.

    [TestMethod]
    public void LogLevel_AllowedValues_AreTheWordsTheReaderAcceptsInAnyCase()
    {
        Assert.AreEqual("none, error, info, verbose or trace, in any case", AllowedValuesOf("log-level"));

        foreach (var word in new[] { "none", "error", "info", "verbose", "trace" })
        {
            Assert.IsNull(OptionArgumentReader.ReadLogLevel(word, out _), word);
            Assert.IsNull(OptionArgumentReader.ReadLogLevel(word.ToUpperInvariant(), out _), word);
        }

        Assert.AreEqual(OptionArgumentReader.BadlyUsed, OptionArgumentReader.ReadLogLevel("debug", out _));
        Assert.AreEqual(OptionArgumentReader.BadlyUsed, OptionArgumentReader.ReadLogLevel("info ", out _));
    }

    [TestMethod]
    public void TlsMax_AllowedValues_AreTheVersionsTheReaderAcceptsExactly()
    {
        Assert.AreEqual("1.0, 1.1, 1.2 or 1.3", AllowedValuesOf("tls-max"));

        foreach (var version in new[] { "1.0", "1.1", "1.2", "1.3" })
        {
            Assert.IsNull(OptionArgumentReader.ReadTlsVersion(version, out _), version);
        }

        foreach (var refused in new[] { "1.4", "0.9", "1.30", "1", "v1.2" })
        {
            Assert.AreEqual(OptionArgumentReader.BadlyUsed, OptionArgumentReader.ReadTlsVersion(refused, out _), refused);
        }
    }

    [TestMethod]
    public void Auth_AllowedValues_AreTheMethodWordsTheReaderAccepts()
    {
        Assert.AreEqual(
            "comma-separated, in any case, no empty item: negotiate, gssapi, ntlm, ntlmv1, digest, scram-sha-256, scram-sha-512, scram-sha-1, digest-md5, cram-md5, apop, basic, plain, login, bearer, oauthbearer, xoauth2, external, aws-sigv4",
            AllowedValuesOf("auth"));

        foreach (var word in OptionArgumentReader.AuthenticationMethodWords)
        {
            Assert.IsNull(OptionArgumentReader.ReadAuthenticationMethods(word.ToUpperInvariant(), out _), word);
        }

        Assert.IsNull(OptionArgumentReader.ReadAuthenticationMethods(string.Join(",", OptionArgumentReader.AuthenticationMethodWords), out _));
        foreach (var refused in new[] { string.Empty, "basic,", ",basic", "basic,,digest", "kerberos", "basic digest" })
        {
            Assert.AreEqual(OptionArgumentReader.BadlyUsed, OptionArgumentReader.ReadAuthenticationMethods(refused, out _), refused);
        }
    }

    [TestMethod]
    public void MaxTime_AllowedValues_AreTheSecondsTheReaderAccepts()
    {
        Assert.AreEqual("0 to 2147483.647, digits with an optional decimal point and more digits", AllowedValuesOf("max-time"));

        foreach (var accepted in new[] { "0", "2147483.647", "2147483", "0.5", "007" })
        {
            Assert.IsNull(OptionArgumentReader.ReadSeconds(accepted, out _), accepted);
        }

        foreach (var refused in new[] { "2147483.648", "2147484", "-1", "1.", ".5", "1e3", "+1", "1,5", string.Empty })
        {
            Assert.AreEqual(OptionArgumentReader.NotANumber, OptionArgumentReader.ReadSeconds(refused, out _), refused);
        }
    }

    [TestMethod]
    public void MaxFilesize_AllowedValues_AreTheBytesTheReaderAccepts()
    {
        Assert.AreEqual(
            "digits with an optional decimal point and more digits, then at most one suffix k, m, g, t or p in either case, "
            + "each 1024 times the one before; at most 9223372036854775807 bytes",
            AllowedValuesOf("max-filesize"));

        Assert.IsNull(OptionArgumentReader.ReadBytes("9223372036854775807", out var largest));
        Assert.AreEqual(long.MaxValue, largest);
        Assert.IsNull(OptionArgumentReader.ReadBytes("1.5k", out var fraction));
        Assert.AreEqual(1536L, fraction);
        Assert.IsNull(OptionArgumentReader.ReadBytes("1P", out var peta));
        Assert.AreEqual(1L << 50, peta);
        Assert.IsNull(OptionArgumentReader.ReadBytes("8191.99p", out _));

        Assert.AreEqual(OptionArgumentReader.TooLarge, OptionArgumentReader.ReadBytes("9223372036854775808", out _));
        Assert.AreEqual(OptionArgumentReader.TooLarge, OptionArgumentReader.ReadBytes("8192p", out _));
        Assert.AreEqual(OptionArgumentReader.BadlyUsed, OptionArgumentReader.ReadBytes("1e", out _));
        Assert.AreEqual(OptionArgumentReader.NotANumber, OptionArgumentReader.ReadBytes("1kk", out _));
        Assert.AreEqual(OptionArgumentReader.NotANumber, OptionArgumentReader.ReadBytes("-1", out _));
    }

    [TestMethod]
    public void MaxConnections_AllowedValues_AreTheNumbersTheReaderAccepts()
    {
        Assert.AreEqual("0 to 2147483647, digits only", AllowedValuesOf("max-connections"));

        Assert.IsNull(OptionArgumentReader.ReadNumber("0", out _));
        Assert.IsNull(OptionArgumentReader.ReadNumber("2147483647", out var largest));
        Assert.AreEqual(int.MaxValue, largest);

        foreach (var refused in new[] { "2147483648", "-1", "+1", "1.5", " 1", string.Empty })
        {
            Assert.AreEqual(OptionArgumentReader.NotANumber, OptionArgumentReader.ReadNumber(refused, out _), refused);
        }
    }

    private static string AllowedValuesOf(string longName)
    {
        Assert.IsTrue(CommandLineOptions.TryFindLong(longName, out var option), longName);
        return option.ArgumentType.AllowedValues;
    }
}
