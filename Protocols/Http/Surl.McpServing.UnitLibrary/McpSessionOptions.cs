namespace Surl.McpServing;

/// <summary>What the server's host gives one MCP session: who the server is, the message limit and the list page size.</summary>
public sealed class McpSessionOptions
{
    /// <summary>The default message limit: 4 MiB, the newline excluded (ADR-0103 decision 1).</summary>
    public const int DefaultMaximumMessageBytes = 4 * 1024 * 1024;

    /// <summary>The default number of entries one page of <c>tools/list</c> lists (ADR-0103 decision 1).</summary>
    public const int DefaultListPageSize = 100;

    /// <summary>Initializes a new instance of the <see cref="McpSessionOptions" /> class.</summary>
    /// <param name="serverInfo">The <c>serverInfo</c> the <c>initialize</c> result carries.</param>
    /// <param name="instructions">The <c>instructions</c> the <c>initialize</c> result carries, or <see langword="null" /> for none.</param>
    /// <param name="maximumMessageBytes">The longest message accepted, in bytes; at least 1.</param>
    /// <param name="listPageSize">The most entries one page of a list holds; at least 1.</param>
    /// <param name="reportHandlerFailure">Told one line for each tool or resource handler that throws, or <see langword="null" /> for none; the wire answer is still <c>-32603 Internal error</c> without the exception text.</param>
    /// <param name="toolCallTimeLimit">The longest a <c>tools/call</c> waits for its handler, or <see langword="null" /> for no limit.</param>
    /// <param name="timeProvider">The clock the time limit is measured on, or <see langword="null" /> for <see cref="TimeProvider.System" />.</param>
    /// <param name="findToolCallRefusal">Asked before each tool call's handler: a text refuses the call with it as an <c>isError</c> result, <see langword="null" /> lets it run.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maximumMessageBytes" /> or <paramref name="listPageSize" /> is less than 1, or <paramref name="toolCallTimeLimit" /> is not more than zero.</exception>
    public McpSessionOptions(
        McpServerInfo serverInfo,
        string? instructions = null,
        int maximumMessageBytes = DefaultMaximumMessageBytes,
        int listPageSize = DefaultListPageSize,
        Action<string>? reportHandlerFailure = null,
        TimeSpan? toolCallTimeLimit = null,
        TimeProvider? timeProvider = null,
        Func<string?>? findToolCallRefusal = null)
    {
        ArgumentNullException.ThrowIfNull(serverInfo);
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumMessageBytes, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(listPageSize, 1);
        if (toolCallTimeLimit is { } limit)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(limit, TimeSpan.Zero, nameof(toolCallTimeLimit));
        }

        ServerInfo = serverInfo;
        Instructions = instructions;
        MaximumMessageBytes = maximumMessageBytes;
        ListPageSize = listPageSize;
        HandlerFailureReporter = reportHandlerFailure;
        ToolCallTimeLimit = toolCallTimeLimit;
        TimeProvider = timeProvider ?? TimeProvider.System;
        ToolCallRefusalFinder = findToolCallRefusal;
    }

    /// <summary>Gets the longest a <c>tools/call</c> waits for its handler, or <see langword="null" /> for no limit.</summary>
    public TimeSpan? ToolCallTimeLimit { get; }

    /// <summary>Gets the clock <see cref="ToolCallTimeLimit" /> is measured on.</summary>
    public TimeProvider TimeProvider { get; }

    /// <summary>
    /// Gets what is asked before each tool call's handler whether the call is refused, or <see langword="null" />
    /// when none is. A text it returns is the call's <c>isError</c> result and the handler never runs.
    /// </summary>
    public Func<string?>? ToolCallRefusalFinder { get; }

    /// <summary>Gets the <c>serverInfo</c> the <c>initialize</c> result carries.</summary>
    public McpServerInfo ServerInfo { get; }

    /// <summary>Gets the <c>instructions</c> the <c>initialize</c> result carries, or <see langword="null" /> for none.</summary>
    public string? Instructions { get; }

    /// <summary>
    /// Gets the longest message accepted, in bytes, the newline excluded. <see cref="McpStreamSession" /> accepts
    /// at most <see cref="Array.MaxLength" /> - 1 bytes when this is higher (ADR-0103 amendment 8).
    /// </summary>
    public int MaximumMessageBytes { get; }

    /// <summary>Gets the most entries one page of a list holds.</summary>
    public int ListPageSize { get; }

    /// <summary>
    /// Gets what is told one line for each tool or resource handler that throws, or <see langword="null" /> for none
    /// (BL-2531). The line names the method, the tool or resource and the exception's type and message; none of it
    /// reaches the client, which gets <c>-32603 Internal error</c>.
    /// </summary>
    public Action<string>? HandlerFailureReporter { get; }

    internal void ReportHandlerFailure(string method, string name, Exception failure) =>
        HandlerFailureReporter?.Invoke($"{method} {name} failed: {failure.GetType().FullName}: {failure.Message}");
}
