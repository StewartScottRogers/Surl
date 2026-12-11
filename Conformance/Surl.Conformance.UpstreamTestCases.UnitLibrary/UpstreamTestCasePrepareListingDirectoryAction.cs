using System.Text;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// <c>test613.pl prepare</c>: makes the directory the SFTP listing cases list, holding
/// <c>asubdir</c>, <c>plainfile.txt</c>, <c>emptyfile.txt</c> and the read-only <c>rofile.txt</c>,
/// the files dated as the script dates them.
/// </summary>
/// <param name="Directory">The directory, as the line writes it.</param>
public sealed record UpstreamTestCasePrepareListingDirectoryAction(string Directory) : UpstreamTestCaseCheckAction
{
    internal const string Subdirectory = "asubdir";

    internal const string PlainFile = "plainfile.txt";

    internal const string EmptyFile = "emptyfile.txt";

    internal const string ReadOnlyFile = "rofile.txt";

    // 2000-01-01 12:00:00 and 2000-12-31 12:00:00 UTC.
    private static readonly DateTimeOffset NewYear = DateTimeOffset.FromUnixTimeSeconds(946728000);

    private static readonly DateTimeOffset YearEnd = DateTimeOffset.FromUnixTimeSeconds(978264000);

    /// <inheritdoc/>
    public override string? Perform(UpstreamTestCaseCheckWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        if (new UpstreamTestCaseMakeDirectoryAction(Directory).Perform(workspace) is { } failure)
        {
            return failure;
        }

        var directory = workspace.FullPath(Directory);
        workspace.Files.CreateDirectory(Path.Combine(directory, Subdirectory));
        WriteDated(workspace.Files, Path.Combine(directory, PlainFile), "Test file to support curl test suite\n", NewYear);
        WriteDated(workspace.Files, Path.Combine(directory, EmptyFile), string.Empty, NewYear);
        var readOnly = Path.Combine(directory, ReadOnlyFile);
        WriteDated(workspace.Files, readOnly, "Read-only test file to support curl test suite\n", YearEnd);
        workspace.Files.MakeReadOnly(readOnly);
        return null;
    }

    /// <inheritdoc/>
    /// <remarks>A failed <c>prepare</c> prints the system's error, so that is the output.</remarks>
    public override string PrecheckOutput(string failure) => failure;

    /// <inheritdoc/>
    /// <remarks>Windows refuses to delete a folder holding a read-only file.</remarks>
    public override void CleanUp(UpstreamTestCaseCheckWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        var readOnly = Path.Combine(workspace.FullPath(Directory), ReadOnlyFile);
        if (workspace.Files.FileExists(readOnly))
        {
            workspace.Files.MakeWritable(readOnly);
        }
    }

    private static void WriteDated(IUpstreamTestCaseCheckFiles files, string path, string text, DateTimeOffset time)
    {
        files.WriteAllBytes(path, Encoding.ASCII.GetBytes(text));
        files.SetLastWriteTime(path, time);
    }
}
