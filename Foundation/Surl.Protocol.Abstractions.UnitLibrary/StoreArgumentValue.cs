namespace Surl.Protocol.Abstractions;

/// <summary>One typed value given for a store operation's argument (ADR-0200, decision 5).</summary>
public readonly record struct StoreArgumentValue
{
    private readonly string? text;
    private readonly long integer;
    private readonly bool flag;
    private readonly ReadOnlyMemory<byte> bytes;

    private StoreArgumentValue(StoreArgumentType type, string? text, long integer, bool flag, ReadOnlyMemory<byte> bytes)
    {
        Type = type;
        this.text = text;
        this.integer = integer;
        this.flag = flag;
        this.bytes = bytes;
    }

    /// <summary>Gets the type of this value.</summary>
    public StoreArgumentType Type { get; }

    /// <summary>Gets the text of a <see cref="StoreArgumentType.Text"/> value; empty for any other type.</summary>
    public string TextValue => text ?? string.Empty;

    /// <summary>Gets the number of an <see cref="StoreArgumentType.Integer"/> value; 0 for any other type.</summary>
    public long IntegerValue => integer;

    /// <summary>Gets the flag of a <see cref="StoreArgumentType.Flag"/> value; false for any other type.</summary>
    public bool FlagValue => flag;

    /// <summary>Gets the bytes of a <see cref="StoreArgumentType.Bytes"/> value; empty for any other type.</summary>
    public ReadOnlyMemory<byte> BytesValue => bytes;

    /// <summary>Creates a text value.</summary>
    /// <param name="value">The text.</param>
    public static StoreArgumentValue Text(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new StoreArgumentValue(StoreArgumentType.Text, value, 0, false, default);
    }

    /// <summary>Creates a whole-number value.</summary>
    /// <param name="value">The number.</param>
    public static StoreArgumentValue Integer(long value) =>
        new(StoreArgumentType.Integer, null, value, false, default);

    /// <summary>Creates a true-or-false value.</summary>
    /// <param name="value">The flag.</param>
    public static StoreArgumentValue Flag(bool value) =>
        new(StoreArgumentType.Flag, null, 0, value, default);

    /// <summary>Creates a bytes value.</summary>
    /// <param name="value">The bytes.</param>
    public static StoreArgumentValue Bytes(ReadOnlyMemory<byte> value) =>
        new(StoreArgumentType.Bytes, null, 0, false, value);
}
