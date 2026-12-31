using System.Text.Json;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// The name of a change to a store: one of the well-known names of <see cref="StoreChange"/>, or a snake_case name a
/// custom store makes up (for example <c>event_moved</c>), per ADR-0200 decision 6. `default` is not a name: its
/// <see cref="Text"/> is empty.
/// </summary>
public readonly struct StoreChangeName : IEquatable<StoreChangeName>, IComparable<StoreChangeName>
{
    /// <summary>The longest a name may be.</summary>
    private const int MaximumLength = 32;

    private static readonly Dictionary<string, StoreChange> StoreChangesByText = ReadStoreChangesByText();

    private static readonly StoreChangeName[] WellKnownNames = [.. Enum.GetValues<StoreChange>().Select(change => (StoreChangeName)change)];

    private readonly string? text;

    /// <summary>
    /// Creates a name, refusing text that is not snake_case: ASCII a-z, 0-9 and underscore only, starting with a letter,
    /// each underscore followed by a letter or digit, 1 to 32 characters.
    /// </summary>
    /// <param name="text">The name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> breaks the rule.</exception>
    public StoreChangeName(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!IsSnakeCase(text))
        {
            throw new ArgumentException(
                "A store change name is snake_case: 1 to 32 characters of a-z, 0-9 and underscore, starting with a letter, with no double or trailing underscore.",
                nameof(text));
        }

        this.text = text;
    }

    /// <summary>The name of each <see cref="StoreChange"/> member, in declaration order.</summary>
    public static IReadOnlyList<StoreChangeName> WellKnown => WellKnownNames;

    /// <summary>The well-known name of <see cref="StoreChange.Written"/>.</summary>
    public static StoreChangeName Written => StoreChange.Written;

    /// <summary>The well-known name of <see cref="StoreChange.Deleted"/>.</summary>
    public static StoreChangeName Deleted => StoreChange.Deleted;

    /// <summary>The well-known name of <see cref="StoreChange.Delivered"/>.</summary>
    public static StoreChangeName Delivered => StoreChange.Delivered;

    /// <summary>The well-known name of <see cref="StoreChange.Published"/>.</summary>
    public static StoreChangeName Published => StoreChange.Published;

    /// <summary>The well-known name of <see cref="StoreChange.Enqueued"/>.</summary>
    public static StoreChangeName Enqueued => StoreChange.Enqueued;

    /// <summary>The well-known name of <see cref="StoreChange.Acknowledged"/>.</summary>
    public static StoreChangeName Acknowledged => StoreChange.Acknowledged;

    /// <summary>The well-known name of <see cref="StoreChange.AccountAdded"/>.</summary>
    public static StoreChangeName AccountAdded => StoreChange.AccountAdded;

    /// <summary>The well-known name of <see cref="StoreChange.AccountRemoved"/>.</summary>
    public static StoreChangeName AccountRemoved => StoreChange.AccountRemoved;

    /// <summary>The well-known name of <see cref="StoreChange.Seeded"/>.</summary>
    public static StoreChangeName Seeded => StoreChange.Seeded;

    /// <summary>The well-known name of <see cref="StoreChange.Reset"/>.</summary>
    public static StoreChangeName Reset => StoreChange.Reset;

    /// <summary>The well-known name of <see cref="StoreChange.Restored"/>.</summary>
    public static StoreChangeName Restored => StoreChange.Restored;

    /// <summary>The well-known name of <see cref="StoreChange.Renamed"/>.</summary>
    public static StoreChangeName Renamed => StoreChange.Renamed;

    /// <summary>The well-known name of <see cref="StoreChange.Created"/>.</summary>
    public static StoreChangeName Created => StoreChange.Created;

    /// <summary>The well-known name of <see cref="StoreChange.MetadataStored"/>.</summary>
    public static StoreChangeName MetadataStored => StoreChange.MetadataStored;

    /// <summary>The well-known name of <see cref="StoreChange.Committed"/>.</summary>
    public static StoreChangeName Committed => StoreChange.Committed;

    /// <summary>The well-known name of <see cref="StoreChange.Bound"/>.</summary>
    public static StoreChangeName Bound => StoreChange.Bound;

    /// <summary>The well-known name of <see cref="StoreChange.Unbound"/>.</summary>
    public static StoreChangeName Unbound => StoreChange.Unbound;

    /// <summary>The well-known name of <see cref="StoreChange.MadeReadOnly"/>.</summary>
    public static StoreChangeName MadeReadOnly => StoreChange.MadeReadOnly;

    /// <summary>The well-known name of <see cref="StoreChange.MadeWritable"/>.</summary>
    public static StoreChangeName MadeWritable => StoreChange.MadeWritable;

    /// <summary>The well-known name of <see cref="StoreChange.OwnerChanged"/>.</summary>
    public static StoreChangeName OwnerChanged => StoreChange.OwnerChanged;

    /// <summary>The well-known name of <see cref="StoreChange.LinkCreated"/>.</summary>
    public static StoreChangeName LinkCreated => StoreChange.LinkCreated;

    /// <summary>The name's text; empty for <c>default</c>.</summary>
    public string Text => text ?? string.Empty;

    /// <summary>Whether this is the name of a <see cref="StoreChange"/> member.</summary>
    public bool IsWellKnown => TryGetStoreChange(out _);

    /// <summary>Creates a name, or says the text is not one.</summary>
    /// <param name="text">The candidate name.</param>
    /// <param name="name">The name when the text is valid; otherwise <c>default</c>.</param>
    /// <returns>Whether the text is a valid name.</returns>
    public static bool TryCreate(string? text, out StoreChangeName name)
    {
        bool isValid = text is not null && IsSnakeCase(text);
        name = isValid ? new StoreChangeName(text!) : default;
        return isValid;
    }

    /// <summary>Finds the <see cref="StoreChange"/> member this name is.</summary>
    /// <param name="change">The member, when this is a well-known name.</param>
    /// <returns>Whether this is a well-known name.</returns>
    public bool TryGetStoreChange(out StoreChange change) => StoreChangesByText.TryGetValue(Text, out change);

    /// <summary>Names a <see cref="StoreChange"/> member.</summary>
    /// <param name="change">The member.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="change"/> is not a defined member.</exception>
    public static implicit operator StoreChangeName(StoreChange change)
    {
        if (!Enum.IsDefined(change))
        {
            throw new ArgumentOutOfRangeException(nameof(change), change, "Not a StoreChange member.");
        }

        return new StoreChangeName(JsonNamingPolicy.SnakeCaseLower.ConvertName(change.ToString()));
    }

    /// <summary>Whether two names have the same text, compared ordinally.</summary>
    public static bool operator ==(StoreChangeName left, StoreChangeName right) => left.Equals(right);

    /// <summary>Whether two names differ.</summary>
    public static bool operator !=(StoreChangeName left, StoreChangeName right) => !left.Equals(right);

    /// <inheritdoc/>
    public bool Equals(StoreChangeName other) => string.Equals(Text, other.Text, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is StoreChangeName other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => string.GetHashCode(Text, StringComparison.Ordinal);

    /// <inheritdoc/>
    public int CompareTo(StoreChangeName other) => string.CompareOrdinal(Text, other.Text);

    /// <inheritdoc/>
    public override string ToString() => Text;

    private static Dictionary<string, StoreChange> ReadStoreChangesByText()
    {
        Dictionary<string, StoreChange> byText = [];
        foreach (StoreChange change in Enum.GetValues<StoreChange>())
        {
            byText[JsonNamingPolicy.SnakeCaseLower.ConvertName(change.ToString())] = change;
        }

        return byText;
    }

    private static bool IsSnakeCase(string candidate)
    {
        if (candidate.Length is 0 or > MaximumLength || !IsLowerLetter(candidate[0]))
        {
            return false;
        }

        for (int index = 1; index < candidate.Length; index++)
        {
            if (!IsAllowedAt(candidate, index))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsAllowedAt(string candidate, int index)
    {
        char character = candidate[index];
        if (character != '_')
        {
            return IsLowerLetter(character) || IsDigit(character);
        }

        return index + 1 < candidate.Length && (IsLowerLetter(candidate[index + 1]) || IsDigit(candidate[index + 1]));
    }

    private static bool IsLowerLetter(char character) => character is >= 'a' and <= 'z';

    private static bool IsDigit(char character) => character is >= '0' and <= '9';
}
