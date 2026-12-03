namespace Surl.Content;

/// <summary>
/// A write stream that closes the one it wraps and then throws the exception it was given, as a
/// file whose last flush fails does.
/// </summary>
internal sealed class UnitTestFailingOnCloseStream(Stream inner, Exception failure) : MemoryStream
{
    protected override void Dispose(bool disposing)
    {
        inner.Dispose();
        throw failure;
    }
}
