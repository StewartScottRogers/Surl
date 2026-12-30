namespace Surl.Tls13;

/// <summary>A ClientHello's <c>encrypted_client_hello</c> extension (RFC 9849 section 5).</summary>
/// <param name="Outer">The outer variant's fields, or null for the inner variant, which has none.</param>
public sealed record EchClientHelloExtension(EchOuterClientHello? Outer)
{
    private const byte OuterType = 0;
    private const byte InnerType = 1;

    /// <summary>Reads the extension's data.</summary>
    /// <param name="data">The extension data, without its two-byte length.</param>
    /// <returns>The extension.</returns>
    /// <exception cref="TlsAlertException">
    /// A length overruns, the payload is empty or bytes are left over
    /// (<see cref="TlsAlert.DecodeError"/>), or the type is neither outer nor inner
    /// (<see cref="TlsAlert.IllegalParameter"/>, section 7).
    /// </exception>
    public static EchClientHelloExtension Read(ReadOnlySpan<byte> data)
    {
        var reader = new TlsReader(data);
        var type = reader.ReadUInt8();
        if (type > InnerType)
        {
            throw new TlsAlertException(TlsAlert.IllegalParameter, $"ECHClientHello type {type} is neither outer nor inner.");
        }

        var outer = type == OuterType ? ReadOuter(ref reader) : null;
        reader.ExpectEnd("encrypted_client_hello");
        return new EchClientHelloExtension(outer);
    }

    private static EchOuterClientHello ReadOuter(ref TlsReader reader)
    {
        var cipherSuite = new EchCipherSuite(reader.ReadUInt16(), reader.ReadUInt16());
        var configId = reader.ReadUInt8();
        var encapsulatedKey = reader.ReadVector16(0).ToArray();
        var payload = reader.ReadVector16(1).ToArray();
        return new EchOuterClientHello(cipherSuite, configId, encapsulatedKey, payload);
    }
}
