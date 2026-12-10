using System.Globalization;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Telnet;

/// <summary>
/// The conversation a test scripts for one TELNET server instance (ADR-0205): a banner in place of the default one, a
/// prompt written after the banner and after each reply, rules that answer the lines a client sends, and the record of
/// the lines it sent. One per server, never static, safe for use from every connection's task. With nothing set the
/// server answers as it always did (the default banner, each line echoed).
/// </summary>
/// <remarks>
/// The first rule added that matches a line answers it; a line no rule matches is echoed. <c>quit</c> always ends the
/// session and is never answered by a rule.
/// </remarks>
public sealed class TelnetScript
{
    /// <summary>A rule that matches a line equal to its text.</summary>
    public const string ExactMatch = "exact";

    /// <summary>A rule that matches a line that starts with its text.</summary>
    public const string PrefixMatch = "prefix";

    /// <summary>The most rules the script holds.</summary>
    public const int MaxRules = 1000;

    /// <summary>The most bytes of a banner, a prompt, a rule's line or a rule's reply.</summary>
    public const int MaxTextBytes = 65536;

    /// <summary>The most received lines kept; the later ones are not recorded.</summary>
    public const int MaxRecordedLines = 1000;

    private readonly Lock gate = new();
    private readonly List<(TelnetScriptRule Rule, byte[] Line)> rules = [];
    private readonly List<TelnetScriptedLine> receivedLines = [];
    private string? banner;
    private string? prompt;
    private int added;

    /// <summary>Where each change is published as a store change; nothing is published unless set.</summary>
    public ISurlEventPublisher Events { get; init; } = DiscardingSurlEventPublisher.Instance;

    /// <summary>The store the changes are published under, <c>telnet</c> unless set.</summary>
    public StoreName StoreName { get; init; } = new("telnet");

    /// <summary>The banner sent in place of the default one, or <see langword="null"/> for the default; empty sends none.</summary>
    public string? Banner
    {
        get
        {
            lock (gate)
            {
                return banner;
            }
        }
    }

    /// <summary>The prompt written after the banner and after each reply; empty when none is set.</summary>
    public string Prompt
    {
        get
        {
            lock (gate)
            {
                return prompt ?? string.Empty;
            }
        }
    }

    /// <summary>The rules, in the order they are matched.</summary>
    public IReadOnlyList<TelnetScriptRule> Rules
    {
        get
        {
            lock (gate)
            {
                return [.. rules.Select(held => held.Rule)];
            }
        }
    }

    /// <summary>The lines the script saw, oldest first.</summary>
    public IReadOnlyList<TelnetScriptedLine> ReceivedLines
    {
        get
        {
            lock (gate)
            {
                return [.. receivedLines];
            }
        }
    }

    /// <summary>
    /// Sets the banner every connection is sent in place of the default one.
    /// </summary>
    /// <param name="text">The banner; its lines are sent ended CRLF. Empty sends no banner.</param>
    /// <exception cref="ArgumentException">The text is too long.</exception>
    public void SetBanner(string text)
    {
        CheckText(text, nameof(text), "banner");
        lock (gate)
        {
            banner = text;
        }

        Events.Publish(new StoreChangedEvent(StoreName, StoreChange.Seeded, "banner", Encoding.UTF8.GetByteCount(text), null));
    }

    /// <summary>
    /// Sets the prompt written after the banner and after each reply, with no line ending.
    /// </summary>
    /// <param name="text">The prompt, such as <c>router&gt; </c>.</param>
    /// <exception cref="ArgumentException">The text is too long.</exception>
    public void SetPrompt(string text)
    {
        CheckText(text, nameof(text), "prompt");
        lock (gate)
        {
            prompt = text;
        }

        Events.Publish(new StoreChangedEvent(StoreName, StoreChange.Seeded, "prompt", Encoding.UTF8.GetByteCount(text), null));
    }

    /// <summary>
    /// Adds a rule that answers the lines it matches.
    /// </summary>
    /// <param name="line">The text a line is compared with; not empty and one line.</param>
    /// <param name="reply">The reply; empty sends no reply bytes.</param>
    /// <param name="match"><see cref="ExactMatch"/> or <see cref="PrefixMatch"/>; exact when null.</param>
    /// <returns>The rule added.</returns>
    /// <exception cref="ArgumentException">An argument is one a rule cannot hold; the message says which.</exception>
    public TelnetScriptRule AddReply(string line, string reply, string? match)
    {
        if (line.Length == 0 || line.AsSpan().ContainsAny('\r', '\n'))
        {
            throw new ArgumentException("The line must be one line of text, not empty.", nameof(line));
        }

        var kind = match ?? ExactMatch;
        if (kind is not (ExactMatch or PrefixMatch))
        {
            throw new ArgumentException("The match must be exact or prefix.", nameof(match));
        }

        CheckText(line, nameof(line), "line");
        CheckText(reply, nameof(reply), "reply");
        TelnetScriptRule rule;
        lock (gate)
        {
            if (rules.Count >= MaxRules)
            {
                throw new ArgumentException($"The script already holds {MaxRules} rules.", nameof(line));
            }

            added++;
            rule = new TelnetScriptRule("r" + added.ToString(CultureInfo.InvariantCulture), line, kind, reply);
            rules.Add((rule, Encoding.UTF8.GetBytes(line)));
        }

        Events.Publish(new StoreChangedEvent(StoreName, StoreChange.Seeded, rule.Id, Encoding.UTF8.GetByteCount(reply), null));
        return rule;
    }

    /// <summary>
    /// Finds the rule that answers a line and records the line.
    /// </summary>
    /// <param name="line">The line the client sent, without its line ending.</param>
    /// <returns>The first rule added that matches, or <see langword="null"/> when none does.</returns>
    public TelnetScriptRule? Answer(ReadOnlySpan<byte> line)
    {
        lock (gate)
        {
            TelnetScriptRule? found = null;
            foreach (var held in rules)
            {
                if (Matches(held, line))
                {
                    found = held.Rule;
                    break;
                }
            }

            if (receivedLines.Count < MaxRecordedLines)
            {
                receivedLines.Add(new TelnetScriptedLine(Encoding.UTF8.GetString(line), found?.Id));
            }

            return found;
        }
    }

    /// <summary>Forgets the banner, the prompt, every rule and every recorded line.</summary>
    public void Reset()
    {
        lock (gate)
        {
            banner = null;
            prompt = null;
            rules.Clear();
            receivedLines.Clear();
            added = 0;
        }
    }

    /// <summary>Takes what the script holds.</summary>
    /// <returns>The way to put it back, and the snapshot's size in bytes.</returns>
    public (Action Restore, long ByteCount) TakeSnapshot()
    {
        lock (gate)
        {
            var heldBanner = banner;
            var heldPrompt = prompt;
            var heldRules = rules.ToList();
            var heldLines = receivedLines.ToList();
            var heldAdded = added;
            var bytes = Encoding.UTF8.GetByteCount(heldBanner ?? string.Empty)
                + Encoding.UTF8.GetByteCount(heldPrompt ?? string.Empty)
                + heldRules.Sum(held => (long)held.Line.Length + Encoding.UTF8.GetByteCount(held.Rule.Reply))
                + heldLines.Sum(held => (long)Encoding.UTF8.GetByteCount(held.Text));
            return (() => Restore(heldBanner, heldPrompt, heldRules, heldLines, heldAdded), bytes);
        }
    }

    private void Restore(string? heldBanner, string? heldPrompt, List<(TelnetScriptRule Rule, byte[] Line)> heldRules, List<TelnetScriptedLine> heldLines, int heldAdded)
    {
        lock (gate)
        {
            banner = heldBanner;
            prompt = heldPrompt;
            rules.Clear();
            rules.AddRange(heldRules);
            receivedLines.Clear();
            receivedLines.AddRange(heldLines);
            added = heldAdded;
        }
    }

    private static bool Matches((TelnetScriptRule Rule, byte[] Line) held, ReadOnlySpan<byte> line) =>
        held.Rule.Match == PrefixMatch ? line.StartsWith(held.Line) : line.SequenceEqual(held.Line);

    private static void CheckText(string text, string parameter, string what)
    {
        if (Encoding.UTF8.GetByteCount(text) > MaxTextBytes)
        {
            throw new ArgumentException($"The {what} holds more than {MaxTextBytes} bytes.", parameter);
        }
    }
}
