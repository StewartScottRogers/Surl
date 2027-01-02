namespace Surl.Mcp;

/// <summary>
/// The one switch outside the host that turns off all our tools (compatibility standard, rule 3; ADR-0257): the
/// file <c>darkfactory/tools-off</c> under <c>LOCALAPPDATA</c>, or under <c>~/.local/share</c> without it. While
/// the file exists <c>surl-mcp</c> runs no tool call. It is looked for on each call, so creating or deleting it
/// takes effect at once.
/// </summary>
public sealed class ToolsOffSwitch
{
    /// <summary>The environment variable that names the folder the switch's file is under.</summary>
    public const string LocalAppDataEnvironmentVariable = "LOCALAPPDATA";

    private readonly Func<string, bool> fileExists;

    /// <summary>Initializes a new instance of the <see cref="ToolsOffSwitch"/> class.</summary>
    /// <param name="localAppData">The value of <c>LOCALAPPDATA</c>; <see langword="null"/> or empty when unset.</param>
    /// <param name="homeDirectory">The user's home directory, used without <c>LOCALAPPDATA</c>.</param>
    /// <param name="fileExists">Whether a file exists.</param>
    /// <exception cref="ArgumentNullException"><paramref name="homeDirectory"/> or <paramref name="fileExists"/> is <see langword="null"/>.</exception>
    public ToolsOffSwitch(string? localAppData, string homeDirectory, Func<string, bool> fileExists)
    {
        ArgumentNullException.ThrowIfNull(homeDirectory);
        ArgumentNullException.ThrowIfNull(fileExists);
        var localData = string.IsNullOrEmpty(localAppData) ? Path.Combine(homeDirectory, ".local", "share") : localAppData;
        FilePath = Path.Combine(localData, "darkfactory", "tools-off");
        this.fileExists = fileExists;
    }

    /// <summary>Gets the file whose existence turns the tools off.</summary>
    public string FilePath { get; }

    /// <summary>Looks for the file.</summary>
    /// <returns>Why a tool call is refused and how to turn the tools back on, or <see langword="null"/> when the file is not there.</returns>
    public string? FindRefusal() =>
        fileExists(FilePath)
            ? $"surl-mcp is off because {FilePath} exists, which turns off all our tools: nothing was started or changed, "
                + "and your MCP client works as normal. Delete that file to turn the tools back on."
            : null;
}
