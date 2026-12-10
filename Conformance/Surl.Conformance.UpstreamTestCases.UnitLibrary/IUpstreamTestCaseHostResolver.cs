namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Finds out whether a host name resolves to an IPv6 address, behind a seam so the
/// <c>%RESOLVE --ipv6</c> check is tested without DNS.
/// </summary>
public interface IUpstreamTestCaseHostResolver
{
    /// <summary>Reports whether <paramref name="host"/> resolves to at least one IPv6 address.</summary>
    /// <param name="host">The host name.</param>
    /// <returns><see langword="true"/> when the system supports IPv6 and the name resolves to one.</returns>
    bool ResolvesToIPv6Address(string host);
}
