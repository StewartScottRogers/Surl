namespace Surl.Mcp;

/// <summary>What the front door asks of the process, so tests drive it with in-memory streams and faulty tools.</summary>
/// <param name="IsInputRedirected">Whether standard input is a pipe or file, as an MCP client's is.</param>
/// <param name="ReadEnvironmentVariable">Reads an environment variable.</param>
/// <param name="OpenInput">Opens standard input.</param>
/// <param name="OpenOutput">Opens standard output.</param>
/// <param name="GetError">Gets standard error.</param>
/// <param name="StartRealTool">Starts the real tool with these command-line arguments.</param>
/// <param name="TimeProvider">The clock the front door's time limits run on.</param>
internal sealed record FrontDoorSeams(
    Func<bool> IsInputRedirected,
    Func<string, string?> ReadEnvironmentVariable,
    Func<Stream> OpenInput,
    Func<Stream> OpenOutput,
    Func<TextWriter> GetError,
    Func<IReadOnlyList<string>, IRealToolProcess> StartRealTool,
    TimeProvider TimeProvider)
{
    /// <summary>Gets the process's seams.</summary>
    public static FrontDoorSeams Process { get; } = new(
        () => System.Console.IsInputRedirected,
        Environment.GetEnvironmentVariable,
        System.Console.OpenStandardInput,
        System.Console.OpenStandardOutput,
        () => System.Console.Error,
        RealToolProcess.StartThisProgram,
        TimeProvider.System);
}
