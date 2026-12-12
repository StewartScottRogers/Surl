namespace Surl.Api;

// BL-2654: SurlServerOptions.WebDav is --webdav (ADR-0213 decision 3).
public sealed partial class SurlServerArgumentsTests
{
    [TestMethod]
    public void Parse_WebDav_ComposesWhatTheOptionComposes()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.WebDav = true;

        var actual = AssertComposesAsSurl(options, HttpListenUrl, "--webdav");

        Assert.IsTrue(actual.WebDav);
    }

    [TestMethod]
    public void Compose_WebDavOff_AddsNoWebDavWord()
    {
        var arguments = SurlServerArguments.Compose(ApiTestSeams.Options(HttpListenUrl));

        CollectionAssert.DoesNotContain(arguments.ToList(), "--webdav");
    }
}
