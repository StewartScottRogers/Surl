using System.Text;
using System.Threading.Channels;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// <c>--add-header</c> reaching the composed HTTP server and HTTP/3 server (ADR-0209, BL-2618), over
/// <see cref="FakeListenerFactory"/> and <see cref="StartTestSeams"/>, with no network.
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    private const string AddedLine = "Cache-Status: surl; hit\r\n";
    private const string AddedField = "cache-status: surl; hit";

    [TestMethod]
    public async Task ComposeAsync_HttpWithAnAddHeader_AddsItsLineToTheReply()
    {
        var reply = await ReplyToOneHttpGetAsync("--add-header", "*=Cache-Status: surl; hit");

        StringAssert.Contains(reply, "\r\n" + AddedLine);
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithAnAddHeaderForAnotherPath_RepliesAsWithoutIt()
    {
        var reply = await ReplyToOneHttpGetAsync("--add-header", "/other/*=Cache-Status: surl; hit");

        Assert.DoesNotContain("Cache-Status", reply);
    }

    [TestMethod]
    public async Task ComposeAsync_Http3WithAnAddHeader_AddsItsFieldToTheReply()
    {
        var fields = await ReplyFieldsToOneHttp3GetAsync("--add-header", "*=Cache-Status: surl; hit");

        CollectionAssert.Contains(fields, AddedField);
    }

    [TestMethod]
    public async Task ComposeAsync_Http3WithNoAddHeader_RepliesWithoutIt()
    {
        var fields = await ReplyFieldsToOneHttp3GetAsync();

        Assert.IsFalse(fields.Any(field => field.StartsWith("cache-status", StringComparison.Ordinal)));
    }
}
