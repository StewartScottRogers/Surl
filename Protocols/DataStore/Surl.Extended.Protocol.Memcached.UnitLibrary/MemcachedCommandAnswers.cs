using System.Globalization;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>Runs one connection's commands on the cache and writes their replies (ADR-0234 decisions 3, 4 and 7).</summary>
internal sealed class MemcachedCommandAnswers(
    IConnection connection, ExchangeContext context, MemcachedItems items, MemcachedStatistics statistics)
{
    /// <summary>Writes <paramref name="line"/> and CR LF.</summary>
    public ValueTask WriteLineAsync(string line) => WriteTextAsync(line + "\r\n");

    /// <summary>Writes <paramref name="line"/> unless <paramref name="command"/> asked for no reply.</summary>
    public ValueTask ReplyAsync(MemcachedCommand command, string line) =>
        command.NoReply ? ValueTask.CompletedTask : WriteLineAsync(line);

    /// <summary>Runs <paramref name="command"/> and writes its reply.</summary>
    /// <param name="command">The command.</param>
    /// <param name="value">The data block of a storage command; otherwise empty.</param>
    /// <returns>Whether the connection stays open: <see langword="false"/> after <c>quit</c>.</returns>
    public async ValueTask<bool> AnswerAsync(MemcachedCommand command, ReadOnlyMemory<byte> value)
    {
        switch (command.Verb)
        {
            case MemcachedVerb.Quit:
                return false;
            case MemcachedVerb.Get or MemcachedVerb.Gets or MemcachedVerb.Gat or MemcachedVerb.Gats:
                await WriteValuesAsync(command);
                break;
            case MemcachedVerb.Stats:
                await WriteTextAsync(StatsReply(command.Arguments));
                break;
            default:
                await ReplyAsync(command, command.TakesDataBlock ? StoreReplyLine(Store(command, value.Span)) : OtherReplyLine(command));
                break;
        }

        return true;
    }

    private ValueTask WriteTextAsync(string text) =>
        connection.WriteAsync(Encoding.Latin1.GetBytes(text), context.CancellationToken);

    // One VALUE block is written at a time, so a line naming a large item many times costs no memory.
    private async ValueTask WriteValuesAsync(MemcachedCommand command)
    {
        // gat publishes one change for each item, so a key named again is read without setting its expiry again.
        var touched = new HashSet<string>(StringComparer.Ordinal);

        foreach (var key in command.Keys)
        {
            if (LookUp(command, key, touched) is { } item)
            {
                await connection.WriteAsync(ValueBlock(command.Verb, key, item), context.CancellationToken);
            }
        }

        await WriteLineAsync("END");
    }

    // gat and gats count in no statistic, as memcached counts them apart.
    private MemcachedItem? LookUp(MemcachedCommand command, byte[] key, HashSet<string> touched)
    {
        if (command.Verb is MemcachedVerb.Gat or MemcachedVerb.Gats)
        {
            return touched.Add(Encoding.Latin1.GetString(key))
                ? items.GetAndTouch(key, command.ExpTime, context.ExchangeId)
                : items.Get(key, context.ExchangeId);
        }

        var item = items.Get(key, context.ExchangeId);
        statistics.CountLookup(item is not null);
        return item;
    }

    private static byte[] ValueBlock(MemcachedVerb verb, byte[] key, MemcachedItem item)
    {
        var cas = verb is MemcachedVerb.Gets or MemcachedVerb.Gats
            ? string.Create(CultureInfo.InvariantCulture, $" {item.Cas}")
            : string.Empty;
        var numbers = string.Create(CultureInfo.InvariantCulture, $" {item.Flags} {item.Value.Length}{cas}\r\n");

        return [.. "VALUE "u8, .. key, .. Encoding.ASCII.GetBytes(numbers), .. item.Value.Span, .. "\r\n"u8];
    }

    private string StatsReply(IReadOnlyList<byte[]> arguments)
    {
        if (arguments.Count == 0)
        {
            return statistics.Report(context.ExchangeId);
        }

        var argument = arguments.Count == 1 ? Encoding.Latin1.GetString(arguments[0]) : null;

        if (argument == "reset")
        {
            statistics.Reset();
            return "RESET\r\n";
        }

        // Reports memcached has and this cache has nothing to put in.
        return argument is "items" or "slabs" or "sizes" or "settings" or "conns"
            ? "END\r\n"
            : MemcachedReplyLines.Error + "\r\n";
    }

    private MemcachedStoreOutcome Store(MemcachedCommand command, ReadOnlySpan<byte> value)
    {
        var key = command.Keys[0];
        var exchange = context.ExchangeId;

        return command.Verb switch
        {
            MemcachedVerb.Set => items.Set(key, command.Flags, command.ExpTime, value, exchange),
            MemcachedVerb.Add => items.Add(key, command.Flags, command.ExpTime, value, exchange),
            MemcachedVerb.Replace => items.Replace(key, command.Flags, command.ExpTime, value, exchange),
            MemcachedVerb.Append => items.Append(key, value, exchange),
            MemcachedVerb.Prepend => items.Prepend(key, value, exchange),
            _ => items.CompareAndSet(key, command.Flags, command.ExpTime, value, command.Unique, exchange),
        };
    }

    // ValueTooLarge has no arm of its own: a value declared too large never reaches the cache.
    private static string StoreReplyLine(MemcachedStoreOutcome outcome) => outcome switch
    {
        MemcachedStoreOutcome.Stored => MemcachedReplyLines.Stored,
        MemcachedStoreOutcome.NotStored => "NOT_STORED",
        MemcachedStoreOutcome.Exists => "EXISTS",
        MemcachedStoreOutcome.NotFound => MemcachedReplyLines.NotFound,
        _ => MemcachedReplyLines.OutOfMemoryStoring,
    };

    // The reply of a command that neither stores a data block nor retrieves.
    private string OtherReplyLine(MemcachedCommand command)
    {
        switch (command.Verb)
        {
            case MemcachedVerb.Delete:
                return items.Delete(command.Keys[0], context.ExchangeId) ? "DELETED" : MemcachedReplyLines.NotFound;
            case MemcachedVerb.Incr:
                return ArithmeticReplyLine(items.Increment(command.Keys[0], command.Delta, context.ExchangeId));
            case MemcachedVerb.Decr:
                return ArithmeticReplyLine(items.Decrement(command.Keys[0], command.Delta, context.ExchangeId));
            case MemcachedVerb.Touch:
                return items.Touch(command.Keys[0], command.ExpTime, context.ExchangeId) ? "TOUCHED" : MemcachedReplyLines.NotFound;
            case MemcachedVerb.FlushAll:
                items.FlushAll(command.ExpTime, context.ExchangeId);
                return "OK";
            case MemcachedVerb.Version:
                return "VERSION " + MemcachedReplyLines.ReportedVersion;
            default:
                // verbosity changes nothing: what is logged is -v's business.
                return "OK";
        }
    }

    private static string ArithmeticReplyLine(MemcachedArithmeticOutcome outcome) => outcome.Kind switch
    {
        MemcachedArithmeticKind.Changed => outcome.Number.ToString(CultureInfo.InvariantCulture),
        MemcachedArithmeticKind.NotFound => MemcachedReplyLines.NotFound,
        MemcachedArithmeticKind.NotNumeric => "CLIENT_ERROR cannot increment or decrement non-numeric value",
        _ => "SERVER_ERROR out of memory",
    };
}
