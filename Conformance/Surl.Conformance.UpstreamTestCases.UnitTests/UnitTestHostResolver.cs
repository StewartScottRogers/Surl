namespace Surl.Conformance.UpstreamTestCases;

/// <summary>A host resolver that answers what a test sets and records what it was asked.</summary>
internal sealed class UnitTestHostResolver : IUpstreamTestCaseHostResolver
{
    public bool Answer { get; set; } = true;

    public List<string> Asked { get; } = [];

    public bool ResolvesToIPv6Address(string host)
    {
        Asked.Add(host);
        return Answer;
    }
}
