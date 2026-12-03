namespace Surl.Content;

/// <summary>
/// A stream of the given bytes that runs an action before each read, so a test changes the file
/// system while an upload's bytes arrive.
/// </summary>
internal sealed class UnitTestActionOnReadStream(byte[] contents, Action beforeEachRead) : MemoryStream(contents)
{
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        beforeEachRead();
        return base.ReadAsync(buffer, cancellationToken);
    }
}
