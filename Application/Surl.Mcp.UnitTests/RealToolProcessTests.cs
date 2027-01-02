using Surl.McpServing;

namespace Surl.Mcp;

[TestClass]
public sealed class RealToolProcessTests
{
    private const string Initialize =
        """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestCategory("Integration")]
    [DataRow(false, "These tools run Surl protocol servers")]
    [DataRow(true, "is not a directory")]
    public async Task RunAsync_TheBuiltSurlMcpBehindTheFrontDoor_AnswersTheHandshake(bool missingRoot, string expected)
    {
        var folder = Directory.CreateTempSubdirectory("surl-front-door-process-");
        try
        {
            var input = new UnitTestChannelInputStream();
            var output = new UnitTestLineOutputStream();
            var program = Path.Combine(AppContext.BaseDirectory, "surl-mcp.dll");
            var seams = FrontDoorSeams.Process with
            {
                ReadEnvironmentVariable = name => name == ToolsOffSwitch.LocalAppDataEnvironmentVariable ? folder.FullName : null,
                OpenInput = () => input,
                OpenOutput = () => output,
                GetError = () => TextWriter.Null,
                StartRealTool = arguments => RealToolProcess.Start("dotnet", [program, .. arguments]),
            };
            string[] arguments = missingRoot ? ["--root", Path.Combine(folder.FullName, "missing")] : [];

            var session = FrontDoor.RunAsync(arguments, seams, TestContext.CancellationToken);
            input.WriteLine(Initialize);
            var answer = await output.NextWriteAsync();
            input.Complete();

            Assert.AreEqual(missingRoot ? 2 : 0, await session);
            StringAssert.Contains(answer, expected);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
