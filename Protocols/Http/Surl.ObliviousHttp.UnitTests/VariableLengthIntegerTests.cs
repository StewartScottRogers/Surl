namespace Surl.ObliviousHttp.UnitTests;

[TestClass]
public sealed class VariableLengthIntegerTests
{
    // RFC 9000 appendix A.1, read from rfc9000.txt on 2026-12-11: the examples of one value in each width.
    [TestMethod]
    [DataRow("c2197c5eff14e88c", 151288809941952652UL, 8)]
    [DataRow("9d7f3e7d", 494878333UL, 4)]
    [DataRow("7bbd", 15293UL, 2)]
    [DataRow("25", 37UL, 1)]
    [DataRow("4025", 37UL, 2)]
    public void TryRead_Rfc9000AppendixA1Example_GivesItsValue(string hex, ulong expected, int width)
    {
        var read = VariableLengthInteger.TryRead(Hex.Bytes(hex), out var value, out var bytesRead);

        Assert.IsTrue(read);
        Assert.AreEqual(expected, value);
        Assert.AreEqual(width, bytesRead);
    }

    [TestMethod]
    public void TryRead_BytesAfterTheInteger_AreLeftAlone()
    {
        VariableLengthInteger.TryRead(Hex.Bytes("25ffff"), out var value, out var bytesRead);

        Assert.AreEqual(37UL, value);
        Assert.AreEqual(1, bytesRead);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("40")]
    [DataRow("9d7f3e")]
    [DataRow("c2197c5eff14e8")]
    public void TryRead_TooFewBytes_IsFalseAndReadsNothing(string hex)
    {
        var read = VariableLengthInteger.TryRead(Hex.Bytes(hex), out var value, out var bytesRead);

        Assert.IsFalse(read);
        Assert.AreEqual(0UL, value);
        Assert.AreEqual(0, bytesRead);
    }

    [TestMethod]
    [DataRow(0UL, 1)]
    [DataRow(63UL, 1)]
    [DataRow(64UL, 2)]
    [DataRow(16383UL, 2)]
    [DataRow(16384UL, 4)]
    [DataRow(1073741823UL, 4)]
    [DataRow(1073741824UL, 8)]
    [DataRow(VariableLengthInteger.MaxValue, 8)]
    public void EncodedLength_AtEachWidthBoundary_IsTheShortestWidth(ulong value, int expected)
    {
        Assert.AreEqual(expected, VariableLengthInteger.EncodedLength(value));
    }

    [TestMethod]
    public void EncodedLength_AboveTheMaximum_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => VariableLengthInteger.EncodedLength(VariableLengthInteger.MaxValue + 1));
    }

    [TestMethod]
    [DataRow(0UL)]
    [DataRow(37UL)]
    [DataRow(63UL)]
    [DataRow(64UL)]
    [DataRow(15293UL)]
    [DataRow(16384UL)]
    [DataRow(494878333UL)]
    [DataRow(1073741824UL)]
    [DataRow(151288809941952652UL)]
    [DataRow(VariableLengthInteger.MaxValue)]
    public void Write_ThenTryRead_GivesTheValueBack(ulong value)
    {
        using var stream = new MemoryStream();

        VariableLengthInteger.Write(stream, value);

        var bytes = stream.ToArray();
        Assert.HasCount(VariableLengthInteger.EncodedLength(value), bytes);
        Assert.IsTrue(VariableLengthInteger.TryRead(bytes, out var read, out _));
        Assert.AreEqual(value, read);
    }

    [TestMethod]
    public void Write_Rfc9000Example_IsItsBytes()
    {
        using var stream = new MemoryStream();

        VariableLengthInteger.Write(stream, 494878333);

        CollectionAssert.AreEqual(Hex.Bytes("9d7f3e7d"), stream.ToArray());
    }

    [TestMethod]
    public void Write_NoDestination_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => VariableLengthInteger.Write(null!, 1));
    }
}
