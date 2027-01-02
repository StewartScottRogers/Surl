using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Surl.Mcp;

/// <summary>
/// The front door's count of failures in a row, kept in one small file per tool version, MCP client and
/// configuration, so that a change of any of them starts a new count. Deleting the file resets it. A file that
/// cannot be read or written counts as no failures: the front door never fails over its own state.
/// </summary>
internal sealed class FrontDoorFailureCount
{
    /// <summary>The count at which the front door stops starting the real tool.</summary>
    public const int Limit = 3;

    // The file's own version number (compatibility standard, rule 4).
    private const string FormatLine = "format=1";

    private FrontDoorFailureCount(string filePath) => FilePath = filePath;

    /// <summary>Gets the file that holds the count.</summary>
    public string FilePath { get; }

    /// <summary>Finds the count for one tool version, client and configuration.</summary>
    /// <param name="folder">The folder the file is in.</param>
    /// <param name="toolVersion">The tool's full version.</param>
    /// <param name="client">The MCP client's name and version.</param>
    /// <param name="configuration">The command line and the environment settings the tool runs with.</param>
    /// <returns>The count.</returns>
    public static FrontDoorFailureCount Find(string folder, string toolVersion, string client, IEnumerable<string> configuration)
    {
        var key = string.Join('\0', [toolVersion, client, .. configuration]);
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..16];
        return new FrontDoorFailureCount(Path.Combine(folder, $"surl-mcp-failures-{hash}.txt"));
    }

    /// <summary>Reads the count and the last failure's reason.</summary>
    /// <returns>The count, 0 when there is no readable count, and the reason.</returns>
    public (int Failures, string Reason) Read()
    {
        try
        {
            var lines = File.ReadAllLines(FilePath);
            return lines is [FormatLine, var count, var reason]
                && int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out int failures)
                    ? (failures, reason)
                    : (0, string.Empty);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return (0, string.Empty);
        }
    }

    /// <summary>Counts one more failure.</summary>
    /// <param name="reason">Why the tool failed, on one line.</param>
    public void Add(string reason)
    {
        var count = (Read().Failures + 1).ToString(CultureInfo.InvariantCulture);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllLines(FilePath, [FormatLine, count, reason]);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Forgets the failures, after a session that ended well.</summary>
    public void Clear()
    {
        try
        {
            File.Delete(FilePath);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
        }
    }
}
