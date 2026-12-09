namespace Surl.Protocol.Abstractions;

/// <summary>
/// The name a shared store is known by on the event stream and in every host: snake_case ASCII, 1 to 32 characters
/// (ADR-0200 decision 1). The thirteen built-in stores have well-known names; a custom store picks its own.
/// <c>default(StoreName)</c> is not a name: its <see cref="Text"/> is empty.
/// </summary>
public readonly struct StoreName : IEquatable<StoreName>, IComparable<StoreName>
{
    /// <summary>The most characters a store name holds.</summary>
    public const int MaximumLength = 32;

    private static readonly StoreName[] WellKnownNames = Enum.GetValues<StoreKind>()
        .Select(kind => new StoreName(SnakeCaseOf(kind.ToString())))
        .ToArray();

    private readonly string? text;

    /// <summary>
    /// Creates a store name.
    /// </summary>
    /// <param name="text">The snake_case text: ASCII a-z, 0-9 and underscore, starting with a letter, no double or trailing underscore, 1 to 32 characters.</param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> breaks the rule.</exception>
    public StoreName(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!IsValid(text))
        {
            throw new ArgumentException(
                $"A store name is snake_case ASCII (a-z, 0-9, _), starts with a letter, has no double or trailing underscore and is 1 to {MaximumLength} characters; got '{text}'.",
                nameof(text));
        }

        this.text = text;
    }

    /// <summary>Every well-known name, in <see cref="StoreKind"/> declaration order.</summary>
    public static IReadOnlyList<StoreName> WellKnown => WellKnownNames;

    /// <summary>The content store's name, <c>content</c>.</summary>
    public static StoreName Content => WellKnownNames[(int)StoreKind.Content];

    /// <summary>The mail store's name, <c>mail</c>.</summary>
    public static StoreName Mail => WellKnownNames[(int)StoreKind.Mail];

    /// <summary>The message bus's name, <c>bus</c>.</summary>
    public static StoreName Bus => WellKnownNames[(int)StoreKind.Bus];

    /// <summary>The account book's name, <c>accounts</c>.</summary>
    public static StoreName Accounts => WellKnownNames[(int)StoreKind.Accounts];

    /// <summary>The Redis keyspace's name, <c>keyspace</c>.</summary>
    public static StoreName Keyspace => WellKnownNames[(int)StoreKind.Keyspace];

    /// <summary>The LDAP directory's name, <c>directory</c>.</summary>
    public static StoreName Directory => WellKnownNames[(int)StoreKind.Directory];

    /// <summary>The DNS zones' name, <c>zones</c>.</summary>
    public static StoreName Zones => WellKnownNames[(int)StoreKind.Zones];

    /// <summary>The AMQP 0-9-1 exchanges' name, <c>exchanges</c>.</summary>
    public static StoreName Exchanges => WellKnownNames[(int)StoreKind.Exchanges];

    /// <summary>The kept sessions' name, <c>sessions</c>.</summary>
    public static StoreName Sessions => WellKnownNames[(int)StoreKind.Sessions];

    /// <summary>The Kafka producers' name, <c>producers</c>.</summary>
    public static StoreName Producers => WellKnownNames[(int)StoreKind.Producers];

    /// <summary>The in-progress uploads' name, <c>uploads</c>.</summary>
    public static StoreName Uploads => WellKnownNames[(int)StoreKind.Uploads];

    /// <summary>The proxy account store's name, <c>proxy_accounts</c>.</summary>
    public static StoreName ProxyAccounts => WellKnownNames[(int)StoreKind.ProxyAccounts];

    /// <summary>The TLS-SRP account store's name, <c>tls_srp_accounts</c>.</summary>
    public static StoreName TlsSrpAccounts => WellKnownNames[(int)StoreKind.TlsSrpAccounts];

    /// <summary>The name's text; empty for <c>default(StoreName)</c>.</summary>
    public string Text => text ?? string.Empty;

    /// <summary>Whether this is the name of one of the built-in stores.</summary>
    public bool IsWellKnown => TryGetStoreKind(out _);

    /// <summary>Converts a built-in store to its well-known name.</summary>
    /// <param name="kind">The built-in store.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined member.</exception>
    public static implicit operator StoreName(StoreKind kind)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not a built-in store.");
        }

        return WellKnownNames[(int)kind];
    }

    /// <summary>Whether two names have the same text, compared ordinally.</summary>
    public static bool operator ==(StoreName left, StoreName right) => left.Equals(right);

    /// <summary>Whether two names differ in text, compared ordinally.</summary>
    public static bool operator !=(StoreName left, StoreName right) => !left.Equals(right);

    /// <summary>Creates a name without throwing.</summary>
    /// <param name="text">The candidate text.</param>
    /// <param name="name">The name, or <c>default</c> when the text breaks the rule.</param>
    /// <returns>Whether the text is a valid name.</returns>
    public static bool TryCreate(string? text, out StoreName name)
    {
        if (text is not null && IsValid(text))
        {
            name = new StoreName(text);
            return true;
        }

        name = default;
        return false;
    }

    /// <summary>Finds the built-in store this name belongs to.</summary>
    /// <param name="kind">The store, or the first member when the name is not well known.</param>
    /// <returns>Whether the name is one of the thirteen well-known names.</returns>
    public bool TryGetStoreKind(out StoreKind kind)
    {
        for (var index = 0; index < WellKnownNames.Length; index++)
        {
            if (WellKnownNames[index].Equals(this))
            {
                kind = (StoreKind)index;
                return true;
            }
        }

        kind = default;
        return false;
    }

    /// <inheritdoc />
    public bool Equals(StoreName other) => string.Equals(Text, other.Text, StringComparison.Ordinal);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is StoreName other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Text);

    /// <inheritdoc />
    public int CompareTo(StoreName other) => string.CompareOrdinal(Text, other.Text);

    /// <inheritdoc />
    public override string ToString() => Text;

    private static bool IsValid(string candidate)
    {
        if (candidate.Length is 0 or > MaximumLength || !char.IsAsciiLetterLower(candidate[0]))
        {
            return false;
        }

        for (var index = 1; index < candidate.Length; index++)
        {
            if (!IsAllowedAfter(candidate[index - 1], candidate[index]))
            {
                return false;
            }
        }

        return candidate[^1] != '_';
    }

    private static bool IsAllowedAfter(char previous, char current) =>
        current == '_' ? previous != '_' : char.IsAsciiLetterLower(current) || char.IsAsciiDigit(current);

    private static string SnakeCaseOf(string pascalCase)
    {
        var snake = new System.Text.StringBuilder();
        foreach (var character in pascalCase)
        {
            if (char.IsAsciiLetterUpper(character) && snake.Length > 0)
            {
                snake.Append('_');
            }

            snake.Append(char.ToLowerInvariant(character));
        }

        return snake.ToString();
    }
}
