using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// Checks <c>--dpop-required</c> against the rest of the line by ADR-0223 decision 2. The refusal is
/// <see cref="SurlExitCode.FailedInit"/>, names the option and holds no token: its reason is a fixed text.
/// </summary>
internal static class DpopOptionReader
{
    /// <summary>The refusal when nothing configured gives the server a token to bind.</summary>
    public const string NeedsAToken =
        "(2) --dpop-required: needs a token to take: a --user :<token> account, --user-file, or an OAuth 2.0 client (--oauth2-client or --oauth2-public-client)";

    /// <summary>
    /// Refuses <c>--dpop-required</c> when the line configures no token: no <c>--user</c> with an empty name, no <c>--user-file</c>
    /// (which may hold one; its content is read at start) and no OAuth 2.0 client.
    /// </summary>
    /// <param name="commandLine">The command line once it is read.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public static CommandLineFailure? RefuseCombination(SurlCommandLine commandLine) =>
        commandLine.DpopRequired && !ConfiguresAToken(commandLine)
            ? new CommandLineFailure(SurlExitCode.FailedInit, NeedsAToken)
            : null;

    private static bool ConfiguresAToken(SurlCommandLine commandLine) =>
        commandLine.Accounts.Any(account => account.UserName.Length == 0)
        || commandLine.UserFile is not null
        || commandLine.OAuth2Clients.Count > 0
        || commandLine.OAuth2PublicClients.Count > 0;
}
