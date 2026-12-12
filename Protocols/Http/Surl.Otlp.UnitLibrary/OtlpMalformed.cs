namespace Surl.Otlp;

/// <summary>
/// Why an OTLP export could not be decoded. Every member has a fixed message in <see cref="OtlpStatusWriter" />, so no
/// failure ever echoes the peer's input.
/// </summary>
public enum OtlpMalformed
{
    /// <summary>Nothing is wrong.</summary>
    None = 0,

    /// <summary>The body ends inside a varint.</summary>
    TruncatedVarint,

    /// <summary>A varint runs past 10 bytes.</summary>
    VarintTooLong,

    /// <summary>The body ends inside a field, or a length runs past the end.</summary>
    TruncatedField,

    /// <summary>A tag names field number 0 or one past 2^29 - 1.</summary>
    InvalidFieldNumber,

    /// <summary>A group or an undefined wire type.</summary>
    UnsupportedWireType,

    /// <summary>A field's wire type does not match the field's type.</summary>
    WrongWireType,

    /// <summary>A trace id that is not 16 bytes or a span id that is not 8.</summary>
    WrongIdLength,

    /// <summary>The body is not JSON (or nests past the reader's depth).</summary>
    InvalidJson,

    /// <summary>A JSON value is not of the kind the field needs.</summary>
    WrongJsonType,

    /// <summary>A trace or span id with a character that is not a hex digit.</summary>
    InvalidHexId,

    /// <summary>A JSON enum given as anything but an integer.</summary>
    EnumNotInteger,

    /// <summary>A number out of range for its field, or an enum value no name is defined for.</summary>
    NumberOutOfRange,

    /// <summary>A bytes value that is not base64.</summary>
    InvalidBase64,

    /// <summary>A value nested past 64 levels.</summary>
    NestingTooDeep,

    /// <summary>A body announced as gzip that is not valid gzip.</summary>
    InvalidGzip,

    /// <summary>A body, or its decompressed form, past 16 MiB.</summary>
    ExportTooLarge,
}
