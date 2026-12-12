using System.Diagnostics.CodeAnalysis;

namespace Surl.Cryptography.Voprf;

/// <summary>A value, or the named reason there is none.</summary>
/// <typeparam name="T">The kind of value an operation gives on success.</typeparam>
public sealed class VoprfResult<T>
    where T : class
{
    private VoprfResult(VoprfStatus status, T? value)
    {
        Status = status;
        Value = value;
    }

    /// <summary>How the operation ended.</summary>
    public VoprfStatus Status { get; }

    /// <summary>The value; null unless <see cref="IsSuccess" />.</summary>
    public T? Value { get; }

    /// <summary>Whether <see cref="Status" /> is <see cref="VoprfStatus.Success" />.</summary>
    [MemberNotNullWhen(true, nameof(Value))]
    public bool IsSuccess => Status == VoprfStatus.Success;

    internal static VoprfResult<T> Ok(T value) => new(VoprfStatus.Success, value);

    internal static VoprfResult<T> Fail(VoprfStatus status) => new(status, null);
}
