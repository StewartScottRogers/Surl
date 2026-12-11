namespace Surl.Conformance.UpstreamTestCases;

/// <summary><c>test610.pl mkdir</c>: creates one directory.</summary>
/// <param name="Path">The directory, as the line writes it.</param>
public sealed record UpstreamTestCaseMakeDirectoryAction(string Path) : UpstreamTestCaseCheckAction
{
    /// <inheritdoc/>
    public override string? Perform(UpstreamTestCaseCheckWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        var directory = workspace.FullPath(Path);
        var parent = System.IO.Path.GetDirectoryName(directory)!;
        if (workspace.Files.FileExists(directory) || workspace.Files.DirectoryExists(directory)
            || !workspace.Files.DirectoryExists(parent))
        {
            return $"mkdir {directory}: it exists, or its parent does not";
        }

        workspace.Files.CreateDirectory(directory);
        return null;
    }
}
