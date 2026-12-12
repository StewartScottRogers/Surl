namespace Surl.ObliviousHttp.UnitTests;

/// <summary>A random source that hands back the bytes it was given for each label, so a test supplies RFC 9458 Appendix A's nonce.</summary>
internal sealed class FixedOhttpRandom(string label, byte[] bytes) : IOhttpRandom
{
    public void NextBytes(string requestedLabel, Span<byte> destination)
    {
        Assert.AreEqual(label, requestedLabel);
        bytes.CopyTo(destination);
    }
}
