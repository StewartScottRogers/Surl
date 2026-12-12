using System.Diagnostics.CodeAnalysis;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// The Windows named pipe a listen URL listens on instead of a TCP port (ADR-0217, decisions 1, 2
/// and 10): a name in the pipe namespace, or <c>*</c> to ask <c>surl</c> to choose one. It is pure
/// text, so it is read, validated and printed the same on every operating system; only binding it
/// is Windows-only.
/// </summary>
public sealed record NamedPipeAddress
{
    /// <summary>
    /// The longest pipe name, in characters, that the pipe namespace allows.
    /// </summary>
    public const int MaximumNameLength = 256;

    /// <summary>
    /// The name that asks <c>surl</c> to choose the pipe's name, as port 0 asks for an ephemeral port.
    /// </summary>
    public const string ChosenName = "*";

    /// <summary>
    /// The prefix of a pipe in the pipe namespace, <c>\\.\pipe\</c>.
    /// </summary>
    public const string PipeNamespacePrefix = @"\\.\pipe\";

    /// <summary>
    /// Creates the address of the pipe <paramref name="name"/>.
    /// </summary>
    /// <param name="name">
    /// The pipe's name, written bare (<c>surl-test</c>) or in full (<c>\\.\pipe\surl-test</c>, the
    /// prefix matched without regard to case and removed), or <c>*</c> for a name <c>surl</c> chooses.
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not a valid pipe name; see <see cref="TryCreate"/>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public NamedPipeAddress(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var reason = Validate(name, out var bareName);
        if (reason is not null)
        {
            throw new ArgumentException(reason, nameof(name));
        }

        Name = bareName;
    }

    /// <summary>
    /// The pipe's name without the <c>\\.\pipe\</c> prefix, or <see cref="ChosenName"/>.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Whether <see cref="Name"/> asks <c>surl</c> to choose the name.
    /// </summary>
    public bool IsChosenName => Name == ChosenName;

    /// <summary>
    /// The pipe's full name in the pipe namespace, <c>\\.\pipe\</c> and <see cref="Name"/>.
    /// </summary>
    public string PipePath => PipeNamespacePrefix + Name;

    /// <summary>
    /// The pipe in curl-style words, <c>npipe:////./pipe/</c> and <see cref="Name"/>, the form
    /// Docker's tooling writes (ADR-0217, decision 7).
    /// </summary>
    public string NamedPipeUrl => "npipe:////./pipe/" + Name;

    /// <summary>
    /// Reads <paramref name="name"/> as a pipe name without throwing.
    /// </summary>
    /// <param name="name">The name, bare or in full, as <see cref="NamedPipeAddress(string)"/> takes it.</param>
    /// <param name="address">The address, or <see langword="null"/> when <paramref name="name"/> is refused.</param>
    /// <param name="refusalReason">
    /// Why it is refused, ready to follow <c>option --named-pipe: </c>, or <see langword="null"/> when it is read.
    /// </param>
    /// <returns><see langword="true"/> when <paramref name="name"/> is a valid pipe name.</returns>
    public static bool TryCreate(
        string? name,
        [NotNullWhen(true)] out NamedPipeAddress? address,
        [NotNullWhen(false)] out string? refusalReason)
    {
        refusalReason = Validate(name, out var bareName);
        address = refusalReason is null ? new NamedPipeAddress(bareName) : null;

        return refusalReason is null;
    }

    private static string? Validate(string? name, out string bareName)
    {
        bareName = name is not null && name.StartsWith(PipeNamespacePrefix, StringComparison.OrdinalIgnoreCase)
            ? name[PipeNamespacePrefix.Length..]
            : name ?? string.Empty;

        if (bareName.Length == 0)
        {
            return "the pipe name is empty";
        }

        if (bareName.Length > MaximumNameLength)
        {
            return $"the pipe name is longer than {MaximumNameLength} characters";
        }

        if (bareName.Contains('\\'))
        {
            return "the pipe name holds a backslash";
        }

        if (bareName.Contains('/'))
        {
            return "the pipe name holds a slash";
        }

        return bareName.Any(char.IsControl) ? "the pipe name holds a control character" : null;
    }
}
