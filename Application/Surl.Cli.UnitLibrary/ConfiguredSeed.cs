namespace Surl.Cli;

/// <summary>
/// One <c>--seed &lt;store&gt;:&lt;operation&gt;[;&lt;argument&gt;=&lt;value&gt;]...</c> item as data (ADR-0200 decision 5):
/// which store, which operation, and the argument texts in the order written. Applying it is done at start, when the
/// store, the operation and the arguments can be checked.
/// </summary>
/// <param name="Store">The store's name, which has the shape of a <c>StoreName</c> (snake_case, 1 to 32 characters).</param>
/// <param name="Operation">The operation's name, as written.</param>
/// <param name="Arguments">Each argument's name and decoded text in the order written; a bare name holds <c>true</c>. A name may repeat, which start refuses.</param>
public sealed record ConfiguredSeed(string Store, string Operation, IReadOnlyList<KeyValuePair<string, string>> Arguments);
