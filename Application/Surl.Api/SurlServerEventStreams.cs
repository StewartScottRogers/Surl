using System.Text.Json;
using Surl.Composition;
using Surl.Composition.Stores;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

/// <summary>
/// Applies <see cref="SurlServerOptions.EventStreams"/> as the <c>sse</c> store's <c>add_stream</c> operation, in process, so
/// the stream's text is not held to the 4,096-character limit of a <c>--seed</c> item (ADR-0220, decision 11).
/// </summary>
internal static class SurlServerEventStreams
{
    private static readonly StoreName SseStoreName = new("sse");

    /// <summary>Throws for a stream no store could be asked for: null, or a null path or text.</summary>
    /// <param name="streams">The streams.</param>
    /// <exception cref="ArgumentException">A stream is null or holds a null path or text.</exception>
    public static void ThrowIfMisused(IReadOnlyList<SurlSseStream> streams)
    {
        if (streams.Any(stream => stream?.Path is null || stream.Events is null))
        {
            throw new ArgumentException("EventStreams may not hold null, a null path or a null Events text.", "options");
        }
    }

    /// <summary>Adds each stream, kept on reset, in order; the first refusal stops it.</summary>
    /// <param name="stores">The composed server's stores.</param>
    /// <param name="streams">The streams, already checked by <see cref="ThrowIfMisused"/>.</param>
    /// <param name="cancellationToken">Cancels before the next stream.</param>
    /// <returns>A task that completes once every stream is held.</returns>
    /// <exception cref="SurlServerStartException">The store refused a stream, or no <c>http</c> or <c>https</c> listen URL is served.</exception>
    public static async Task AddAsync(ComposedStores stores, IReadOnlyList<SurlSseStream> streams, CancellationToken cancellationToken)
    {
        using var discarded = new Utf8JsonWriter(Stream.Null);
        var writer = new JsonStoreResultWriter(discarded);
        for (var index = 0; index < streams.Count; index++)
        {
            try
            {
                await stores.RunOperationAsync(SseStoreName, "add_stream", ArgumentsOf(streams[index]), writer, cancellationToken);
            }
            catch (Exception refusal) when (refusal is StoreNotFoundException or StoreOperationRefusedException)
            {
                var reason = $"EventStreams[{index}]: {refusal.Message.TrimEnd('.')}";
                throw new SurlServerStartException(new SurlStartFailure(SurlExitCode.FailedInit, [reason]));
            }
        }
    }

    private static Dictionary<string, StoreArgumentValue> ArgumentsOf(SurlSseStream stream)
    {
        var arguments = new Dictionary<string, StoreArgumentValue>(StringComparer.Ordinal)
        {
            ["path"] = StoreArgumentValue.Text(stream.Path),
            ["open"] = StoreArgumentValue.Flag(stream.Open),
            ["keep_on_reset"] = StoreArgumentValue.Flag(true),
        };
        if (stream.Events.Length > 0)
        {
            arguments["text"] = StoreArgumentValue.Text(stream.Events);
        }

        AddInteger(arguments, "retry_ms", stream.RetryMilliseconds);
        AddInteger(arguments, "keepalive_ms", stream.KeepAliveMilliseconds);
        AddInteger(arguments, "pace_ms", stream.PaceMilliseconds);
        return arguments;
    }

    private static void AddInteger(Dictionary<string, StoreArgumentValue> arguments, string name, int? value)
    {
        if (value is { } given)
        {
            arguments[name] = StoreArgumentValue.Integer(given);
        }
    }
}
