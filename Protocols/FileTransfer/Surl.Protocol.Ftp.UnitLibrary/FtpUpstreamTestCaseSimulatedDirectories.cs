using System.Globalization;
using System.Text;

namespace Surl.Protocol.Ftp;

/// <summary>
/// The made-up directory tree upstream's FTP test server answers from below <c>/fully_simulated</c>,
/// for its wildcard cases: ported from <c>tests/directories.pm</c> (its lists, sizes and line
/// layout) and <c>switch_directory</c> in <c>tests/ftpserver.pl</c>, tag <c>curl-8_21_0</c>.
/// </summary>
internal static class FtpUpstreamTestCaseSimulatedDirectories
{
    private const string Root = "/";
    private const string Simulated = "/fully_simulated";
    private const string TestNumberPrefix = "test-";

    private static readonly SimulatedEntry Dot = new(".", "04-27-10  05:12AM", "drwxrwxrwx", "Apr 27  5:12", 4, 20480);
    private static readonly SimulatedEntry DotDot = new("..", "04-23-10  03:12AM", "drwxrwxrwx", "Apr 23  3:12", 4, 20480);
    private static readonly SimulatedEntry Chmod1 = File("chmod1", "01-11-10  10:00AM", "-r--r--r--", "Jan 11 10:00", "This file should have permissions 444\n");
    private static readonly SimulatedEntry Chmod2 = File("chmod2", "02-01-10  08:00AM", "-rw-rw-rw-", "Feb  1  8:00", "This file should have permissions 666\n");
    private static readonly SimulatedEntry Chmod3 = File("chmod3", "02-01-10  08:00AM", "-rwxrwxrwx", "Feb  1  8:00", "This file should have permissions 777\n");

    // chmod4 and chmod5 are directories that nonetheless have content, which SIZE and RETR answer with.
    private static readonly SimulatedEntry Chmod4 =
        new("chmod4", "05-04-10  04:31AM", "d--S--S--t", "May  4  4:31", 1, 4096, "This file should have permissions 001\n");
    private static readonly SimulatedEntry Chmod5 =
        new("chmod5", "05-04-10  04:31AM", "d--s--s--T", "May  4  4:31", 1, 4096, "This file should have permissions 110\n");
    private static readonly SimulatedEntry EmptyFile = File("empty_file.dat", "04-27-10  11:01AM", "-rw-r--r--", "Apr 27 11:01", "");
    private static readonly SimulatedEntry FileTxt = File("file.txt", "04-27-10  11:01AM", "-rw-r--r--", "Apr 27 11:01", "This is content of file \"file.txt\"\n");
    private static readonly SimulatedEntry DotNeXt = new(".NeXT", "01-23-05  02:05AM", "drwxrwxrwx", "Jan 23  2:05", 4, 4096);
    private static readonly SimulatedEntry SomeOtherText =
        File("someothertext.txt", "04-27-10  11:01AM", "-rw-r--r--", "Apr 27 11:01", "Some junk ;-) This file does not really exist.\n");
    private static readonly SimulatedEntry WeirdDirectory = new("weirddir.txt", "04-23-10  03:12AM", "drwxr-xrwx", "Apr 23  3:12", 2, 4096);

    // Links are only in the UNIX list, so no DOS time of theirs is ever written.
    private static readonly SimulatedEntry Link = File("link -> file.txt", "", "lrwxrwxrwx", "Jan  6  4:42", "");
    private static readonly SimulatedEntry AbsoluteLink = File("link_absolute -> /data/ftp/file.txt", "", "lrwxrwxrwx", "Jan  6  4:45", "");

    private static readonly Dictionary<string, SimulatedDirectory> Directories = new(StringComparer.Ordinal)
    {
        ["/fully_simulated/"] = new(
            false,
            [
                Dot,
                DotDot,
                new("DOS", "11-01-08  11:11AM", "drwx--x--x", "Nov 01  2008", 11, 4096),
                new("UNIX", "11-01-08  11:11AM", "drwx--x--x", "Nov 01  2008", 11, 4096),
            ]),
        ["/fully_simulated/UNIX/"] = new(
            false,
            [Dot, DotDot, Chmod1, Chmod2, Chmod3, Chmod4, Chmod5, EmptyFile, FileTxt, Link, AbsoluteLink, DotNeXt, SomeOtherText, WeirdDirectory]),
        ["/fully_simulated/DOS/"] = new(
            true,
            [Dot, DotDot, Chmod1, Chmod2, Chmod3, Chmod4, Chmod5, EmptyFile, FileTxt, DotNeXt, SomeOtherText, WeirdDirectory]),
    };

    /// <summary>
    /// The directory <c>CWD <paramref name="target"/></c> leaves a connection in that was in
    /// <paramref name="current"/>, ending in <c>/</c>. A <c>test-N</c> target changes nothing.
    /// </summary>
    internal static string Change(string current, string target)
    {
        if (NamesATestNumber(target))
        {
            return current;
        }

        return target == Root ? Root : target.TrimEnd('/').Split('/').Aggregate(current, Enter);
    }

    /// <summary>Whether <paramref name="directory"/> is answered from this tree and not from the case's parts.</summary>
    internal static bool IsSimulated(string directory) => directory.StartsWith(Simulated, StringComparison.Ordinal);

    /// <summary>What <c>LIST</c> sends in <paramref name="directory"/>: nothing for one the tree has no list for.</summary>
    internal static byte[] Listing(string directory) =>
        Directories.TryGetValue(directory, out var found)
            ? Encoding.Latin1.GetBytes(string.Concat(found.Entries.Select(entry => found.IsDos ? DosLine(entry) : UnixLine(entry))))
            : [];

    /// <summary>
    /// The content of <paramref name="name"/> in <paramref name="directory"/>, or
    /// <see langword="null"/> when there is none: no such entry, or a directory with no content.
    /// </summary>
    internal static byte[]? FindFile(string directory, string name) =>
        Directories.TryGetValue(directory, out var found)
        && found.Entries.FirstOrDefault(entry => entry.Name == name) is { Content: { } content }
            ? Encoding.Latin1.GetBytes(content)
            : null;

    private static string Enter(string current, string name) => name switch
    {
        "" => Root,
        ".." => current == Root ? Root : WithoutLastDirectory(current),
        _ => current + name + "/",
    };

    private static bool NamesATestNumber(string target) =>
        target.StartsWith(TestNumberPrefix, StringComparison.Ordinal)
        && target.Length > TestNumberPrefix.Length
        && char.IsAsciiDigit(target[TestNumberPrefix.Length]);

    // As upstream: only the letters and digits before the last slash go, with it, so
    // "/fully_simulated/" keeps "/fully_", and a name ending in anything else stays.
    private static string WithoutLastDirectory(string current)
    {
        var end = current.Length - 1;
        var start = end;

        // Every directory starts with a slash, which stops the walk.
        while (char.IsAsciiLetterOrDigit(current[start - 1]))
        {
            start--;
        }

        return start == end ? current : current[..start];
    }

    private static SimulatedEntry File(string name, string dosTime, string mode, string time, string content) =>
        new(name, dosTime, mode, time, 1, null, content);

    private static string UnixLine(SimulatedEntry entry) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{entry.Mode} {entry.HardLinks,4} ftp-default ftp-default {entry.DirectorySize ?? entry.Content!.Length,7} {entry.Time} {entry.Name}\r\n");

    private static string DosLine(SimulatedEntry entry) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{entry.DosTime} {(entry.DirectorySize is null ? $"{entry.Content!.Length,20}" : "      <DIR>         ")} {entry.Name}\r\n");

    private sealed record SimulatedDirectory(bool IsDos, SimulatedEntry[] Entries);

    // DirectorySize is null for a file or a link, whose size is its content's length.
    private sealed record SimulatedEntry(
        string Name, string DosTime, string Mode, string Time, int HardLinks, int? DirectorySize, string? Content = null);
}
