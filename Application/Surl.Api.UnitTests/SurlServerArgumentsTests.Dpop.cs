namespace Surl.Api;

// BL-2742: SurlServerOptions.DpopRequired is the --dpop-required option (ADR-0223 decision 8).
public sealed partial class SurlServerArgumentsTests
{
    [TestMethod]
    public void Compose_DpopRequired_ComposesTheOption()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.DpopRequired = true;

        var arguments = SurlServerArguments.Compose(options);

        Assert.AreEqual(1, arguments.Count(word => word == "--dpop-required"));
    }

    [TestMethod]
    public void Compose_NoDpopRequired_AddsNoDpopWord()
    {
        var arguments = SurlServerArguments.Compose(ApiTestSeams.Options(HttpListenUrl));

        Assert.DoesNotContain(word => word.Contains("dpop", StringComparison.Ordinal), arguments);
    }
}
