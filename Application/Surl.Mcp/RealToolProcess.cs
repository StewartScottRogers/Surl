using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Surl.Mcp;

/// <summary>The real tool as a child process: this same <c>surl-mcp</c>, marked as running behind the front door.</summary>
internal sealed class RealToolProcess : IRealToolProcess
{
    /// <summary>The environment variable that tells a <c>surl-mcp</c> it is the real tool, not the front door.</summary>
    public const string BehindFrontDoorEnvironmentVariable = "SURL_MCP_BEHIND_FRONT_DOOR";

    private const string StartsAProcess = "Starts or drives a process; RealToolProcessTests runs it in Integration tests.";

    private readonly Process process;

    [ExcludeFromCodeCoverage(Justification = StartsAProcess)]
    private RealToolProcess(Process process) => this.process = process;

    public Stream Input
    {
        [ExcludeFromCodeCoverage(Justification = StartsAProcess)]
        get => process.StandardInput.BaseStream;
    }

    public Stream Output
    {
        [ExcludeFromCodeCoverage(Justification = StartsAProcess)]
        get => process.StandardOutput.BaseStream;
    }

    public Stream Error
    {
        [ExcludeFromCodeCoverage(Justification = StartsAProcess)]
        get => process.StandardError.BaseStream;
    }

    /// <summary>Gets the command that runs this program again.</summary>
    /// <param name="processPath">The running process's file: a native or apphost <c>surl-mcp</c>, or <c>dotnet</c>.</param>
    /// <param name="entryPath">The program's own file, which <c>dotnet</c> is given first.</param>
    /// <param name="arguments">The command-line arguments.</param>
    /// <returns>The file to run and its arguments.</returns>
    public static (string FileName, IReadOnlyList<string> Arguments) CommandFor(
        string processPath, string entryPath, IReadOnlyList<string> arguments) =>
        string.Equals(Path.GetFileNameWithoutExtension(processPath), "dotnet", StringComparison.OrdinalIgnoreCase)
            ? (processPath, [entryPath, .. arguments])
            : (processPath, arguments);

    /// <summary>Starts this program again as the real tool.</summary>
    /// <param name="arguments">The command-line arguments.</param>
    /// <returns>The running process.</returns>
    [ExcludeFromCodeCoverage(Justification = StartsAProcess)]
    public static IRealToolProcess StartThisProgram(IReadOnlyList<string> arguments)
    {
        var command = CommandFor(Environment.ProcessPath!, Environment.GetCommandLineArgs()[0], arguments);
        return Start(command.FileName, command.Arguments);
    }

    /// <summary>Starts a process with its three standard streams redirected, marked as behind the front door.</summary>
    /// <param name="fileName">The file to run.</param>
    /// <param name="arguments">Its arguments.</param>
    /// <returns>The running process.</returns>
    /// <exception cref="System.ComponentModel.Win32Exception">The file cannot be run.</exception>
    [ExcludeFromCodeCoverage(Justification = StartsAProcess)]
    public static RealToolProcess Start(string fileName, IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo(fileName, arguments)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        };
        start.Environment[BehindFrontDoorEnvironmentVariable] = "1";
        return new RealToolProcess(Process.Start(start)!);
    }

    [ExcludeFromCodeCoverage(Justification = StartsAProcess)]
    public async Task<int> WaitForExitAsync()
    {
        await process.WaitForExitAsync().ConfigureAwait(false);
        return process.ExitCode;
    }

    [ExcludeFromCodeCoverage(Justification = StartsAProcess)]
    public void Kill() => process.Kill();

    [ExcludeFromCodeCoverage(Justification = StartsAProcess)]
    public void Dispose()
    {
        process.Kill();
        process.Dispose();
    }
}
