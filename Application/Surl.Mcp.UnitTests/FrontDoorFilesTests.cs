using System.Text;

namespace Surl.Mcp;

[TestClass]
public sealed class FrontDoorFilesTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("")]
    [DataRow("format=2\n3\nwhy\n")]
    [DataRow("format=1\nmany\nwhy\n")]
    public void Read_NoCountOrOneItCannotRead_IsZero(string content)
    {
        var folder = Directory.CreateTempSubdirectory("surl-front-door-count-");
        try
        {
            var count = FrontDoorFailureCount.Find(folder.FullName, "1.0.0", "client 1", []);
            File.WriteAllText(count.FilePath, content);

            Assert.AreEqual((0, string.Empty), count.Read());
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Find_ANewToolVersion_IsANewCount()
    {
        var old = FrontDoorFailureCount.Find("folder", "1.0.0", "client 1", []);

        Assert.AreNotEqual(old.FilePath, FrontDoorFailureCount.Find("folder", "1.0.1", "client 1", []).FilePath);
    }

    [TestMethod]
    public void AddReadAndClear_AFolderThatCannotBeMade_CountsNothingAndDoesNotThrow()
    {
        var notAFolder = Path.GetTempFileName();
        try
        {
            var count = FrontDoorFailureCount.Find(notAFolder, "1.0.0", "client 1", []);

            count.Add("why");
            count.Clear();

            Assert.AreEqual((0, string.Empty), count.Read());
        }
        finally
        {
            File.Delete(notAFolder);
        }
    }

    [TestMethod]
    public async Task ReadAsync_LinesLongLinesAndAnUnendedTail_ComeAsPieces()
    {
        var reader = new FrontDoorLineReader(new MemoryStream(Encoding.UTF8.GetBytes("ab\n" + new string('c', 200000) + "\ntail")), 65536);

        var lines = new List<string>();
        while (await reader.ReadAsync(TestContext.CancellationToken) is { } piece)
        {
            lines.Add(Encoding.UTF8.GetString(piece));
        }

        Assert.AreEqual("ab\n", lines[0]);
        Assert.IsTrue(lines[1].Length >= 65536 && !lines[1].Contains('\n'));
        Assert.AreEqual(200001, lines.Skip(1).SkipLast(1).Sum(piece => piece.Length));
        Assert.AreEqual("tail", lines[^1]);
    }

    [TestMethod]
    public async Task ReadAsync_AStreamThatFails_Ends()
    {
        var pipe = new System.IO.Pipelines.Pipe();
        await pipe.Writer.CompleteAsync(new IOException("broken"));
        var reader = new FrontDoorLineReader(pipe.Reader.AsStream());

        Assert.IsNull(await reader.ReadAsync(TestContext.CancellationToken));
    }

    [TestMethod]
    [DataRow("/usr/bin/dotnet", new[] { "/tool/surl-mcp.dll", "--root", "." })]
    [DataRow("/tool/surl-mcp", new[] { "--root", "." })]
    public void CommandFor_DotnetOrTheProgramItself_RunsThisProgramAgain(string processPath, string[] expected)
    {
        var command = RealToolProcess.CommandFor(processPath, "/tool/surl-mcp.dll", ["--root", "."]);

        Assert.AreEqual(processPath, command.FileName);
        CollectionAssert.AreEqual(expected, command.Arguments.ToArray());
    }
}
