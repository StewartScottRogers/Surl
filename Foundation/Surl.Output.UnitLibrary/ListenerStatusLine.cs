using Surl.Protocol.Abstractions;

namespace Surl.Output;

/// <summary>
/// Writes the listener status line, <c>Listening on &lt;scheme&gt;://&lt;host&gt;:&lt;bound port&gt;/</c>,
/// one per bound listen URL (ADR-0007, section 7). For a listen URL on a Unix domain socket the
/// line carries the port asked for and ends with <c> over </c> and the socket's
/// <see cref="UnixSocketAddress.UnixUrl"/> (ADR-0094, decision 6).
/// </summary>
/// <remarks>
/// Every line ends with <see cref="Environment.NewLine"/> (ADR-0007, section 5). Each line
/// is written with one call under a lock, so status lines from several threads never
/// interleave.
/// </remarks>
/// <param name="writer">Where the status lines go; <c>surl</c> passes stdout.</param>
public sealed class ListenerStatusLine(TextWriter writer)
{
    private readonly TextWriter writer = writer ?? throw new ArgumentNullException(nameof(writer));
    private readonly Lock writeLock = new();

    /// <summary>
    /// Formats a bound listen URL as the status line and the engine's notes write it:
    /// <c>&lt;scheme&gt;://&lt;host&gt;:&lt;bound port&gt;/</c>, the host bracketed when it
    /// is an IPv6 literal and a zone written as <c>%25&lt;zone&gt;</c>.
    /// </summary>
    /// <param name="listenUrl">
    /// The listen URL, with <see cref="ListenUrl.BoundPort"/> set; or one on a Unix domain socket,
    /// which binds no port, so its text carries the port asked for (ADR-0094, decision 6).
    /// </param>
    /// <returns>The listen URL's text, for example <c>http://[::1]:49731/</c>.</returns>
    /// <exception cref="ArgumentException"><paramref name="listenUrl"/> is on TCP and has no bound port yet.</exception>
    public static string FormatBoundListenUrl(ListenUrl listenUrl)
    {
        ArgumentNullException.ThrowIfNull(listenUrl);
        var bindsNoTcpPort = listenUrl.UnixSocket is not null || listenUrl.NamedPipe is not null || listenUrl.VmSocket is not null;
        var boundPort = bindsNoTcpPort ? listenUrl.Port : listenUrl.BoundPort;
        if (boundPort is null)
        {
            throw new ArgumentException("The listen URL has not been bound yet.", nameof(listenUrl));
        }

        var host = listenUrl.Host.Contains(':', StringComparison.Ordinal)
            ? "[" + listenUrl.Host.Replace("%", "%25", StringComparison.Ordinal) + "]"
            : listenUrl.Host;

        return $"{listenUrl.Scheme}://{host}:{boundPort}/";
    }

    /// <summary>
    /// Formats the status line for a bound listen URL, without its line ending.
    /// </summary>
    /// <param name="listenUrl">The listen URL, with <see cref="ListenUrl.BoundPort"/> set, or one on a Unix domain socket.</param>
    /// <returns>
    /// <c>Listening on </c> and <see cref="FormatBoundListenUrl"/>'s text, and for a listen URL on a
    /// Unix domain socket <c> over </c> and the socket in curl's own words
    /// (<c>Listening on http://localhost:80/ over unix:///tmp/surl.sock</c>, ADR-0094, decision 6), and for one on
    /// a Windows named pipe <c> over npipe:////./pipe/&lt;name&gt;</c> (ADR-0217, decision 7), and for one on a
    /// Hyper-V socket or vsock <c> over hyperv://&lt;vm&gt;/&lt;service&gt;</c> or <c> over vsock://&lt;cid&gt;:&lt;port&gt;</c> (ADR-0218, decision 8).
    /// </returns>
    /// <exception cref="ArgumentException"><paramref name="listenUrl"/> is on TCP and has no bound port yet.</exception>
    public static string Format(ListenUrl listenUrl)
    {
        var line = "Listening on " + FormatBoundListenUrl(listenUrl);
        if (listenUrl.UnixSocket is { } unixSocket)
        {
            return line + " over " + unixSocket.UnixUrl;
        }

        if (listenUrl.NamedPipe is { } namedPipe)
        {
            return line + " over " + namedPipe.NamedPipeUrl;
        }

        return listenUrl.VmSocket is { } vmSocket ? line + " over " + vmSocket.VmSocketUrl : line;
    }

    /// <summary>
    /// Writes the status line for a bound listen URL, ending with <see cref="Environment.NewLine"/>.
    /// </summary>
    /// <param name="listenUrl">The listen URL, with <see cref="ListenUrl.BoundPort"/> set, or one on a Unix domain socket.</param>
    /// <exception cref="ArgumentException"><paramref name="listenUrl"/> is on TCP and has no bound port yet.</exception>
    public void Write(ListenUrl listenUrl)
    {
        var line = Format(listenUrl) + Environment.NewLine;
        lock (writeLock)
        {
            writer.Write(line);
        }
    }
}
