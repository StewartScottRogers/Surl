namespace Surl.Extended.Protocol.Memcached;

/// <summary>What <see cref="MemcachedCommandReader.ReadLineAsync"/> found.</summary>
public enum MemcachedLineReadKind
{
    /// <summary>A whole line.</summary>
    Line,

    /// <summary>A line past its bound: close with no bytes (ADR-0234 decision 2).</summary>
    LineTooLong,

    /// <summary>The client closed its side.</summary>
    ConnectionClosed,
}
