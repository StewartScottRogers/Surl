namespace Surl.Conformance.UpstreamTestCases;

/// <summary><c>test610.pl rmdir</c>: deletes an empty directory.</summary>
/// <param name="Path">The directory, as the line writes it.</param>
public sealed record UpstreamTestCaseRemoveDirectoryAction(string Path) : UpstreamTestCaseCheckAction
{
    /// <inheritdoc/>
    public override string? Perform(UpstreamTestCaseCheckWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        var directory = workspace.FullPath(Path);
        if (!workspace.Files.DirectoryExists(directory))
        {
            return $"rmdir {directory}: not a directory";
        }

        workspace.Files.DeleteEmptyDirectory(directory);
        return null;
    }
}
