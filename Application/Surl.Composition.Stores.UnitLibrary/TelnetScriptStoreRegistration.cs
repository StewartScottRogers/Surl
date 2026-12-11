using Surl.Core;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Telnet;

namespace Surl.Composition.Stores;

/// <summary>
/// Joins the scripted TELNET conversation to whole-instance reset, snapshot and restore and describes its operations as
/// data (ADR-0205): the <c>telnet</c> store, held by an instance that serves <c>telnet</c>. Its seeds <c>set_banner</c>,
/// <c>set_prompt</c> and <c>add_reply</c> reach every host through the generic store operations (<c>--seed</c>,
/// <c>Surl.Api</c>'s store operations, the control endpoint and <c>surl-mcp</c>); <c>list_script</c> and
/// <c>read_lines</c> give back the script and the lines the clients sent.
/// </summary>
public static class TelnetScriptStoreRegistration
{
    /// <summary>The store's name, <c>telnet</c>.</summary>
    public static StoreName Name { get; } = new("telnet");

    /// <summary>
    /// Describes the operations of <paramref name="script"/>: <c>set_banner</c>, <c>set_prompt</c> and <c>add_reply</c>
    /// (seed), <c>list_script</c> (list) and <c>read_lines</c> (read).
    /// </summary>
    /// <param name="script">The scripted conversation the operations run against.</param>
    /// <returns>The operations.</returns>
    public static IReadOnlyList<StoreOperation> Operations(TelnetScript script) =>
    [
        new(
            "set_banner",
            StoreOperationKind.Seed,
            "Sets the banner each connection is sent after the opening negotiation, in place of the default one; each line is sent ended CRLF, and empty text sends no banner.",
            [new StoreArgument("text", StoreArgumentType.Text, true, "The banner text, UTF-8.")],
            (values, _, cancellationToken) => RefuseOrRun(cancellationToken, () => script.SetBanner(values.Text("text")!))),
        new(
            "set_prompt",
            StoreOperationKind.Seed,
            "Sets the prompt written, with no line ending, after the banner and after each reply or echo.",
            [new StoreArgument("text", StoreArgumentType.Text, true, "The prompt text, such as 'router> '.")],
            (values, _, cancellationToken) => RefuseOrRun(cancellationToken, () => script.SetPrompt(values.Text("text")!))),
        new(
            "add_reply",
            StoreOperationKind.Seed,
            "Scripts the reply to the lines a client sends that a rule matches; the first rule added that matches answers, a line no rule matches is echoed, and quit still ends the session.",
            [
                new StoreArgument("line", StoreArgumentType.Text, true, "The line to match, without its line ending; compared case-sensitively."),
                new StoreArgument("reply", StoreArgumentType.Text, true, "The reply, UTF-8; each line is sent ended CRLF, and empty text sends no reply bytes."),
                new StoreArgument("match", StoreArgumentType.Text, false, "exact, or prefix to match the lines that start with the text; exact when not given."),
            ],
            (values, _, cancellationToken) => RefuseOrRun(cancellationToken, () => script.AddReply(values.Text("line")!, values.Text("reply")!, values.Text("match")))),
        new(
            "list_script",
            StoreOperationKind.List,
            "Lists the rules in the order they are matched.",
            [],
            (_, writer, _) => WriteRules(script.Rules, writer)),
        new(
            "read_lines",
            StoreOperationKind.Read,
            "Reads back the lines clients sent, oldest first, each with the rule that answered it (none when it was echoed).",
            [],
            (_, writer, _) => WriteLines(script.ReceivedLines, writer)),
    ];

    /// <summary>
    /// Builds the store that resets, snapshots and restores <paramref name="script"/>.
    /// </summary>
    /// <param name="script">The script the composed TELNET server answers from.</param>
    /// <param name="events">Where reset and restore are published.</param>
    /// <returns>The store, which also describes the operations.</returns>
    public static DelegateStoreAdapter For(TelnetScript script, SurlEventStream events) =>
        new(
            Name,
            _ =>
            {
                script.Reset();
                events.Publish(new StoreChangedEvent(Name, StoreChange.Reset, string.Empty, null, null));
                return Task.CompletedTask;
            },
            (_, _) =>
            {
                var (restore, byteCount) = script.TakeSnapshot();
                return Task.FromResult(new TakenSnapshot(
                    Name,
                    byteCount,
                    _ =>
                    {
                        restore();
                        events.Publish(new StoreChangedEvent(Name, StoreChange.Restored, string.Empty, null, null));
                        return Task.CompletedTask;
                    }));
            })
        {
            Operations = Operations(script),
            Subject = script,
        };

    // An argument the script cannot hold is the store's own refusal, in the script's text.
    private static Task RefuseOrRun(CancellationToken cancellationToken, Action change)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            change();
            return Task.CompletedTask;
        }
        catch (ArgumentException refusal)
        {
            throw new StoreOperationRefusedException(refusal.Message);
        }
    }

    private static Task WriteRules(IReadOnlyList<TelnetScriptRule> rules, IStoreResultWriter writer)
    {
        writer.BeginList("rules");
        foreach (var rule in rules)
        {
            writer.BeginItem();
            writer.Text("id", rule.Id);
            writer.Text("line", rule.Line);
            writer.Text("match", rule.Match);
            writer.Text("reply", rule.Reply);
            writer.EndItem();
        }

        writer.EndList();
        return Task.CompletedTask;
    }

    private static Task WriteLines(IReadOnlyList<TelnetScriptedLine> lines, IStoreResultWriter writer)
    {
        writer.BeginList("lines");
        foreach (var line in lines)
        {
            writer.BeginItem();
            writer.Text("text", line.Text);
            writer.Text("rule", line.RuleId ?? string.Empty);
            writer.EndItem();
        }

        writer.EndList();
        return Task.CompletedTask;
    }
}
