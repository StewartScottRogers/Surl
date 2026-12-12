namespace Surl.Composition;

// BL-2812: token type 1's key ID status line.
public sealed partial class SurlServerCompositionTests
{
    [TestMethod]
    public async Task ComposeAsync_TypeOneIssuerWithAKeyMadeAtStart_NamesItsKeyIdAfterTheListeningLine()
    {
        var (log, failure) = await StartAndReadStatusAsync(readFile: null, "--privacy-pass-issuer", "--privacy-pass-type", "1");

        Assert.IsNull(failure);
        var lines = log.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.TrimEnd('\r')).ToArray();
        var keyIdLine = lines.Single(line => line.StartsWith("privacy pass issuer type 1 key id ", StringComparison.Ordinal));
        Assert.AreEqual("privacy pass issuer type 1 key id ".Length + 64, keyIdLine.Length);
        Assert.IsGreaterThan(Array.FindIndex(lines, line => line.StartsWith("Listening on ", StringComparison.Ordinal)), Array.IndexOf(lines, keyIdLine));
        Assert.DoesNotContain("privacy pass issuer key id", log);
    }
}
