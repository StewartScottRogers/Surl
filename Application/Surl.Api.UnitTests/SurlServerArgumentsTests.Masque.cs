namespace Surl.Api;

// BL-2797: SurlServerOptions.MasqueAddress and MasqueClientAddress are --masque-address and --masque-client-address (ADR-0216 decision 7).
public sealed partial class SurlServerArgumentsTests
{
    [TestMethod]
    public void Compose_BothMasqueMembers_ComposeTheirOptions()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.MasqueAddress = "10.99.0.1";
        options.MasqueClientAddress = "10.99.0.2";

        var arguments = SurlServerArguments.Compose(options).ToList();

        var start = arguments.IndexOf("--masque-address");
        CollectionAssert.AreEqual(
            new[] { "--masque-address", "10.99.0.1", "--masque-client-address", "10.99.0.2" }, arguments.GetRange(start, 4));
    }

    [TestMethod]
    public void Compose_OneMasqueMember_ComposesOnlyItsOption()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.MasqueClientAddress = "10.99.0.2";

        var arguments = SurlServerArguments.Compose(options);

        Assert.DoesNotContain("--masque-address", arguments);
        Assert.Contains("--masque-client-address", arguments);
    }

    [TestMethod]
    public void Compose_NoMasqueMember_AddsNoMasqueWord()
    {
        var arguments = SurlServerArguments.Compose(ApiTestSeams.Options(HttpListenUrl));

        Assert.DoesNotContain(word => word.StartsWith("--masque", StringComparison.Ordinal), arguments);
    }

    [TestMethod]
    [DataRow("", "MasqueAddress")]
    [DataRow("not an address", "MasqueAddress")]
    [DataRow("fd78::1", "MasqueAddress")]
    [DataRow("", "MasqueClientAddress")]
    [DataRow("fd78::2", "MasqueClientAddress")]
    public void ThrowIfMisused_ANonIpv4Member_IsAnArgumentExceptionNamingTheProperty(string value, string property)
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        if (property == "MasqueAddress")
        {
            options.MasqueAddress = value;
        }
        else
        {
            options.MasqueClientAddress = value;
        }

        var exception = Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(options));

        StringAssert.Contains(exception.Message, property);
    }

    [TestMethod]
    public void ThrowIfMisused_IPv4Members_AreAccepted()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.MasqueAddress = "10.99.0.1";
        options.MasqueClientAddress = "10.99.0.2";

        SurlServerArguments.ThrowIfMisused(options);
    }
}
