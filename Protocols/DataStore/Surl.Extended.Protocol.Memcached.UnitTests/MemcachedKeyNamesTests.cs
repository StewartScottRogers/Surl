namespace Surl.Extended.Protocol.Memcached;

[TestClass]
public sealed class MemcachedKeyNamesTests
{
    [TestMethod]
    public void Of_ReadsUtf8AndWritesOtherBytesInHex()
    {
        Assert.AreEqual("café", MemcachedKeyNames.Of("café"u8));
        Assert.AreEqual("a\\xFFb\\xC3", MemcachedKeyNames.Of([0x61, 0xFF, 0x62, 0xC3]));
    }

    [TestMethod]
    public void Of_CutsTheNameAt256Characters() =>
        Assert.AreEqual(256, MemcachedKeyNames.Of(Enumerable.Repeat((byte)0xFF, 250).ToArray()).Length);
}
