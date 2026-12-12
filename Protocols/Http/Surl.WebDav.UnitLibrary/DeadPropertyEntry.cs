namespace Surl.WebDav;

/// <summary>
/// One dead property in a snapshot of <see cref="WebDavState"/>.
/// </summary>
/// <param name="Path">The resource key the property belongs to (see <see cref="WebDavState"/>).</param>
/// <param name="Element">The property element as XML text, whitespace preserved.</param>
public sealed record DeadPropertyEntry(string Path, string Element);
