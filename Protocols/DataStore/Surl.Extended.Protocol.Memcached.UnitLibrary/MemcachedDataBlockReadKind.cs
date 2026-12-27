namespace Surl.Extended.Protocol.Memcached;

/// <summary>What <see cref="MemcachedCommandReader.ReadDataBlockAsync"/> found.</summary>
public enum MemcachedDataBlockReadKind
{
    /// <summary>The declared bytes, then CR LF.</summary>
    Data,

    /// <summary>The two bytes after the declared ones are not CR LF; reading goes on after them.</summary>
    Unterminated,

    /// <summary>The client closed its side.</summary>
    ConnectionClosed,
}
