using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Syslog;

/// <summary>
/// Publishes one received message to the message bus, as ADR-0232 decisions 7 to 9 say: the log
/// line, the <c>command</c>-stage fault, then the publish, with no account.
/// </summary>
internal sealed class SyslogPublisher
{
    private const string MalformedReasonHeader = "syslog-malformed";

    // The fault rules' command key for one received message.
    private const string MessageCommand = "message";

    private readonly MessageBus.MessageBus bus;

    public SyslogPublisher(MessageBus.MessageBus bus)
    {
        ArgumentNullException.ThrowIfNull(bus);
        this.bus = bus;
    }

    /// <summary>
    /// Publishes <paramref name="message"/>. False when a drop fault took it, which has then
    /// aborted <paramref name="connection"/>; a message the bus refuses is logged and is true.
    /// </summary>
    public async ValueTask<bool> PublishAsync(SyslogMessage message, ExchangeContext context, IConnection? connection)
    {
        context.Log.Note(SyslogMessageLine.Format(message));
        var rule = await FindFaultAsync(message.Topic, context, connection);
        if (rule is { Kind: FaultKind.Drop, AfterReceivedBytes: null })
        {
            return false;
        }

        if (rule is not null && rule.Kind != FaultKind.Delay)
        {
            context.Log.Note($"Fault rule {rule.Id} not applied: a {rule.Kind} rule is not applied to a syslog message.");
        }

        Publish(message, context);
        return true;
    }

    private static ValueTask<FaultRule?> FindFaultAsync(string topic, ExchangeContext context, IConnection? connection)
    {
        var point = new FaultPoint(FaultStage.Command)
        {
            ExchangeId = context.ExchangeId,
            ListenUrl = ReportedListenUrl.Format(context.ListenUrl),
            Scheme = context.Scheme,
            Path = topic,
            Command = MessageCommand,
        };
        return connection is null
            ? CommandStageFaults.FindAndApplyAsync(context, point, topic)
            : CommandStageFaults.FindAndApplyAsync(context, connection, point, topic);
    }

    private void Publish(SyslogMessage message, ExchangeContext context)
    {
        var published = new BusMessage(message.Topic, message.Bytes)
        {
            Headers = message.MalformedReason is { } reason ? [new BusMessageHeader(MalformedReasonHeader, reason)] : [],
        };
        var result = bus.Publish(published, account: null, BusExchange.Of(context));
        if (result.Outcome != MessageBusOutcome.Succeeded)
        {
            context.Log.Note($"syslog message not published to {message.Topic}: {result.Outcome}");
        }
    }
}
