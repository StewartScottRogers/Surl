namespace Surl.Protocol.Telnet;

/// <summary>
/// One line a client sent that the script saw (ADR-0205): what a test reads back to assert what its client typed.
/// </summary>
/// <param name="Text">The line, without its line ending, decoded as UTF-8.</param>
/// <param name="RuleId">The identifier of the rule that answered it, or <see langword="null"/> when the line was echoed.</param>
public sealed record TelnetScriptedLine(string Text, string? RuleId);
