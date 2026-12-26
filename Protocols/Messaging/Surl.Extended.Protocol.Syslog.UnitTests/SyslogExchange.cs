using System.Net;
using System.Text;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Syslog;

/// <summary>One exchange a syslog server is served in, with what it recorded and the bus it publishes to.</summary>
internal sealed class SyslogExchange : IDisposable
{
    public SyslogExchange(MessageBus.MessageBus? bus = null)
    {
        Bus = bus ?? new MessageBus.MessageBus(TimeProvider.System, events: Events);
    }

    public MessageBus.MessageBus Bus { get; }

    public RecordingSurlEventPublisher Events { get; } = new();

    public RecordingExchangeLog Log { get; } = new();

    public CancellationTokenSource Cancellation { get; } = new();

    public IFaultPlan Faults { get; init; } = EmptyFaultPlan.Instance;

    public TimeProvider Time { get; init; } = TimeProvider.System;

    public ExchangeLimits Limits { get; init; } = ExchangeLimits.Default with { HeadTimeout = Timeout.InfiniteTimeSpan };

    public string Scheme { get; init; } = "syslog";

    public ExchangeContext Context => new(
        7,
        new ListenUrl(Scheme, "127.0.0.1", 514),
        new IPEndPoint(IPAddress.Loopback, 514),
        new IPEndPoint(IPAddress.Loopback, 40000),
        Log,
        Time,
        Cancellation.Token)
    {
        Faults = Faults,
        Limits = Limits,
        Events = Events,
    };

    /// <summary>The payloads logged on <paramref name="topic"/>, as UTF-8.</summary>
    public string[] Published(string topic) =>
        [.. Bus.ReadLog(topic, 0, long.MaxValue).Records.Select(record => Encoding.UTF8.GetString(record.Message.Payload.Span))];

    public void Dispose() => Cancellation.Dispose();
}
