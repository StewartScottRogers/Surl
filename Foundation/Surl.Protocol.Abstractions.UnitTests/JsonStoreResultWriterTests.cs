using System.Text;
using System.Text.Json;

namespace Surl.Protocol.Abstractions.UnitTests;

[TestClass]
public sealed class JsonStoreResultWriterTests
{
    private static string Write(Action<IStoreResultWriter> body)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            body(new JsonStoreResultWriter(json));
            json.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    [TestMethod]
    public void EachMemberKind_IsWrittenInOrder()
    {
        string result = Write(writer =>
        {
            writer.Text("title", "hello");
            writer.Text("note", null);
            writer.Number("count", 42);
            writer.Flag("read_only", true);
            writer.Bytes("body", new byte[] { 1, 2, 3 });
        });

        Assert.AreEqual("{\"title\":\"hello\",\"note\":null,\"count\":42,\"read_only\":true,\"body\":\"AQID\"}", result);
    }

    [TestMethod]
    public void AList_IsAnArrayOfObjects()
    {
        string result = Write(writer =>
        {
            writer.BeginList("files");
            writer.BeginItem();
            writer.Text("name", "a");
            writer.EndItem();
            writer.BeginItem();
            writer.Text("name", "b");
            writer.EndItem();
            writer.EndList();
        });

        Assert.AreEqual("{\"files\":[{\"name\":\"a\"},{\"name\":\"b\"}]}", result);
    }
}
