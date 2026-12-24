using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2988: a drop with after-bytes at the command stage cuts the response, given at start or added while serving, and is
// refused where a listener or a custom protocol server cannot cut one (ADR-0141, amendment 6).
public sealed partial class SurlServerTests
{
    private static readonly SurlFault CutHello =
        SurlFault.DropConnection() with { Stage = FaultStage.Command, Path = "/hello.txt", AfterBytes = 3 };

    private const string UnscopedCutRefused =
        "option --fault: key after-bytes with stage=command cuts only http and https responses; give scheme=http or scheme=https, or listen only on http and https";

    [TestMethod]
    [DataRow(true, DisplayName = "Given at start")]
    [DataRow(false, DisplayName = "Added while serving")]
    public async Task Faults_AResponseCut_SendsTheBytesBeforeItAndPublishesTheRule(bool atStart)
    {
        var seams = new ApiTestSeams();
        var options = FaultOptions();
        if (atStart)
        {
            options.Faults.Add(CutHello);
        }

        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        if (!atStart)
        {
            server.Faults.Add(CutHello);
        }

        var connection = await ServeOneAsync(seams);
        var applied = (FaultAppliedEvent)await server.WaitForEventAsync(
            new SurlEventQuery { Kind = SurlEventKind.FaultApplied }, ExchangeTimeLimit, TestContext.CancellationToken);

        StringAssert.EndsWith(Encoding.ASCII.GetString(connection.WrittenToClient), "\r\n\r\nhel");
        Assert.AreEqual(FaultStage.Command, applied.Stage);
        Assert.AreEqual("/hello.txt", applied.Target);
    }

    [TestMethod]
    public async Task Faults_AddAnUnscopedCutBesideAListenerThatCannotCut_IsRefused()
    {
        var seams = new ApiTestSeams();
        var options = FaultOptions();
        options.ListenUrls.Add("smtp://127.0.0.1:0");
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        var exception = Assert.ThrowsExactly<ArgumentException>(() => server.Faults.Add(CutHello));

        StringAssert.StartsWith(exception.Message, UnscopedCutRefused);
        Assert.AreEqual("f1", server.Faults.Add(CutHello with { Scheme = "http" }));
    }

    [TestMethod]
    [DataRow(null, DisplayName = "Naming no scheme")]
    [DataRow("cal", DisplayName = "Naming the custom scheme")]
    public void Compose_AResponseCutACustomProtocolServerWouldBeHanded_IsRefused(string? scheme)
    {
        var options = ApiTestSeams.Options(Http);
        options.ProtocolServers.Add(new SurlProtocolServer("cal", _ => throw new AssertFailedException("Composed.")));
        options.ListenUrls.Add("cal://127.0.0.1:0");
        options.Faults.Add(CutHello with { Scheme = scheme });

        var exception = Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.Compose(options));

        StringAssert.StartsWith(exception.Message, "A response cut (stage command with after-bytes) is made on http and https only");
    }

    [TestMethod]
    public void Compose_AnHttpResponseCutBesideACustomProtocolServer_IsAccepted()
    {
        var options = ApiTestSeams.Options(Http);
        options.ProtocolServers.Add(new SurlProtocolServer("cal", _ => throw new AssertFailedException("Composed.")));
        options.ListenUrls.Add("cal://127.0.0.1:0");
        options.Faults.Add(CutHello with { Scheme = "http" });

        CollectionAssert.Contains(SurlServerArguments.Compose(options).ToList(), "--fault");
    }

    [TestMethod]
    public void ToRule_AnOverrideAnsweringACutWhereNoneCanBeMade_Throws()
    {
        var point = new FaultPoint(FaultStage.Command) { Scheme = "smtp" };

        Assert.ThrowsExactly<ArgumentException>(() => ResponseOverrideHook.ToRule(CutHello, point));
        Assert.IsTrue(ResponseOverrideHook.ToRule(CutHello, point with { Scheme = "http", CutsResponseBody = true }).CutsResponseBody);
    }
}
