using System.Text;

namespace Surl.PeerDisclosure;

/// <summary>
/// The values a peer-disclosure test (NFR-019, ADR-0207 layer 2) plants behind a server's failure paths:
/// a Windows path, a POSIX path, a user name, an exception message and a version string. None may appear in
/// any byte the server sends to a peer. They are fixed text, read from no machine, so a test using them gives
/// the same answer on Windows, Linux and macOS. This one file is linked into each test project that sets
/// <c>UsesPlantedPeerSecrets</c> by the repository's <c>Directory.Build.targets</c>.
/// </summary>
internal static class PlantedPeerSecrets
{
    /// <summary>A Windows path, drive letter and backslashes.</summary>
    public const string WindowsPath = @"C:\Users\planted-peer-user\planted-secret-folder\planted-secret.dat";

    /// <summary>A POSIX path.</summary>
    public const string PosixPath = "/home/planted-peer-user/planted-secret-folder/planted-secret.dat";

    /// <summary>A user name, as <c>Environment.UserName</c> would give it.</summary>
    public const string UserName = "planted-peer-user";

    /// <summary>The text of an exception a store or file system might throw.</summary>
    public const string ExceptionMessage = "planted exception message: the store broke at planted-secret.dat";

    /// <summary>A version string, as a build, the runtime or the operating system would report one.</summary>
    public const string VersionString = "97.88.77.66-planted";

    /// <summary>Every planted value.</summary>
    public static IReadOnlyList<string> All { get; } = [WindowsPath, PosixPath, UserName, ExceptionMessage, VersionString];

    /// <summary>
    /// True when <paramref name="bytes"/> hold any planted value as raw single-byte text, as UTF-8, or as UTF-16
    /// in either byte order.
    /// </summary>
    public static bool ContainsAny(ReadOnlySpan<byte> bytes)
    {
        foreach (var value in All)
        {
            foreach (var encoded in Encodings(value))
            {
                if (bytes.IndexOf(encoded) >= 0)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static byte[][] Encodings(string value) =>
    [
        Encoding.Latin1.GetBytes(value),
        Encoding.UTF8.GetBytes(value),
        Encoding.Unicode.GetBytes(value),
        Encoding.BigEndianUnicode.GetBytes(value),
    ];
}
