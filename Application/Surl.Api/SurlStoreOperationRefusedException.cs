using Surl.Protocol.Abstractions;

namespace Surl.Api;

/// <summary>
/// A store refused an operation run by name through <see cref="SurlServer.RunStoreOperationAsync"/>, for a reason
/// of its own such as a quota (ADR-0200, decision 5). An <see cref="InvalidOperationException"/>, as a seed's refusal
/// is; the generic member never throws <see cref="SurlSeedRefusedException"/>.
/// </summary>
public sealed class SurlStoreOperationRefusedException : InvalidOperationException
{
    internal SurlStoreOperationRefusedException(StoreName store, string operation, string refusal)
        : base($"{store.Text}: {operation} was refused: {refusal}")
    {
        Store = store;
        Operation = operation;
        Refusal = refusal;
    }

    /// <summary>The store that refused.</summary>
    public StoreName Store { get; }

    /// <summary>The operation that was refused.</summary>
    public string Operation { get; }

    /// <summary>The store's own refusal text.</summary>
    public string Refusal { get; }
}
