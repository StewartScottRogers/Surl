using System.Net;
using System.Net.Sockets;

namespace Surl.Protocol.Abstractions;

[TestClass]
public sealed class NamedPipePeerTests
{
    [TestMethod]
    public void Constructor_PipeName_IsKeptAndHasNoIpAddress()
    {
        EndPoint peer = new NamedPipePeer("surl-test");

        Assert.AreEqual("surl-test", ((NamedPipePeer)peer).PipeName);
        Assert.AreEqual(AddressFamily.Unspecified, peer.AddressFamily);
        Assert.IsNotInstanceOfType<IPEndPoint>(peer);
    }

    [TestMethod]
    public void ToString_IsNpipeAndTheName()
    {
        Assert.AreEqual("npipe:surl-test", new NamedPipePeer("surl-test").ToString());
    }

    [TestMethod]
    public void Constructor_EmptyName_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new NamedPipePeer(string.Empty));
    }

    [TestMethod]
    public void Constructor_NullName_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new NamedPipePeer(null!));
    }
}
