namespace Surl.Conformance.UpstreamTestCases;

[TestClass]
public sealed class UpstreamTestCasePerlCheckActionsTests
{
    private const string Text = "to stay the same";

    private static readonly string CaseDirectory = Path.GetFullPath("case");

    private readonly UnitTestInMemoryCheckFiles files = new();

    private readonly UnitTestHostResolver resolver = new();

    private readonly Dictionary<string, string> variables = new(StringComparer.Ordinal)
    {
        ["LOGDIR"] = "log",
        ["TESTNUMBER"] = "1683",
        ["HOSTIP"] = "127.0.0.1",
        ["CLIENTIP"] = "127.0.0.1",
        ["CLIENT6IP"] = "[::1]",
    };

    [TestMethod]
    [DataRow("127.0.0.1", true)]
    [DataRow("10.0.0.1", true)]
    [DataRow("192.168.1.5", false)]
    [DataRow("", false)]
    public void Perform_RequireLoopbackHostAddress_PassesOnlyForAnAddressEndingZeroZeroOne(string hostAddress, bool passes)
    {
        variables["HOSTIP"] = hostAddress;
        var action = new UpstreamTestCaseRequireLoopbackHostAddressAction("only .0.0.1");

        var failure = action.Perform(Workspace());

        Assert.AreEqual(passes ? null : "only .0.0.1", failure);
        Assert.AreEqual("only .0.0.1", action.PrecheckOutput("only .0.0.1"));
    }

    [TestMethod]
    public void Perform_RequireLoopbackHostAddress_WithNoHostAddressFails()
    {
        variables.Remove("HOSTIP");

        Assert.AreEqual("m", new UpstreamTestCaseRequireLoopbackHostAddressAction("m").Perform(Workspace()));
    }

    [TestMethod]
    public void Perform_RequireClientAddress_PassesOnlyWhenTheVariableHasTheValue()
    {
        var action = new UpstreamTestCaseRequireClientAddressAction("CLIENTIP", "127.0.0.1", "needs the default");

        Assert.IsNull(action.Perform(Workspace()));
        variables["CLIENTIP"] = "10.1.1.1";
        Assert.AreEqual("needs the default", action.Perform(Workspace()));
        variables.Remove("CLIENTIP");
        Assert.AreEqual("needs the default", action.Perform(Workspace()));
        Assert.AreEqual("needs the default", action.PrecheckOutput("needs the default"));
    }

    [TestMethod]
    public void Perform_ResolveIPv6Host_AsksTheResolverAndSaysWhatResolveSaysOnFailure()
    {
        var action = new UpstreamTestCaseResolveIPv6HostAction("ip6-localhost");

        Assert.IsNull(action.Perform(Workspace()));
        resolver.Answer = false;
        var failure = action.Perform(Workspace());

        Assert.AreEqual("Resolving IPv6 'ip6-localhost' did not work", failure);
        Assert.AreEqual(failure, action.PrecheckOutput(failure!));
        CollectionAssert.AreEqual(new[] { "ip6-localhost", "ip6-localhost" }, resolver.Asked);
    }

    [TestMethod]
    [DataRow(-922349651L, -922349651L, true)]
    [DataRow(960898200L, 960898200L, true)]
    [DataRow(1234567890L, 1234567891L, false)]
    [DataRow(-922349651L, -922349650L, false)]
    public void Perform_RequireFileTime_ComparesWholeUnixSeconds(long dated, long expected, bool passes)
    {
        var path = Path.Combine(CaseDirectory, "log", "1683");
        files.Files[path] = [];
        files.Times[path] = DateTimeOffset.FromUnixTimeSeconds(dated);

        var failure = new UpstreamTestCaseRequireFileTimeAction("%LOGDIR/%TESTNUMBER", expected).Perform(Workspace());

        Assert.AreEqual(passes, failure is null);
    }

    [TestMethod]
    public void Perform_RequireFileTime_RoundsAFractionOfASecondDown()
    {
        var path = Path.Combine(CaseDirectory, "log", "f");
        files.Files[path] = [];
        files.Times[path] = DateTimeOffset.FromUnixTimeSeconds(-5).AddMilliseconds(900);

        Assert.IsNull(new UpstreamTestCaseRequireFileTimeAction("%LOGDIR/f", -5).Perform(Workspace()));
    }

    [TestMethod]
    public void Perform_RequireFileTime_FailsWhenTheFileIsMissing() =>
        Assert.IsNotNull(new UpstreamTestCaseRequireFileTimeAction("%LOGDIR/f", 0).Perform(Workspace()));

    [TestMethod]
    public void Perform_WriteNumberedFiles_WritesAHundredFilesHoldingTheExactText()
    {
        Assert.IsNull(new UpstreamTestCaseWriteNumberedFilesAction("%LOGDIR/exist%TESTNUMBER", Text).Perform(Workspace()));

        Assert.HasCount(100, files.Files);
        foreach (var number in Enumerable.Range(1, 100))
        {
            var path = Path.Combine(CaseDirectory, "log", $"exist1683.{number}");
            Assert.AreEqual(Text, UpstreamTestCaseText.Text(files.Files[path]));
        }
    }

    [TestMethod]
    public void Perform_RequireNumberedFiles_PassesOnlyWhenEveryFileHoldsExactlyTheText()
    {
        var write = new UpstreamTestCaseWriteNumberedFilesAction("%LOGDIR/exist%TESTNUMBER", Text);
        var require = new UpstreamTestCaseRequireNumberedFilesAction("%LOGDIR/exist%TESTNUMBER", Text);
        Assert.IsNotNull(require.Perform(Workspace()));
        write.Perform(Workspace());
        Assert.IsNull(require.Perform(Workspace()));

        var last = Path.Combine(CaseDirectory, "log", "exist1683.100");
        files.Files[last] = UpstreamTestCaseText.Bytes(Text + "\n");
        Assert.AreEqual($"incorrect {last}", require.Perform(Workspace()));
        files.Files[last] = UpstreamTestCaseText.Bytes("to stay the sam");
        Assert.IsNotNull(require.Perform(Workspace()));
        files.Files.Remove(last);
        Assert.IsNotNull(require.Perform(Workspace()));
    }

    [TestMethod]
    public void Perform_NullWorkspace_Throws()
    {
        UpstreamTestCaseCheckAction[] actions =
        [
            new UpstreamTestCaseRequireLoopbackHostAddressAction("m"),
            new UpstreamTestCaseRequireClientAddressAction("CLIENTIP", "a", "m"),
            new UpstreamTestCaseResolveIPv6HostAction("h"),
            new UpstreamTestCaseRequireFileTimeAction("p", 0),
            new UpstreamTestCaseWriteNumberedFilesAction("p", "t"),
            new UpstreamTestCaseRequireNumberedFilesAction("p", "t"),
        ];

        foreach (var action in actions)
        {
            Assert.ThrowsExactly<ArgumentNullException>(() => action.Perform(null!));
        }
    }

    [TestMethod]
    public void Checks_Case8WithANonLoopbackHost_SkipsPrecheckWithTheLinesMessage()
    {
        variables["HOSTIP"] = "10.1.2.3";
        using var checks = new UpstreamTestCaseChecks(8, UnitTestImportedCases.For("win-x64", 8).TestCase, Workspace());

        var result = checks.RunPrecheck();

        Assert.IsNotNull(result);
        Assert.AreEqual("precheck:Test only works for HOSTIPs ending with .0.0.1", result.Reason);
    }

    [TestMethod]
    public void Checks_CasesWhoseChecksPass_DoNotSkipOrFail()
    {
        foreach (var number in new[] { 8, 241, 1082, 1083, 1683 })
        {
            using var checks = new UpstreamTestCaseChecks(number, UnitTestImportedCases.For("win-x64", number).TestCase, Workspace());

            Assert.IsNull(checks.RunPrecheck(), $"test{number}");
        }

        using var postchecks = new UpstreamTestCaseChecks(1683, UnitTestImportedCases.For("win-x64", 1683).TestCase, Workspace());
        Assert.IsNull(postchecks.RunPostcheck());
    }

    [TestMethod]
    public void Checks_Case241WithNoIPv6Name_SkipsWithWhatResolveSays()
    {
        resolver.Answer = false;
        using var checks = new UpstreamTestCaseChecks(241, UnitTestImportedCases.For("win-x64", 241).TestCase, Workspace());

        Assert.AreEqual("precheck:Resolving IPv6 'ip6-localhost' did not work", checks.RunPrecheck()!.Reason);
    }

    [TestMethod]
    public void Checks_Case1683_WritesThenVerifiesAndAFileChangedFailsThePostcheck()
    {
        files.Directories.Add(Path.Combine(CaseDirectory, "log"));
        using var checks = new UpstreamTestCaseChecks(1683, UnitTestImportedCases.For("win-x64", 1683).TestCase, Workspace());

        Assert.IsNotNull(checks.RunPostcheck());
        Assert.IsNull(checks.RunPrecheck());
        Assert.IsNull(checks.RunPostcheck());
        files.Files[Path.Combine(CaseDirectory, "log", "exist1683.7")] = [];
        Assert.IsNotNull(checks.RunPostcheck());
    }

    [TestMethod]
    public void Checks_FileTimeCases_PassTheirPostcheckOnlyWhenDated()
    {
        foreach (var (number, name, seconds) in new[] { (762, "762", -922349651L), (1443, "1443", 960898200L), (1444, "curl1444.out", 1234567890L) })
        {
            variables["TESTNUMBER"] = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
            using var checks = new UpstreamTestCaseChecks(number, UnitTestImportedCases.For("win-x64", number).TestCase, Workspace());
            var path = Path.Combine(CaseDirectory, "log", name);
            Assert.IsNotNull(checks.RunPostcheck(), $"test{number}");
            files.Files[path] = [];
            files.Times[path] = DateTimeOffset.FromUnixTimeSeconds(seconds);
            Assert.IsNull(checks.RunPostcheck(), $"test{number}");
            files.Times[path] = DateTimeOffset.FromUnixTimeSeconds(seconds + 1);
            Assert.IsNotNull(checks.RunPostcheck(), $"test{number}");
        }
    }

    private UpstreamTestCaseCheckWorkspace Workspace() => new(files, CaseDirectory, variables, resolver);
}
