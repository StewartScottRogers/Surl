using System.Text;
using System.Text.RegularExpressions;

namespace Surl.Protocol.Abstractions;

/// <summary>One place in a source file that could put exception text, a user name or a version into a byte sent to a peer.</summary>
/// <param name="Path">The file, relative to the repository root, with '/' separators.</param>
/// <param name="Line">The 1-based line of the use.</param>
/// <param name="Rule">What the use is, for example <c>catch variable 'ex'.Message</c>.</param>
internal sealed record PeerDisclosureHit(string Path, int Line, string Rule)
{
    /// <inheritdoc />
    public override string ToString() => $"{Path}:{Line}: {Rule}";
}

/// <summary>
/// Layer 1 of ADR-0207: reads one source text and lists every use of an API that can carry exception text, a user name or
/// a version into a byte sent to a peer. Comments and string literals are removed first (the text of an interpolation
/// hole is kept), so a name in a comment or a string is never a hit.
/// </summary>
internal static partial class PeerDisclosureSourceScan
{
    private const char HoleStart = '\u0001';
    private const char HoleEnd = '\u0002';

    /// <summary>The one file Amendment 9 decision 3 lets send a version that changes with a build (MCP <c>serverInfo.version</c>).</summary>
    internal const string McpVersionExemptPath = "Protocols/Http/Surl.Extended.Protocol.McpServer.UnitLibrary/McpServerIdentity.cs";

    /// <summary>The one member of <see cref="McpVersionExemptPath"/> that may do so.</summary>
    internal const string McpVersionExemptSymbol = "CreateServerInfo";

    private static readonly (Regex Pattern, string Rule)[] AnywhereRules =
    [
        (EnvironmentMemberPattern(), "Environment member that names the user, machine or a version"),
        (Literal(@"\bRuntimeInformation\s*\."), "RuntimeInformation"),
        (Literal(@"\bFileVersionInfo\b"), "FileVersionInfo"),
        (Literal(@"\bAssemblyInformationalVersion"), "AssemblyInformationalVersion"),
        (Literal(@"\bGetName\s*\(\s*\)\s*\.\s*Version\b"), "GetName().Version"),
        (Literal(@"\bGetLastPInvokeErrorMessage\b"), "GetLastPInvokeErrorMessage"),
    ];

    /// <summary>Lists every hit in <paramref name="source"/>, in line order.</summary>
    /// <param name="relativePath">The file's path relative to the repository root, '/' separated; names the file in each hit.</param>
    /// <param name="source">The file's text.</param>
    /// <returns>The hits that are neither the operator's log nor the MCP version exemption.</returns>
    internal static IReadOnlyList<PeerDisclosureHit> Scan(string relativePath, string source, IReadOnlyCollection<string>? exchangeLogProperties = null)
    {
        var code = StripCommentsAndStrings(source);
        var logNames = ExchangeLogNames(code);
        var logProperties = exchangeLogProperties ?? [];
        var found = new List<(int Index, string Rule)>();
        foreach (var (pattern, rule) in AnywhereRules)
        {
            found.AddRange(pattern.Matches(code).Select(match => (match.Index, rule)));
        }

        var catchUses = CatchVariableUses(code).ToList();
        found.AddRange(catchUses);
        var catchIndexes = catchUses.Select(use => use.Index).ToHashSet();
        found.AddRange(ExceptionValueUses(code).Where(use => !catchIndexes.Contains(use.Index)));
        return found
            .Where(hit => !IsInsideLogStatement(code, hit.Index, logNames, logProperties))
            .Where(hit => !IsMcpVersionExemption(relativePath, code, hit.Index))
            .Select(hit => new PeerDisclosureHit(relativePath, LineOf(code, hit.Index), hit.Rule))
            .Distinct()
            .OrderBy(hit => hit.Line)
            .ToList();
    }

    private static Regex Literal(string pattern) => new(pattern, RegexOptions.CultureInvariant);

    [GeneratedRegex(@"\bEnvironment\s*\.\s*(UserName|UserDomainName|MachineName|Version|OSVersion)\b")]
    private static partial Regex EnvironmentMemberPattern();

    [GeneratedRegex(@"\bIExchangeLog\??\s+(\w+)")]
    private static partial Regex ExchangeLogDeclarationPattern();

    [GeneratedRegex(@"\bcatch\s*\(\s*[\w.<>?,\[\]]+(?:\s+(\w+))\s*\)")]
    private static partial Regex CatchHeaderPattern();

    [GeneratedRegex(@"\b(?:public|internal|private|protected)\s+(?:(?:static|sealed|override|virtual|async|unsafe|new)\s+)*[\w<>\[\]?,.]+\s+(\w+)\s*\(")]
    private static partial Regex MemberDeclarationPattern();

    private static IEnumerable<(int Index, string Rule)> CatchVariableUses(string code)
    {
        foreach (Match header in CatchHeaderPattern().Matches(code))
        {
            var name = header.Groups[1].Value;
            if (name == "_")
            {
                continue;
            }

            var end = EndOfCatchBlock(code, header.Index + header.Length);
            var scope = code[..end];
            var escaped = Regex.Escape(name);
            var uses = new (Regex Pattern, string Rule)[]
            {
                (new Regex($@"(?<![\w.]){escaped}\s*\??\s*\.\s*(Message|ToString|StackTrace|GetType|Source|InnerException)\b", RegexOptions.CultureInvariant),
                    $"catch variable '{name}' member"),
                (new Regex($@"{HoleStart}\s*{escaped}\s*[,:{HoleEnd}]", RegexOptions.CultureInvariant),
                    $"catch variable '{name}' interpolated"),
                (new Regex($@"\+\s*{escaped}(?![\w.(])|(?<![\w.]){escaped}\s*\+(?!\+)", RegexOptions.CultureInvariant),
                    $"catch variable '{name}' concatenated"),
            };
            foreach (var (pattern, rule) in uses)
            {
                for (var match = pattern.Match(scope, header.Index + header.Length); match.Success; match = match.NextMatch())
                {
                    yield return (match.Index, rule);
                }
            }
        }
    }

    /// <summary>The prefix of a <see cref="PeerDisclosureHit.Rule"/> for exception text read outside a catch block (Amendment 4).</summary>
    internal const string ExceptionValueRulePrefix = "exception value";

    [GeneratedRegex(@"\b(?:[\w.]*Exception|Exception)\??\s+(\w+)\s*(?=[,;)=}]|\bin\b)")]
    private static partial Regex ExceptionDeclarationPattern();

    [GeneratedRegex(@"\b\w*(?:Exception|Failure|Cause|Error)\w*\s*:\s*\{\s*\}\s+(\w+)")]
    private static partial Regex ExceptionPropertyPatternVariablePattern();

    [GeneratedRegex(@"\bInnerException\s*\??\s*\.\s*(Message|ToString|StackTrace)\b")]
    private static partial Regex InnerExceptionTextPattern();

    /// <summary>
    /// Amendment 4: text read from a value declared as an exception (parameter, local, field, pattern variable or a
    /// property pattern on a failure) or from <c>InnerException</c>, wherever it is, not only inside a catch block. This is
    /// where a lane moved a caught message into a property, a returned exception or a helper. Each hit reads
    /// <c>in &lt;member&gt;</c>, the member that holds the use.
    /// </summary>
    private static IEnumerable<(int Index, string Rule)> ExceptionValueUses(string code)
    {
        var names = ExceptionDeclarationPattern().Matches(code).Select(match => match.Groups[1].Value)
            .Concat(ExceptionPropertyPatternVariablePattern().Matches(code).Select(match => match.Groups[1].Value))
            .Where(name => name != "_")
            .Distinct()
            .ToList();
        foreach (var name in names)
        {
            var escaped = Regex.Escape(name);
            var uses = new[]
            {
                $@"(?<![\w.]){escaped}\s*\??\s*\.\s*(?:Message|ToString|StackTrace|GetType|Source|InnerException)\b",
                $@"{HoleStart}\s*{escaped}\s*[,:{HoleEnd}]",
                $@"\+\s*{escaped}(?![\w.(])|(?<![\w.]){escaped}\s*\+(?!\+)",
            };
            foreach (var use in uses)
            {
                foreach (Match match in Regex.Matches(code, use, RegexOptions.CultureInvariant))
                {
                    yield return (match.Index, ExceptionValueRule(code, match.Index));
                }
            }
        }

        foreach (Match match in InnerExceptionTextPattern().Matches(code))
        {
            yield return (match.Index, ExceptionValueRule(code, match.Index));
        }

        if (ExceptionSubclassPattern().IsMatch(code))
        {
            foreach (Match match in OwnMessageReadPattern().Matches(code))
            {
                yield return (match.Index, ExceptionValueRule(code, match.Index));
            }

            foreach (Match match in TextMemberPattern().Matches(code).Where(match => match.Groups[1].Value != "Message"))
            {
                yield return (match.Index, $"{ExceptionValueRulePrefix} in {match.Groups[1].Value}");
            }
        }
    }

    /// <summary>A <c>string</c> property or field an exception class declares: text that a catch can read and pass on (Amendment 4).</summary>
    [GeneratedRegex(@"\b(?:public|internal|private|protected)\s+(?:(?:static|sealed|override|virtual|readonly|new)\s+)*string\??\s+(\w+)\s*(?:\{|=>|=|;)")]
    private static partial Regex TextMemberPattern();

    [GeneratedRegex(@"\bclass\s+\w+[^{;=]*:\s*(?:[\w.]*Exception)\b")]
    private static partial Regex ExceptionSubclassPattern();

    /// <summary>An exception's own <c>Message</c> read by name inside its class, as in <c>public string Reason =&gt; Message;</c>.</summary>
    [GeneratedRegex(@"(?<!string\s)(?<![\w.@])(?:(?:base|this)\s*\.\s*)?Message\b(?!\s*(?:=[^=>]|\{))")]
    private static partial Regex OwnMessageReadPattern();

    private static string ExceptionValueRule(string code, int index) =>
        $"{ExceptionValueRulePrefix} in {EnclosingMember(code, index)}";

    /// <summary>The name of the constructor, method or property whose declaration most recently precedes <paramref name="index"/>.</summary>
    private static string EnclosingMember(string code, int index) =>
        MemberOrConstructorPattern().Matches(code[..index]).LastOrDefault()?.Groups[1].Value ?? "(type)";

    [GeneratedRegex(@"\b(?:public|internal|private|protected)\s+(?:(?:static|sealed|override|virtual|async|unsafe|new|readonly)\s+)*(?:[\w<>\[\]?,.]+\s+)?(\w+)\s*(?:\(|=>|\{\s*get)")]
    private static partial Regex MemberOrConstructorPattern();

    private static int EndOfCatchBlock(string code, int afterHeader)
    {
        var index = code.IndexOf('{', afterHeader);
        if (index < 0)
        {
            return code.Length;
        }

        var depth = 0;
        for (; index < code.Length; index++)
        {
            depth += code[index] == '{' ? 1 : code[index] == '}' ? -1 : 0;
            if (depth == 0)
            {
                return index + 1;
            }
        }

        return code.Length;
    }

    /// <summary>
    /// The names of the <c>IExchangeLog</c>-typed properties the abstractions declare (<c>ExchangeContext.Log</c>), so
    /// <c>context.Log.Note(...)</c> in a server is recognised as the operator's log.
    /// </summary>
    /// <param name="abstractionsSources">The text of the abstractions library's files.</param>
    /// <returns>The property names, which begin with a capital letter.</returns>
    internal static IReadOnlyCollection<string> ExchangeLogProperties(IEnumerable<string> abstractionsSources) =>
        abstractionsSources
            .SelectMany(source => ExchangeLogPropertyPattern().Matches(StripCommentsAndStrings(source)))
            .Select(match => match.Groups[1].Value)
            .Distinct()
            .ToList();

    [GeneratedRegex(@"\bIExchangeLog\??\s+([A-Z]\w*)\s*(?=[,;)={])")]
    private static partial Regex ExchangeLogPropertyPattern();

    private static HashSet<string> ExchangeLogNames(string code) =>
        ExchangeLogDeclarationPattern().Matches(code).Select(match => match.Groups[1].Value).ToHashSet();

    private static bool IsInsideLogStatement(string code, int index, HashSet<string> logNames, IReadOnlyCollection<string> logProperties)
    {
        if (logNames.Count == 0 && logProperties.Count == 0)
        {
            return false;
        }

        var start = code.LastIndexOfAny([';', '{', '}'], Math.Max(index - 1, 0)) + 1;
        var end = code.IndexOf(';', index);
        var statement = code[start..(end < 0 ? code.Length : end)];
        return logNames.Any(name => Regex.IsMatch(statement, $@"(?<![\w.]){Regex.Escape(name)}\s*\??\s*\.\s*\w+\s*[(<]"))
            || logProperties.Any(name => Regex.IsMatch(statement, $@"\.\s*{Regex.Escape(name)}\s*\??\s*\.\s*\w+\s*[(<]"));
    }

    private static bool IsMcpVersionExemption(string relativePath, string code, int index)
    {
        if (relativePath != McpVersionExemptPath)
        {
            return false;
        }

        var enclosing = MemberDeclarationPattern().Matches(code[..index]).LastOrDefault();
        return enclosing?.Groups[1].Value == McpVersionExemptSymbol;
    }

    private static int LineOf(string code, int index) => code.AsSpan(0, index).Count('\n') + 1;

    /// <summary>
    /// Replaces comments, string and character literals with spaces, keeping every newline and keeping the code of an
    /// interpolation hole between <c>U+0001</c> and <c>U+0002</c>.
    /// </summary>
    internal static string StripCommentsAndStrings(string source)
    {
        var output = new StringBuilder(source.Length);
        var index = 0;
        LexCode(source, ref index, output, inHole: false);
        return output.ToString();
    }

    private static void Blank(StringBuilder output, char c) => output.Append(c == '\n' ? '\n' : ' ');

    private static void LexCode(string s, ref int i, StringBuilder o, bool inHole)
    {
        var braces = 0;
        var parens = 0;
        while (i < s.Length)
        {
            if (LexNonCode(s, ref i, o))
            {
                continue;
            }

            var c = s[i];
            if (inHole && c == '}' && braces == 0)
            {
                i++;
                return;
            }

            if (inHole && c == ':' && braces == 0 && parens == 0 && Next(s, i) != ':')
            {
                SkipFormatSpecifier(s, ref i, o);
                return;
            }

            braces += c == '{' ? 1 : c == '}' ? -1 : 0;
            parens += c == '(' ? 1 : c == ')' ? -1 : 0;
            o.Append(c);
            i++;
        }
    }

    private static void SkipFormatSpecifier(string s, ref int i, StringBuilder o)
    {
        o.Append(':');
        while (i < s.Length && s[i] != '}')
        {
            i++;
        }

        i++;
    }

    /// <summary>Consumes a comment, character literal or string at <paramref name="i"/> if one starts there.</summary>
    private static bool LexNonCode(string s, ref int i, StringBuilder o)
    {
        var c = s[i];
        if (c == '/' && Next(s, i) == '/')
        {
            while (i < s.Length && s[i] != '\n')
            {
                i++;
            }

            return true;
        }

        if (c == '/' && Next(s, i) == '*')
        {
            var close = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
            var stop = close < 0 ? s.Length : close + 2;
            for (; i < stop; i++)
            {
                Blank(o, s[i]);
            }

            return true;
        }

        if (c == '\'')
        {
            LexCharacterLiteral(s, ref i, o);
            return true;
        }

        if (StartsString(s, i, out var quoteAt))
        {
            LexString(s, ref i, quoteAt, o);
            return true;
        }

        return false;
    }

    private static char Next(string s, int i) => i + 1 < s.Length ? s[i + 1] : '\0';

    private static void LexCharacterLiteral(string s, ref int i, StringBuilder o)
    {
        o.Append(' ');
        i++;
        while (i < s.Length && s[i] != '\'' && s[i] != '\n')
        {
            i += s[i] == '\\' ? 2 : 1;
        }

        o.Append(' ');
        i++;
    }

    private static bool StartsString(string s, int i, out int quoteAt)
    {
        quoteAt = i;
        while (quoteAt < s.Length && (s[quoteAt] == '$' || s[quoteAt] == '@'))
        {
            quoteAt++;
        }

        return quoteAt < s.Length && s[quoteAt] == '"' && (quoteAt > i || s[i] == '"');
    }

    private static void LexString(string s, ref int i, int quoteAt, StringBuilder o)
    {
        var prefix = s.AsSpan(i, quoteAt - i);
        var dollars = prefix.Count('$');
        var verbatim = prefix.Contains('@');
        var quotes = 0;
        while (quoteAt + quotes < s.Length && s[quoteAt + quotes] == '"')
        {
            quotes++;
        }

        var raw = quotes >= 3;
        for (; i < quoteAt + (raw ? quotes : 1); i++)
        {
            o.Append(' ');
        }

        while (i < s.Length)
        {
            if (raw ? RunOfQuotes(s, i) >= quotes : s[i] == '"' && !(verbatim && Next(s, i) == '"'))
            {
                var closing = raw ? quotes : 1;
                for (var n = 0; n < closing; n++, i++)
                {
                    o.Append(' ');
                }

                return;
            }

            LexStringPiece(s, ref i, o, dollars, verbatim, raw);
        }
    }

    private static int RunOfQuotes(string s, int i)
    {
        var run = 0;
        while (i + run < s.Length && s[i + run] == '"')
        {
            run++;
        }

        return run;
    }

    private static void LexStringPiece(string s, ref int i, StringBuilder o, int dollars, bool verbatim, bool raw)
    {
        var c = s[i];
        if (dollars > 0 && c == '{')
        {
            var run = 0;
            while (i + run < s.Length && s[i + run] == '{')
            {
                run++;
            }

            var needed = raw ? dollars : 1;
            if (raw ? run >= needed : run % 2 == 1)
            {
                for (var n = 0; n < run - needed; n++, i++)
                {
                    o.Append(' ');
                }

                i += needed;
                o.Append(HoleStart);
                LexCode(s, ref i, o, inHole: true);
                o.Append(HoleEnd);
                for (var n = 1; raw && n < needed && i < s.Length && s[i] == '}'; n++)
                {
                    i++;
                }

                return;
            }

            for (var n = 0; n < run; n++, i++)
            {
                o.Append(' ');
            }

            return;
        }

        var width = !raw && !verbatim && c == '\\' ? 2 : !raw && verbatim && c == '"' ? 2 : 1;
        for (var n = 0; n < width && i < s.Length; n++, i++)
        {
            Blank(o, s[i]);
        }
    }
}
