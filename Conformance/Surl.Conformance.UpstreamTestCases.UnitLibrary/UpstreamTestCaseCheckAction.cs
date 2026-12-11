namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// One C# action a recognised <c>&lt;precheck&gt;</c> or <c>&lt;postcheck&gt;</c> line stands for
/// (ADR-0080, amendment of BL-2340). No Perl runs. Paths are held as the line writes them, their
/// variables unsubstituted, until the action is performed.
/// </summary>
public abstract record UpstreamTestCaseCheckAction
{
    /// <summary>
    /// Performs the action.
    /// </summary>
    /// <param name="workspace">Where it acts.</param>
    /// <returns><see langword="null"/> when it succeeded, else why it failed.</returns>
    /// <exception cref="IOException">A file-system operation failed.</exception>
    /// <exception cref="UnauthorizedAccessException">A file-system operation was refused.</exception>
    public abstract string? Perform(UpstreamTestCaseCheckWorkspace workspace);

    /// <summary>
    /// What the Perl line writes to stdout when this action fails in a <c>&lt;precheck&gt;</c>,
    /// which becomes the case's skip reason. An action of <c>test610.pl</c> writes nothing, so
    /// runtests reports <c>precheck command error</c>.
    /// </summary>
    /// <param name="failure">Why the action failed.</param>
    /// <returns>The output.</returns>
    public virtual string PrecheckOutput(string failure) => "precheck command error";

    /// <summary>
    /// Undoes what would stop the case's folder being deleted, after the case has ended; most
    /// actions leave nothing of the kind.
    /// </summary>
    /// <param name="workspace">Where the action acted.</param>
    public virtual void CleanUp(UpstreamTestCaseCheckWorkspace workspace)
    {
    }
}
