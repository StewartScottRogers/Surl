namespace Surl.Tls13;

/// <summary>
/// Reverses a client's EncodedClientHelloInner (RFC 9849 section 5.1) into the ClientHelloInner it
/// stands for, and checks it as section 7.1 asks. Opening the sealed payload is the caller's work.
/// </summary>
public static class EncodedClientHelloInner
{
    private const int RandomLength = 32;
    private const byte InnerEchType = 1;
    private const ushort Tls12Version = 0x0303;

    /// <summary>
    /// Rebuilds the ClientHelloInner: the encoded ClientHello without its padding, with the outer
    /// hello's legacy_session_id and with <c>ech_outer_extensions</c> replaced by the outer hello's
    /// extensions it names.
    /// </summary>
    /// <param name="encoded">The opened EncodedClientHelloInner.</param>
    /// <param name="outer">The ClientHelloOuter that carried it.</param>
    /// <returns>The inner ClientHello, read, and its handshake message, header included, for the transcript.</returns>
    /// <exception cref="TlsAlertException">
    /// A length is wrong (<see cref="TlsAlert.DecodeError"/>); the padding is not zero, an outer
    /// extension named is missing, repeated, <c>encrypted_client_hello</c>,
    /// <c>ech_outer_extensions</c> or out of order, the hello has no well-formed inner
    /// <c>encrypted_client_hello</c>, or it offers TLS 1.2 or below
    /// (<see cref="TlsAlert.IllegalParameter"/>); or the rebuilt message fails
    /// <see cref="ClientHello.Read"/>, with that alert.
    /// </exception>
    public static (ClientHello ClientHello, byte[] Message) Rebuild(ReadOnlySpan<byte> encoded, ClientHello outer)
    {
        ArgumentNullException.ThrowIfNull(outer);
        var reader = new TlsReader(encoded);
        var legacyVersion = reader.ReadUInt16();
        var random = reader.ReadBytes(RandomLength).ToArray();
        reader.ReadVector8(0); // legacy_session_id: the outer hello's replaces it.
        var cipherSuites = reader.ReadVector16(0).ToArray();
        var compressionMethods = reader.ReadVector8(0).ToArray();
        var extensions = Expand(TlsExtensionBlock.Read(reader.ReadVector16(0)), outer.Extensions);
        CheckPaddingIsZero(ref reader);

        var message = TlsWriter.Handshake(TlsHandshakeType.ClientHello, writer =>
        {
            writer.WriteUInt16(legacyVersion);
            writer.WriteBytes(random);
            writer.WriteVector(1, outer.LegacySessionId);
            writer.WriteVector(2, cipherSuites);
            writer.WriteVector(1, compressionMethods);
            writer.WriteExtensions(extensions);
        });
        var inner = ClientHello.Read(message);
        CheckInnerExtension(inner);
        CheckOffersOnlyTls13(inner);
        return (inner, message);
    }

    private static void CheckPaddingIsZero(ref TlsReader reader)
    {
        while (!reader.IsAtEnd)
        {
            if (reader.ReadUInt8() != 0)
            {
                throw Illegal("The padding of EncodedClientHelloInner is not all zeros.");
            }
        }
    }

    private static List<TlsExtension> Expand(List<TlsExtension> encoded, IReadOnlyList<TlsExtension> outer)
    {
        var expanded = new List<TlsExtension>();
        foreach (var extension in encoded)
        {
            if (extension.Type == TlsExtensionType.EchOuterExtensions)
            {
                expanded.AddRange(FindInOuter(extension.Data.Span, outer));
            }
            else
            {
                expanded.Add(extension);
            }
        }

        // The encoded block and the outer one each fit two bytes; the two together may not.
        if (expanded.Sum(extension => 4 + extension.Data.Length) > ushort.MaxValue)
        {
            throw Illegal("The inner ClientHello's extensions are longer than an extension block can be.");
        }

        return expanded;
    }

    /// <summary>
    /// The outer extensions an OuterExtensions list names, found in one pass over the outer hello
    /// (section 5.1 asks for linear time): a name that is missing, repeated or out of order is never
    /// found ahead of the last one.
    /// </summary>
    private static List<TlsExtension> FindInOuter(ReadOnlySpan<byte> data, IReadOnlyList<TlsExtension> outer)
    {
        var reader = new TlsReader(data);
        var names = TlsReader.ReadUInt16List(reader.ReadVector8(2), "OuterExtensions");
        reader.ExpectEnd("ech_outer_extensions");
        var found = new List<TlsExtension>(names.Length);
        var position = 0;
        foreach (var name in names)
        {
            var type = (TlsExtensionType)name;
            if (type is TlsExtensionType.EncryptedClientHello or TlsExtensionType.EchOuterExtensions)
            {
                throw Illegal($"ech_outer_extensions may not name extension 0x{name:X4}.");
            }

            while (position < outer.Count && outer[position].Type != type)
            {
                position++;
            }

            if (position == outer.Count)
            {
                throw Illegal($"Extension 0x{name:X4} is missing from ClientHelloOuter, repeated or out of order.");
            }

            found.Add(outer[position++]);
        }

        return found;
    }

    private static void CheckInnerExtension(ClientHello inner)
    {
        var extension = TlsExtensionBlock.Find(inner.Extensions, TlsExtensionType.EncryptedClientHello);
        if (extension is null || !extension.Data.Span.SequenceEqual([InnerEchType]))
        {
            throw Illegal("ClientHelloInner has no well-formed encrypted_client_hello of type inner.");
        }
    }

    private static void CheckOffersOnlyTls13(ClientHello inner)
    {
        if (inner.SupportedVersions is not { } versions || versions.Any(version => version <= Tls12Version))
        {
            throw Illegal("ClientHelloInner offers TLS 1.2 or below.");
        }
    }

    private static TlsAlertException Illegal(string message) => new(TlsAlert.IllegalParameter, message);
}
