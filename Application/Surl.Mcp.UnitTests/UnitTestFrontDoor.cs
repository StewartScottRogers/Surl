using Surl.McpServing;

namespace Surl.Mcp;

/// <summary>
/// A front door over in-memory streams, a faulty-on-demand real tool, a manual clock and a temporary folder as
/// <c>LOCALAPPDATA</c>, so no test touches the user's profile or the tools-off switch.
/// </summary>
internal sealed class UnitTestFrontDoor : IDisposable
{
    private readonly CancellationToken stop;

    private readonly string folder = Directory.CreateTempSubdirectory("surl-front-door-").FullName;

    private readonly StringWriter errorText = new();

    private readonly TextWriter error;

    private readonly int writesBeforeFailure;

    public UnitTestFrontDoor(CancellationToken stop, int writesBeforeFailure = int.MaxValue)
    {
        this.stop = stop;
        this.writesBeforeFailure = writesBeforeFailure;
        error = TextWriter.Synchronized(errorText);
        Environment[ToolsOffSwitch.LocalAppDataEnvironmentVariable] = folder;
        Renew();
    }

    public Dictionary<string, string?> Environment { get; } = [];

    public string[] Arguments { get; set; } = [];

    public Exception? StartFailure { get; set; }

    public int Starts { get; private set; }

    public UnitTestChannelInputStream Client { get; private set; } = null!;

    public UnitTestLineOutputStream Output { get; private set; } = null!;

    public UnitTestRealToolProcess Tool { get; private set; } = null!;

    public UnitTestWaitedOnTimeProvider Time { get; } = new();

    public Task<int> Session { get; private set; } = null!;

    public string ErrorText => errorText.ToString().TrimEnd();

    public FrontDoorSeams CreateSeams() =>
        new(
            () => true,
            name => Environment.GetValueOrDefault(name),
            () => Client,
            () => Output,
            () => error,
            _ =>
            {
                Starts++;
                return StartFailure is null ? Tool : throw StartFailure;
            },
            Time);

    public void Start() => Session = FrontDoor.RunAsync(Arguments, CreateSeams(), stop);

    public async Task HandshakeAsync(string request, string reply)
    {
        Client.WriteLine(request);
        await Tool.NextInputAsync();
        Tool.Write(reply);
        await Output.NextWriteAsync();
    }

    // A whole session of one handshake, returning the instructions it was answered with.
    public async Task<string> RunOneHandshakeAsync(string request)
    {
        Renew();
        Client.WriteLine(request);
        Client.Complete();
        Start();
        await Session;
        using var document = System.Text.Json.JsonDocument.Parse(Output.Writes[0]);
        return document.RootElement.GetProperty("result").GetProperty("instructions").GetString()!;
    }

    public string[] CountFiles()
    {
        var darkFactory = Path.Combine(folder, "darkfactory");
        return Directory.Exists(darkFactory) ? Directory.GetFiles(darkFactory) : [];
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);

    // A new client, output and tool, for the next session over the same folder.
    public void Renew()
    {
        Client = new UnitTestChannelInputStream();
        Output = new UnitTestLineOutputStream(writesBeforeFailure);
        Tool = new UnitTestRealToolProcess();
    }
}
