namespace Surl.Conformance.UpstreamTestCases;

[TestClass]
public sealed class UpstreamTestCaseCheckLinesTests
{
    private const string Log = "%PWD/%LOGDIR/";

    [TestMethod]
    public void RecognisePrecheck_Case610_IsMakeDirectory() => AssertActions(
        Precheck(610),
        new UpstreamTestCaseMakeDirectoryAction(Log + "test%TESTNUMBER.dir"));

    [TestMethod]
    public void RecognisePostcheck_Case611_IsRemoveDirectory() => AssertActions(
        Postcheck(611),
        new UpstreamTestCaseRemoveDirectoryAction(Log + "test%TESTNUMBER.new"));

    [TestMethod]
    public void RecognisePostcheck_Case608_IsRequireGoneThenMove() => AssertActions(
        Postcheck(608),
        new UpstreamTestCaseRequireGoneAction(Log + "file%TESTNUMBER.txt"),
        new UpstreamTestCaseMoveFileAction(Log + "file%TESTNUMBER-renamed.txt", Log + "file%TESTNUMBER.txt"));

    [TestMethod]
    public void RecognisePostcheck_Case625_IsMovesRemovalsAndRemoveFile() => AssertActions(
        Postcheck(625),
        new UpstreamTestCaseMoveFileAction(Log + "test%TESTNUMBER.a/upload.%TESTNUMBER", Log + "upload.%TESTNUMBER"),
        new UpstreamTestCaseRemoveDirectoryAction(Log + "test%TESTNUMBER.a"),
        new UpstreamTestCaseRemoveFileAction(Log + "test%TESTNUMBER.b/upload.%TESTNUMBER"),
        new UpstreamTestCaseRemoveDirectoryAction(Log + "test%TESTNUMBER.b"));

    [TestMethod]
    public void RecognisePrecheck_Case613_IsPrepare() => AssertActions(
        Precheck(613),
        new UpstreamTestCasePrepareListingDirectoryAction(Log + "test%TESTNUMBER.dir"));

    [TestMethod]
    public void RecognisePostcheck_Case613_IsPostprocessWithAListing() => AssertActions(
        Postcheck(613),
        new UpstreamTestCasePostprocessListingDirectoryAction(Log + "test%TESTNUMBER.dir", Log + "curl%TESTNUMBER.out", null));

    [TestMethod]
    public void RecognisePostcheck_Case615_IsPostprocessWithTheDirectoryAlone() => AssertActions(
        Postcheck(615),
        new UpstreamTestCasePostprocessListingDirectoryAction(Log + "test%TESTNUMBER.dir", null, null));

    [TestMethod]
    public void RecognisePostcheck_Case1446_IsPostprocessWithATime() => AssertActions(
        Postcheck(1446),
        new UpstreamTestCasePostprocessListingDirectoryAction(Log + "test%TESTNUMBER.dir", "%LOGDIR/curl%TESTNUMBER.out", 978264000));

    [TestMethod]
    [DataRow("%PERL %SRCDIR/libtest/other.pl x\n")]
    [DataRow("%PERL %SRCDIR/libtest/test610.pl\n")]
    [DataRow("%PERL %SRCDIR/libtest/test610.pl chmod %LOGDIR/f\n")]
    [DataRow("%PERL %SRCDIR/libtest/test610.pl mkdir %LOGDIR/f \n")]
    [DataRow("%PERL %SRCDIR/libtest/test610.pl mkdir /tmp/f\n")]
    [DataRow("%PERL %SRCDIR/libtest/test610.pl rm %LOGDIR/../f\n")]
    [DataRow("%PERL %SRCDIR/libtest/test610.pl rm %LOGDIR/./f\n")]
    [DataRow("%PERL %SRCDIR/libtest/test%TESTNUMBER.pl rm %LOGDIR/f\n")]
    [DataRow("%PERL %SRCDIR/libtest/test613.pl rm %LOGDIR/f\n")]
    [DataRow("%PERL %SRCDIR/libtest/test610.pl prepare %LOGDIR/f\n")]
    [DataRow(" %PERL %SRCDIR/libtest/test610.pl rm %LOGDIR/f\n")]
    [DataRow("%PERL %SRCDIR/libtest/test610.pl rm %LOGDIR/f\nsecond\n")]
    public void RecognisePrecheckAndPostcheck_AnotherLine_AreUnrecognised(string text)
    {
        var part = Part(text);

        Assert.IsNull(UpstreamTestCaseCheckLines.RecognisePrecheck(42, part));
        Assert.IsNull(UpstreamTestCaseCheckLines.RecognisePostcheck(42, part));
    }

    [TestMethod]
    public void RecognisePrecheck_APostprocessLine_IsUnrecognised() => Assert.IsNull(
        UpstreamTestCaseCheckLines.RecognisePrecheck(42, Part("%PERL %SRCDIR/libtest/test613.pl postprocess %LOGDIR/d\n")));

    [TestMethod]
    public void RecognisePostcheck_APrepareLine_IsUnrecognised() => Assert.IsNull(
        UpstreamTestCaseCheckLines.RecognisePostcheck(42, Part("%PERL %SRCDIR/libtest/test613.pl prepare %LOGDIR/d\n")));

    [TestMethod]
    public void RecognisePrecheckAndPostcheck_NullPart_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => UpstreamTestCaseCheckLines.RecognisePrecheck(42, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => UpstreamTestCaseCheckLines.RecognisePostcheck(42, null!));
    }

    [TestMethod]
    public void RecognisePrecheck_Case8_IsTheLoopbackHostAddressCheck() => AssertActions(
        Precheck(8),
        new UpstreamTestCaseRequireLoopbackHostAddressAction("Test only works for HOSTIPs ending with .0.0.1"));

    [TestMethod]
    public void RecognisePrecheck_Case1082_IsTheClientAddressCheck() => AssertActions(
        Precheck(1082),
        new UpstreamTestCaseRequireClientAddressAction("CLIENTIP", "127.0.0.1", "Test requires default test client host address"));

    [TestMethod]
    public void RecognisePrecheck_Case241_IsTheResolve() => AssertActions(
        Precheck(241),
        new UpstreamTestCaseResolveIPv6HostAction("ip6-localhost"));

    [TestMethod]
    public void RecognisePrecheck_Case1083_IsTheClientAddressCheckThenTheResolve() => AssertActions(
        Precheck(1083),
        new UpstreamTestCaseRequireClientAddressAction("CLIENT6IP", "[::1]", "Test requires default test client host address"),
        new UpstreamTestCaseResolveIPv6HostAction("ip6-localhost"));

    [TestMethod]
    [DataRow(762, "%LOGDIR/%TESTNUMBER", -922349651L)]
    [DataRow(1443, "%LOGDIR/%TESTNUMBER", 960898200L)]
    [DataRow(1444, "%LOGDIR/curl%TESTNUMBER.out", 1234567890L)]
    public void RecognisePostcheck_FileTimeCases_AreTheFileTimeCheck(int number, string path, long seconds) => AssertActions(
        Postcheck(number),
        new UpstreamTestCaseRequireFileTimeAction(path, seconds));

    [TestMethod]
    public void RecognisePrecheckAndPostcheck_Case1683_AreTheNumberedFilesWriteAndCheck()
    {
        AssertActions(Precheck(1683), new UpstreamTestCaseWriteNumberedFilesAction("%LOGDIR/exist%TESTNUMBER", "to stay the same"));
        AssertActions(Postcheck(1683), new UpstreamTestCaseRequireNumberedFilesAction("%LOGDIR/exist%TESTNUMBER", "to stay the same"));
    }

    [TestMethod]
    public void RecognisePrecheckAndPostcheck_NearMissesOfTheCasesLines_AreUnrecognised()
    {
        foreach (var number in new[] { 8, 241, 1082, 1083, 1683 })
        {
            foreach (var near in NearMisses(PrecheckLine(number)).Where(near => near != PrecheckLine(number)))
            {
                Assert.IsNull(UpstreamTestCaseCheckLines.RecognisePrecheck(number, Part(near)), near);
                Assert.IsNull(UpstreamTestCaseCheckLines.RecognisePostcheck(number, Part(near)), near);
            }
        }

        foreach (var number in new[] { 762, 1444, 1683 })
        {
            foreach (var near in NearMisses(PostcheckLine(number)).Where(near => near != PostcheckLine(number)))
            {
                Assert.IsNull(UpstreamTestCaseCheckLines.RecognisePrecheck(number, Part(near)), near);
                Assert.IsNull(UpstreamTestCaseCheckLines.RecognisePostcheck(number, Part(near)), near);
            }
        }
    }

    [TestMethod]
    public void RecognisePrecheckAndPostcheck_APostcheckLineAsAPrecheckAndTheReverse_AreUnrecognised()
    {
        Assert.IsNull(UpstreamTestCaseCheckLines.RecognisePrecheck(762, Part(PostcheckLine(762))));
        Assert.IsNull(UpstreamTestCaseCheckLines.RecognisePostcheck(8, Part(PrecheckLine(8))));
        Assert.IsNull(UpstreamTestCaseCheckLines.RecognisePostcheck(1683, Part(PrecheckLine(1683))));
        Assert.IsNull(UpstreamTestCaseCheckLines.RecognisePrecheck(1683, Part(PostcheckLine(1683))));
    }

    [TestMethod]
    public void RecognisePostcheck_AFileTimeTooLongForALong_IsUnrecognised() => Assert.IsNull(
        UpstreamTestCaseCheckLines.RecognisePostcheck(
            762, Part(PostcheckLine(762).Replace("-922349651", "99999999999999999999", StringComparison.Ordinal))));

    // One-character-class changes to a line: a different expression, a path outside the log
    // directory, a message that would need Perl escaping, an extra word.
    private static IEnumerable<string> NearMisses(string line)
    {
        yield return line + " ";
        yield return " " + line;
        yield return line.Replace("%PERL", "%PERL2", StringComparison.Ordinal);
        yield return line.Replace("%LOGDIR", "/tmp", StringComparison.Ordinal);
        yield return line.Replace("%LOGDIR/", "%LOGDIR/../", StringComparison.Ordinal);
        yield return line.Replace("'", "$", StringComparison.Ordinal).Replace("\"", "$", StringComparison.Ordinal);
        yield return line.Replace("ne", "eq", StringComparison.Ordinal).Replace("!=", "==", StringComparison.Ordinal);
        yield return line.Replace("ip6-localhost", "localhost", StringComparison.Ordinal);
        yield return line.Replace("to stay the same", "to stay the $same", StringComparison.Ordinal);
        yield return line.Replace("1..100", "1..99", StringComparison.Ordinal);
    }

    private static string PrecheckLine(int number) =>
        UnitTestImportedCases.For("win-x64", number).TestCase.FindPart("client", "precheck")!.Lines[0].TrimEnd('\n');

    private static string PostcheckLine(int number) =>
        UnitTestImportedCases.For("win-x64", number).TestCase.FindPart("verify", "postcheck")!.Lines[0].TrimEnd('\n');
    private static IReadOnlyList<UpstreamTestCaseCheckAction>? Precheck(int number) =>
        UpstreamTestCaseCheckLines.RecognisePrecheck(number, UnitTestImportedCases.For("win-x64", number).TestCase.FindPart("client", "precheck")!);

    private static IReadOnlyList<UpstreamTestCaseCheckAction>? Postcheck(int number) =>
        UpstreamTestCaseCheckLines.RecognisePostcheck(number, UnitTestImportedCases.For("win-x64", number).TestCase.FindPart("verify", "postcheck")!);

    private static UpstreamTestCasePart Part(string text) => new(
        "precheck", new Dictionary<string, string>(StringComparer.Ordinal), text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line + "\n").ToList());

    private static void AssertActions(IReadOnlyList<UpstreamTestCaseCheckAction>? actual, params UpstreamTestCaseCheckAction[] expected)
    {
        Assert.IsNotNull(actual);
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }
}
