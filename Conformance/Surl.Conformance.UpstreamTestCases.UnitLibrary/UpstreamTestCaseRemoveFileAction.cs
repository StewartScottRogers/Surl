namespace Surl.Conformance.UpstreamTestCases;

/// <summary><c>test610.pl rm</c>: deletes a file.</summary>
/// <param name="Path">The file, as the line writes it.</param>
public sealed record UpstreamTestCaseRemoveFileAction(string Path) : UpstreamTestCaseCheckAction
{
    /// <inheritdoc/>
    public override string? Perform(UpstreamTestCaseCheckWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        var file = workspace.FullPath(Path);
        if (!workspace.Files.FileExists(file))
        {
            return $"rm {file}: not a file";
        }

        workspace.Files.DeleteFile(file);
        return null;
    }
}
