namespace Surl.Cli;

/// <summary>
/// What a parsed command line tells <c>surl</c> to do. The parser only records what was asked
/// (<see cref="CommandLineParseResult.Request"/>); the host renders the text.
/// </summary>
public enum CommandLineOutcome
{
    /// <summary>Serve the listen URLs with the parsed options.</summary>
    Serve,

    /// <summary>
    /// Write the help for <see cref="CommandLineParseResult.HelpSubject"/> to stdout and stderr and exit
    /// with <c>SurlExitCode.Ok</c>.
    /// </summary>
    ShowHelp,

    /// <summary>
    /// Write the AI help for <see cref="CommandLineParseResult.AiHelpTopic"/> to stdout and stderr and exit
    /// with <c>SurlExitCode.Ok</c> (ADR-0046 decision 1).
    /// </summary>
    ShowAiHelp,

    /// <summary>Write the manual to stdout and exit with <c>SurlExitCode.Ok</c> (ADR-0034 decision 6).</summary>
    ShowManual,

    /// <summary>Write the version text to stdout and exit with <c>SurlExitCode.Ok</c>.</summary>
    ShowVersion,

    /// <summary>Write the failure to stderr and exit with its exit code.</summary>
    Refused,
}
