namespace Surl.WebDav;

/// <summary>
/// Which of the three choices of a <c>propfind</c> body (RFC 4918, section 14.20) a request makes.
/// </summary>
internal enum PropfindKind
{
    /// <summary>Every live property the resource has, with its value (<c>allprop</c>, or an empty body).</summary>
    AllProperties,

    /// <summary>Every property name, without a value (<c>propname</c>).</summary>
    PropertyNames,

    /// <summary>Only the properties a <c>prop</c> element names.</summary>
    NamedProperties,
}
