namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// <c>exit((stat("path"))[9] != seconds)</c> (cases 762, 1443 and 1444): passes when the file exists
/// and its last-write time, in whole Unix seconds rounded down, is <paramref name="Seconds"/>, which
/// may be negative.
/// </summary>
/// <param name="Path">The file, as the line writes it.</param>
/// <param name="Seconds">The time the line expects.</param>
public sealed record UpstreamTestCaseRequireFileTimeAction(string Path, long Seconds) : UpstreamTestCaseCheckAction
{
    /// <inheritdoc/>
    public override string? Perform(UpstreamTestCaseCheckWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        var path = workspace.FullPath(Path);

        return workspace.Files.FileExists(path) && workspace.Files.GetLastWriteTime(path).ToUnixTimeSeconds() == Seconds
            ? null
            : $"{path} is missing or not dated {Seconds}";
    }
}
