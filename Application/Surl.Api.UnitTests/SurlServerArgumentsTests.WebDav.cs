using Surl.Protocol.Abstractions;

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

    // BL-2839: SurlServerOptions.NamedPipe is --named-pipe (ADR-0217).
    [TestMethod]
    public void Parse_NamedPipe_ComposesWhatTheOptionComposes()
    {
        var options = ApiTestSeams.Options("http://localhost/");
        options.NamedPipe = "*";

        var actual = AssertComposesAsSurl(options, "http://localhost/", "--named-pipe", "*");

        Assert.AreEqual(NamedPipeAddress.ChosenName, actual.NamedPipe?.Name);
    }

    [TestMethod]
    public void Compose_NamedPipeNotGiven_AddsNoNamedPipeWord()
    {
        var arguments = SurlServerArguments.Compose(ApiTestSeams.Options(HttpListenUrl));

        CollectionAssert.DoesNotContain(arguments.ToList(), "--named-pipe");
    }

    // BL-2847: SurlServerOptions.VmSocket is --vm-socket (ADR-0218).
    [TestMethod]
    public void Parse_VmSocket_ComposesWhatTheOptionComposes()
    {
        var options = ApiTestSeams.Options("http://localhost/");
        options.VmSocket = "vsock:local:*";

        var actual = AssertComposesAsSurl(options, "http://localhost/", "--vm-socket", "vsock:local:*");

        Assert.AreEqual(VmSocketAddress.ForVsock(VmSocketAddress.LocalCid, VmSocketAddress.AnyPort), actual.VmSocket);
    }

    [TestMethod]
    public void Compose_VmSocketNotGiven_AddsNoVmSocketWord()
    {
        var arguments = SurlServerArguments.Compose(ApiTestSeams.Options(HttpListenUrl));

        CollectionAssert.DoesNotContain(arguments.ToList(), "--vm-socket");
    }

    [TestMethod]
    public void Compose_WebDavOff_AddsNoWebDavWord()
    {
        var arguments = SurlServerArguments.Compose(ApiTestSeams.Options(HttpListenUrl));

        CollectionAssert.DoesNotContain(arguments.ToList(), "--webdav");
    }
}
