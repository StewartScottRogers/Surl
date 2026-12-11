namespace Surl.Cli;

/// <summary>
/// What a command line asked <c>surl</c> to show or do, and about what: the kind of request and its subject. The
/// parser only records the request; the host that owns the text (<c>CommandLineRunner</c> in <c>surl</c>,
/// <c>AiHelpResourceProvider</c> in <c>surl-mcp</c>) renders it.
/// </summary>
/// <param name="Kind">The outcome the request belongs to.</param>
/// <param name="Subject">
/// The help subject for <see cref="CommandLineOutcome.ShowHelp"/> or the topic for
/// <see cref="CommandLineOutcome.ShowAiHelp"/>, exactly as written; <see langword="null"/> when none was given
/// and for every other kind.
/// </param>
public readonly record struct CommandLineRequest(CommandLineOutcome Kind, string? Subject);
