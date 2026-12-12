namespace Surl.Cryptography.BlindRsa.UnitTests;

/// <summary>A random source that answers each <c>Fill</c> with the next scripted chunk, which must be exactly as long as the span.</summary>
internal sealed class ScriptedRandomByteSource(params byte[][] chunks) : IRandomByteSource
{
    private int _next;

    public int FillCount => _next;

    public void Fill(Span<byte> destination)
    {
        var chunk = chunks[_next++];
        Assert.HasCount(destination.Length, chunk, "scripted chunk length");
        chunk.CopyTo(destination);
    }
}
