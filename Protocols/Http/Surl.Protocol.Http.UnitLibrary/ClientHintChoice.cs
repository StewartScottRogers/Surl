namespace Surl.Protocol.Http;

/// <summary>Which <c>--vary</c> rule chose the file served, or that none did (ADR-0226 decisions 7 and 10).</summary>
/// <param name="RuleNumber">The 1-based position of the rule among the <c>--vary</c> items as given; <c>0</c> when none matched.</param>
/// <param name="Field">The rule's field; empty when none matched.</param>
/// <param name="Value">The request's value of that field; empty when none matched.</param>
/// <param name="File">The content-store path the rule chose; empty when none matched.</param>
public sealed record ClientHintChoice(int RuleNumber, string Field, string Value, string File)
{
    /// <summary>No rule chose a file: the path's own file is served.</summary>
    public static ClientHintChoice None { get; } = new(0, string.Empty, string.Empty, string.Empty);
}
