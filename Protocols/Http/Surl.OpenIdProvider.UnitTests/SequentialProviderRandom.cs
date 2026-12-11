namespace Surl.OpenIdProvider;

/// <summary>
/// A source whose every draw of one kind differs from the one before, so each device code and user code a test gets is new. With
/// <paramref name="drawsPerValue"/> above one, that many draws of a kind in a row give the same bytes, which is how a test makes
/// a user code collide.
/// </summary>
/// <param name="drawsPerValue">How many draws of one kind in a row give the same bytes.</param>
internal sealed class SequentialProviderRandom(int drawsPerValue = 1) : IProviderRandom
{
    private readonly Dictionary<ProviderRandomKind, int> drawsByKind = [];

    public byte[] NextBytes(ProviderRandomKind kind, int count)
    {
        var draws = drawsByKind.GetValueOrDefault(kind);
        drawsByKind[kind] = draws + 1;
        var seed = draws / drawsPerValue;

        return [.. Enumerable.Range(0, count).Select(index => (byte)(seed + index))];
    }
}
