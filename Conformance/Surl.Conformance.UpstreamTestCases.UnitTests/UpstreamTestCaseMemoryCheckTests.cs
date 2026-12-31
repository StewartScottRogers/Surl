using static Surl.Conformance.UpstreamTestCases.UpstreamTestCaseText;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Checks the memory check of the verify checker: leaks and <c>&lt;limits&gt;</c>, as runtests
/// applies them with <c>TrackMemory</c> at tag <c>curl-8_21_0</c>.
/// </summary>
[TestClass]
public sealed class UpstreamTestCaseMemoryCheckTests
{
    private const string Clean = "MEM a.c:1 malloc(200) = 0xa1\nMEM a.c:2 free(0xa1)\n";

    private const string Leaking = "MEM a.c:1 malloc(200) = 0xa1\n";

    [TestMethod]
    public void Check_TrackMemoryAndLeakingDump_FailsMemory()
    {
        var result = Check("", Leaking);

        Assert.AreEqual("memory", result.FailedSection);
        Assert.AreEqual("Leak detected: memory still allocated: 200 bytes; At 0xa1, there is 200 bytes allocated by a.c:1", result.Difference);
    }

    [TestMethod]
    public void Check_TrackMemoryAndCleanDump_Passes() => Assert.IsTrue(Check("", Clean).Passed);

    [TestMethod]
    public void Check_TrackMemoryAndNoDump_Passes() => Assert.IsTrue(Check("", null).Passed);

    [TestMethod]
    public void Check_NoTrackMemoryAndLeakingDump_Passes() => Assert.IsTrue(Check("", Leaking, trackMemory: false).Passed);

    [TestMethod]
    public void Check_WrongExitCodeAndLeakingDump_FailsErrorCodeFirst() =>
        Assert.AreEqual("errorcode", Check("<errorcode>\n7\n</errorcode>\n", Leaking).FailedSection);

    [TestMethod]
    [DataRow("<limits>\nAllocations: 0\n</limits>\n", "allocs", "0 allocations allowed, did 1")]
    [DataRow("<limits>\nmaximum allocated: 199\n</limits>\n", "allocsize", "199 bytes allowed at once, had 200")]
    public void Check_DumpOverTheCasesLimit_Fails(string verify, string section, string difference)
    {
        var result = Check(verify, Clean);

        Assert.AreEqual(section, result.FailedSection);
        Assert.AreEqual(difference, result.Difference);
    }

    [TestMethod]
    public void Check_DumpWithinTheCasesLimits_Passes() =>
        Assert.IsTrue(Check("<limits>\nAllocations: 1\nMaximum allocated: 200\nsomething else\n</limits>\n", Clean).Passed);

    [TestMethod]
    public void Check_MoreThanAThousandAllocationsAndNoLimits_FailsAllocs()
    {
        var dump = string.Concat(Enumerable.Repeat(Clean, 1001));

        Assert.AreEqual("allocs", Check("", dump).FailedSection);
    }

    [TestMethod]
    public void Check_MoreThanAMillionBytesAndNoLimits_FailsAllocsize() =>
        Assert.AreEqual("allocsize", Check("", "MEM a.c:1 malloc(1000001) = 0xa1\nMEM a.c:2 free(0xa1)\n").FailedSection);

    private static UpstreamTestCaseVerifyResult Check(string verify, string? dump, bool trackMemory = true)
    {
        var testCase = UpstreamTestCaseParser.Parse(Bytes($"<testcase>\n<verify>\n{verify}</verify>\n</testcase>\n"), Environment());
        var run = new UpstreamTestCaseRunRecord(0, [], [], [], [], [], []) { MemoryDump = dump is null ? null : Bytes(dump) };
        var features = new HashSet<string>(trackMemory ? ["TrackMemory"] : [], StringComparer.Ordinal);

        return new UpstreamTestCaseVerifyChecker(new UnitTestInMemoryRunFiles(), features).Check(testCase, run);
    }
}
