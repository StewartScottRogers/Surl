namespace Surl.ObliviousHttp;

/// <summary>Why a Binary HTTP message is invalid (RFC 9292 section 4); <see cref="None"/> means it is not.</summary>
public enum BinaryHttpMalformation
{
    /// <summary>The message is well formed.</summary>
    None = 0,

    /// <summary>The message ends inside a part that cannot be truncated (RFC 9292 section 3.8).</summary>
    Truncated,

    /// <summary>The framing indicator is not one this kind of message may start with (section 3.3).</summary>
    BadFramingIndicator,

    /// <summary>A padding byte after the trailer section is not zero (section 3.8).</summary>
    NonZeroPadding,

    /// <summary>The message holds more field lines or content than <see cref="BinaryHttpLimits"/> allows.</summary>
    TooLarge,

    /// <summary>The method or the scheme is empty or is not a token (section 3.4).</summary>
    InvalidRequestControlData,

    /// <summary>A field line has a zero-length name (section 3.6).</summary>
    EmptyFieldName,

    /// <summary>A field name has a byte HTTP/2 does not permit, including an upper-case letter (section 3.6).</summary>
    InvalidFieldName,

    /// <summary>A field value holds NUL, CR or LF, or starts or ends with a space or tab (section 3.6).</summary>
    InvalidFieldValue,

    /// <summary>A field is named <c>:method</c>, <c>:scheme</c>, <c>:authority</c>, <c>:path</c> or <c>:status</c>, or a trailer is a pseudo-field.</summary>
    ForbiddenPseudoField,

    /// <summary>A pseudo-field comes after an ordinary field (section 3.6).</summary>
    MisplacedPseudoField,
}
