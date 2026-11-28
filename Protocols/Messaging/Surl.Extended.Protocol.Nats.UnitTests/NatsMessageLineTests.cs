using System.Text;

namespace Surl.Extended.Protocol.Nats.UnitTests;

[TestClass]
public sealed class NatsMessageLineTests
{
    [TestMethod]
    public void Encode_WithoutHeaders_IsTheMsgLineThePayloadAndCrLf()
    {
        var bytes = NatsMessageLine.Encode("foo", "1", "bar", [], withHeaders: false, "hi"u8, Array.MaxLength);

        Assert.AreEqual("MSG foo 1 bar 2\r\nhi\r\n", Encoding.UTF8.GetString(bytes!));
    }

    [TestMethod]
    [DataRow(0, 2147483591)]
    [DataRow(12, 2147483579)]
    [DataRow(2147483591, 2147483591)]
    public void Encode_DeliveryThatDoesNotFitInOneArray_IsNullWithoutReadingItsBytes(int headerBytes, int payloadBytes)
    {
        using var headerBlock = new UnitTestUnallocatedPayload(headerBytes);
        using var payload = new UnitTestUnallocatedPayload(payloadBytes);

        var bytes = NatsMessageLine.Encode(
            "foo", "1", null, headerBlock.GetSpan(), withHeaders: true, payload.GetSpan(), Array.MaxLength);

        Assert.IsNull(bytes);
    }
}
