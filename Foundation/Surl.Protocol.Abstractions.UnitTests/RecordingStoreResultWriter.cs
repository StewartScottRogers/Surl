using System.Globalization;

namespace Surl.Protocol.Abstractions.UnitTests;

/// <summary>An <see cref="IStoreResultWriter"/> that records each call as one line, for tests.</summary>
internal sealed class RecordingStoreResultWriter : IStoreResultWriter
{
    public List<string> Members { get; } = [];

    public void Text(string name, string? value) => Members.Add($"text {name}={value ?? "null"}");

    public void Number(string name, long value) => Members.Add($"number {name}={value.ToString(CultureInfo.InvariantCulture)}");

    public void Flag(string name, bool value) => Members.Add($"flag {name}={(value ? "true" : "false")}");

    public void Bytes(string name, ReadOnlyMemory<byte> value) => Members.Add($"bytes {name}={value.Length}");

    public void BeginList(string name) => Members.Add($"list {name}");

    public void BeginItem() => Members.Add("item");

    public void EndItem() => Members.Add("end item");

    public void EndList() => Members.Add("end list");
}
