namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>
/// The RDATA of TLSA (RFC 6698 section 2.1): a certificate usage octet, a selector octet, a
/// matching type octet, and the certificate association data to the end of the RDATA, which is
/// at least one octet.
/// </summary>
public sealed record DnsTlsaData : DnsRecordData
{
    private readonly byte[] associationData;

    /// <summary>Creates the RDATA with the three octets and <paramref name="associationData"/>.</summary>
    /// <exception cref="ArgumentException">The association data is empty.</exception>
    public DnsTlsaData(byte usage, byte selector, byte matchingType, byte[] associationData)
    {
        ArgumentNullException.ThrowIfNull(associationData);

        if (associationData.Length == 0)
        {
            throw new ArgumentException("A TLSA record holds at least one octet of association data.", nameof(associationData));
        }

        Usage = usage;
        Selector = selector;
        MatchingType = matchingType;
        this.associationData = associationData.ToArray();
    }

    /// <summary>The certificate usage (RFC 6698 section 2.1.1).</summary>
    public byte Usage { get; }

    /// <summary>The selector (RFC 6698 section 2.1.2).</summary>
    public byte Selector { get; }

    /// <summary>The matching type (RFC 6698 section 2.1.3).</summary>
    public byte MatchingType { get; }

    /// <summary>The certificate association data (RFC 6698 section 2.1.4).</summary>
    public ReadOnlyMemory<byte> AssociationData => associationData;

    /// <inheritdoc/>
    public override DnsRecordType Type => DnsRecordType.TLSA;

    /// <inheritdoc/>
    internal override void WriteTo(DnsMessageWriter writer)
    {
        writer.WriteUInt8(Usage);
        writer.WriteUInt8(Selector);
        writer.WriteUInt8(MatchingType);
        writer.WriteBytes(associationData);
    }
}
