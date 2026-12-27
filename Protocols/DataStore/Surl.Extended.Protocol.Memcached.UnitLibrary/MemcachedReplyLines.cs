namespace Surl.Extended.Protocol.Memcached;

/// <summary>The reply lines, without their CR LF, that the server answers with (ADR-0234).</summary>
public static class MemcachedReplyLines
{
    /// <summary>The version of memcached whose behaviour is followed, as <c>version</c> and <c>stats</c> give it.</summary>
    public const string ReportedVersion = "1.6.39";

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

    /// <summary>A data block whose two bytes after it are not CR LF.</summary>
    public const string BadDataChunk = "CLIENT_ERROR bad data chunk";

    /// <summary>A line before the login a connection needs that is not a login.</summary>
    public const string Unauthenticated = "CLIENT_ERROR unauthenticated";

    /// <summary>A refused login.</summary>
    public const string AuthenticationFailure = "CLIENT_ERROR authentication failure";

    /// <summary>A login whose data has fewer than two words, or is declared too long.</summary>
    public const string BadAuthenticationTokenFormat = "CLIENT_ERROR bad authentication token format";

    /// <summary>A login whose data block does not end where it said.</summary>
    public const string BadCommandLineTermination = "CLIENT_ERROR bad command line termination";

    /// <summary>A value stored, or a login accepted.</summary>
    public const string Stored = "STORED";

    /// <summary>There is no item under the key.</summary>
    public const string NotFound = "NOT_FOUND";

    /// <summary>A value declared past <see cref="MemcachedItems.MaxValueByteCount"/>.</summary>
    public const string ObjectTooLarge = "SERVER_ERROR object too large for cache";

    /// <summary>A value that would pass the bound on items or bytes, or an <c>out-of-space</c> fault.</summary>
    public const string OutOfMemoryStoring = "SERVER_ERROR out of memory storing object";
}
