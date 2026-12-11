using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>Writes what a store operation reports as one text line per value, for a test to compare.</summary>
internal sealed class TestStoreResultWriter : IStoreResultWriter
{
    /// <summary>Gets the lines written so far, oldest first.</summary>
    public List<string> Written { get; } = [];

    /// <inheritdoc/>
    public void Text(string name, string? value) => Written.Add($"{name}={value}");

    /// <inheritdoc/>
    public void Number(string name, long value) => Written.Add($"{name}={value}");

    /// <inheritdoc/>
    public void Flag(string name, bool value) => Written.Add($"{name}={value}");

    /// <inheritdoc/>
    public void Bytes(string name, ReadOnlyMemory<byte> value) => Written.Add($"{name}={value.Length}");

    /// <inheritdoc/>
    public void BeginList(string name) => Written.Add($"{name}[");

    /// <inheritdoc/>
    public void BeginItem()
    {
    }

    /// <inheritdoc/>
    public void EndItem()
    {
    }

    /// <inheritdoc/>
    public void EndList() => Written.Add("]");
}
