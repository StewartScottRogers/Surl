namespace Surl.WebDav;

/// <summary>One condition of an <c>If</c> list: a state token or an entity tag, possibly negated (RFC 4918 section 10.4).</summary>
/// <param name="Negated">Whether <c>Not</c> precedes it.</param>
/// <param name="IsEntityTag">Whether it is an entity tag (<c>[...]</c>) rather than a state token (<c>&lt;...&gt;</c>).</param>
/// <param name="Value">The token, or the entity tag with its quotes.</param>
internal sealed record WebDavIfCondition(bool Negated, bool IsEntityTag, string Value);

/// <summary>One parenthesised list of an <c>If</c> field.</summary>
/// <param name="TagKey">The resource key the list is tagged with; <see langword="null"/> for an untagged list, and an empty
/// string for a tag that names no valid path.</param>
/// <param name="Conditions">The conditions, all of which must hold.</param>
internal sealed record WebDavIfList(string? TagKey, IReadOnlyList<WebDavIfCondition> Conditions);

/// <summary>What an <c>If</c> field says about one resource.</summary>
/// <param name="HasApplicableList">Whether any list is untagged or tagged with the resource.</param>
/// <param name="IsSatisfied">Whether any applicable list holds.</param>
/// <param name="SubmittedTokens">The state tokens of the lists that hold (those not negated).</param>
internal sealed record WebDavIfOutcome(bool HasApplicableList, bool IsSatisfied, IReadOnlySet<string> SubmittedTokens);

/// <summary>
/// Reads and evaluates the <c>If</c> field (RFC 4918 section 10.4).
/// </summary>
internal static class WebDavIfField
{
    /// <summary>The most characters a field may hold.</summary>
    public const int MaxLength = 8192;

    /// <summary>The most lists a field may hold, and the most conditions in one list.</summary>
    public const int MaxItems = 64;

    /// <summary>
    /// Reads a field value.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The lists; <see langword="null"/> when it is malformed, empty or over a limit.</returns>
    public static IReadOnlyList<WebDavIfList>? Parse(string value)
    {
        if (value.Length > MaxLength)
        {
            return null;
        }

        var reading = new ListsReading();
        int at = 0;
        while (SkipSpaces(value, ref at) < value.Length)
        {
            if (!(value[at] == '<' ? reading.TryTag(value, ref at) : reading.TryList(value, ref at)))
            {
                return null;
            }
        }

        return reading.Lists.Count == 0 || reading.ExpectsList ? null : reading.Lists;
    }

    // The state of one Parse: tagged lists have a tag before each run of lists, untagged ones none, and the two never mix.
    private sealed class ListsReading
    {
        private bool? tagged;
        private string? tag;

        public List<WebDavIfList> Lists { get; } = [];

        public bool ExpectsList { get; private set; }

        public bool TryTag(string value, ref int at)
        {
            if (ExpectsList || tagged == false || ReadBracketed(value, ref at, '>') is not { } text)
            {
                return false;
            }

            tag = KeyOfTag(text);
            tagged = true;
            ExpectsList = true;
            return true;
        }

        public bool TryList(string value, ref int at)
        {
            if (value[at] != '(' || Lists.Count >= MaxItems || ReadList(value, ref at, tag) is not { } list)
            {
                return false;
            }

            tagged ??= false;
            ExpectsList = false;
            Lists.Add(list);
            return true;
        }
    }

    /// <summary>
    /// Evaluates the lists for one resource.
    /// </summary>
    /// <param name="lists">What <see cref="Parse"/> returned.</param>
    /// <param name="key">The resource key the lists are judged against.</param>
    /// <param name="entityTag">The resource's current entity tag with its quotes; <see langword="null"/> when it has none.</param>
    /// <param name="liveTokens">The tokens of the locks that matter to the request.</param>
    /// <param name="untaggedListsApply">Whether a list with no resource tag counts for <paramref name="key"/>; false for a resource other than the request URI.</param>
    /// <returns>The outcome.</returns>
    public static WebDavIfOutcome Evaluate(IReadOnlyList<WebDavIfList> lists, string key, string? entityTag, IReadOnlyCollection<string> liveTokens, bool untaggedListsApply = true)
    {
        WebDavIfList[] applicable = [.. lists.Where(list => list.TagKey is null ? untaggedListsApply : list.TagKey == key)];
        HashSet<string> submitted = new(StringComparer.Ordinal);
        bool satisfied = false;
        foreach (WebDavIfList list in applicable.Where(list => list.Conditions.All(condition => Holds(condition, entityTag, liveTokens))))
        {
            satisfied = true;
            submitted.UnionWith(PositiveTokens([list]));
        }

        return new WebDavIfOutcome(applicable.Length > 0, satisfied, submitted);
    }

    /// <summary>
    /// Every state token the lists name without <c>Not</c>.
    /// </summary>
    /// <param name="lists">Lists <see cref="Parse"/> returned.</param>
    /// <returns>The tokens.</returns>
    public static IReadOnlyList<string> PositiveTokens(IReadOnlyList<WebDavIfList> lists) =>
        [.. lists.SelectMany(list => list.Conditions).Where(condition => !condition.Negated && !condition.IsEntityTag).Select(condition => condition.Value)];

    private static bool Holds(WebDavIfCondition condition, string? entityTag, IReadOnlyCollection<string> liveTokens)
    {
        bool matches = condition.IsEntityTag ? entityTag is not null && entityTag == condition.Value : liveTokens.Contains(condition.Value);
        return matches != condition.Negated;
    }

    private static WebDavIfList? ReadList(string value, ref int at, string? tag)
    {
        at++;
        List<WebDavIfCondition> conditions = [];
        while (SkipSpaces(value, ref at) < value.Length && conditions.Count < MaxItems)
        {
            if (value[at] == ')')
            {
                at++;
                return conditions.Count == 0 ? null : new WebDavIfList(tag, conditions);
            }

            if (ReadCondition(value, ref at) is not { } condition)
            {
                return null;
            }

            conditions.Add(condition);
        }

        return null;
    }

    private static WebDavIfCondition? ReadCondition(string value, ref int at)
    {
        bool negated = string.Compare(value, at, "Not", 0, 3, StringComparison.OrdinalIgnoreCase) == 0;
        if (negated)
        {
            at += 3;
            SkipSpaces(value, ref at);
        }

        if (at >= value.Length)
        {
            return null;
        }

        bool isEntityTag = value[at] == '[';
        string? text = isEntityTag || value[at] == '<' ? ReadBracketed(value, ref at, isEntityTag ? ']' : '>') : null;
        return text is null ? null : new WebDavIfCondition(negated, isEntityTag, text);
    }

    // At an opening bracket: the text up to the closing one, with the position after it; null when there is no closing one.
    private static string? ReadBracketed(string value, ref int at, char close)
    {
        int end = value.IndexOf(close, at + 1);
        if (end < 0)
        {
            return null;
        }

        string text = value[(at + 1)..end];
        at = end + 1;
        return text;
    }

    private static int SkipSpaces(string value, ref int at)
    {
        while (at < value.Length && char.IsWhiteSpace(value[at]))
        {
            at++;
        }

        return at;
    }

    private static string KeyOfTag(string text)
    {
        string? path = text.StartsWith('/') ? text : Uri.TryCreate(text, UriKind.Absolute, out Uri? uri) ? uri.AbsolutePath : null;
        return path is null ? string.Empty : WebDavHref.KeyOf(WebDavHref.Of(path, false));
    }
}
