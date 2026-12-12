using System.Security.Cryptography;
using System.Text;
using Surl.Compression;

namespace Surl.Api;

// BL-2672 (ADR-0214 decision 9): compression dictionaries through SurlServerOptions, on a real loopback instance. The dictionary and the
// page are files of SurlServerOptions.Files. The hash is RFC 9842 section 2.2: Available-Dictionary is a Structured Field Byte Sequence
// (":" base64 ":") of the SHA-256 of the dictionary's bytes; section 5 gives the dcz body as a 40-byte header (a Zstandard skippable
// frame holding the 32-byte hash) then a Zstandard frame that uses the dictionary as a raw prefix.
public sealed partial class SurlServerTests
{
    private const int DczHeaderLength = 40;

    private static readonly byte[] DictionaryBytes = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat(
        "<li class=\"item\"><a href=\"/products/information\">the product information and the description</a></li>\n", 6)));

    private static readonly byte[] PageBytes = Encoding.ASCII.GetBytes("<ul>\n" + string.Concat(Enumerable.Range(0, 20).Select(number =>
        $"<li class=\"item\"><a href=\"/products/information\">the product information and the description {number}</a></li>\n")) + "</ul>\n");

    private static string AvailableDictionaryOf(byte[] dictionary) => ":" + Convert.ToBase64String(SHA256.HashData(dictionary)) + ":";

    private static SurlServerOptions DictionaryOptions()
    {
        var options = new SurlServerOptions { AllowAnonymous = true, RecordExchanges = true };
        options.ListenUrls.Add("http://127.0.0.1:0");
        options.Files["dict.bin"] = DictionaryBytes;
        options.Files["pages/page.html"] = PageBytes;
        options.CompressionDictionaries.Add(new SurlCompressionDictionary("/dict.bin", "/pages/*", ["document"], "version 1"));

        return options;
    }

    private async Task<HttpResponseMessage> GetPageAsync(SurlServer server, byte[] dictionaryOfTheHash)
    {
        using var client = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{server.BoundUrl.Port}/pages/page.html");
        request.Headers.TryAddWithoutValidation("Accept-Encoding", "dcz");
        request.Headers.TryAddWithoutValidation("Available-Dictionary", AvailableDictionaryOf(dictionaryOfTheHash));

        return await client.SendAsync(request, HttpCompletionOption.ResponseContentRead, TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task CompressionDictionary_TheDictionaryFile_IsAnsweredWithUseAsDictionaryAndItsOwnBytes()
    {
        await using var server = await SurlServer.StartAsync(DictionaryOptions(), TestContext.CancellationToken);
        using var client = new HttpClient();

        using var response = await client.GetAsync($"http://127.0.0.1:{server.BoundUrl.Port}/dict.bin", TestContext.CancellationToken);

        Assert.AreEqual(System.Net.HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("match=\"/pages/*\", match-dest=(\"document\"), id=\"version 1\"", string.Join(", ", response.Headers.GetValues("Use-As-Dictionary")));
        CollectionAssert.AreEqual(DictionaryBytes, await response.Content.ReadAsByteArrayAsync(TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task CompressionDictionary_APageRequestNamingTheDictionarysHash_IsAnsweredDczThatDecodesWithTheDictionary()
    {
        await using var server = await SurlServer.StartAsync(DictionaryOptions(), TestContext.CancellationToken);

        using var response = await GetPageAsync(server, DictionaryBytes);

        Assert.AreEqual(System.Net.HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("dcz", Assert.ContainsSingle(response.Content.Headers.ContentEncoding));
        StringAssert.Contains(string.Join(", ", response.Headers.Vary), "Available-Dictionary");
        var body = await response.Content.ReadAsByteArrayAsync(TestContext.CancellationToken);
        CollectionAssert.AreEqual(PageBytes, ZstdFrameDecoder.Decode(body.AsSpan(DczHeaderLength), PageBytes.Length, DictionaryBytes).Output);
        Assert.IsLessThan(PageBytes.Length, body.Length);
    }

    [TestMethod]
    public async Task CompressionDictionary_APageRequestWithAnotherHash_IsAnsweredAsTheFileItself()
    {
        await using var server = await SurlServer.StartAsync(DictionaryOptions(), TestContext.CancellationToken);

        using var response = await GetPageAsync(server, "other"u8.ToArray());

        Assert.IsEmpty(response.Content.Headers.ContentEncoding);
        CollectionAssert.AreEqual(PageBytes, await response.Content.ReadAsByteArrayAsync(TestContext.CancellationToken));
    }
}
