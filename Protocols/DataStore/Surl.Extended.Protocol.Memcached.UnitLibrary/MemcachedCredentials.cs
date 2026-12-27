using System.Text;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>
/// The user name and password of a login's data block: its first two words split at spaces. Words
/// after them are ignored, as memcached ignores them.
/// </summary>
/// <param name="UserName">The first word, read as UTF-8.</param>
/// <param name="Password">The second word's bytes.</param>
internal sealed record MemcachedCredentials(string UserName, ReadOnlyMemory<byte> Password)
{
    /// <summary>The credentials in <paramref name="data"/>, or <see langword="null"/> when it has fewer than two words.</summary>
    public static MemcachedCredentials? Read(ReadOnlySpan<byte> data) =>
        MemcachedCommandLine.SplitAtSpaces(data) is [var userName, var password, ..]
            ? new(Encoding.UTF8.GetString(userName), password)
            : null;
}
