namespace Surl.Conformance.UpstreamTestCases;

[TestClass]
public sealed class UpstreamTestCaseSftpListingTests
{
    [TestMethod]
    public void Canonicalise_AListingOfThePreparedDirectory_IsCase613sDatacheck()
    {
        const string Listing =
            "-rw-r--r--    1 0        0              37 Jan  1  2000 plainfile.txt\n"
            + "drwxr-xr-x    2 0        0            4096 Dec  3 10:00 .\n"
            + "-r--r--r--    1 0        0              47 Dec 31  2000 rofile.txt\n"
            + "drwxr-xr-x    3 0        0            4096 Dec  3 10:00 ..\n"
            + "-rw-r--r--    1 0        0               0 Jan  1  2000 emptyfile.txt\n"
            + "drwxr-xr-x    2 0        0            4096 Dec  3 10:00 asubdir\n";
        var datacheck = UnitTestImportedCases.For("win-x64", 613).TestCase.FindPart("reply", "datacheck")!;

        var canonical = Canonicalise(Listing);

        Assert.AreEqual(UpstreamTestCaseText.Text(datacheck.Content), canonical);
    }

    [TestMethod]
    public void Canonicalise_ALineThatIsNeitherFileNorDirectory_IsKeptAndAShortOneSortsFirst()
    {
        const string Listing = "-rw-r--r--    1 0        0               1 Jan  1  2000 a\ntotal 3\n";

        var canonical = Canonicalise(Listing);

        Assert.AreEqual("total 3\n-rw???????    1 U         U               1 Jan  1  2000 a\n", canonical);
    }

    [TestMethod]
    public void Canonicalise_Null_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => UpstreamTestCaseSftpListing.Canonicalise(null!));

    private static string Canonicalise(string listing) =>
        UpstreamTestCaseText.Text(UpstreamTestCaseSftpListing.Canonicalise(UpstreamTestCaseText.Bytes(listing)));
}
