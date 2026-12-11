namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// One run case's recognised <c>&lt;precheck&gt;</c> and <c>&lt;postcheck&gt;</c>
/// (<see cref="UpstreamTestCaseCheckLines"/>): call <see cref="RunPrecheck"/> before the case's
/// files are written and curl runs, <see cref="RunPostcheck"/> after curl and before the verify
/// check, and <see cref="Dispose"/> when the case has ended, however it ended.
/// </summary>
public sealed class UpstreamTestCaseChecks : IDisposable
{
    private readonly int number;
    private readonly UpstreamTestCaseCheckWorkspace workspace;
    private readonly IReadOnlyList<UpstreamTestCaseCheckAction> precheck;
    private readonly IReadOnlyList<UpstreamTestCaseCheckAction> postcheck;

    /// <summary>
    /// Reads the case's checks.
    /// </summary>
    /// <param name="number">The case's number.</param>
    /// <param name="selected">The case as the selector parsed it, its check variables unsubstituted.</param>
    /// <param name="workspace">Where the actions act in this run.</param>
    /// <remarks>An absent or unrecognised part does nothing; the selector skips an unrecognised one.</remarks>
    public UpstreamTestCaseChecks(int number, UpstreamTestCase selected, UpstreamTestCaseCheckWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(workspace);

        this.number = number;
        this.workspace = workspace;
        precheck = selected.FindPart("client", "precheck") is { } before
            ? UpstreamTestCaseCheckLines.RecognisePrecheck(number, before) ?? []
            : [];
        postcheck = selected.FindPart("verify", "postcheck") is { } after
            ? UpstreamTestCaseCheckLines.RecognisePostcheck(number, after) ?? []
            : [];
    }

    /// <summary>
    /// Performs the precheck.
    /// </summary>
    /// <returns>
    /// <see langword="null"/> when the case goes on, else its result: skipped
    /// <c>precheck:&lt;the output's first line&gt;</c>.
    /// </returns>
    public UpstreamTestCaseResult? RunPrecheck() =>
        FindFailure(precheck) is var (action, failure)
            ? UpstreamTestCaseResult.Skip(number, UpstreamTestCaseSkipReasons.PrecheckSaid(action.PrecheckOutput(failure)))
            : null;

    /// <summary>
    /// Performs the postcheck.
    /// </summary>
    /// <returns>
    /// <see langword="null"/> when it passed, else why the first failing action failed; the case
    /// then fails <see cref="UpstreamTestCaseResult.PostcheckReason"/>.
    /// </returns>
    public string? RunPostcheck() => FindFailure(postcheck)?.Failure;

    /// <summary>
    /// Makes what the precheck made read-only writable again, so the case's folder can be deleted.
    /// </summary>
    public void Dispose()
    {
        foreach (var action in precheck)
        {
            action.CleanUp(workspace);
        }
    }

    // The actions run in turn and the first that fails ends the line, as the script's die does.
    private (UpstreamTestCaseCheckAction Action, string Failure)? FindFailure(IReadOnlyList<UpstreamTestCaseCheckAction> actions)
    {
        foreach (var action in actions)
        {
            if (TryPerform(action) is { } failure)
            {
                return (action, failure);
            }
        }

        return null;
    }

    private string? TryPerform(UpstreamTestCaseCheckAction action)
    {
        try
        {
            return action.Perform(workspace);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return exception.Message;
        }
    }
}
