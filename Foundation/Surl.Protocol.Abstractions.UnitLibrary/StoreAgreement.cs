namespace Surl.Protocol.Abstractions;

/// <summary>A store's declared relationship with a partner store, run after a reset or restore reached only one.</summary>
/// <param name="Partner">The other store.</param>
/// <param name="AgreeAsync">Makes the declaring store agree with the partner again.</param>
public sealed record StoreAgreement(StoreName Partner, Func<CancellationToken, Task> AgreeAsync);
