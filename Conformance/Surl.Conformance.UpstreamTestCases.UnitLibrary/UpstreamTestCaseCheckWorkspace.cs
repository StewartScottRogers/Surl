namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Where a case's check actions act: the file-system seam, the case's folder (curl's working
/// directory) and the run's variables.
/// </summary>
/// <param name="Files">The file system.</param>
/// <param name="CaseDirectory">The case's folder, a full path.</param>
/// <param name="Variables">The run's variables, substituted into a captured path.</param>
/// <param name="HostResolver">Answers the %RESOLVE check.</param>
public sealed record UpstreamTestCaseCheckWorkspace(
    IUpstreamTestCaseCheckFiles Files,
    string CaseDirectory,
    IReadOnlyDictionary<string, string> Variables,
    IUpstreamTestCaseHostResolver HostResolver)
{
    /// <summary>
    /// Turns a path as a check line writes it into a full path: the run's variables substituted,
    /// a relative result taken from the case's folder.
    /// </summary>
    /// <param name="path">The path, such as <c>%PWD/%LOGDIR/test%TESTNUMBER.dir</c>.</param>
    /// <returns>The full path.</returns>
    public string FullPath(string path) =>
        Path.GetFullPath(UpstreamTestCaseVariables.Substitute(path, Variables), CaseDirectory);
}
