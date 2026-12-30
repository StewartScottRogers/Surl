using System.Text;

namespace Surl.Tls13;

/// <summary>
/// One ECHConfig (RFC 9849 section 4): its version, its bytes as they are on the wire and, for
/// version <c>0xfe0d</c>, its contents. A configuration of another version is kept as its bytes.
/// </summary>
public sealed class EchConfig
{
    /// <summary>The ECH version of RFC 9849, the only one whose contents are read.</summary>
    public const ushort SupportedVersion = 0xFE0D;

    private const int CipherSuiteLength = 4;

    private EchConfig(ushort version, byte[] encoded, EchConfigContents? contents)
    {
        Version = version;
        Encoded = encoded;
        Contents = contents;
    }

    /// <summary>The configuration's version.</summary>
    public ushort Version { get; }

    /// <summary>The whole ECHConfig, version and length included: what HPKE's <c>info</c> carries (section 6.1).</summary>
    public ReadOnlyMemory<byte> Encoded { get; }

    /// <summary>The contents, or null when <see cref="Version"/> is not <see cref="SupportedVersion"/>.</summary>
    public EchConfigContents? Contents { get; }

    /// <summary>Writes a configuration of version <c>0xfe0d</c> holding <paramref name="contents"/>.</summary>
    /// <param name="contents">The contents. Each vector must fit its length prefix.</param>
    /// <returns>The configuration.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A field is longer than its length prefix can say.</exception>
    public static EchConfig Create(EchConfigContents contents)
    {
        ArgumentNullException.ThrowIfNull(contents);
        var encoded = TlsWriter.Body(writer =>
        {
            writer.WriteUInt16(SupportedVersion);
            writer.WriteVector(2, body => WriteContents(body, contents));
        });
        return new EchConfig(SupportedVersion, encoded, contents);
    }

    /// <summary>Reads the next ECHConfig of a list.</summary>
    internal static EchConfig Read(ref TlsReader list)
    {
        var version = list.ReadUInt16();
        var body = list.ReadVector16(0).ToArray();
        var encoded = TlsWriter.Body(writer =>
        {
            writer.WriteUInt16(version);
            writer.WriteVector(2, body);
        });
        return new EchConfig(version, encoded, version == SupportedVersion ? ReadContents(body) : null);
    }

    private static EchConfigContents ReadContents(ReadOnlySpan<byte> contents)
    {
        var reader = new TlsReader(contents);
        var configId = reader.ReadUInt8();
        var kemId = reader.ReadUInt16();
        var publicKey = reader.ReadVector16(1).ToArray();
        var cipherSuites = ReadCipherSuites(reader.ReadVector16(CipherSuiteLength));
        var maximumNameLength = reader.ReadUInt8();
        var publicName = Encoding.Latin1.GetString(reader.ReadVector8(1));
        var extensions = TlsExtensionBlock.Read(reader.ReadVector16(0));
        reader.ExpectEnd("the ECHConfigContents");
        return new EchConfigContents(
            configId,
            kemId,
            publicKey,
            cipherSuites,
            maximumNameLength,
            publicName,
            [.. extensions.Select(extension => new EchConfigExtension((ushort)extension.Type, extension.Data))]);
    }

    private static List<EchCipherSuite> ReadCipherSuites(ReadOnlySpan<byte> vector)
    {
        var reader = new TlsReader(vector);
        var cipherSuites = new List<EchCipherSuite>();
        while (!reader.IsAtEnd)
        {
            cipherSuites.Add(new EchCipherSuite(reader.ReadUInt16(), reader.ReadUInt16()));
        }

        return cipherSuites;
    }

    private static void WriteContents(TlsWriter writer, EchConfigContents contents)
    {
        writer.WriteUInt8(contents.ConfigId);
        writer.WriteUInt16(contents.KemId);
        writer.WriteVector(2, contents.PublicKey.Span);
        writer.WriteVector(2, suites =>
        {
            foreach (var suite in contents.CipherSuites)
            {
                suites.WriteUInt16(suite.KdfId);
                suites.WriteUInt16(suite.AeadId);
            }
        });
        writer.WriteUInt8(contents.MaximumNameLength);
        writer.WriteVector(1, Encoding.Latin1.GetBytes(contents.PublicName));
        writer.WriteExtensions(contents.Extensions.Select(extension => new TlsExtension((TlsExtensionType)extension.Type, extension.Data)));
    }
}
