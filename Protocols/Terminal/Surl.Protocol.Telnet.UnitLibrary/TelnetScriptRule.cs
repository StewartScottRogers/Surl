namespace Surl.Protocol.Telnet;

/// <summary>
/// One scripted answer (ADR-0205): the reply sent for each line the client sends that the rule matches.
/// </summary>
/// <param name="Id">The rule's identifier, <c>r1</c>, <c>r2</c>, ... in the order added.</param>
/// <param name="Line">The text a line is compared with, compared byte for byte and case-sensitively as UTF-8.</param>
/// <param name="Match"><see cref="TelnetScript.ExactMatch"/> or <see cref="TelnetScript.PrefixMatch"/>.</param>
/// <param name="Reply">The reply, sent with each of its lines ended CRLF; empty sends no reply bytes.</param>
public sealed record TelnetScriptRule(string Id, string Line, string Match, string Reply);
