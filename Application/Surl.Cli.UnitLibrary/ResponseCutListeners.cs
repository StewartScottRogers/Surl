namespace Surl.Cli;

/// <summary>
/// Refuses a response cut (<c>drop;stage=command;after-bytes=&lt;n&gt;</c>) that names neither a scheme nor a listener on an
/// instance with a listener that cannot cut a response, so no server is handed a rule it would not obey (ADR-0141,
/// amendment 6). The command line, <c>Surl.Api</c>, <c>Surl.Mcp</c> and the control endpoint all ask here.
/// </summary>
/// <remarks>
/// Public because more than one host calls it, but not a supported programming interface: it may change in any release
/// (ADR-0099, decision 1).
/// </remarks>
public static class ResponseCutListeners
{
    /// <summary>The refusal after <c>option &lt;name&gt;: </c>.</summary>
    public const string NameASchemeOrListenOnlyOnHttp =
        ConfiguredFaultReader.CutsOnlyHttp + "; give scheme=http or scheme=https, or listen only on http and https";

    /// <summary>The schemes <paramref name="commandLine"/> listens on; a proxy listener is <c>http-proxy</c>, whose responses are not cut.</summary>
    /// <param name="commandLine">The parsed command line.</param>
    /// <returns>The schemes.</returns>
    public static IReadOnlyList<string> SchemesOf(SurlCommandLine commandLine)
    {
        ArgumentNullException.ThrowIfNull(commandLine);

        return [.. commandLine.ListenUrls.Select(url => url.Scheme), .. commandLine.ProxyListenUrls.Select(_ => "http-proxy")];
    }

    /// <summary>Why a rule is refused on an instance listening on <paramref name="listenerSchemes"/>.</summary>
    /// <param name="cutsResponseBody">Whether the rule is a response cut.</param>
    /// <param name="scheme">The rule's <c>scheme</c>, or null.</param>
    /// <param name="listener">The rule's <c>listener</c>, or null.</param>
    /// <param name="listenerSchemes">The schemes the instance listens on.</param>
    /// <returns><see cref="NameASchemeOrListenOnlyOnHttp"/>, or null when the rule is accepted.</returns>
    public static string? Refusal(bool cutsResponseBody, string? scheme, string? listener, IEnumerable<string> listenerSchemes)
    {
        ArgumentNullException.ThrowIfNull(listenerSchemes);

        return cutsResponseBody && scheme is null && listener is null && !listenerSchemes.All(ConfiguredFaultReader.CutsResponsesOf)
            ? NameASchemeOrListenOnlyOnHttp
            : null;
    }
}
