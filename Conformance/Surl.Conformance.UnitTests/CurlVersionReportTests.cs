namespace Surl.Conformance;

[TestClass]
public sealed class CurlVersionReportTests
{
    [TestMethod]
    public void Parse_PortVersionOutput_ReadsItsLinesAsRuntestsDoes()
    {
        var report = CurlVersionReport.Parse(CurlVersionSamples.PortVersionOutput);

        Assert.AreEqual("curl 8.22.0 (x86_64-w64-mingw32) libcurl/8.22.0 Schannel", report.VersionLine);
        Assert.AreEqual("8.22.0", report.Version);
        Assert.AreEqual("8.22.0", report.VersionNumber);
        Assert.HasCount(27, report.Protocols);
        Assert.AreEqual("dict", report.Protocols[0]);
        Assert.DoesNotContain("smb", report.Protocols);
        CollectionAssert.Contains(report.Features.ToList(), "brotli");
    }

    [TestMethod]
    public void Parse_DevelopmentVersion_KeepsTheTokenAndCutsTheNumberToDigitsAndDots()
    {
        var report = CurlVersionReport.Parse("curl 8.23.0-DEV (Linux) libcurl/8.23.0-DEV\n");

        Assert.AreEqual("8.23.0-DEV", report.Version);
        Assert.AreEqual("8.23.0", report.VersionNumber);
        Assert.IsEmpty(report.Protocols);
        Assert.IsEmpty(report.Features);
    }

    [TestMethod]
    public void Parse_NoCurlLine_ThrowsFormatException()
    {
        Assert.ThrowsExactly<FormatException>(() => CurlVersionReport.Parse("Protocols: http\n"));
        Assert.ThrowsExactly<ArgumentNullException>(() => CurlVersionReport.Parse(null!));
    }

    [TestMethod]
    public void FromPin_ReferencePin_TakesThePinsVersionProtocolsAndFeatures()
    {
        var pin = PinnedUpstreamCurl.ReferencePins().Single(candidate => candidate.Platform == "win-x64");

        var report = CurlVersionReport.FromPin(pin);

        Assert.AreEqual(pin.Version, report.VersionLine);
        Assert.AreEqual("8.21.0", report.Version);
        Assert.AreEqual("8.21.0", report.VersionNumber);
        Assert.AreSame(pin.Protocols, report.Protocols);
        Assert.AreSame(pin.Features, report.Features);
    }

    [TestMethod]
    public void FromPin_PinWithoutAVersionLine_HasAnEmptyVersion()
    {
        var pin = new PinnedUpstreamCurlBuild("win-x64", "/curl", "AB", string.Empty, [], UpstreamCurlBuildRole.Reference);

        var report = CurlVersionReport.FromPin(pin);

        Assert.AreEqual(string.Empty, report.Version);
        Assert.AreEqual(string.Empty, report.VersionNumber);
        Assert.ThrowsExactly<ArgumentNullException>(() => CurlVersionReport.FromPin(null!));
    }
}
