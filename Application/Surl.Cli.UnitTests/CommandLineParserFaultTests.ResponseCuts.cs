using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>A <c>drop</c> with <c>after-bytes</c> at the command stage cuts an HTTP response (BL-2988).</summary>
public sealed partial class CommandLineParserFaultTests
{
    private const string CutsHttpOnly = "option --fault: key after-bytes with stage=command cuts only http and https responses";

    [TestMethod]
    public void Parse_TheReportedCutRule_IsRead()
    {
        var fault = Served("--fault", "drop;stage=command;path=/orders;after-bytes=300;times=1", Url).Faults.Single();

        Assert.AreEqual(new ConfiguredFault(FaultKind.Drop) { Stage = FaultStage.Command, Path = "/orders", AfterBytes = 300, Times = 1 }, fault);
        Assert.IsTrue(fault.CutsResponseBody);
    }

    [TestMethod]
    [DataRow("drop;stage=command;after-bytes=1;scheme=http")]
    [DataRow("drop;stage=command;after-bytes=1;scheme=HTTPS;close=reset")]
    [DataRow("drop;stage=command;after-bytes=1;listener=https://127.0.0.1:0")]
    public void Parse_ACutOfAnHttpOrHttpsResponse_IsRead(string item) =>
        Assert.IsTrue(Served("--fault", item, "http://127.0.0.1:0/", "smtp://127.0.0.1:0").Faults.Single().CutsResponseBody);

    [TestMethod]
    [DataRow("drop")]
    [DataRow("drop;after-bytes=5")]
    [DataRow("drop;stage=command")]
    [DataRow("drop;after-received-bytes=5")]
    [DataRow("delay;ms=1;stage=command")]
    public void Parse_AnyOtherRule_CutsNoResponseBodyAndIsReadBesideEveryListener(string item) =>
        Assert.IsFalse(Served("--fault", item, "smtp://127.0.0.1:0").Faults.Single().CutsResponseBody);

    [TestMethod]
    [DataRow("drop;stage=command;after-bytes=0", "option --fault: key after-bytes must be 1 or more with stage=command")]
    [DataRow("drop;stage=command;after-bytes=5;close=graceful", "option --fault: key close=graceful cannot be given with stage=command")]
    [DataRow("drop;stage=command;after-bytes=5;scheme=s3", CutsHttpOnly + ", not scheme s3")]
    [DataRow("drop;stage=command;after-bytes=5;scheme=ws", CutsHttpOnly + ", not scheme ws")]
    [DataRow("drop;stage=command;after-bytes=5;scheme=http-proxy", CutsHttpOnly + ", not scheme http-proxy")]
    [DataRow("drop;stage=command;after-bytes=5;listener=smtp://127.0.0.1:0", CutsHttpOnly + ", not scheme smtp")]
    public void Parse_ACutNoServerCanMake_IsRefusedWithItsReason(string item, string message) =>
        AssertOptionRefused(["--fault", item, Url], message);

    [TestMethod]
    [DataRow("smtp://127.0.0.1:0")]
    [DataRow("ws://127.0.0.1:0")]
    public void Parse_AnUnscopedCutBesideAListenerThatCannotCut_IsRefused(string other) =>
        AssertOptionRefused(
            ["--fault", "drop;stage=command;after-bytes=5", Url, other],
            CutsHttpOnly + "; give scheme=http or scheme=https, or listen only on http and https");

    [TestMethod]
    public void Parse_AnUnscopedCutBesideAProxyListener_IsRefused() =>
        AssertOptionRefused(
            ["--fault", "drop;stage=command;after-bytes=5", "--proxy", "http://127.0.0.1:0"],
            CutsHttpOnly + "; give scheme=http or scheme=https, or listen only on http and https");
}
