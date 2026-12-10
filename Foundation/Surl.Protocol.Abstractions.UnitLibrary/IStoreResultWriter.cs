namespace Surl.Protocol.Abstractions;

/// <summary>
/// Where a store operation writes its result (ADR-0200, decision 5), so every host shows one result shape without
/// reflection. A result is the members the operation writes, in order, named in snake_case. The writer writes
/// members into a result its caller has already opened; it never opens or closes the result itself.
/// </summary>
public interface IStoreResultWriter
{
    /// <summary>
    /// Writes a text member; a <see langword="null"/> value means the member has no value.
    /// </summary>
    /// <param name="name">The member's snake_case name.</param>
    /// <param name="value">The text, or <see langword="null"/>.</param>
    void Text(string name, string? value);

    /// <summary>
    /// Writes a whole-number member.
    /// </summary>
    /// <param name="name">The member's snake_case name.</param>
    /// <param name="value">The number.</param>
    void Number(string name, long value);

    /// <summary>
    /// Writes a true-or-false member.
    /// </summary>
    /// <param name="name">The member's snake_case name.</param>
    /// <param name="value">The flag.</param>
    void Flag(string name, bool value);

    /// <summary>
    /// Writes a member that is bytes, as base64 text in JSON. The writer keeps every byte; a host bounds them.
    /// </summary>
    /// <param name="name">The member's snake_case name.</param>
    /// <param name="value">The bytes.</param>
    void Bytes(string name, ReadOnlyMemory<byte> value);

    /// <summary>
    /// Opens a member that is a list of items; each item is written between <see cref="BeginItem"/> and
    /// <see cref="EndItem"/>, and the list is closed with <see cref="EndList"/>.
    /// </summary>
    /// <param name="name">The member's snake_case name.</param>
    void BeginList(string name);

    /// <summary>
    /// Opens the next item of the open list; the members written until <see cref="EndItem"/> belong to it.
    /// </summary>
    void BeginItem();

    /// <summary>
    /// Closes the open item.
    /// </summary>
    void EndItem();

    /// <summary>
    /// Closes the open list.
    /// </summary>
    void EndList();
}
