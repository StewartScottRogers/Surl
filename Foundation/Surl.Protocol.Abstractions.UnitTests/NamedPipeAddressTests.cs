namespace Surl.Protocol.Abstractions;

[TestClass]
public sealed class NamedPipeAddressTests
{
    [TestMethod]
    public void Constructor_BareName_KeepsItAndPrintsEveryForm()
    {
        var address = new NamedPipeAddress("surl-test");

        Assert.AreEqual("surl-test", address.Name);
        Assert.IsFalse(address.IsChosenName);
        Assert.AreEqual(@"\\.\pipe\surl-test", address.PipePath);
        Assert.AreEqual("npipe:////./pipe/surl-test", address.NamedPipeUrl);
    }

    [TestMethod]
    [DataRow(@"\\.\pipe\surl-test")]
    [DataRow(@"\\.\PIPE\surl-test")]
    public void Constructor_FullName_RemovesThePrefixWithoutRegardToCase(string written)
    {
        var address = new NamedPipeAddress(written);

        Assert.AreEqual("surl-test", address.Name);
        Assert.AreEqual(new NamedPipeAddress("surl-test"), address);
    }

    [TestMethod]
    public void Constructor_Star_AsksForAChosenName()
    {
        var address = new NamedPipeAddress("*");

        Assert.IsTrue(address.IsChosenName);
        Assert.AreEqual("*", address.Name);
    }

    [TestMethod]
    public void Constructor_LongestName_IsAccepted()
    {
        var address = new NamedPipeAddress(new string('a', 256));

        Assert.AreEqual(256, address.Name.Length);
    }

    [TestMethod]
    [DataRow("", "the pipe name is empty")]
    [DataRow(@"\\.\pipe\", "the pipe name is empty")]
    [DataRow("a\\b", "the pipe name holds a backslash")]
    [DataRow(@"\\.\pipe\a\b", "the pipe name holds a backslash")]
    [DataRow("a/b", "the pipe name holds a slash")]
    [DataRow("a\tb", "the pipe name holds a control character")]
    [DataRow("a\0b", "the pipe name holds a control character")]
    public void TryCreate_InvalidName_GivesTheReason(string name, string expectedReason)
    {
        var read = NamedPipeAddress.TryCreate(name, out var address, out var reason);

        Assert.IsFalse(read);
        Assert.IsNull(address);
        Assert.AreEqual(expectedReason, reason);
    }

    [TestMethod]
    public void TryCreate_TooLongName_GivesTheReason()
    {
        var read = NamedPipeAddress.TryCreate(new string('a', 257), out var address, out var reason);

        Assert.IsFalse(read);
        Assert.IsNull(address);
        Assert.AreEqual("the pipe name is longer than 256 characters", reason);
    }

    [TestMethod]
    public void TryCreate_Null_IsRefusedAsEmpty()
    {
        var read = NamedPipeAddress.TryCreate(null, out _, out var reason);

        Assert.IsFalse(read);
        Assert.AreEqual("the pipe name is empty", reason);
    }

    [TestMethod]
    public void TryCreate_ValidName_GivesTheAddressAndNoReason()
    {
        var read = NamedPipeAddress.TryCreate(@"\\.\pipe\docker", out var address, out var reason);

        Assert.IsTrue(read);
        Assert.IsNull(reason);
        Assert.AreEqual("docker", address!.Name);
    }

    [TestMethod]
    public void Constructor_InvalidName_ThrowsWithTheReason()
    {
        var exception = Assert.ThrowsExactly<ArgumentException>(() => new NamedPipeAddress("a/b"));

        StringAssert.Contains(exception.Message, "the pipe name holds a slash");
    }

    [TestMethod]
    public void Constructor_NullName_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new NamedPipeAddress(null!));
    }
}
