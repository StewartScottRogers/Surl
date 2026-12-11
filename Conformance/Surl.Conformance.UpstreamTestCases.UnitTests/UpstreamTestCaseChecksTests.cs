namespace Surl.Conformance.UpstreamTestCases;

[TestClass]
public sealed class UpstreamTestCaseChecksTests
{
    private static readonly string CaseDirectory = Path.GetFullPath("case");

    private static readonly string LogDirectory = Path.Combine(CaseDirectory, "log");

    private readonly UnitTestInMemoryCheckFiles files = new();

    private readonly UnitTestHostResolver resolver = new();

    public UpstreamTestCaseChecksTests() => files.Directories.Add(LogDirectory);

    [TestMethod]
    public void Perform_MakeDirectory_CreatesItAndFailsWhenItExistsOrItsParentDoesNot()
    {
        var action = new UpstreamTestCaseMakeDirectoryAction("%LOGDIR/d");

        Assert.IsNull(action.Perform(Workspace(613)));

        Assert.Contains(Log("d"), files.Directories);
        Assert.IsNotNull(action.Perform(Workspace(613)));
        Assert.IsNotNull(new UpstreamTestCaseMakeDirectoryAction("%LOGDIR/no/d").Perform(Workspace(613)));
        files.Files[Log("f")] = [];
        Assert.IsNotNull(new UpstreamTestCaseMakeDirectoryAction("%LOGDIR/f").Perform(Workspace(613)));
    }

    [TestMethod]
    public void Perform_RemoveDirectory_DeletesItAndFailsWhenItIsNone()
    {
        files.Directories.Add(Log("d"));
        var action = new UpstreamTestCaseRemoveDirectoryAction("%LOGDIR/d");

        Assert.IsNull(action.Perform(Workspace(613)));

        Assert.DoesNotContain(Log("d"), files.Directories);
        Assert.IsNotNull(action.Perform(Workspace(613)));
    }

    [TestMethod]
    public void Perform_RemoveFile_DeletesItAndFailsWhenItIsNone()
    {
        files.Files[Log("f")] = [];
        var action = new UpstreamTestCaseRemoveFileAction("%LOGDIR/f");

        Assert.IsNull(action.Perform(Workspace(613)));

        Assert.IsEmpty(files.Files);
        Assert.IsNotNull(action.Perform(Workspace(613)));
    }

    [TestMethod]
    public void Perform_MoveFile_ReplacesTheDestinationAndFailsWithoutASourceOrOntoADirectory()
    {
        files.Files[Log("a")] = [1];
        files.Files[Log("b")] = [2];
        var action = new UpstreamTestCaseMoveFileAction("%LOGDIR/a", "%LOGDIR/b");

        Assert.IsNull(action.Perform(Workspace(613)));

        CollectionAssert.AreEqual(new byte[] { 1 }, files.Files[Log("b")]);
        Assert.HasCount(1, files.Files);
        Assert.IsNotNull(action.Perform(Workspace(613)));
        files.Directories.Add(Log("d"));
        Assert.IsNotNull(new UpstreamTestCaseMoveFileAction("%LOGDIR/b", "%LOGDIR/d").Perform(Workspace(613)));
    }

    [TestMethod]
    public void Perform_RequireGone_FailsOnAnExistingFileOrDirectory()
    {
        var action = new UpstreamTestCaseRequireGoneAction("%PWD/%LOGDIR/p");

        Assert.IsNull(action.Perform(Workspace(613)));
        files.Files[Log("p")] = [];
        Assert.IsNotNull(action.Perform(Workspace(613)));
        files.Files.Clear();
        files.Directories.Add(Log("p"));
        Assert.IsNotNull(action.Perform(Workspace(613)));
    }

    [TestMethod]
    public void Perform_Prepare_MakesTheFilesTest613PlMakesAndMarksOneReadOnly()
    {
        var action = new UpstreamTestCasePrepareListingDirectoryAction("%LOGDIR/d");

        Assert.IsNull(action.Perform(Workspace(613)));

        var directory = Log("d");
        CollectionAssert.AreEquivalent(new[] { LogDirectory, directory, Path.Combine(directory, "asubdir") }, files.Directories.ToArray());
        AssertFile("plainfile.txt", "Test file to support curl test suite\n", 37, 946728000);
        AssertFile("emptyfile.txt", string.Empty, 0, 946728000);
        AssertFile("rofile.txt", "Read-only test file to support curl test suite\n", 47, 978264000);
        Assert.HasCount(3, files.Files);
        CollectionAssert.AreEqual(new[] { Path.Combine(directory, "rofile.txt") }, files.ReadOnly.ToArray());
        Assert.IsNotNull(action.Perform(Workspace(613)));
    }

    [TestMethod]
    public void Perform_PostprocessWithAListing_RemovesTheDirectoryAndRewritesTheListing()
    {
        Prepare();
        files.Files[Log("out")] = UpstreamTestCaseText.Bytes("drwxr-xr-x    2 0        0            4096 Dec  3 10:00 .\n");

        var failure = new UpstreamTestCasePostprocessListingDirectoryAction("%LOGDIR/d", "%LOGDIR/out", null).Perform(Workspace(613));

        Assert.IsNull(failure);
        CollectionAssert.AreEqual(new[] { LogDirectory }, files.Directories.ToArray());
        Assert.IsEmpty(files.Files[Log("out")]);
    }

    [TestMethod]
    public void Perform_PostprocessAfterTheCaseMarkedAnotherFileReadOnly_StillRemovesTheDirectory()
    {
        Prepare();
        files.MakeReadOnly(Path.Combine(Log("d"), "plainfile.txt"));

        var failure = new UpstreamTestCasePostprocessListingDirectoryAction("%LOGDIR/d", null, null).Perform(Workspace(613));

        Assert.IsNull(failure);
        CollectionAssert.AreEqual(new[] { LogDirectory }, files.Directories.ToArray());
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("%LOGDIR/missing")]
    [DataRow("%LOGDIR/empty")]
    public void Perform_PostprocessWithoutAListing_ChangesNothingElse(string? file)
    {
        Prepare();
        files.Files[Log("empty")] = [];

        var failure = new UpstreamTestCasePostprocessListingDirectoryAction("%LOGDIR/d", file, null).Perform(Workspace(613));

        Assert.IsNull(failure);
        CollectionAssert.AreEqual(new[] { Log("empty") }, files.Files.Keys.ToArray());
    }

    [TestMethod]
    [DataRow("%LOGDIR/out", 978264000L, true)]
    [DataRow("%LOGDIR/out", 946728000L, false)]
    [DataRow("%LOGDIR/missing", 978264000L, false)]
    public void Perform_PostprocessWithATime_ChecksTheFilesTime(string file, long seconds, bool passes)
    {
        Prepare();
        files.Files[Log("out")] = [1];
        files.Times[Log("out")] = DateTimeOffset.FromUnixTimeSeconds(978264000);

        var failure = new UpstreamTestCasePostprocessListingDirectoryAction("%LOGDIR/d", file, seconds).Perform(Workspace(613));

        Assert.AreEqual(passes, failure is null);
        CollectionAssert.AreEqual(new byte[] { 1 }, files.Files[Log("out")]);
    }

    [TestMethod]
    public void Perform_PostprocessWithoutTheDirectory_Fails() => Assert.IsNotNull(
        new UpstreamTestCasePostprocessListingDirectoryAction("%LOGDIR/d", null, null).Perform(Workspace(613)));

    [TestMethod]
    public void RunPrecheckAndPostcheck_ImportedCase611_ActBeforeAndAfter()
    {
        using var checks = Checks(611);

        Assert.IsNull(checks.RunPrecheck());
        Assert.Contains(Log("test611.dir"), files.Directories);
        files.Directories.Add(Log("test611.new"));
        Assert.IsNull(checks.RunPostcheck());
        Assert.DoesNotContain(Log("test611.new"), files.Directories);
    }

    [TestMethod]
    public void RunPrecheck_FailedTest610Action_SkipsAsRunteststsCommandError()
    {
        files.Directories.Add(Log("test611.dir"));
        using var checks = Checks(611);

        var result = checks.RunPrecheck();

        Assert.AreEqual("test611 skip precheck:precheck command error", result?.ToString());
    }

    [TestMethod]
    public void RunPrecheck_FailedPrepare_SkipsWithTheFailureAsItsOutput()
    {
        files.Directories.Add(Log("test613.dir"));
        using var checks = Checks(613);

        var result = checks.RunPrecheck();

        Assert.AreEqual($"precheck:mkdir {Log("test613.dir")}: it exists, or its parent does not", result?.Reason);
    }

    [TestMethod]
    public void RunPostcheck_AnActionThatThrows_IsItsMessageAndEndsTheLine()
    {
        var upload = Path.Combine(Log("test624.dir"), "upload.624");
        files.Files[upload] = [1];
        files.Directories.Add(Log("test624.dir"));
        files.Files[Path.Combine(Log("test624.dir"), "left")] = [];
        using var checks = Checks(624);

        var failure = checks.RunPostcheck();

        Assert.AreEqual($"{Log("test624.dir")} is missing or not empty", failure);
        Assert.Contains(Log("upload.624"), files.Files.Keys);
    }

    [TestMethod]
    public void Dispose_AfterPrepare_MakesTheReadOnlyFileWritable()
    {
        var checks = Checks(1583);
        Assert.IsNull(checks.RunPrecheck());

        checks.Dispose();

        Assert.IsEmpty(files.ReadOnly);
        files.Files.Clear();
        checks.Dispose();
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("<precheck>\nsomething\n</precheck>\n")]
    public void RunPrecheckAndPostcheck_NoRecognisedCheck_DoNothing(string client)
    {
        var testCase = UpstreamTestCaseParser.Parse(
            UpstreamTestCaseText.Bytes($"<testcase>\n<client>\n{client}</client>\n<verify>\n{client.Replace("precheck", "postcheck", StringComparison.Ordinal)}</verify>\n</testcase>\n"),
            UpstreamTestCaseText.Environment());
        using var checks = new UpstreamTestCaseChecks(42, testCase, Workspace(42));

        Assert.IsNull(checks.RunPrecheck());
        Assert.IsNull(checks.RunPostcheck());
    }

    [TestMethod]
    public void Constructor_NullArguments_Throw()
    {
        var testCase = UnitTestImportedCases.For("win-x64", 611).TestCase;

        Assert.ThrowsExactly<ArgumentNullException>(() => new UpstreamTestCaseChecks(611, null!, Workspace(611)));
        Assert.ThrowsExactly<ArgumentNullException>(() => new UpstreamTestCaseChecks(611, testCase, null!));
    }

    [TestMethod]
    public void PerformAndCleanUp_NullWorkspace_Throw()
    {
        UpstreamTestCaseCheckAction[] actions =
        [
            new UpstreamTestCaseMakeDirectoryAction("a"),
            new UpstreamTestCaseRemoveDirectoryAction("a"),
            new UpstreamTestCaseRemoveFileAction("a"),
            new UpstreamTestCaseMoveFileAction("a", "b"),
            new UpstreamTestCaseRequireGoneAction("a"),
            new UpstreamTestCasePrepareListingDirectoryAction("a"),
            new UpstreamTestCasePostprocessListingDirectoryAction("a", null, null),
        ];

        foreach (var action in actions)
        {
            Assert.ThrowsExactly<ArgumentNullException>(() => action.Perform(null!));
        }

        Assert.ThrowsExactly<ArgumentNullException>(() => actions[5].CleanUp(null!));
    }

    [TestMethod]
    public void PrecheckSaid_SeveralLines_IsTheFirstWithoutItsNewline()
    {
        Assert.AreEqual("precheck:first", UpstreamTestCaseSkipReasons.PrecheckSaid("first\r\nsecond\n"));
        Assert.ThrowsExactly<ArgumentNullException>(() => UpstreamTestCaseSkipReasons.PrecheckSaid(null!));
    }

    private UpstreamTestCaseChecks Checks(int number) =>
        new(number, UnitTestImportedCases.For("win-x64", number).TestCase, Workspace(number));

    private UpstreamTestCaseCheckWorkspace Workspace(int number) => new(
        files,
        CaseDirectory,
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["LOGDIR"] = "log",
            ["PWD"] = CaseDirectory,
            ["TESTNUMBER"] = number.ToString(System.Globalization.CultureInfo.InvariantCulture),
        },
        resolver);

    private static string Log(string name) => Path.Combine(LogDirectory, name);

    private void Prepare() => Assert.IsNull(new UpstreamTestCasePrepareListingDirectoryAction("%LOGDIR/d").Perform(Workspace(613)));

    private void AssertFile(string name, string text, int length, long seconds)
    {
        var path = Path.Combine(Log("d"), name);
        Assert.AreEqual(text, UpstreamTestCaseText.Text(files.Files[path]));
        Assert.HasCount(length, files.Files[path]);
        Assert.AreEqual(seconds, files.Times[path].ToUnixTimeSeconds());
    }
}
