using System.Text.Json;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

public sealed partial class SurlServer
{
    /// <summary>
    /// The name of every store this server holds, built-in or a test's own, in registered order, whether or not it
    /// has operations; the names a reset, snapshot or event filter may name (ADR-0200, decision 5).
    /// </summary>
    /// <returns>One name per held store.</returns>
    /// <exception cref="ObjectDisposedException">The server was stopped.</exception>
    public IReadOnlyList<StoreName> GetHeldStoreNames()
    {
        ThrowIfStopped();

        return composedServing.Stores.RegisteredStoreOrder;
    }

    /// <summary>
    /// Describes the operations of each store this server holds that has at least one, in registered order, so a test
    /// can find what <see cref="RunStoreOperationAsync"/> accepts (ADR-0200, decision 5).
    /// </summary>
    /// <returns>One description per store with operations.</returns>
    /// <exception cref="ObjectDisposedException">The server was stopped.</exception>
    public IReadOnlyList<SurlStoreDescription> DescribeStores()
    {
        ThrowIfStopped();

        return [.. composedServing.Stores.DescribeStores().Select(description => new SurlStoreDescription(description.Store, description.Operations))];
    }

    /// <summary>
    /// Runs one seed, read or list operation of one store by name, as <c>POST /v1/stores/{store}/operations/{operation}</c>
    /// does, and returns what it wrote. The arguments are checked first, so a refusal that names a store, an
    /// operation or an argument changes nothing (ADR-0200, decision 5).
    /// </summary>
    /// <param name="store">The store's name.</param>
    /// <param name="operation">The operation's name.</param>
    /// <param name="arguments">The typed argument values by name; <see langword="null"/> for none.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The operation's result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
    /// <exception cref="SurlNotFoundException">The server holds no store of that name, or the store has no such operation.</exception>
    /// <exception cref="ArgumentException">An argument is missing, unknown or of the wrong type.</exception>
    /// <exception cref="SurlStoreOperationRefusedException">The store refused, for example for a quota.</exception>
    /// <exception cref="ObjectDisposedException">The server was stopped.</exception>
    public async Task<SurlStoreResult> RunStoreOperationAsync(
        StoreName store,
        string operation,
        IReadOnlyDictionary<string, StoreArgumentValue>? arguments = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfStopped();
        ArgumentNullException.ThrowIfNull(operation);
        var stores = composedServing.Stores;
        try
        {
            using var buffer = new MemoryStream();
            await using (var json = new Utf8JsonWriter(buffer))
            {
                json.WriteStartObject();
                await stores.RunOperationAsync(store, operation, arguments ?? new Dictionary<string, StoreArgumentValue>(), new JsonStoreResultWriter(json), cancellationToken);
                json.WriteEndObject();
            }

            using var document = JsonDocument.Parse(buffer.ToArray());
            var kind = stores.DescribeStores().Single(description => description.Store == store).Operations.Single(candidate => candidate.Name == operation).Kind;

            return new SurlStoreResult(store, operation, kind, document.RootElement.Clone());
        }
        catch (StoreNotFoundException notFound)
        {
            throw new SurlNotFoundException(notFound.Message);
        }
        catch (StoreOperationRefusedException refused)
        {
            throw new SurlStoreOperationRefusedException(store, operation, refused.Message);
        }
    }
}
