using System.Globalization;

namespace Surl.WebDav;

/// <summary>
/// Reads the <c>Timeout</c> field (RFC 4918 section 10.7) into the seconds a lock is granted (ADR-0213 decision 7).
/// </summary>
internal static class WebDavTimeoutField
{
    private const string SecondPrefix = "Second-";

    /// <summary>
    /// The first <c>Second-N</c> choice, limited to 1 through <see cref="WebDavLockTable.MaxSeconds"/>; a field with no such
    /// choice (none, <c>Infinite</c>, a malformed number) gets <see cref="WebDavLockTable.DefaultSeconds"/>.
    /// </summary>
    /// <param name="value">The field value, or <see langword="null"/>.</param>
    /// <returns>The seconds to grant.</returns>
    public static int Read(string? value)
    {
        foreach (string choice in (value ?? string.Empty).Split(',', StringSplitOptions.TrimEntries))
        {
            if (choice.StartsWith(SecondPrefix, StringComparison.OrdinalIgnoreCase)
                && long.TryParse(choice[SecondPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out long seconds))
            {
                return (int)Math.Clamp(seconds, 1, WebDavLockTable.MaxSeconds);
            }
        }

        return WebDavLockTable.DefaultSeconds;
    }
}
