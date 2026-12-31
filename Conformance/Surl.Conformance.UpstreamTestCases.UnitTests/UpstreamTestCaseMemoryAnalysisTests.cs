using static Surl.Conformance.UpstreamTestCases.UpstreamTestCaseText;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Checks the reading of a curl memory dump against hand-written dumps in the format of upstream's
/// <c>memdebug.c</c>, as <c>tests/memanalyzer.pm</c> at tag <c>curl-8_21_0</c> judges them.
/// </summary>
[TestClass]
public sealed class UpstreamTestCaseMemoryAnalysisTests
{
    [TestMethod]
    public void Analyze_EveryAllocationKindFreed_FindsNoProblemAndCounts()
    {
        var analysis = Analyze(
            "MEM a.c:1 malloc(32) = 0xa1\n" +
            "MEM a.c:2 calloc(2,8) = 0xa2\n" +
            "MEM a.c:3 realloc((nil), 10) = 0xa3\n" +
            "MEM a.c:4 realloc(0xa3, 100) = 0xa4\n" +
            "MEM a.c:5 strdup(0xb0) (4) = 0xa5\n" +
            "MEM a.c:6 wcsdup(0xb1) (6) = 0xa6\n" +
            "MEM a.c:7 free((nil))\n" +
            "MEM a.c:8 free(0xa1)\n" +
            "MEM a.c:9 free(0xa2)\n" +
            "MEM a.c:10 free(0xa4)\n" +
            "MEM a.c:11 free(0xa5)\n" +
            "MEM a.c:12 free(0xa6)\n");

        Assert.IsEmpty(analysis.Problems);
        Assert.AreEqual(6, analysis.Allocations);
        Assert.AreEqual(158, analysis.MaximumAllocated);
    }

    [TestMethod]
    public void Analyze_MemoryNotFreed_ReportsTheLeakAndWhereItWasAllocated()
    {
        var analysis = Analyze("MEM a.c:1 malloc(32) = 0xa1\nMEM a.c:2 malloc(8) = 0xa2\nMEM a.c:3 free(0xa2)\n");

        CollectionAssert.AreEqual(
            new[] { "Leak detected: memory still allocated: 32 bytes", "At 0xa1, there is 32 bytes allocated by a.c:1" },
            analysis.Problems.ToArray());
    }

    [TestMethod]
    [DataRow("MEM a.c:1 free(0xa1)\n", "FREE ERROR: No memory allocated: MEM a.c:1 free(0xa1)")]
    [DataRow("MEM a.c:1 malloc(1) = 0xa1\nMEM a.c:2 free(0xa1)\nMEM a.c:3 free(0xa1)\n", "FREE ERROR: Memory freed twice at a.c:2: MEM a.c:3 free(0xa1)")]
    [DataRow("MEM a.c:1 malloc(1) = 0xa1\nMEM a.c:2 malloc(1) = 0xa1\nMEM a.c:3 free(0xa1)\n", "Mixed debug compile: 0xa1 is already allocated: MEM a.c:2 malloc(1) = 0xa1")]
    [DataRow("MEM a.c:1 nonsense\n", "Not recognized input line: nonsense")]
    [DataRow("WHAT is this\n", "Not recognized prefix line: WHAT is this")]
    [DataRow("\n\n", "Not recognized prefix line: ")]
    [DataRow("FD a.c:1 sclose(5)\n", "Close without open: FD a.c:1 sclose(5)")]
    [DataRow("FD a.c:1 socket() = 5\n", "Open file descriptor created at a.c:1")]
    [DataRow("FILE a.c:1 fclose(0x1)\n", "fclose() without fopen(): FILE a.c:1 fclose(0x1)")]
    [DataRow("FILE a.c:1 fopen(\"f\",\"r\") = 0x1\n", "fopen() left open, called at a.c:1")]
    [DataRow("ADDR a.c:1 freeaddrinfo(0x1)\n", "freeaddrinfo() without getaddrinfo(): ADDR a.c:1 freeaddrinfo(0x1)")]
    [DataRow("ADDR a.c:1 getaddrinfo() = 0x1\n", "getaddrinfo() result left, called at a.c:1")]
    public void Analyze_DumpRuntestsFaults_ReportsItsProblem(string dump, string expected) =>
        Assert.Contains(expected, Analyze(dump).Problems.ToList());

    [TestMethod]
    [DataRow("")]
    [DataRow("MEM a.c:1 malloc() = 0xa1")]
    [DataRow("MEM a.c:1 free((nil))")]
    [DataRow("BT a.c:1\nLIMIT a.c:2 malloc reached memlimit\nGETNAME a.c:3 getnameinfo()\n")]
    [DataRow("FD a.c:1 socket() = 5\nFD a.c:2 socketpair() = 6 7\nFD a.c:3 accept() = 8\nFD a.c:4 sclose(5)\nFD a.c:5 sclose(6)\nFD a.c:6 sclose(7)\nFD a.c:7 sclose(8)\nFD a.c:8 other()\n")]
    [DataRow("FILE a.c:1 fopen(\"f\",\"r\") = 0x1\nFILE a.c:2 fdopen(\"5\",\"w\") = 0x2\nFILE a.c:3 fopen(\"g\",\"r\") = (nil)\nFILE a.c:4 fclose(0x1)\nFILE a.c:5 fclose(0x2)\nFILE a.c:6 other()\n")]
    [DataRow("ADDR a.c:1 getaddrinfo() = (nil)\nADDR a.c:2 getaddrinfo() = 0x1\nADDR a.c:3 freeaddrinfo(0x1)\nADDR a.c:4 other()\n")]
    public void Analyze_DumpRuntestsAccepts_FindsNoProblem(string dump) =>
        Assert.IsEmpty(Analyze(dump).Problems);

    [TestMethod]
    public void Analyze_NullDump_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => UpstreamTestCaseMemoryAnalysis.Analyze(null!));

    private static UpstreamTestCaseMemoryAnalysis Analyze(string dump) => UpstreamTestCaseMemoryAnalysis.Analyze(Bytes(dump));
}
