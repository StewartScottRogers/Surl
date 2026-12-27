namespace Surl.Extended.Protocol.Memcached;

/// <summary>
/// What <see cref="MemcachedCommandLine.Read"/> makes of one line: a command, a refusal to answer,
/// or an HTTP request line that closes the connection.
/// </summary>
public sealed class MemcachedCommandLineOutcome
{
    private MemcachedCommandLineOutcome(MemcachedCommand? command, string? refusalLine, bool noReply)
    {
        Command = command;
        RefusalLine = refusalLine;
        NoReply = noReply;
    }

    /// <summary>The line's last word starts <c>HTTP/</c> and its name is unknown: close with no reply.</summary>
    public static MemcachedCommandLineOutcome CloseConnection { get; } = new(null, null, false);

    /// <summary>The command, or <see langword="null"/> when the line gives none.</summary>
    public MemcachedCommand? Command { get; }

    /// <summary>The reply line of a refused line, without its CR LF; otherwise <see langword="null"/>.</summary>
    public string? RefusalLine { get; }

    /// <summary>Whether the line asked for no reply, so neither a refusal nor the command's reply is sent.</summary>
    public bool NoReply { get; }

    /// <summary>Whether the connection is closed with no reply.</summary>
    public bool ClosesConnection => Command is null && RefusalLine is null;

    /// <summary>A line that gives <paramref name="command"/>.</summary>
    /// <param name="command">The command.</param>
    /// <returns>The outcome.</returns>
    public static MemcachedCommandLineOutcome Accepted(MemcachedCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return new(command, null, command.NoReply);
    }

    /// <summary>A line refused with <paramref name="refusalLine"/>; no data block is taken for it.</summary>
    /// <param name="refusalLine">The reply line, without its CR LF.</param>
    /// <param name="noReply">Whether the line asked for no reply.</param>
    /// <returns>The outcome.</returns>
    public static MemcachedCommandLineOutcome Refused(string refusalLine, bool noReply = false)
    {
        ArgumentNullException.ThrowIfNull(refusalLine);
        return new(null, refusalLine, noReply);
    }
}
