using Surl.Tls13;

namespace Surl.Networking;

[TestClass]
public sealed class ThrowawayEchKeyTests
{
    [TestMethod]
    public void Create_PublicName_GivesTheConfigurationAdr0240Describes()
    {
        using var random = new UnitTestFirstByteRandom(9);

        var key = ThrowawayEchKey.Create("public.test", random);

        var contents = EchConfigList.Read(EchConfigList.Write([key.Config]))[0].Contents!;
        Assert.AreEqual(9, contents.ConfigId);
        Assert.AreEqual(0x0020, contents.KemId);
        Assert.AreEqual(32, contents.PublicKey.Length);
        CollectionAssert.AreEqual(
            new[] { new EchCipherSuite(1, 1), new EchCipherSuite(1, 3) }, contents.CipherSuites.ToArray());
        Assert.AreEqual(64, contents.MaximumNameLength);
        Assert.AreEqual("public.test", contents.PublicName);
        Assert.IsEmpty(contents.Extensions);
    }

    [TestMethod]
    public void Create_SameRandomness_GivesTheSameConfiguration()
    {
        using var first = new UnitTestFirstByteRandom(1);
        using var second = new UnitTestFirstByteRandom(1);

        CollectionAssert.AreEqual(
            ThrowawayEchKey.Create("public.test", first).Config.Encoded.ToArray(),
            ThrowawayEchKey.Create("public.test", second).Config.Encoded.ToArray());
    }

    [TestMethod]
    public void Create_NullArgument_Throws()
    {
        using var random = new UnitTestFirstByteRandom(1);

        Assert.ThrowsExactly<ArgumentNullException>(() => ThrowawayEchKey.Create(null!, random));
        Assert.ThrowsExactly<ArgumentNullException>(() => ThrowawayEchKey.Create("public.test", null!));
    }
}
