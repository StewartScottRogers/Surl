using Surl.Cli;
using Surl.Control;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// A test reads the DNS zones back as zone-file text through the control target of a started server
/// (ADR-0164 decision 9, BL-1220), with no DNS client.
/// </summary>
[TestClass]
public sealed class ComposedControlTargetZoneReadTests
{
    private const string Zone = "$TTL 60\n@ SOA ns hostmaster 1 2 3 4 30\nwww A 192.0.2.7\n";
    private const string ZoneBack = "example.com. 60 IN SOA ns.example.com. hostmaster.example.com. 1 2 3 4 30\nwww.example.com. 60 IN A 192.0.2.7\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ControlTarget_ReadsZonesBackAndRefusesAnAbsentOne()
    {
        await using var serving = await ComposeAsync();
        var target = new ComposedControlTarget(serving.Events, serving.Faults, serving.Stores);
        await target.SeedZoneAsync("example.com", Zone, TestContext.CancellationToken);

        var text = await target.ReadZoneAsync("example.com", TestContext.CancellationToken);
        var apexes = await target.ListZonesAsync(TestContext.CancellationToken);
        var refusal = await Assert.ThrowsExactlyAsync<ControlRefusalException>(() => target.ReadZoneAsync("other.test", TestContext.CancellationToken));

        Assert.AreEqual(ZoneBack, text);
        CollectionAssert.AreEqual(new[] { "example.com." }, apexes.ToArray());
        Assert.AreEqual(ControlRefusalKind.NotFound, refusal.Kind);
    }

    private async Task<ComposedServing> ComposeAsync()
    {
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(["--allow-anonymous", "dns://127.0.0.1:5300"], ["dns"]).CommandLine!,
            new StartTestSeams(new FakeListenerFactory()).Seams with { AreExtensionsTurnedOn = true },
            TestContext.CancellationToken);
        Assert.IsNull(start.Failure);
        return start.Serving!;
    }
}
