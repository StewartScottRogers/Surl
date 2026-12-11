namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// <c>%PERL -e 'if("%HOSTIP" !~ /\.0\.0\.1$/) {print "..."; exit(1)}'</c> (case 8): passes when the
/// test host's address ends <c>.0.0.1</c>; otherwise the line prints its message and the case skips.
/// </summary>
/// <param name="Message">What the line prints.</param>
public sealed record UpstreamTestCaseRequireLoopbackHostAddressAction(string Message) : UpstreamTestCaseCheckAction
{
    private const string Suffix = ".0.0.1";

    /// <inheritdoc/>
    public override string? Perform(UpstreamTestCaseCheckWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        return workspace.Variables.GetValueOrDefault("HOSTIP", string.Empty).EndsWith(Suffix, StringComparison.Ordinal)
            ? null
            : Message;
    }

    /// <inheritdoc/>
    public override string PrecheckOutput(string failure) => failure;
}
