namespace Surl.Extended.Protocol.Memcached;

/// <summary>The reply lines, without their CR LF, that reading a command can give (ADR-0234 decision 2).</summary>
public static class MemcachedReplyLines
{
    /// <summary>An empty line, an unknown command name or a wrong number of words.</summary>
    public const string Error = "ERROR";

    /// <summary>A key over 250 bytes, or a bad number on a storage or <c>verbosity</c> line.</summary>
    public const string BadCommandLineFormat = "CLIENT_ERROR bad command line format";

    /// <summary>A bad <c>exptime</c> or <c>flush_all</c> delay.</summary>
    public const string InvalidExptime = "CLIENT_ERROR invalid exptime argument";

    /// <summary>A bad <c>incr</c> or <c>decr</c> number.</summary>
    public const string InvalidDelta = "CLIENT_ERROR invalid numeric delta argument";

    /// <summary>A word after a <c>delete</c> key that is not <c>0</c> or <c>noreply</c>; two spaces before <c>Usage</c>.</summary>
    public const string DeleteUsage = "CLIENT_ERROR bad command line format.  Usage: delete <key> [noreply]";
}
