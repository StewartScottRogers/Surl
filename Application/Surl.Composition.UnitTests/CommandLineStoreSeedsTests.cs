using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>The writer a start-time seed's result goes through (ADR-0200 decision 5, BL-2489).</summary>
[TestClass]
public sealed class CommandLineStoreSeedsTests
{
    [TestMethod]
    public void SeedOutcomeWriter_MembersThatCarryNoRefusal_AreIgnored()
    {
        var writer = new CommandLineStoreSeeds.SeedOutcomeWriter();
        IStoreResultWriter result = writer;

        result.Number("n", 1);
        result.Flag("f", true);
        result.Bytes("b", new byte[] { 1 });
        result.BeginList("l");
        result.BeginItem();
        result.EndItem();
        result.EndList();
        result.Text("outcome", "done");
        result.Text("delivery", null);

        writer.ThrowIfTheStoreReportedARefusal();
    }

    [TestMethod]
    public void SeedOutcomeWriter_ADeliveryThatDidNotSucceed_IsARefusal()
    {
        var writer = new CommandLineStoreSeeds.SeedOutcomeWriter();
        writer.Text("delivery", "message_too_large");

        var refusal = Assert.ThrowsExactly<StoreOperationRefusedException>(writer.ThrowIfTheStoreReportedARefusal);

        Assert.AreEqual("the store answered delivery 'message_too_large'", refusal.Message);
    }
}
