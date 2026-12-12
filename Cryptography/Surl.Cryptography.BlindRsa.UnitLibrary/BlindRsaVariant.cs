namespace Surl.Cryptography.BlindRsa;

/// <summary>
/// One of the four named RSABSSA variants of RFC 9474 section 5. Every variant uses SHA-384 and MGF1 with SHA-384; they differ
/// in the EMSA-PSS salt length (48 or 0 bytes) and in the message preparation (identity or a 32-byte random prefix).
/// </summary>
public sealed class BlindRsaVariant
{
    /// <summary>The length in bytes of the random prefix <c>PrepareRandomize</c> puts before the message (RFC 9474 section 4.1).</summary>
    public const int MessagePrefixLength = 32;

    /// <summary>RSABSSA-SHA384-PSS-Randomized: salt length 48, randomized message preparation.</summary>
    public static readonly BlindRsaVariant Sha384PssRandomized = new("RSABSSA-SHA384-PSS-Randomized", 48, true);

    /// <summary>RSABSSA-SHA384-PSSZERO-Randomized: salt length 0, randomized message preparation.</summary>
    public static readonly BlindRsaVariant Sha384PssZeroRandomized = new("RSABSSA-SHA384-PSSZERO-Randomized", 0, true);

    /// <summary>RSABSSA-SHA384-PSS-Deterministic: salt length 48, identity message preparation (the variant of Privacy Pass token type 2).</summary>
    public static readonly BlindRsaVariant Sha384PssDeterministic = new("RSABSSA-SHA384-PSS-Deterministic", 48, false);

    /// <summary>RSABSSA-SHA384-PSSZERO-Deterministic: salt length 0, identity message preparation; the only variant whose signatures are deterministic.</summary>
    public static readonly BlindRsaVariant Sha384PssZeroDeterministic = new("RSABSSA-SHA384-PSSZERO-Deterministic", 0, false);

    private BlindRsaVariant(string name, int saltLength, bool prependsRandomPrefix)
    {
        Name = name;
        SaltLength = saltLength;
        PrependsRandomPrefix = prependsRandomPrefix;
    }

    /// <summary>The variant's name in RFC 9474 section 5.</summary>
    public string Name { get; }

    /// <summary>The EMSA-PSS salt length in bytes.</summary>
    public int SaltLength { get; }

    /// <summary>Whether message preparation puts <see cref="MessagePrefixLength" /> random bytes before the message.</summary>
    public bool PrependsRandomPrefix { get; }
}
