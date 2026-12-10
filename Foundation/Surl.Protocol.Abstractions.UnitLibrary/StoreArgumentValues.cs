using System.Globalization;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// The checked, typed arguments one call of a <see cref="StoreOperation"/> was given (ADR-0200, decision 5).
/// <see cref="Check"/> takes typed values from a JSON host; <see cref="Parse"/> takes text pairs from the command
/// line. Both refuse with <see cref="StoreArgumentException"/>, so every host refuses alike.
/// </summary>
public sealed class StoreArgumentValues
{
    private readonly IReadOnlyDictionary<string, StoreArgumentValue> values;

    private StoreArgumentValues(IReadOnlyDictionary<string, StoreArgumentValue> values) => this.values = values;

    /// <summary>The values given, typed and checked, by argument name.</summary>
    public IReadOnlyDictionary<string, StoreArgumentValue> Given => values;

    /// <summary>
    /// Checks typed values against an operation's arguments.
    /// </summary>
    /// <param name="operation">The operation about to run.</param>
    /// <param name="given">The values given, by argument name.</param>
    /// <returns>The values, now known to fit the operation.</returns>
    /// <exception cref="StoreArgumentException">A name is unknown, a value has the wrong type or a required argument is missing.</exception>
    public static StoreArgumentValues Check(StoreOperation operation, IReadOnlyDictionary<string, StoreArgumentValue> given)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(given);
        foreach (var pair in given)
        {
            var argument = operation.Arguments.FirstOrDefault(candidate => candidate.Name == pair.Key)
                ?? throw new StoreArgumentException($"unknown argument '{pair.Key}'");
            if (pair.Value.Type != argument.Type)
            {
                throw new StoreArgumentException($"argument '{argument.Name}' must be {Describe(argument.Type)}");
            }
        }

        foreach (var argument in operation.Arguments)
        {
            if (argument.IsRequired && !given.ContainsKey(argument.Name))
            {
                throw new StoreArgumentException($"missing required argument '{argument.Name}'");
            }
        }

        return new StoreArgumentValues(given);
    }

    /// <summary>
    /// Reads text pairs, as the command line gives them, as typed values and checks them. An <see cref="StoreArgumentType.Integer"/>
    /// is a decimal <see cref="long"/>; a <see cref="StoreArgumentType.Flag"/> is <c>true</c> or <c>false</c> and a bare
    /// key, whose value is empty, means <c>true</c>; <see cref="StoreArgumentType.Bytes"/> is the UTF-8 of the text.
    /// A name given twice keeps its last value.
    /// </summary>
    /// <param name="operation">The operation about to run.</param>
    /// <param name="text">The name and text value of each argument given.</param>
    /// <returns>The values, now known to fit the operation.</returns>
    /// <exception cref="StoreArgumentException">A name is unknown, a text does not read as its type or a required argument is missing.</exception>
    public static StoreArgumentValues Parse(StoreOperation operation, IReadOnlyList<KeyValuePair<string, string>> text)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(text);
        var typed = new Dictionary<string, StoreArgumentValue>(StringComparer.Ordinal);
        foreach (var pair in text)
        {
            var argument = operation.Arguments.FirstOrDefault(candidate => candidate.Name == pair.Key)
                ?? throw new StoreArgumentException($"unknown argument '{pair.Key}'");
            typed[pair.Key] = Read(argument, pair.Value);
        }

        return Check(operation, typed);
    }

    /// <summary>Gets whether the argument was given.</summary>
    /// <param name="name">The argument's name.</param>
    public bool IsGiven(string name) => values.ContainsKey(name);

    /// <summary>Gets a text argument.</summary>
    /// <param name="name">The argument's name.</param>
    /// <returns>The text, or <see langword="null"/> when the argument was not given.</returns>
    public string? Text(string name) => Find(name, StoreArgumentType.Text)?.TextValue;

    /// <summary>Gets a whole-number argument.</summary>
    /// <param name="name">The argument's name.</param>
    /// <returns>The number, or <see langword="null"/> when the argument was not given.</returns>
    public long? Integer(string name) => Find(name, StoreArgumentType.Integer)?.IntegerValue;

    /// <summary>Gets a flag argument.</summary>
    /// <param name="name">The argument's name.</param>
    /// <returns>The flag; <see langword="false"/> when the argument was not given.</returns>
    public bool Flag(string name) => Find(name, StoreArgumentType.Flag)?.FlagValue ?? false;

    /// <summary>Gets a bytes argument.</summary>
    /// <param name="name">The argument's name.</param>
    /// <returns>The bytes; empty when the argument was not given.</returns>
    public ReadOnlyMemory<byte> Bytes(string name) => Find(name, StoreArgumentType.Bytes)?.BytesValue ?? default;

    private static StoreArgumentValue Read(StoreArgument argument, string text)
    {
        if (argument.Type == StoreArgumentType.Integer)
        {
            return ReadInteger(argument, text);
        }

        if (argument.Type == StoreArgumentType.Flag)
        {
            return ReadFlag(argument, text);
        }

        return argument.Type == StoreArgumentType.Text
            ? StoreArgumentValue.Text(text)
            : StoreArgumentValue.Bytes(System.Text.Encoding.UTF8.GetBytes(text));
    }

    private static StoreArgumentValue ReadInteger(StoreArgument argument, string text) =>
        long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
            ? StoreArgumentValue.Integer(number)
            : throw new StoreArgumentException($"argument '{argument.Name}' must be {Describe(argument.Type)}");

    private static StoreArgumentValue ReadFlag(StoreArgument argument, string text) => text switch
    {
        "" or "true" => StoreArgumentValue.Flag(true),
        "false" => StoreArgumentValue.Flag(false),
        _ => throw new StoreArgumentException($"argument '{argument.Name}' must be {Describe(argument.Type)}"),
    };

    private static string Describe(StoreArgumentType type) => type switch
    {
        StoreArgumentType.Text => "text",
        StoreArgumentType.Integer => "an integer",
        StoreArgumentType.Flag => "a flag",
        _ => "bytes",
    };

    private StoreArgumentValue? Find(string name, StoreArgumentType type)
    {
        if (!values.TryGetValue(name, out var value))
        {
            return null;
        }

        return value.Type == type
            ? value
            : throw new InvalidOperationException($"Argument '{name}' is {Describe(value.Type)}, not {Describe(type)}.");
    }
}
