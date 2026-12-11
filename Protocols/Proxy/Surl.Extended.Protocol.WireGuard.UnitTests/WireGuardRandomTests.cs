namespace Surl.Extended.Protocol.WireGuard;

[TestClass]
public sealed class WireGuardRandomTests
{
    private static readonly WireGuardRandomLabel[] Labels = [.. Enum.GetValues<WireGuardRandomLabel>()];

    [TestMethod]
    public void Seeded_SameSeedAndCalls_GiveTheSameBytesAndLabelsHaveTheirOwnStreams()
    {
        var first = new SeededWireGuardRandom(7);
        var second = new SeededWireGuardRandom(7);
        var results = new List<byte[]>();
        foreach (WireGuardRandomLabel label in Labels)
        {
            byte[] a = new byte[40];
            byte[] b = new byte[40];
            first.Fill(label, a);
            second.Fill(label, b);
            CollectionAssert.AreEqual(a, b);
            results.Add(a);
        }

        Assert.HasCount(Labels.Length, results.Select(Convert.ToHexString).Distinct());
    }

    [TestMethod]
    public void Seeded_DrawingAgain_GivesDifferentBytesAndAnotherSeedGivesOthers()
    {
        var random = new SeededWireGuardRandom(1);
        byte[] one = new byte[32];
        byte[] two = new byte[32];
        byte[] other = new byte[32];
        random.Fill(WireGuardRandomLabel.Index, one);
        random.Fill(WireGuardRandomLabel.Index, two);
        new SeededWireGuardRandom(2).Fill(WireGuardRandomLabel.Index, other);

        CollectionAssert.AreNotEqual(one, two);
        CollectionAssert.AreNotEqual(one, other);
    }

    [TestMethod]
    public void Seeded_UndefinedLabel_Throws()
    {
        var random = new SeededWireGuardRandom(1);

        Assert.Throws<ArgumentOutOfRangeException>(() => random.Fill((WireGuardRandomLabel)99, new byte[4]));
    }

    [TestMethod]
    public void Cryptographic_FillsEveryLabelAndRefusesAnUndefinedOne()
    {
        var random = new CryptographicWireGuardRandom();
        foreach (WireGuardRandomLabel label in Labels)
        {
            byte[] bytes = new byte[32];
            random.Fill(label, bytes);
            Assert.IsTrue(bytes.Any(b => b != 0));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => random.Fill((WireGuardRandomLabel)99, new byte[4]));
    }

    [TestMethod]
    public void Peer_KeyOfTheWrongLength_Throws()
    {
        Assert.Throws<ArgumentException>(() => new WireGuardPeer(new byte[31]));
        Assert.Throws<ArgumentException>(() => new WireGuardPeer(new byte[32], new byte[5]));
        Assert.Throws<ArgumentNullException>(() => new WireGuardPeer(null!));
    }
}
