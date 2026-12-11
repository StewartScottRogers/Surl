namespace Surl.WebDav;

/// <summary>
/// What a <c>Depth</c> field asks for (RFC 4918, section 10.2).
/// </summary>
internal enum WebDavDepth
{
    /// <summary>The resource alone.</summary>
    Zero,

    /// <summary>The resource and its direct members.</summary>
    One,

    /// <summary>The resource and everything under it; also what no <c>Depth</c> field means.</summary>
    Infinity,

    /// <summary>A value the section does not define.</summary>
    Invalid,
}
