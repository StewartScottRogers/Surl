namespace Surl.Cli;

/// <summary>
/// Reads one <c>--seed &lt;store&gt;:&lt;operation&gt;[;&lt;argument&gt;=&lt;value&gt;]...</c> argument (ADR-0200 decision 5)
/// into a <see cref="ConfiguredSeed"/>. The item is split as ADR-0101 decision 3 has it: at every <c>;</c>, the head at
/// its first <c>:</c>, each attribute at its first <c>=</c>, a bare name meaning <c>true</c>, each field percent-decoded.
/// Only the item's shape and the store name's syntax are checked here; whether the store, the operation and its
/// argument names exist is known at start.
/// </summary>
internal static class ConfiguredSeedReader
{
    /// <summary>The longest store name, as <c>StoreName</c> allows.</summary>
    public const int MaxStoreNameLength = 32;

    /// <summary>A head with no <c>:</c> or no store before it.</summary>
    public const string ItemMustStartWithStoreAndOperation = "the item must start with <store>:<operation>";

    /// <summary>A head whose <c>:</c> has no operation after it.</summary>
    public const string OperationNameIsMissing = "the operation name is missing";

    /// <summary>An attribute with no name before its <c>=</c>.</summary>
    public const string ArgumentNameIsEmpty = "an empty argument name";

    private const string TrueText = "true";

    /// <summary>The item's argument type (ADR-0046 decision 6).</summary>
    public static readonly OptionArgumentType ArgumentType = new(
        "<store>:<operation>[;<argument>=<value>]...",
        "a store name and one of its seed operations, then that operation's own arguments, checked at start; "
        + "fields percent-encode %, ; and =; a bare argument name means true");

    /// <summary><see cref="Read"/> with the item's argument type.</summary>
    public static readonly OptionArgumentReading<ConfiguredSeed> Reading = new(Read, ArgumentType);

    /// <summary>The item a refused argument leaves behind.</summary>
    public static ConfiguredSeed Empty { get; } = new(string.Empty, string.Empty, []);

    /// <summary>A store name that is not lower-case letters, digits and single underscores starting with a letter.</summary>
    /// <param name="store">The store name as written.</param>
    /// <returns><c>'&lt;store&gt;' is not a store name (...)</c>.</returns>
    public static string NotAStoreName(string store) =>
        $"'{store}' is not a store name (lower-case letters, digits and single underscores, starting with a letter)";

    /// <summary>Reads one <c>--seed</c> argument.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The seed, when accepted; <see cref="Empty"/> otherwise.</param>
    /// <returns>The refusal reason after <c>option &lt;name&gt;: </c>, or <see langword="null"/>.</returns>
    public static string? Read(string argument, out ConfiguredSeed value)
    {
        ArgumentNullException.ThrowIfNull(argument);
        value = Empty;
        if (argument.Length > ConfigurationItemReader.MaxItemLength)
        {
            return ConfigurationItemReader.ItemTooLong;
        }

        var parts = argument.Split(';');
        var failure = ReadHead(parts[0], out var store, out var operation);
        var arguments = new List<KeyValuePair<string, string>>();
        foreach (var attribute in parts.AsSpan(1))
        {
            failure ??= ReadAttribute(attribute, arguments);
        }

        if (failure is null)
        {
            value = new(store, operation, arguments);
        }

        return failure;
    }

    private static string? ReadHead(string head, out string store, out string operation)
    {
        store = string.Empty;
        operation = string.Empty;
        var at = head.IndexOf(':', StringComparison.Ordinal);
        if (at <= 0)
        {
            return ItemMustStartWithStoreAndOperation;
        }

        store = head[..at];
        operation = head[(at + 1)..];
        if (!IsStoreName(store))
        {
            return NotAStoreName(store);
        }

        return operation.Length == 0 ? OperationNameIsMissing : null;
    }

    private static string? ReadAttribute(string attribute, List<KeyValuePair<string, string>> arguments)
    {
        var at = attribute.IndexOf('=', StringComparison.Ordinal);
        var nameRaw = at < 0 ? attribute : attribute[..at];
        if (nameRaw.Length == 0)
        {
            return ArgumentNameIsEmpty;
        }

        var failure = ConfigurationItemReader.ReadName(nameRaw, out var name);
        var text = TrueText;
        if (failure is null && at >= 0)
        {
            failure = ReadValue(attribute[(at + 1)..], out text);
        }

        arguments.Add(new(name, text));
        return failure;
    }

    /// <summary>A value may be empty; otherwise it is decoded and holds no U+0000.</summary>
    private static string? ReadValue(string raw, out string text)
    {
        text = string.Empty;
        return raw.Length == 0 ? null : ConfigurationItemReader.ReadText(raw, out text);
    }

    /// <summary>The <c>StoreName</c> rule (ADR-0200 decision 1): ASCII a-z, 0-9 and _, a letter first, an underscore followed by a letter or digit, 1 to 32 characters.</summary>
    private static bool IsStoreName(string text)
    {
        if (text.Length > MaxStoreNameLength || !char.IsAsciiLetterLower(text[0]))
        {
            return false;
        }

        for (var index = 1; index < text.Length; index++)
        {
            var isUnderscore = text[index] == '_';
            var isPlain = char.IsAsciiLetterLower(text[index]) || char.IsAsciiDigit(text[index]);
            var endsWithUnderscore = isUnderscore && (index + 1 == text.Length || text[index + 1] == '_');
            if (!(isPlain || isUnderscore) || endsWithUnderscore)
            {
                return false;
            }
        }

        return true;
    }
}
