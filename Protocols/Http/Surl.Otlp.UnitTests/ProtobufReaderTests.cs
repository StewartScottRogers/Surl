namespace Surl.Otlp;

[TestClass]
public sealed class ProtobufReaderTests
{
    private static OtlpMalformed ReadFirst(byte[] bytes, out ProtobufField field) => new ProtobufReader(bytes).TryReadField(out field);

    [TestMethod]
    public void TryReadField_Varint_IsRead()
    {
        // Tag 0x08 = field 1 varint; 0x96 0x01 = 150.
        var result = ReadFirst([0x08, 0x96, 0x01], out var field);

        Assert.AreEqual(OtlpMalformed.None, result);
        Assert.AreEqual(1, field.FieldNumber);
        Assert.AreEqual(ProtobufWireType.Varint, field.WireType);
        Assert.AreEqual(150UL, field.ReadVarint());
    }

    [TestMethod]
    public void TryReadField_Fixed64Fixed32AndLengthDelimited_AreRead()
    {
        // 0x09 = field 1 fixed64, little endian 1; 0x15 = field 2 fixed32, 2; 0x1A = field 3 LEN, 2 bytes "hi".
        var reader = new ProtobufReader(new byte[] { 0x09, 1, 0, 0, 0, 0, 0, 0, 0, 0x15, 2, 0, 0, 0, 0x1A, 0x02, 0x68, 0x69 });

        Assert.AreEqual(OtlpMalformed.None, reader.TryReadField(out var first));
        Assert.AreEqual(OtlpMalformed.None, reader.TryReadField(out var second));
        Assert.AreEqual(OtlpMalformed.None, reader.TryReadField(out var third));

        Assert.AreEqual(1UL, first.ReadFixed64());
        Assert.AreEqual(2U, second.ReadFixed32());
        Assert.AreEqual("hi", third.ReadString());
        Assert.IsTrue(reader.IsAtEnd);
    }

    [TestMethod]
    public void TryReadField_Truncations_AreNamed()
    {
        Assert.AreEqual(OtlpMalformed.TruncatedVarint, ReadFirst([0x08, 0x80], out _));
        Assert.AreEqual(OtlpMalformed.TruncatedVarint, ReadFirst([0x08], out _));
        Assert.AreEqual(OtlpMalformed.TruncatedField, ReadFirst([0x09, 1, 2, 3], out _));
        Assert.AreEqual(OtlpMalformed.TruncatedField, ReadFirst([0x15, 1, 2], out _));
        Assert.AreEqual(OtlpMalformed.TruncatedField, ReadFirst([0x1A, 0x05, 0x68], out _));
        Assert.AreEqual(OtlpMalformed.TruncatedVarint, ReadFirst([0x1A], out _));
    }

    [TestMethod]
    public void TryReadField_VarintOfElevenBytes_IsTooLong()
    {
        var bytes = new byte[] { 0x08 }.Concat(Enumerable.Repeat((byte)0x80, 10)).Concat([(byte)0x01]).ToArray();

        Assert.AreEqual(OtlpMalformed.VarintTooLong, ReadFirst(bytes, out _));
    }

    [TestMethod]
    public void TryReadField_BadTags_AreNamed()
    {
        Assert.AreEqual(OtlpMalformed.InvalidFieldNumber, ReadFirst([0x00], out _));
        // Field number 2^29 is one past the largest, tag 2^32 as a varint.
        Assert.AreEqual(OtlpMalformed.InvalidFieldNumber, ReadFirst([0x80, 0x80, 0x80, 0x80, 0x10], out _));
        Assert.AreEqual(OtlpMalformed.UnsupportedWireType, ReadFirst([0x0B], out _));
        Assert.AreEqual(OtlpMalformed.UnsupportedWireType, ReadFirst([0x0C], out _));
        Assert.AreEqual(OtlpMalformed.UnsupportedWireType, ReadFirst([0x0E], out _));
        Assert.AreEqual(OtlpMalformed.UnsupportedWireType, ReadFirst([0x0F], out _));
    }

    [TestMethod]
    public void Accessors_WrongWireType_Throw()
    {
        ReadFirst([0x08, 0x01], out var varint);

        Assert.ThrowsExactly<OtlpMalformedException>(() => varint.ReadString());
        Assert.ThrowsExactly<OtlpMalformedException>(() => varint.ReadFixed64());
    }

    [TestMethod]
    public void ReadRepeatedVarints_PackedAndUnpacked_AreBothRead()
    {
        var all = new List<ulong>();
        // Field 1 unpacked: two fields of one varint each. Field 1 packed: one LEN run of 1, 300 (0xAC 0x02), 3.
        var reader = new ProtobufReader(new byte[] { 0x08, 0x07, 0x08, 0x08, 0x0A, 0x04, 0x01, 0xAC, 0x02, 0x03 });

        while (!reader.IsAtEnd)
        {
            reader.TryReadField(out var field);
            Assert.AreEqual(OtlpMalformed.None, field.ReadRepeatedVarints(all));
        }

        CollectionAssert.AreEqual(new ulong[] { 7, 8, 1, 300, 3 }, all);
    }

    [TestMethod]
    public void ReadRepeatedVarints_Bad_AreNamed()
    {
        ReadFirst([0x0A, 0x01, 0x80], out var truncatedPacked);
        ReadFirst([0x09, 1, 0, 0, 0, 0, 0, 0, 0], out var fixed64);

        Assert.AreEqual(OtlpMalformed.TruncatedVarint, truncatedPacked.ReadRepeatedVarints([]));
        Assert.AreEqual(OtlpMalformed.WrongWireType, fixed64.ReadRepeatedVarints([]));
    }

    [TestMethod]
    public void ReadRepeatedFixed64_PackedAndUnpacked_AreBothRead()
    {
        var all = new List<ulong>();
        // Field 1 unpacked fixed64 = 5; field 1 packed: two fixed64, 6 and 7.
        var reader = new ProtobufReader(new byte[] { 0x09, 5, 0, 0, 0, 0, 0, 0, 0, 0x0A, 0x10, 6, 0, 0, 0, 0, 0, 0, 0, 7, 0, 0, 0, 0, 0, 0, 0 });

        while (!reader.IsAtEnd)
        {
            reader.TryReadField(out var field);
            Assert.AreEqual(OtlpMalformed.None, field.ReadRepeatedFixed64(all));
        }

        CollectionAssert.AreEqual(new ulong[] { 5, 6, 7 }, all);
    }

    [TestMethod]
    public void ReadRepeatedFixed64_Bad_AreNamed()
    {
        ReadFirst([0x0A, 0x03, 1, 2, 3], out var shortRun);
        ReadFirst([0x08, 0x01], out var varint);

        Assert.AreEqual(OtlpMalformed.TruncatedField, shortRun.ReadRepeatedFixed64([]));
        Assert.AreEqual(OtlpMalformed.WrongWireType, varint.ReadRepeatedFixed64([]));
    }
}
