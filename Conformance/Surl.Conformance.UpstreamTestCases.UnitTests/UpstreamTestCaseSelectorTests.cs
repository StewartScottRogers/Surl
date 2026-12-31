namespace Surl.Conformance.UpstreamTestCases;

[TestClass]
public sealed class UpstreamTestCaseSelectorTests
{
    private const int Number = 42;

    [TestMethod]
    public void Constructor_NullRules_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new UpstreamTestCaseSelector(null!));
    }

    [TestMethod]
    public void FindSkipReason_NullCase_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => Selector().FindSkipReason(Number, null!));
    }

    [TestMethod]
    public void FindSkipReason_PlainHttpCase_IsRunnable()
    {
        Assert.IsNull(Selector().FindSkipReason(Number, Case(client: Server("http"))));
    }

    [TestMethod]
    public void FindSkipReason_CaseListedInDisabled_SkipsDisabledUpstream()
    {
        var rules = Rules() with { DisabledCases = new HashSet<int> { Number } };

        Assert.AreEqual("disabled-upstream", new UpstreamTestCaseSelector(rules).FindSkipReason(Number, Case(client: Server("http"))));
    }

    [TestMethod]
    public void FindSkipReason_UnitTool_SkipsUnitTest()
    {
        Assert.AreEqual("unittest", Reason(Server("http") + "<tool>\nunit1300\n</tool>\n"));
    }

    [TestMethod]
    public void FindSkipReason_UnitTestFeature_SkipsUnitTest()
    {
        Assert.AreEqual("unittest", Reason(Server("http") + Features("unittest")));
    }

    [TestMethod]
    public void FindSkipReason_LibTestTool_SkipsLibTest()
    {
        Assert.AreEqual("libtest", Reason(Server("http") + "<tool>\nlib%TESTNUMBER\n</tool>\n"));
    }

    [TestMethod]
    [DataRow(2402, UpstreamLibtestAvailability.Present, null)]
    [DataRow(2402, UpstreamLibtestAvailability.NotPinned, "libtest")]
    [DataRow(2402, UpstreamLibtestAvailability.PinnedButAbsent, "libtest-not-built:lib2402")]
    [DataRow(42, UpstreamLibtestAvailability.Present, null)]
    [DataRow(42, UpstreamLibtestAvailability.PinnedButAbsent, "libtest-not-built:lib42")]
    public void FindSkipReason_LibTestCase_RunsOnlyWhereTheProgramsArePresent(int number, UpstreamLibtestAvailability availability, string? expected)
    {
        var rules = Rules() with { Libtests = availability };

        Assert.AreEqual(expected, new UpstreamTestCaseSelector(rules).FindSkipReason(number, Case(Server("http") + "<tool>\nlib%TESTNUMBER\n</tool>\n")));
    }

    [TestMethod]
    public void FindSkipReason_ToolThatIsNoLibtestProgram_SkipsLibTestThoughTheProgramsArePresent()
    {
        var rules = Rules() with { Libtests = UpstreamLibtestAvailability.Present };

        Assert.AreEqual("libtest", new UpstreamTestCaseSelector(rules).FindSkipReason(Number, Case(Server("http") + "<tool>\ntool%TESTNUMBER\n</tool>\n")));
    }

    [TestMethod]
    public void FindSkipReason_DebugFeature_SkipsDebugBuild()
    {
        Assert.AreEqual("debug-build", Reason(Server("http") + Features("Debug")));
    }

    [TestMethod]
    public void FindSkipReason_TrackMemoryFeature_SkipsDebugBuild()
    {
        Assert.AreEqual("debug-build", Reason(Server("http") + Features("TrackMemory")));
    }

    [TestMethod]
    [DataRow("Debug")]
    [DataRow("TrackMemory")]
    public void FindSkipReason_BuildHasTheDebugFeature_RunsTheCase(string feature)
    {
        var rules = Rules() with { Features = new HashSet<string>(["SSL", feature], StringComparer.Ordinal) };

        Assert.IsNull(new UpstreamTestCaseSelector(rules).FindSkipReason(Number, Case(client: Server("http") + Features(feature))));
    }

    [TestMethod]
    public void FindSkipReason_BuildHasOnlyTheOtherDebugFeature_SkipsDebugBuild()
    {
        var rules = Rules() with { Features = new HashSet<string>(["SSL", "TrackMemory"], StringComparer.Ordinal) };

        Assert.AreEqual("debug-build", new UpstreamTestCaseSelector(rules).FindSkipReason(Number, Case(client: Server("http") + Features("Debug"))));
    }

    [TestMethod]
    public void FindSkipReason_PerlCommand_SkipsPerlCommand()
    {
        Assert.AreEqual("perl-command", Reason(Server("http") + "<command type=\"perl\">\n-e 1\n</command>\n"));
    }

    [TestMethod]
    public void FindSkipReason_ShellCommand_SkipsPerlCommand()
    {
        Assert.AreEqual("perl-command", Reason(Server("http") + "<command type=\"shell\">\ntrue\n</command>\n"));
    }

    [TestMethod]
    [DataRow("%PERL -e 1")]
    [DataRow("-K %SRCDIR/test1119.pl")]
    [DataRow("-K %SRCDIR/../docs/options-in-versions")]
    public void FindSkipReason_CommandNamesPerlOrAFileOutsideTheData_SkipsNeedsPerl(string command)
    {
        Assert.AreEqual("needs-perl", Reason(Server("http") + Command(command)));
    }

    [TestMethod]
    public void FindSkipReason_FileNamesAPerlScript_SkipsNeedsPerl()
    {
        Assert.AreEqual("needs-perl", Reason(Server("http") + "<file1 name=\"%LOGDIR/x\">\nrun check.pl\n</file1>\n"));
    }

    [TestMethod]
    [DataRow("-K %SRCDIR/data/data1400.c http://example.pl/")]
    [DataRow("--cacert %SRCDIR/certs/test-ca.crt")]
    public void FindSkipReason_CommandNamesOnlyImportedDataOrAPolishHost_IsRunnable(string command)
    {
        Assert.IsNull(Reason(Server("http") + Command(command)));
    }

    [TestMethod]
    public void FindSkipReason_Precheck_SkipsPrecheck()
    {
        Assert.AreEqual("precheck", Reason(Server("http") + "<precheck>\nsomething\n</precheck>\n"));
    }

    // ADR-0252: with no server half there is nothing for Surl to answer, whatever the precheck asks.
    [TestMethod]
    public void FindSkipReason_PrecheckOfACaseWithNoServerHalf_SkipsNoServerHalf()
    {
        Assert.AreEqual("no-server-half", Reason(Server("file") + "<precheck>\nsomething\n</precheck>\n"));
    }

    [TestMethod]
    public void FindSkipReason_PostcheckInVerify_SkipsPostcheck()
    {
        Assert.AreEqual("postcheck", Reason(Server("http"), verify: "<postcheck>\nsomething\n</postcheck>\n"));
    }

    [TestMethod]
    public void FindSkipReason_PostcheckInClient_SkipsPostcheck()
    {
        Assert.AreEqual("postcheck", Reason(Server("http") + "<postcheck>\nsomething\n</postcheck>\n"));
    }

    [TestMethod]
    public void FindSkipReason_NoServer_SkipsNoServerHalf()
    {
        Assert.AreEqual("no-server-half", Reason(Command("file://localhost/x")));
    }

    [TestMethod]
    public void FindSkipReason_CaseWithoutAClientSection_SkipsNoServerHalf()
    {
        var testCase = UpstreamTestCaseParser.Parse(UpstreamTestCaseText.Bytes("<testcase>\n<info>\n</info>\n</testcase>\n"), UpstreamTestCaseText.Environment());

        Assert.AreEqual("no-server-half", Selector().FindSkipReason(Number, testCase));
    }

    [TestMethod]
    public void FindSkipReason_CaseWithoutAVerifySection_IsRunnable()
    {
        var testCase = UpstreamTestCaseParser.Parse(
            UpstreamTestCaseText.Bytes("<testcase>\n<client>\n<server>\nhttp\n</server>\n</client>\n</testcase>\n"),
            UpstreamTestCaseText.Environment());

        Assert.IsNull(Selector().FindSkipReason(Number, testCase));
    }

    [TestMethod]
    [DataRow("file")]
    [DataRow("none")]
    public void FindSkipReason_OnlyFileOrNone_SkipsNoServerHalf(string server)
    {
        Assert.AreEqual("no-server-half", Reason(Server(server)));
    }

    [TestMethod]
    public void FindSkipReason_ServerNotBuilt_SkipsServerNotBuiltWithItsName()
    {
        Assert.AreEqual("server-not-built:quic", Reason("<server>\nhttp\nquic\n</server>\n"));
    }

    // BL-1119: the http/3 gateway half (ADR-0154) is built and the pin's HTTP3 adds nghttpx-h3, so 2500 and 2503 run.
    [TestMethod]
    [DataRow("linux-x64", 2500)]
    [DataRow("linux-x64", 2503)]
    [DataRow("osx-arm64", 2500)]
    [DataRow("osx-arm64", 2503)]
    public void FindSkipReason_ImportedHttp3CaseForAReferencePinWithHttp3_IsRunnable(string platform, int number)
    {
        var (selector, testCase) = UnitTestImportedCases.For(platform, number);

        Assert.IsNull(selector.FindSkipReason(number, testCase));
    }

    [TestMethod]
    [DataRow(2500, "feature-missing:http/3")]
    [DataRow(2503, "feature-missing:http/3")]
    public void FindSkipReason_ImportedHttp3CaseForTheWindowsReferencePin_SkipsFeatureMissingNeverServerNotBuilt(int number, string expected)
    {
        var (selector, testCase) = UnitTestImportedCases.For("win-x64", number);

        var reason = selector.FindSkipReason(number, testCase);

        Assert.AreEqual(expected, reason);
        Assert.DoesNotContain("server-not-built", reason!);
    }

    [TestMethod]
    public void ForBuild_Http3_TakesTheHttpServerHalfsCommands()
    {
        var rules = UpstreamTestCaseSelectionRules.ForBuild(PinnedUpstreamCurl.ReferencePins()[0], new HashSet<int>(), new HashSet<int>());

        Assert.IsTrue(rules.SupportsServerCommand("http/3", "swsclose"));
        Assert.IsTrue(rules.SupportsServerCommand("http/3", "upgrade"));
    }

    // BL-1118: the http/2 gateway half (ADR-0154) is built, so the four runnable http/2 cases run on a pin with HTTP2.
    [TestMethod]
    [DataRow("linux-x64", 1700)]
    [DataRow("linux-x64", 1701)]
    [DataRow("linux-x64", 1702)]
    [DataRow("linux-x64", 2403)]
    [DataRow("osx-arm64", 1700)]
    [DataRow("osx-arm64", 2403)]
    public void FindSkipReason_ImportedHttp2CaseForAReferencePinWithHttp2_IsRunnable(string platform, int number)
    {
        var (selector, testCase) = UnitTestImportedCases.For(platform, number);

        Assert.IsNull(selector.FindSkipReason(number, testCase));
    }

    [TestMethod]
    [DataRow(1700, "feature-missing:h2c")]
    [DataRow(1701, "feature-missing:h2c")]
    [DataRow(1702, "feature-missing:h2c")]
    [DataRow(2403, "feature-missing:http/2")]
    public void FindSkipReason_ImportedHttp2CaseForTheWindowsReferencePin_SkipsFeatureMissingNeverServerNotBuilt(int number, string expected)
    {
        var (selector, testCase) = UnitTestImportedCases.For("win-x64", number);

        var reason = selector.FindSkipReason(number, testCase);

        Assert.AreEqual(expected, reason);
        Assert.DoesNotContain("server-not-built", reason!);
    }

    [TestMethod]
    public void ForBuild_Http2_TakesTheHttpServerHalfsCommands()
    {
        var rules = UpstreamTestCaseSelectionRules.ForBuild(PinnedUpstreamCurl.ReferencePins()[0], new HashSet<int>(), new HashSet<int>());

        Assert.IsTrue(rules.SupportsServerCommand("http/2", "swsclose"));
        Assert.IsTrue(rules.SupportsServerCommand("http/2", "upgrade"));
    }

    [TestMethod]
    public void FindSkipReason_DnsCaseOnAPinWithoutOverrideDns_SkipsFeatureMissingNotServerNotBuilt()
    {
        Assert.AreEqual("feature-missing:override-dns", Reason("<server>\nhttp\ndns\n</server>\n" + Features("override-dns")));
    }

    [TestMethod]
    public void FindSkipReason_DnsLineNoServerHalfImplements_SkipsServerCommandUnsupportedWithItsName()
    {
        Assert.AreEqual("servercmd-unsupported:HTTPS", Reason(Server("dns"), reply: "<dns>\n# a comment\nHTTPS: 1 .\n</dns>\n"));
    }

    [TestMethod]
    public void FindSkipReason_DnsLineTheDnsServerSupports_IsRunnable()
    {
        var rules = Rules() with { SupportsServerCommand = (server, command) => server == "dns" && command == "A" };
        var testCase = Case(client: "<server>\nhttp\ndns\n</server>\n", reply: "<dns>\nA: 127.0.0.1\n</dns>\n");

        Assert.IsNull(new UpstreamTestCaseSelector(rules).FindSkipReason(Number, testCase));
    }

    [TestMethod]
    public void FindSkipReason_ServerTheTableDoesNotHold_SkipsServerNotBuilt()
    {
        Assert.AreEqual("server-not-built:quic", Reason(Server("quic")));
    }

    [TestMethod]
    public void FindSkipReason_ServerLineWithMoreWords_CountsItsFirstWord()
    {
        Assert.IsNull(Reason(Server("http extra words")));
    }

    [TestMethod]
    public void FindSkipReason_SchemeTheBuildLacks_SkipsProtocolMissing()
    {
        Assert.AreEqual("protocol-missing:rtsp", Reason(Server("rtsp-ipv6")));
    }

    [TestMethod]
    public void FindSkipReason_FeatureTheBuildLacks_SkipsFeatureMissing()
    {
        Assert.AreEqual("feature-missing:HTTP3", Reason(Server("http") + Features("SSL", "HTTP3")));
    }

    [TestMethod]
    public void FindSkipReason_NegatedFeatureTheBuildHas_SkipsFeatureMissingWithTheBang()
    {
        Assert.AreEqual("feature-missing:!SSL", Reason(Server("http") + Features("!HTTP3", "!SSL")));
    }

    [TestMethod]
    public void FindSkipReason_UnsupportedServerCommand_SkipsServerCommandUnsupported()
    {
        Assert.AreEqual("servercmd-unsupported:REPLY", Reason(Server("ftp"), reply: "<servercmd>\n# a comment\nREPLY PASV 500 no\n</servercmd>\n"));
    }

    [TestMethod]
    public void FindSkipReason_ServerCommandTheMainServerSupports_IsRunnable()
    {
        var rules = Rules() with { SupportsServerCommand = (server, command) => server == "ftp" && command == "REPLY" };
        var testCase = Case(client: Server("ftp"), reply: "<servercmd>\nREPLY PASV 500 no\n</servercmd>\n");

        Assert.IsNull(new UpstreamTestCaseSelector(rules).FindSkipReason(Number, testCase));
    }

    [TestMethod]
    public void FindSkipReason_UnsupportedStripLine_SkipsStripPartUnsupported()
    {
        var rules = Rules() with { SupportsStripLine = (part, line) => part == "strip" && line == "^Date:" };
        var testCase = Case(
            client: Server("http"),
            verify: "<strip>\n^Date:\n\n# note\n</strip>\n<strippart>\ns/x/y/e\n</strippart>\n");

        Assert.AreEqual("strippart-unsupported", new UpstreamTestCaseSelector(rules).FindSkipReason(Number, testCase));
    }

    [TestMethod]
    public void FindSkipReason_EveryStripLineSupported_IsRunnable()
    {
        var testCase = Case(client: Server("http"), verify: "<strip>\n^Date:\n</strip>\n<stripfile1>\ns/a/b/\n</stripfile1>\n");

        Assert.IsNull(Selector().FindSkipReason(Number, testCase));
    }

    [TestMethod]
    public void FindSkipReason_CaseOnTheExclusionList_SkipsTestServerChoice()
    {
        var rules = Rules() with { TestServerChoices = new HashSet<int> { Number } };

        Assert.AreEqual("test-server-choice", new UpstreamTestCaseSelector(rules).FindSkipReason(Number, Case(client: Server("http"))));
    }

    [TestMethod]
    public void FindSkipReason_SeveralReasonsApply_GivesTheFirstInTheAdrsOrder()
    {
        Assert.AreEqual("libtest", Reason(Server("dns") + "<tool>\nlib1500\n</tool>\n" + Features("Debug")));
    }

    // BL-1131: the https-mtls half is composed, so 2088 and 2089's shape (SSL, !Schannel) runs on an OpenSSL pin and skips on Schannel.
    [TestMethod]
    [DataRow("linux-x64", null)]
    [DataRow("osx-arm64", null)]
    [DataRow("win-x64", "feature-missing:!Schannel")]
    public void FindSkipReason_HttpsMtlsCaseNotNeedingSchannel_RunsOnOpenSslPinsAndSkipsOnSchannel(string platform, string? expected)
    {
        var pin = PinnedUpstreamCurl.ReferencePins().Single(candidate => candidate.Platform == platform);
        var rules = UpstreamTestCaseSelectionRules.ForBuild(pin, new HashSet<int>(), new HashSet<int>());
        var testCase = Case(client: Server("https-mtls") + Features("SSL", "!Schannel", "local-http"));

        Assert.AreEqual(expected, new UpstreamTestCaseSelector(rules).FindSkipReason(Number, testCase));
    }

    [TestMethod]
    [DataRow("win-x64", "Schannel")]
    [DataRow("linux-x64", "OpenSSL")]
    [DataRow("osx-arm64", "OpenSSL")]
    public void FindSkipReason_HttpsCaseNeedingTheReferenceBuildsTlsBackend_IsRunnableOnItsPlatform(string platform, string backend)
    {
        var pin = PinnedUpstreamCurl.ReferencePins().Single(candidate => candidate.Platform == platform);
        var rules = UpstreamTestCaseSelectionRules.ForBuild(pin, new HashSet<int>(), new HashSet<int>());
        var testCase = Case(client: Server("https") + Features("SSL", backend, "proxy", "!Debug"));

        Assert.IsNull(new UpstreamTestCaseSelector(rules).FindSkipReason(Number, testCase));
    }

    [TestMethod]
    [DataRow(320)]
    [DataRow(321)]
    [DataRow(322)]
    [DataRow(324)]
    public void FindSkipReason_ImportedTlsSrpCaseForTheWindowsReferencePin_SkipsFeatureMissingTlsSrp(int number)
    {
        var (selector, testCase) = UnitTestImportedCases.For("win-x64", number);

        Assert.AreEqual("feature-missing:TLS-SRP", selector.FindSkipReason(number, testCase));
    }

    [TestMethod]
    [DataRow("linux-x64", 320)]
    [DataRow("linux-x64", 324)]
    [DataRow("osx-arm64", 321)]
    [DataRow("osx-arm64", 322)]
    public void FindSkipReason_ImportedTlsSrpCaseForAReferencePinWithTlsSrp_IsRunnable(string platform, int number)
    {
        var (selector, testCase) = UnitTestImportedCases.For(platform, number);

        Assert.IsNull(selector.FindSkipReason(number, testCase));
    }

    [TestMethod]
    public void ForClient_PortVersionLackingSmb_SkipsAnSmbCaseAndRunsAnHttpCase()
    {
        var report = CurlVersionReport.Parse(CurlVersionSamples.PortVersionOutput);
        var selector = new UpstreamTestCaseSelector(UpstreamTestCaseSelectionRules.ForClient(report, new HashSet<int>(), new HashSet<int>()));

        Assert.AreEqual("protocol-missing:smb", selector.FindSkipReason(Number, Case(client: Server("smb"))));
        Assert.IsNull(selector.FindSkipReason(Number, Case(client: Server("http") + Features("SSL", "Schannel", "brotli"))));
    }

    [TestMethod]
    public void ForClient_NullArguments_Throw()
    {
        var report = CurlVersionReport.Parse(CurlVersionSamples.PortVersionOutput);

        Assert.ThrowsExactly<ArgumentNullException>(() => UpstreamTestCaseSelectionRules.ForClient(null!, new HashSet<int>(), new HashSet<int>()));
        Assert.ThrowsExactly<ArgumentNullException>(() => UpstreamTestCaseSelectionRules.ForClient(report, null!, new HashSet<int>()));
        Assert.ThrowsExactly<ArgumentNullException>(() => UpstreamTestCaseSelectionRules.ForClient(report, new HashSet<int>(), null!));
    }

    [TestMethod]
    public void ForBuild_NullArguments_Throw()
    {
        var pin = PinnedUpstreamCurl.ReferencePins()[0];

        Assert.ThrowsExactly<ArgumentNullException>(() => UpstreamTestCaseSelectionRules.ForBuild(null!, new HashSet<int>(), new HashSet<int>()));
        Assert.ThrowsExactly<ArgumentNullException>(() => UpstreamTestCaseSelectionRules.ForBuild(pin, null!, new HashSet<int>()));
        Assert.ThrowsExactly<ArgumentNullException>(() => UpstreamTestCaseSelectionRules.ForBuild(pin, new HashSet<int>(), null!));
    }

    [TestMethod]
    public void ForBuild_AsSurlStandsToday_AcceptsTheBuiltServerHalvesCommandsAndTheInterpretedStripLinesAndExcludesTheGivenCases()
    {
        var rules = UpstreamTestCaseSelectionRules.ForBuild(PinnedUpstreamCurl.ReferencePins()[0], new HashSet<int>(), new HashSet<int> { 802 });

        Assert.IsTrue(rules.SupportsServerCommand("ftp", "REPLY"));
        Assert.IsTrue(rules.SupportsServerCommand("ftp", "DELAY"));
        Assert.IsTrue(rules.SupportsServerCommand("ftp", "RETRWEIRDO"));
        Assert.IsFalse(rules.SupportsServerCommand("ftp", "NODATACONN"));
        Assert.IsTrue(rules.SupportsServerCommand("smtp", "REPLY"));
        Assert.IsFalse(rules.SupportsServerCommand("smtp", "SLOWDOWN"));
        Assert.IsFalse(rules.SupportsServerCommand("imaps", "REPLY"));
        Assert.IsTrue(rules.SupportsServerCommand("http", "writedelay:"));
        Assert.IsTrue(rules.SupportsServerCommand("http", "upgrade"));
        Assert.IsTrue(rules.SupportsStripLine("strip", "^Date:"));
        Assert.IsTrue(rules.SupportsStripLine("strippart", "s/^Date:.*//"));
        Assert.IsFalse(rules.SupportsStripLine("strippart", "chomp;"));
        CollectionAssert.AreEquivalent(new[] { 802 }, rules.TestServerChoices.ToList());
        Assert.Contains("http", rules.Protocols);
    }

    [TestMethod]
    [DataRow("http", "<servercmd>\nwritedelay: 10\nskip: 4\n</servercmd>\n", null)]
    [DataRow("https", "<servercmd>\nauth_required\nswsclose\n</servercmd>\n", null)]
    [DataRow("http", "<servercmd>\nupgrade\n</servercmd>\n", null)]
    [DataRow("http", "<servercmd>\nstream\n</servercmd>\n", "servercmd-unsupported:stream")]
    [DataRow("http", "<servercmd>\nconnection-monitor\n</servercmd>\n", null)]
    [DataRow("ftp", "<servercmd>\nconnection-monitor\n</servercmd>\n", "servercmd-unsupported:connection-monitor")]
    [DataRow("http", "<postcmd>\nwait 1\n</postcmd>\n", null)]
    [DataRow("https", "<postcmd>\nwait 20\n</postcmd>\n", null)]
    [DataRow("ftp", "<postcmd>\nwait 1\n</postcmd>\n", "servercmd-unsupported:postcmd")]
    [DataRow("http", "<postcmd>\n# nothing\n</postcmd>\n", null)]
    [DataRow("ftp", "<servercmd>\nidle\n</servercmd>\n", "servercmd-unsupported:idle")]
    public void FindSkipReason_ServerCommandsUnderTodaysRules_RunOrSkipByTheServerHalfsTable(string server, string reply, string? expected)
    {
        var rules = Rules() with { SupportsServerCommand = UpstreamTestCaseServerCommands.IsSupported };

        var reason = new UpstreamTestCaseSelector(rules).FindSkipReason(Number, Case(client: Server(server), reply: reply));

        Assert.AreEqual(expected, reason);
    }

    // BL-898: a command is supported when any named server's row implements it.
    [TestMethod]
    [DataRow("http\nimap", "AUTH", null)]
    [DataRow("http\nimap", "stream", "servercmd-unsupported:stream")]
    [DataRow("imap\nhttp", "swsclose", null)]
    [DataRow("http\nimap", "DELAY", "servercmd-unsupported:DELAY")]
    public void FindSkipReason_SeveralServers_SupportsACommandAnyNamedServerImplements(string servers, string word, string? expected)
    {
        var rules = Rules() with
        {
            SupportsServerCommand = UpstreamTestCaseServerCommands.IsSupported,
            Protocols = new HashSet<string>(["http", "imap"], StringComparer.Ordinal),
        };
        var testCase = Case(client: Server(servers), reply: $"<servercmd>\n{word}\n</servercmd>\n");

        var reason = new UpstreamTestCaseSelector(rules).FindSkipReason(Number, testCase);

        Assert.AreEqual(expected, reason);
    }

    // BL-397: the file-system servers' cases, inline, on Windows' reference build (no smb) and on
    // the supplementary build ADR-0030 pinned for SMB, each excluded class with its named reason.
    [TestMethod]
    [DataRow("0E773709", "sftp", "", null)]
    [DataRow("0E773709", "scp", "", null)]
    [DataRow("0E773709", "sftp", "<features>\nsftp\n!badlibssh\n</features>\n", null)]
    [DataRow("0E773709", "smb", "<features>\nsmb\n</features>\n", "protocol-missing:smb")]
    [DataRow("589C8E4D", "smb", "<features>\nsmb\n</features>\n", null)]
    [DataRow("0E773709", "sftp", "<precheck>\n%PERL %SRCDIR/libtest/test613.pl prepare %PWD/%LOGDIR/test.dir\n</precheck>\n", null)]
    [DataRow("0E773709", "sftp", "<precheck>\n%PERL %SRCDIR/libtest/other.pl x\n</precheck>\n", "precheck")]
    [DataRow("0E773709", "sftp", "<postcheck>\n%PERL %SRCDIR/libtest/test610.pl gone %PWD/%LOGDIR/x\n</postcheck>\n", "postcheck")]
    [DataRow("0E773709", "sftp", "<tool>\nlib%TESTNUMBER\n</tool>\n", "libtest")]
    [DataRow("0E773709", "sftp", "<tool>\nunit2604\n</tool>\n", "unittest")]
    [DataRow("0E773709", "sftp", "", "servercmd-unsupported:Testnum", "<servercmd>\nTestnum 1\n</servercmd>\n")]
    public void FindSkipReason_FileSystemServersCases_RunOrSkipWithTheirNamedReason(
        string pinPrefix, string server, string client, string? expected, string reply = "")
    {
        var pin = AllPins().Single(candidate => candidate.Sha256.StartsWith(pinPrefix, StringComparison.Ordinal));
        var rules = UpstreamTestCaseSelectionRules.ForBuild(pin, new HashSet<int>(), new HashSet<int>());
        var testCase = Case(client: Server(server) + client + Command($"-u %USER: {server}://%HOSTIP:%SSHPORT/x"), reply: reply);

        var reason = new UpstreamTestCaseSelector(rules).FindSkipReason(Number, testCase);

        Assert.AreEqual(expected, reason);
    }

    [TestMethod]
    public void FindSkipReason_FileSystemServersCaseWithAnUnrecognisedPostcheck_SkipsPostcheck()
    {
        var rules = UpstreamTestCaseSelectionRules.ForBuild(AllPins().Single(pin => pin.Sha256.StartsWith("0E773709", StringComparison.Ordinal)), new HashSet<int>(), new HashSet<int>());
        var testCase = Case(client: Server("sftp"), verify: "<postcheck>\n%PERL %SRCDIR/libtest/other.pl x\n</postcheck>\n");

        Assert.AreEqual("postcheck", new UpstreamTestCaseSelector(rules).FindSkipReason(Number, testCase));
    }

    // BL-2341: the test610.pl and test613.pl cases' checks are recognised, so none of them skips for one.
    [TestMethod]
    [DataRow(608)]
    [DataRow(610)]
    [DataRow(611)]
    [DataRow(612)]
    [DataRow(613)]
    [DataRow(614)]
    [DataRow(615)]
    [DataRow(624)]
    [DataRow(625)]
    [DataRow(627)]
    [DataRow(638)]
    [DataRow(639)]
    [DataRow(1446)]
    [DataRow(1583)]
    public void FindSkipReason_ImportedSftpCaseWithFileActionChecks_IsRunnableOnEveryReferencePin(int number)
    {
        foreach (var platform in new[] { "win-x64", "linux-x64", "osx-arm64", "osx-x64", "linux-arm64", "win-arm64" })
        {
            var (selector, testCase) = UnitTestImportedCases.For(platform, number);

            Assert.IsNull(selector.FindSkipReason(number, testCase), platform);
        }
    }

    // BL-2342: the address, resolver, file-time and numbered-file cases' checks are recognised, so
    // none of them skips precheck or postcheck.
    [TestMethod]
    [DataRow(8)]
    [DataRow(241)]
    [DataRow(762)]
    [DataRow(1082)]
    [DataRow(1083)]
    [DataRow(1443)]
    [DataRow(1444)]
    [DataRow(1683)]
    public void FindSkipReason_ImportedCaseWithPerlOneLinerChecks_DoesNotSkipPrecheckOrPostcheck(int number)
    {
        foreach (var platform in new[] { "win-x64", "linux-x64", "osx-arm64", "osx-x64", "linux-arm64", "win-arm64" })
        {
            var (selector, testCase) = UnitTestImportedCases.For(platform, number);

            Assert.IsFalse(
                selector.FindSkipReason(number, testCase) is "precheck" or "postcheck",
                $"test{number} on {platform}");
        }
    }
    private static IReadOnlyList<PinnedUpstreamCurlBuild> AllPins() =>
        UpstreamCurlBuildPins.Parse(File.ReadAllText(Path.Combine(PinnedUpstreamCurl.RepositoryRoot(), UpstreamCurlBuildPins.FileName)));

    private static string? Reason(string client, string reply = "", string verify = "") =>
        Selector().FindSkipReason(Number, Case(client, reply, verify));

    private static UpstreamTestCaseSelector Selector() => new(Rules());

    private static UpstreamTestCaseSelectionRules Rules() => new(
        new HashSet<int>(),
        new HashSet<string>(["http", "https", "ftp"], StringComparer.Ordinal),
        new HashSet<string>(["SSL", "IPv6"], StringComparer.Ordinal),
        static (_, _) => false,
        static (_, _) => true,
        new HashSet<int>());

    private static string Server(string name) => $"<server>\n{name}\n</server>\n";

    private static string Command(string command) => $"<command>\n{command}\n</command>\n";

    private static string Features(params string[] features) => $"<features>\n{string.Join("\n", features)}\n</features>\n";

    private static UpstreamTestCase Case(string client, string reply = "", string verify = "") =>
        UpstreamTestCaseParser.Parse(
            UpstreamTestCaseText.Bytes($"<testcase>\n<reply>\n{reply}</reply>\n<client>\n{client}</client>\n<verify>\n{verify}</verify>\n</testcase>\n"),
            UpstreamTestCaseText.Environment());
}
