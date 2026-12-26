namespace Surl.Cli;

[TestClass]
public sealed class FaultReplyShapesTests
{
    [TestMethod]
    public void HasShape_EveryOriginalAndExtendedSchemeButTheSyslogOnes_HasAnErrorShape()
    {
        string[] schemes = [.. SchemeDefaultPorts.Schemes, .. ExtendedSchemeDefaultPorts.Schemes, "http-proxy", "https-proxy"];

        var withoutShape = schemes.Where(scheme => !FaultReplyShapes.HasShape(scheme)).ToArray();

        // Syslog sends nothing back, so there is no error reply to shape (ADR-0232 decision 9).
        CollectionAssert.AreEquivalent(new[] { "syslog", "syslogs" }, withoutShape);
    }

    [TestMethod]
    public void HasShape_SchemeNoServerClaims_HasNone() => Assert.IsFalse(FaultReplyShapes.HasShape("nonesuch"));
}
