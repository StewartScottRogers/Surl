using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Kafka;

/// <summary>
/// Writes what a Kafka request changed on the shared message bus to the bus's files, as every
/// answerer that changes something the bus persists does before it answers (ADR-0100 decision 3.7).
/// </summary>
internal static class KafkaBusFiles
{
    /// <summary>
    /// Saves the bus's unsaved changes, never cancelled, so a request received as the server stops
    /// is written before the exchange ends. A failed write is noted in the exchange log; the change
    /// stays in memory and serving goes on.
    /// </summary>
    /// <param name="bus">The shared message bus.</param>
    /// <param name="context">The exchange whose log takes the note.</param>
    /// <returns>A task that ends when the save has.</returns>
    public static async ValueTask SaveChangesAsync(MessageBus.MessageBus bus, ExchangeContext context)
    {
        var saved = await bus.SaveChangesAsync(CancellationToken.None);
        if (saved.Outcome != MessageBusOutcome.Succeeded)
        {
            context.Log.Note($"The message bus could not save its files ({saved.FailureMessage}); the change is kept in memory.");
        }
    }
}
