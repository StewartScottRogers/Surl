namespace Surl.ObliviousHttp;

/// <summary>Which of the two layouts of RFC 9292 section 3 a message uses.</summary>
public enum BinaryHttpLengthKind
{
    /// <summary>Every field section and the content carry a length prefix (framing indicator 0 or 1).</summary>
    Known,

    /// <summary>Field sections and content are terminated by a zero (framing indicator 2 or 3).</summary>
    Indeterminate,
}
