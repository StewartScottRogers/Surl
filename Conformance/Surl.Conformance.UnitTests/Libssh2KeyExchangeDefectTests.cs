namespace Surl.Conformance;

[TestClass]
public sealed class Libssh2KeyExchangeDefectTests
{
    private const string Stderr = "curl: (2) Failure establishing ssh session: -8, Unable to exchange encryption keys\n";

    [TestMethod]
    public void Matches_WindowsExit2WithTheMessage_IsTheDefect() =>
        Assert.IsTrue(Libssh2KeyExchangeDefect.Matches(true, 2, Stderr));

    [TestMethod]
    public void Matches_NotWindows_IsNotTheDefect() =>
        Assert.IsFalse(Libssh2KeyExchangeDefect.Matches(false, 2, Stderr));

    [TestMethod]
    public void Matches_AnotherExitCode_IsNotTheDefect() =>
        Assert.IsFalse(Libssh2KeyExchangeDefect.Matches(true, 67, Stderr));

    [TestMethod]
    [DataRow("")]
    [DataRow("curl: (2) Failure establishing ssh session: -5, Unable to exchange encryption keys")]
    [DataRow("curl: (2) Failure establishing ssh session: -8, Timeout")]
    public void Matches_AnotherMessage_IsNotTheDefect(string standardError) =>
        Assert.IsFalse(Libssh2KeyExchangeDefect.Matches(true, 2, standardError));
}
