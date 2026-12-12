using System.Security.Cryptography;

namespace Surl.Cryptography.Voprf.UnitTests;

[TestClass]
public sealed class ExpandMessageXmdTests
{
    private static readonly byte[] Tag = TestBytes.Ascii("QUUX-V01-CS02-with-expander-SHA256-128");

    [TestMethod]
    public void Expand_EveryRfc9380AppendixKVector_ReproducesTheUniformBytes()
    {
        Assert.HasCount(20, Rfc9380XmdVectors.All);

        foreach (var vector in Rfc9380XmdVectors.All)
        {
            var hash = new HashAlgorithmName(vector.Hash == "SHA256" ? "SHA256" : "SHA512");

            var uniform = ExpandMessageXmd.Expand(TestBytes.Ascii(vector.Message), TestBytes.Ascii(vector.DomainSeparationTag), vector.Length, hash);

            Assert.AreEqual(vector.UniformBytes, TestBytes.ToHex(uniform), $"{vector.Hash} message '{vector.Message}' length {vector.Length}");
        }
    }

    [TestMethod]
    public void Expand_Sha384_GivesTheRequestedLengthAndIsRepeatable()
    {
        var first = ExpandMessageXmd.Expand([1, 2], Tag, 100, HashAlgorithmName.SHA384);
        var second = ExpandMessageXmd.Expand([1, 2], Tag, 100, HashAlgorithmName.SHA384);

        Assert.HasCount(100, first);
        CollectionAssert.AreEqual(first, second);
    }

    [TestMethod]
    public void Expand_UnsupportedHash_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => ExpandMessageXmd.Expand([], Tag, 32, HashAlgorithmName.SHA1));
    }

    [TestMethod]
    public void Expand_EmptyTag_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => ExpandMessageXmd.Expand([], [], 32, HashAlgorithmName.SHA256));
    }

    [TestMethod]
    public void Expand_TagOf256Bytes_Throws()
    {
        var tag = new byte[256];

        Assert.ThrowsExactly<ArgumentException>(() => ExpandMessageXmd.Expand([], tag, 32, HashAlgorithmName.SHA256));
    }

    [TestMethod]
    public void Expand_TagOf255Bytes_IsAccepted()
    {
        var tag = new byte[255];

        var uniform = ExpandMessageXmd.Expand([], tag, 32, HashAlgorithmName.SHA256);

        Assert.HasCount(32, uniform);
    }

    [TestMethod]
    public void Expand_ZeroOrNegativeLength_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => ExpandMessageXmd.Expand([], Tag, 0, HashAlgorithmName.SHA256));
        Assert.ThrowsExactly<ArgumentException>(() => ExpandMessageXmd.Expand([], Tag, -1, HashAlgorithmName.SHA256));
    }

    [TestMethod]
    public void Expand_LengthOverSixtyFiveThousand_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => ExpandMessageXmd.Expand([], Tag, 65536, HashAlgorithmName.SHA512));
    }

    [TestMethod]
    public void Expand_MoreThan255Blocks_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => ExpandMessageXmd.Expand([], Tag, (255 * 48) + 1, HashAlgorithmName.SHA384));
    }

    [TestMethod]
    public void Expand_Exactly255Blocks_IsAccepted()
    {
        var uniform = ExpandMessageXmd.Expand([], Tag, 255 * 48, HashAlgorithmName.SHA384);

        Assert.HasCount(255 * 48, uniform);
    }
}
