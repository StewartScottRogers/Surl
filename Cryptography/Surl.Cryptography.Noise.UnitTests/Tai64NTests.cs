namespace Surl.Cryptography.Noise;

[TestClass]
public sealed class Tai64NTests
{
    [TestMethod]
    public void Encode_UnixEpoch_IsTwoToTheSixtySecondPlusTen()
    {
        byte[] encoded = Tai64N.Encode(DateTimeOffset.UnixEpoch);

        Assert.AreEqual("400000000000000a00000000", Convert.ToHexStringLower(encoded));
    }

    [TestMethod]
    public void Encode_SecondsAndNanoseconds_AreBigEndian()
    {
        DateTimeOffset moment = DateTimeOffset.UnixEpoch.AddSeconds(0x0102).AddTicks(5);

        byte[] encoded = Tai64N.Encode(moment);

        Assert.AreEqual("400000000000010c000001f4", Convert.ToHexStringLower(encoded));
    }

    [TestMethod]
    public void Encode_LaterMoment_SortsAfterEarlier()
    {
        byte[] earlier = Tai64N.Encode(new DateTimeOffset(2026, 12, 11, 0, 0, 0, TimeSpan.Zero));
        byte[] later = Tai64N.Encode(new DateTimeOffset(2026, 12, 11, 0, 0, 1, TimeSpan.Zero));

        Assert.IsLessThan(0, earlier.AsSpan().SequenceCompareTo(later));
    }
}
