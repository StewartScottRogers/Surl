namespace Surl.Conformance;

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
