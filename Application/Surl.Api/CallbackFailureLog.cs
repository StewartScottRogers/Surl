using System.Text;
using Surl.Output;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

/// <summary>
/// What one server's throwing <c>OnEvent</c> callbacks leave behind (ADR-0124, decision 5, amendment BL-3083): a
/// warning line in the server's log for each, and the first <see cref="MaxKeptFailures"/> of them kept, so a test
/// finds a failed assertion without subscribing to <see cref="HookFailedEvent"/>. Safe to use from every callback's pump.
/// </summary>
/// <param name="log">The server's log, itself safe to write from several threads.</param>
internal sealed class CallbackFailureLog(TextWriter log)
{
    /// <summary>How many failures are kept; later ones are logged and counted only.</summary>
    internal const int MaxKeptFailures = 100;

    private readonly List<HookFailedEvent> kept = [];
    private long count;

    /// <summary>How many failures were reported, those not kept among them.</summary>
    public long Count
    {
        get
        {
            lock (kept)
            {
                return count;
            }
        }
    }

    /// <summary>Keeps <paramref name="failure"/> and logs it, its message escaped to one printable line.</summary>
    /// <param name="failure">The callback's failure.</param>
    /// <param name="on">The event the callback threw on.</param>
    public void Report(HookFailedEvent failure, SurlEvent on)
    {
        lock (kept)
        {
            count++;
            if (kept.Count < MaxKeptFailures)
            {
                kept.Add(failure);
            }
        }

        // The message may echo what a client sent, so it cannot add a line or a terminal escape of its own.
        var message = ExchangeLogEscaping.Escape(Encoding.UTF8.GetBytes(failure.Message));
        log.WriteLine($"surl: warning: event callback {failure.HookId} threw on {on.GetType().Name}: {message}");
    }

    /// <summary>The kept failures, oldest first: a copy later failures do not change.</summary>
    /// <returns>The failures.</returns>
    public IReadOnlyList<HookFailedEvent> Snapshot()
    {
        lock (kept)
        {
            return [.. kept];
        }
    }
}
