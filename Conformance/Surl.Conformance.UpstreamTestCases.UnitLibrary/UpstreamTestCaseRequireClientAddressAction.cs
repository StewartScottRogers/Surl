namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// The test client's address check of cases 1082 and 1083, <c>'%CLIENTIP' ne '127.0.0.1'</c> and
/// <c>'%CLIENT6IP' ne '[::1]'</c>: passes when the run's variable has the value the line names;
/// otherwise the line prints its message and the case skips.
/// </summary>
/// <param name="VariableName">The variable, <c>CLIENTIP</c> or <c>CLIENT6IP</c>.</param>
/// <param name="Address">The value the line compares it with.</param>
/// <param name="Message">What the line prints.</param>
public sealed record UpstreamTestCaseRequireClientAddressAction(string VariableName, string Address, string Message)
    : UpstreamTestCaseCheckAction
{
    /// <inheritdoc/>
    public override string? Perform(UpstreamTestCaseCheckWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        return string.Equals(workspace.Variables.GetValueOrDefault(VariableName), Address, StringComparison.Ordinal)
            ? null
            : Message;
    }

    /// <inheritdoc/>
    public override string PrecheckOutput(string failure) => failure;
}
