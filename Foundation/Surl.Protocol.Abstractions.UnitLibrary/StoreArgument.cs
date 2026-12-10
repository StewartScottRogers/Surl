namespace Surl.Protocol.Abstractions;

/// <summary>One argument a store operation takes (ADR-0200, decision 5).</summary>
/// <param name="Name">The argument's snake_case name.</param>
/// <param name="Type">The type its value must have.</param>
/// <param name="IsRequired">Whether the operation refuses a call that leaves it out.</param>
/// <param name="Description">What the argument means, in a sentence.</param>
public sealed record StoreArgument(string Name, StoreArgumentType Type, bool IsRequired, string Description);
