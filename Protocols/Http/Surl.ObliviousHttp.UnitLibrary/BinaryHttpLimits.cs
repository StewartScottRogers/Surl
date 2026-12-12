namespace Surl.ObliviousHttp;

/// <summary>
/// What the reader will hold for one message, so a peer cannot make it allocate by choosing a length (RFC 9292 section 8).
/// Every length is also checked against the bytes that remain before it is believed.
/// </summary>
public sealed record BinaryHttpLimits
{
    /// <summary>The most field lines one field section may hold; more is <see cref="BinaryHttpMalformation.TooLarge"/>.</summary>
    public int MaxFieldLines { get; init; } = 1000;

    /// <summary>The most content bytes a message may hold; more is <see cref="BinaryHttpMalformation.TooLarge"/>.</summary>
    public int MaxContentBytes { get; init; } = 16 * 1024 * 1024;
}
