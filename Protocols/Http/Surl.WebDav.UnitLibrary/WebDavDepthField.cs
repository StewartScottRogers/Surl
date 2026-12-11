namespace Surl.WebDav;

/// <summary>
/// Reads the <c>Depth</c> field (RFC 4918, section 10.2).
/// </summary>
internal static class WebDavDepthField
{
    /// <summary>
    /// Reads a field value; <c>0</c>, <c>1</c> and <c>infinity</c> (any case, surrounding spaces ignored) are
    /// <see cref="WebDavDepth.Zero"/>, <see cref="WebDavDepth.One"/> and <see cref="WebDavDepth.Infinity"/>.
    /// </summary>
    /// <param name="value">The field value, or <see langword="null"/> when the request has no <c>Depth</c> field,
    /// which section 9.1 reads as <c>infinity</c>.</param>
    /// <returns>What it asks for.</returns>
    public static WebDavDepth Read(string? value) =>
        value?.Trim() switch
        {
            null => WebDavDepth.Infinity,
            "0" => WebDavDepth.Zero,
            "1" => WebDavDepth.One,
            { } other when other.Equals("infinity", StringComparison.OrdinalIgnoreCase) => WebDavDepth.Infinity,
            _ => WebDavDepth.Invalid,
        };
}
