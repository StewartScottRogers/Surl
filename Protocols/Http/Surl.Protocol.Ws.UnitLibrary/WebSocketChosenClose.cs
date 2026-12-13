using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Ws;

/// <summary>A chosen close (ADR-0134 decision 3): the rule, the path it was applied to, and the CLOSE's code and reason.</summary>
/// <param name="Rule">The fault rule.</param>
/// <param name="Path">The request path it was applied to.</param>
/// <param name="Code">The close code.</param>
/// <param name="Reason">The close reason; empty for none.</param>
internal sealed record WebSocketChosenClose(FaultRule Rule, string Path, ushort Code, string Reason);
