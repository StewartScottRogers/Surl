namespace Surl.Conformance.UpstreamTestCases;

/// <summary><c>test610.pl move</c>: moves a file, replacing a file at the destination.</summary>
/// <param name="Source">The file, as the line writes it.</param>
/// <param name="Destination">Where it goes, as the line writes it.</param>
public sealed record UpstreamTestCaseMoveFileAction(string Source, string Destination) : UpstreamTestCaseCheckAction
{
    /// <inheritdoc/>
    public override string? Perform(UpstreamTestCaseCheckWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        var source = workspace.FullPath(Source);
        var destination = workspace.FullPath(Destination);
        if (!workspace.Files.FileExists(source) || workspace.Files.DirectoryExists(destination))
        {
            return $"move {source} {destination}: the source is not a file, or the destination is a directory";
        }

        workspace.Files.MoveFile(source, destination);
        return null;
    }
}
