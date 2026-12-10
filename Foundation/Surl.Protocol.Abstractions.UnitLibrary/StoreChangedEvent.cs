namespace Surl.Protocol.Abstractions;

/// <summary>
/// One of the instance's shared stores changed.
/// </summary>
/// <param name="Store">Which store changed; a built-in store converts implicitly from its <see cref="StoreKind"/>.</param>
/// <param name="Change">What changed; a well-known change converts implicitly from its <see cref="StoreChange"/>, and a custom store may name its own.</param>
/// <param name="Name">
/// The path, mailbox, topic or queue, or account name the change touched.
/// </param>
/// <param name="ByteCount">How many bytes were written or delivered, or <see langword="null"/> when none apply.</param>
/// <param name="ExchangeId">The exchange that made the change, or <see langword="null"/> for a seed, reset or restore.</param>
public sealed record StoreChangedEvent(
    StoreName Store,
    StoreChangeName Change,
    string Name,
    long? ByteCount,
    long? ExchangeId) : SurlEvent
{
    /// <inheritdoc />
    public override long? ExchangeId { get; } = ExchangeId;

    /// <summary>
    /// The account the change is about: <see cref="Name"/> when the store is <see cref="StoreName.Accounts"/>,
    /// otherwise <see langword="null"/>.
    /// </summary>
    public override string? Account => Store == StoreName.Accounts ? Name : null;

    /// <inheritdoc />
    public override void WriteMembers(ISurlEventMemberWriter writer)
    {
        writer.Name(nameof(Store), Store.Text);
        writer.Name(nameof(Change), Change.Text);
        writer.Text(nameof(Name), Name);
        writer.Number(nameof(ByteCount), ByteCount);
        writer.Number(nameof(ExchangeId), ExchangeId);
        writer.Text(nameof(PreviousName), PreviousName);
        writer.TextList(nameof(DeliveredFor), DeliveredFor);
    }

    /// <summary>
    /// The name the entry had before a <see cref="StoreChange.Renamed"/> change;
    /// <see langword="null"/> for every other change.
    /// </summary>
    public string? PreviousName { get; init; }

    /// <summary>
    /// The envelope addresses, as sent and in <c>RCPT</c> order, that resolved to the owner of this mail copy
    /// (ADR-0053 Amendment 1, decision 7); <see langword="null"/> when none apply, as for every store but mail.
    /// </summary>
    public IReadOnlyList<string>? DeliveredFor { get; init; }
}
