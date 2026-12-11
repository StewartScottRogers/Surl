namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// <c>%RESOLVE --ipv6 ip6-localhost</c> (cases 241 and 1083, ADR-0080's amendment of BL-2340,
/// section 3): passes when the injected resolver finds an IPv6 address for the host; otherwise the
/// output is the one upstream's <c>resolve</c> prints and the case skips.
/// </summary>
/// <param name="Host">The host name.</param>
public sealed record UpstreamTestCaseResolveIPv6HostAction(string Host) : UpstreamTestCaseCheckAction
{
    /// <inheritdoc/>
    public override string? Perform(UpstreamTestCaseCheckWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        return workspace.HostResolver.ResolvesToIPv6Address(Host) ? null : $"Resolving IPv6 '{Host}' did not work";
    }

    /// <inheritdoc/>
    public override string PrecheckOutput(string failure) => failure;
}
