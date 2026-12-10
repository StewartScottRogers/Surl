namespace Surl.Conformance.UpstreamTestCases;

/// <summary><c>test610.pl gone</c>: changes nothing and fails when the path exists.</summary>
/// <param name="Path">The path, as the line writes it.</param>
public sealed record UpstreamTestCaseRequireGoneAction(string Path) : UpstreamTestCaseCheckAction
{
    /// <inheritdoc/>
    public override string? Perform(UpstreamTestCaseCheckWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        var path = workspace.FullPath(Path);

        return workspace.Files.FileExists(path) || workspace.Files.DirectoryExists(path)
            ? $"gone {path}: it exists"
            : null;
    }
}
