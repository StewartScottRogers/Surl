using Surl.Cli;
using Surl.Content;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;

namespace Surl.Composition;

/// <summary>
/// Composes <c>--compression-dictionary</c> (ADR-0214 decision 2): makes each rule with the HTTP server's own check and builds the
/// one set of dictionary rules the HTTP/1.x, HTTP/2 and HTTP/3 servers of an instance share.
/// </summary>
internal static class CompressionDictionaryComposition
{
    /// <summary>Makes the rules of the command line's dictionaries.</summary>
    /// <param name="commandLine">The command line, read and checked by the parser.</param>
    /// <param name="contentStore">The one content store a dictionary's path is looked up in.</param>
    /// <param name="servesHttp">Whether the instance serves an <c>http</c> or <c>https</c> listen URL.</param>
    /// <returns>
    /// The rules, empty without the option, or <see langword="null"/> when the instance serves no HTTP; or the exit code and text of
    /// the refusal. Without the option the HTTP servers hold no dictionary, so every answer is as before.
    /// </returns>
    internal static (CompressionDictionaryRules? Rules, SurlExitCode ExitCode, string? FailureMessage) Compose(
        SurlCommandLine commandLine, ContentStore contentStore, bool servesHttp)
    {
        if (!servesHttp)
        {
            return (null, SurlExitCode.Ok, null);
        }

        var rules = new List<CompressionDictionaryRule>();
        foreach (var configured in commandLine.CompressionDictionaries)
        {
            if (!CompressionDictionaryRule.TryCreate(configured.Path, configured.Match, configured.MatchDestinations, configured.Id, out var rule, out var reason))
            {
                return (null, SurlExitCode.FailedInit, $"(2) option --compression-dictionary: {reason}");
            }

            rules.Add(rule!);
        }

        return (new CompressionDictionaryRules(contentStore, rules), SurlExitCode.Ok, null);
    }
}
