namespace Surl.Mcp;

[TestClass]
public sealed class ToolsOffSwitchTests
{
    [TestMethod]
    public void FilePath_WithLocalAppData_IsDarkfactoryToolsOffUnderIt()
    {
        var toolsOff = new ToolsOffSwitch("local", "home", _ => false);

        Assert.AreEqual(Path.Combine("local", "darkfactory", "tools-off"), toolsOff.FilePath);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    public void FilePath_WithoutLocalAppData_IsUnderTheHomeDirectorysLocalShare(string? localAppData)
    {
        var toolsOff = new ToolsOffSwitch(localAppData, "home", _ => false);

        Assert.AreEqual(Path.Combine("home", ".local", "share", "darkfactory", "tools-off"), toolsOff.FilePath);
    }

    [TestMethod]
    public void FindRefusal_NoFile_IsNull()
    {
        Assert.IsNull(new ToolsOffSwitch("local", "home", _ => false).FindRefusal());
    }

    [TestMethod]
    public void FindRefusal_FilePresent_NamesItAndSaysHowToTurnTheToolsBackOn()
    {
        var asked = new List<string>();
        var toolsOff = new ToolsOffSwitch("local", "home", path =>
        {
            asked.Add(path);
            return true;
        });

        var refusal = toolsOff.FindRefusal();

        Assert.AreEqual(
            $"surl-mcp is off because {toolsOff.FilePath} exists, which turns off all our tools: nothing was started or changed, "
            + "and your MCP client works as normal. Delete that file to turn the tools back on.",
            refusal);
        CollectionAssert.AreEqual(new[] { toolsOff.FilePath }, asked);
    }

    [TestMethod]
    public void Constructor_NullHomeDirectoryOrFileExists_ThrowsArgumentNullException()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new ToolsOffSwitch(null, null!, _ => false));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ToolsOffSwitch(null, "home", null!));
    }
}
