namespace Surl.Protocol.Abstractions;

/// <summary>The type of one argument of a store operation (ADR-0200, decision 5).</summary>
public enum StoreArgumentType
{
    /// <summary>Text; an enum is its snake_case name.</summary>
    Text,

    /// <summary>A whole number held as a <see cref="long"/>.</summary>
    Integer,

    /// <summary>True or false.</summary>
    Flag,

    /// <summary>Bytes; a stream or byte array.</summary>
    Bytes,
}
