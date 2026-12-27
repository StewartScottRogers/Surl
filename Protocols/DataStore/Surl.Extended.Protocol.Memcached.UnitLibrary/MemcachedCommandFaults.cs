using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>
/// Asks the exchange's fault plan about a command that is about to run (ADR-0234 decision 9): at
/// <see cref="FaultStage.Command"/> for every command, and at <see cref="FaultStage.StoreWrite"/>
/// for one that writes a value. The point names the command in upper case and its first key.
/// </summary>
internal static class MemcachedCommandFaults
{
    /// <summary>Finds and applies the <c>delay</c>, <c>drop</c> or <c>error</c> rule of <paramref name="command"/>.</summary>
    public static async ValueTask<MemcachedCommandFaultOutcome> FindAndApplyAsync(
        ExchangeContext context, IConnection connection, MemcachedCommand command, string? account)
    {
        var point = PointOf(FaultStage.Command, context, command, account);
        var target = point.Path ?? point.Command!;
        var rule = await CommandStageFaults.FindAndApplyAsync(context, connection, point, target);

        return rule switch
        {
            { Kind: FaultKind.Drop } => new(true, null),
            { Kind: FaultKind.Error } => new(false, ChosenReplyLine(context, rule, point.Command!, target)),
            _ => default,
        };
    }

    /// <summary>
    /// Whether an <c>out-of-space</c> rule matches <paramref name="command"/>, which writes a value:
    /// a storage command, <c>incr</c> or <c>decr</c>.
    /// </summary>
    public static async ValueTask<bool> RunsOutOfSpaceAsync(ExchangeContext context, MemcachedCommand command, string? account)
    {
        if (!WritesAValue(command))
        {
            return false;
        }

        var point = PointOf(FaultStage.StoreWrite, context, command, account);

        if (await context.Faults.FindAsync(point, context.CancellationToken) is not { Kind: FaultKind.OutOfSpace } rule)
        {
            return false;
        }

        context.Log.Note($"{point.Command} was refused as out of space by fault rule {rule.Id}.");
        context.Events.Publish(new FaultAppliedEvent(rule.Id, FaultKind.OutOfSpace, FaultStage.StoreWrite, context.ExchangeId, point.Path!));
        return true;
    }

    private static bool WritesAValue(MemcachedCommand command) =>
        command.TakesDataBlock || command.Verb is MemcachedVerb.Incr or MemcachedVerb.Decr;

    private static FaultPoint PointOf(FaultStage stage, ExchangeContext context, MemcachedCommand command, string? account) => new(stage)
    {
        ExchangeId = context.ExchangeId,
        ListenUrl = ReportedListenUrl.Format(context.ListenUrl),
        Scheme = context.Scheme,
        Account = account,
        Path = command.Keys.Count > 0 ? MemcachedKeyNames.Of(command.Keys[0]) : null,
        Command = command.Verb == MemcachedVerb.FlushAll ? "FLUSH_ALL" : command.Verb.ToString().ToUpperInvariant(),
    };

    // A reply that cannot be one SERVER_ERROR line is noted as not applied, and the command runs.
    private static string? ChosenReplyLine(ExchangeContext context, FaultRule rule, string verb, string target)
    {
        if (string.IsNullOrEmpty(rule.Reply) || rule.Reply.AsSpan().IndexOfAny('\r', '\n') >= 0)
        {
            context.Log.Note($"Fault rule {rule.Id} not applied to {verb}: its reply does not fit a SERVER_ERROR line.");
            return null;
        }

        context.Log.Note($"{verb} was answered with an error by fault rule {rule.Id}.");
        context.Events.Publish(new FaultAppliedEvent(rule.Id, FaultKind.Error, FaultStage.Command, context.ExchangeId, target));
        return $"SERVER_ERROR {rule.Reply}";
    }
}
