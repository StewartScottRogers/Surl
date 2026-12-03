namespace Surl.Content;

/// <summary>
/// A stream whose every read throws the exception it was given, so a test proves not one byte
/// was asked for, or what a failing source does to an upload.
/// </summary>
internal sealed class UnitTestThrowOnReadStream(Exception failure) : MemoryStream
{
    public override int Read(byte[] buffer, int offset, int count) => throw failure;

    public override int Read(Span<byte> buffer) => throw failure;

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => throw failure;
}
