using System.Xml.Linq;

namespace Surl.WebDav;

/// <summary>
/// One <c>set</c> or <c>remove</c> instruction of a <c>PROPPATCH</c> (RFC 4918, section 14.23 and 14.26).
/// </summary>
/// <param name="IsSet"><see langword="true"/> for <c>set</c>, <see langword="false"/> for <c>remove</c>.</param>
/// <param name="Property">For <c>set</c>, the property element with its value; for <c>remove</c>, an empty element
/// that only names the property.</param>
public sealed record DeadPropertyInstruction(bool IsSet, XElement Property);
