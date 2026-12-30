using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-3083: what a throwing OnEvent callback leaves behind - a log line each, and the first failures kept.
[TestClass]
public sealed class CallbackFailureLogTests
{
    [TestMethod]
    public void Report_PastTheMost_KeepsTheFirstCountsEveryOneAndLogsEveryOne()
    {
        var written = new StringWriter();
        var log = new CallbackFailureLog(written);

        for (var number = 1; number <= CallbackFailureLog.MaxKeptFailures + 2; number++)
        {
            log.Report(new HookFailedEvent("h1", HookFailure.Threw, "n" + number), new ExchangeEndedEvent(number, 0, 0));
        }

        var kept = log.Snapshot();
        Assert.HasCount(CallbackFailureLog.MaxKeptFailures, kept);
        Assert.AreEqual("n1", kept[0].Message);
        Assert.AreEqual(CallbackFailureLog.MaxKeptFailures + 2, log.Count);
        Assert.HasCount(CallbackFailureLog.MaxKeptFailures + 2, written.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
    }
}
