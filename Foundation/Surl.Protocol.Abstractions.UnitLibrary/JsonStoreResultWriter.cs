using System.Text.Json;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// The one JSON writer every host shares for a store operation's result (ADR-0200, decision 5). It writes members
/// into a JSON object its caller has opened on <paramref name="writer"/> and never opens or closes that object. A
/// <c>null</c> text is a JSON <c>null</c>, bytes are a base64 string, and a list is an array of objects.
/// </summary>
/// <param name="writer">The JSON writer, positioned inside an open object.</param>
public sealed class JsonStoreResultWriter(Utf8JsonWriter writer) : IStoreResultWriter
{
    /// <inheritdoc />
    public void Text(string name, string? value) => writer.WriteString(name, value);

    /// <inheritdoc />
    public void Number(string name, long value) => writer.WriteNumber(name, value);

    /// <inheritdoc />
    public void Flag(string name, bool value) => writer.WriteBoolean(name, value);

    /// <inheritdoc />
    public void Bytes(string name, ReadOnlyMemory<byte> value) => writer.WriteBase64String(name, value.Span);

    /// <inheritdoc />
    public void BeginList(string name) => writer.WriteStartArray(name);

    /// <inheritdoc />
    public void BeginItem() => writer.WriteStartObject();

    /// <inheritdoc />
    public void EndItem() => writer.WriteEndObject();

    /// <inheritdoc />
    public void EndList() => writer.WriteEndArray();
}
