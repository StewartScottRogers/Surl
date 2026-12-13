namespace Surl.Api;

// BL-2906: SurlServerOptions.DpopBind, DpopNonce, DpopNonceLifetimeSeconds, DpopIatWindowSeconds, DpopAlgorithms and DpopSeed
// are the --dpop-bind, --dpop-nonce, --dpop-nonce-lifetime, --dpop-iat-window, --dpop-alg and --dpop-seed options (ADR-0223 decision 8).
public sealed partial class SurlServerArgumentsTests
{
    [TestMethod]
    public void Compose_DpopShapingMembers_ComposeEachAsItsOption()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.DpopRequired = true;
        options.DpopBind.Add("A-_0123456789abcdefghijklmnopqrstuvwxyzABCD");
        options.DpopBind.Add("B-_0123456789abcdefghijklmnopqrstuvwxyzABCD");
        options.DpopNonce = true;
        options.DpopNonceLifetimeSeconds = 60;
        options.DpopIatWindowSeconds = 30;
        options.DpopAlgorithms.Add("ES256");
        options.DpopAlgorithms.Add("PS256");
        options.DpopSeed = 7;

        var text = string.Join(' ', SurlServerArguments.Compose(options));

        StringAssert.Contains(text, "--dpop-bind A-_0123456789abcdefghijklmnopqrstuvwxyzABCD --dpop-bind B-_0123456789abcdefghijklmnopqrstuvwxyzABCD");
        StringAssert.Contains(text, "--dpop-nonce --dpop-nonce-lifetime 60 --dpop-iat-window 30 --dpop-alg ES256 --dpop-alg PS256 --dpop-seed 7");
    }

    [TestMethod]
    public void ThrowIfMisused_ANullDpopBindOrAlgorithm_IsAnArgumentException()
    {
        var withBind = ApiTestSeams.Options(HttpListenUrl);
        withBind.DpopBind.Add(null!);
        var withAlgorithm = ApiTestSeams.Options(HttpListenUrl);
        withAlgorithm.DpopAlgorithms.Add(null!);

        Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(withBind));
        Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(withAlgorithm));
    }
}
