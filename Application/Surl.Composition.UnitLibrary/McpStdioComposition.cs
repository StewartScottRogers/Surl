using Surl.Cli;
using Surl.Composition.Stores;
using Surl.Content;
using Surl.Core;
using Surl.Extended.Protocol.McpServer;
using Surl.Output;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// Serves <c>mcp+stdio:</c> (ADR-0111 decision 5): one MCP session on the host's standard input and output, the
/// only listen URL of its run. Standard output carries only MCP messages; every line this writes goes to the log.
/// </summary>
public static class McpStdioComposition
{
    private const long SessionExchangeId = 1;

    private const string ListenUrlText = "mcp+stdio:";

    private const string CannotCombine = "mcp+stdio: serves standard input and output and cannot be combined with another listen URL";

    /// <summary>Tells whether the command line asks for <c>mcp+stdio:</c>.</summary>
    /// <param name="commandLine">The parsed command line.</param>
    /// <returns><see langword="true"/> when any listen URL is <c>mcp+stdio</c>.</returns>
    public static bool IsAsked(SurlCommandLine commandLine)
    {
        ArgumentNullException.ThrowIfNull(commandLine);
        return commandLine.ListenUrls.Any(listenUrl => listenUrl.Scheme == ListenUrlParser.StdioScheme);
    }

    /// <summary>
    /// Refuses a command line that would put anything but MCP messages on standard output, or that serves another
    /// listen URL beside <c>mcp+stdio:</c>; both are <see cref="SurlExitCode.FailedInit"/>.
    /// </summary>
    /// <param name="commandLine">The parsed command line that <see cref="IsAsked"/>.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public static SurlStartFailure? FindRefusal(SurlCommandLine commandLine)
    {
        ArgumentNullException.ThrowIfNull(commandLine);
        if (commandLine.ListenUrls.Count > 1 || commandLine.ProxyListenUrls.Count > 0)
        {
            return Refuse(CannotCombine);
        }

        if (commandLine.TraceFile == "-" || commandLine.LogFile == "-")
        {
            return Refuse("mcp+stdio: standard output carries only MCP messages, so --trace, --trace-ascii and --log-file cannot write to '-'");
        }

        if (commandLine.Faults.Count > 0)
        {
            return Refuse("mcp+stdio: takes no --fault, because an mcp+stdio session is outside the serving engine, which applies the fault rules");
        }

        return commandLine.ControlListenUrl is not null
            ? Refuse("mcp+stdio: takes no --control, because an mcp+stdio session is outside the serving engine, which the control endpoint controls")
            : null;
    }

    /// <summary>
    /// Serves one session over <paramref name="input"/> and <paramref name="output"/> until the input ends or
    /// <paramref name="cancellationToken"/> is cancelled, over the content store the command line's exposure options give.
    /// <c>--max-message</c> bounds each message; 0, or more than <see cref="int.MaxValue"/>, is passed to the session
    /// as <see cref="int.MaxValue"/>. With <c>--directory</c> the directory is probed, its <c>.surl/lock</c> taken and
    /// held until this returns, and the store's owner and link records loaded, as the other modes do (ADR-0031
    /// decisions 3, 4 and 7, ADR-0241 decision 2, ADR-0242 decision 9).
    /// </summary>
    /// <param name="commandLine">The parsed command line, already past <see cref="FindRefusal"/>.</param>
    /// <param name="timeProvider">The clock the in-memory content store stamps with.</param>
    /// <param name="input">Standard input.</param>
    /// <param name="output">Standard output: only MCP messages are written to it.</param>
    /// <param name="log">The log stream, standard error: the status line goes here.</param>
    /// <param name="cancellationToken">Ends the session.</param>
    /// <param name="events">
    /// The event stream the session publishes on, as a connection to a network <c>mcp</c> listener does (ADR-0162
    /// amendment 1, BL-2538): the session is one exchange, with <see cref="ExchangeStartedEvent"/>, an
    /// <see cref="ExchangeBytesEvent"/> for each chunk read or written, the store changes its tools make, and
    /// <see cref="ExchangeEndedEvent"/>; <see langword="null"/> publishes nothing.
    /// </param>
    /// <param name="dataDirectoryFileSystem">The file system the <c>--directory</c> is read and written through;
    /// <see langword="null"/> is a <see cref="DiskContentFileSystem"/>.</param>
    /// <param name="canOpenDataDirectory">Tells whether the <c>--directory</c> can be opened;
    /// <see langword="null"/> is <see cref="DataDirectoryProbe.CanOpen"/>. Not called without <c>--directory</c>.</param>
    /// <param name="takeDataDirectoryLock">Takes the <c>--directory</c>'s lock;
    /// <see langword="null"/> is <see cref="DataDirectoryLock.Take"/>. Not called without <c>--directory</c>.</param>
    /// <returns>
    /// <see langword="null"/> when the session has ended, or, before anything is served: the
    /// <see cref="SurlExitCode.CouldNotReadFile"/> failure of a directory that cannot be opened or a record file
    /// that cannot be loaded, or the lock's refusal (<see cref="SurlExitCode.DataDirectoryInUse"/> or
    /// <see cref="SurlExitCode.CouldNotWriteFile"/>).
    /// </returns>
    public static async Task<SurlStartFailure?> ServeAsync(
        SurlCommandLine commandLine,
        TimeProvider timeProvider,
        Stream input,
        Stream output,
        TextWriter log,
        CancellationToken cancellationToken,
        ISurlEventPublisher? events = null,
        IContentFileSystem? dataDirectoryFileSystem = null,
        Func<string, bool>? canOpenDataDirectory = null,
        Func<string, DataDirectoryLockOutcome>? takeDataDirectoryLock = null)
    {
        ArgumentNullException.ThrowIfNull(commandLine);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(log);

        var directoryLock = TakeDirectoryLock(
            commandLine.DataDirectory,
            canOpenDataDirectory ?? DataDirectoryProbe.CanOpen,
            takeDataDirectoryLock ?? DataDirectoryLock.Take);
        if (directoryLock.FailureMessage is { } lockFailure)
        {
            return new SurlStartFailure(directoryLock.ExitCode, [lockFailure]);
        }

        using var heldLock = directoryLock.Holder;
        return await ServeSessionAsync(
            commandLine, timeProvider, input, output, log, events ?? DiscardingSurlEventPublisher.Instance,
            dataDirectoryFileSystem ?? new DiskContentFileSystem(), cancellationToken);
    }

    // The probe (37), then the lock (124, 23), as the other modes order them (ADR-0031 decisions 3 and 7).
    private static (SurlExitCode ExitCode, string? FailureMessage, IDisposable? Holder) TakeDirectoryLock(
        string? dataDirectory, Func<string, bool> canOpen, Func<string, DataDirectoryLockOutcome> takeLock)
    {
        if (dataDirectory is null)
        {
            return (SurlExitCode.Ok, null, null);
        }

        if (!canOpen(dataDirectory))
        {
            return (SurlExitCode.CouldNotReadFile, $"(37) Could not open directory {dataDirectory}", null);
        }

        var outcome = takeLock(dataDirectory);
        return (outcome.ExitCode, outcome.FailureMessage, outcome.Holder);
    }

    // The session itself, run while the caller holds the directory's lock.
    private static async Task<SurlStartFailure?> ServeSessionAsync(
        SurlCommandLine commandLine,
        TimeProvider timeProvider,
        Stream input,
        Stream output,
        TextWriter log,
        ISurlEventPublisher events,
        IContentFileSystem dataDirectoryFileSystem,
        CancellationToken cancellationToken)
    {
        ContentStore store;
        try
        {
            (store, var failureMessage) = await ComposeSessionContentStoreAsync(
                commandLine, timeProvider, events, dataDirectoryFileSystem, cancellationToken);
            if (failureMessage is not null)
            {
                return new SurlStartFailure(SurlExitCode.CouldNotReadFile, [failureMessage]);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Stopped before serving began: the same clean stop as one while serving.
            return null;
        }

        SurlServerComposition.WritePeerLinksWarning(commandLine, log);
        if (commandLine.LogLevel >= LogLevel.Info)
        {
            await log.WriteLineAsync("Listening on mcp+stdio:");
        }

        var bytesLog = new EventPublishingExchangeLog(SilentExchangeLog.Instance, events, SessionExchangeId, SilentExchangeLog.Instance);
        var streams = new ExchangeLoggingStream(input, output, bytesLog);
        events.Publish(new ExchangeStartedEvent(SessionExchangeId, ListenUrlText, McpStdioSession.Scheme, StandardStreamsPeer.Instance));
        try
        {
            await McpStdioSession.RunAsync(
                streams,
                streams,
                store,
                ExtendedProtocolServers.SurlVersion,
                MaximumMessageBytes(commandLine.Limits.MaxMessageBytes),
                cancellationToken,
                SessionExchangeId);
        }
        finally
        {
            events.Publish(new ExchangeEndedEvent(SessionExchangeId, bytesLog.ReceivedByteCount, bytesLog.SentByteCount));
        }

        return null;
    }

    // The session's content store, with the records under the data directory loaded; the failure message is the
    // text after "surl: " when one cannot be loaded.
    internal static async Task<(ContentStore Store, string? FailureMessage)> ComposeSessionContentStoreAsync(
        SurlCommandLine commandLine,
        TimeProvider timeProvider,
        ISurlEventPublisher events,
        IContentFileSystem dataDirectoryFileSystem,
        CancellationToken cancellationToken)
    {
        var store = SurlServerComposition.ComposeContentStore(
            commandLine,
            SurlServerComposition.ComposeContentFileSystem(commandLine, timeProvider, dataDirectoryFileSystem),
            events,
            EmptyFaultPlan.Instance);
        return (store, await SurlServerComposition.LoadContentRecordsAsync(store, commandLine.DataDirectory, cancellationToken));
    }

    // The session takes an int of at least 1, so --max-message 0, no limit, is the largest int, as over HTTP.
    private static int MaximumMessageBytes(long maxMessage) => maxMessage is 0 or > int.MaxValue ? int.MaxValue : (int)maxMessage;

    private static SurlStartFailure Refuse(string line) => new(SurlExitCode.FailedInit, [line]);
}
