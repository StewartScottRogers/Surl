using Surl.Content;
using Surl.Control;

namespace Surl.Composition;

/// <summary>
/// The control target refuses a response cut that a listener of its instance cannot make (BL-2988; ADR-0141, amendment 6).
/// No network: composed, never served.
/// </summary>
[TestClass]
public sealed class ComposedControlTargetFaultTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task AddFault_AResponseCut_IsAddedOnlyWhereItsListenersCanCut()
    {
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse(["--allow-anonymous", "http://127.0.0.1:0/"]),
            new StartTestSeams().Seams with { ContentWithoutDataDirectory = new InMemoryContentFileSystem(TimeProvider.System) },
            TestContext.CancellationToken);
        await using var serving = start.Serving ?? throw new AssertFailedException(string.Join(" ", start.Failure!.Lines));
        var cutting = new ComposedControlTarget(serving.Events, serving.Faults, serving.Stores, TextWriter.Null, serving.ListenerSchemes);
        var mixed = new ComposedControlTarget(serving.Events, serving.Faults, serving.Stores, TextWriter.Null, ["http", "smtp"]);
        const string Cut = "drop;stage=command;after-bytes=3";

        var refusal = Assert.ThrowsExactly<ControlRefusalException>(() => mixed.AddFault(Cut));

        StringAssert.StartsWith(refusal.Message, "option --fault: key after-bytes with stage=command cuts only http and https responses;");
        Assert.AreEqual("f1", cutting.AddFault(Cut));
        Assert.AreEqual(Cut, cutting.ListFaults().Single().Item);
        Assert.AreEqual("f2", mixed.AddFault(Cut + ";scheme=http"));
    }
}
