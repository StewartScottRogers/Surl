using System.Formats.Asn1;
using System.Security.Cryptography;
using Surl.Cryptography.Hpke;
using Surl.Tls13;

namespace Surl.Networking;

/// <summary>The RFC 9934 key file of ADR-0240 decision 2, written by each test with a key it generates.</summary>
[TestClass]
public sealed class EchKeyFileLoaderTests
{
    private const string X25519Oid = "1.3.101.110";

    private static readonly byte[] PrivateKey = RandomNumberGenerator.GetBytes(32);

    private static readonly byte[] PublicKey = HpkeBaseMode.ComputePublicKey(PrivateKey);

    [TestMethod]
    public void Load_KeyAndConfigurationFromADisk_GivesTheConfigurationsOfThatKey()
    {
        using var files = new TemporaryTlsFiles();
        var path = files.Write("ech.pem", KeyFile(
            Pkcs8(PrivateKey),
            List(Config(1), Config(2, publicKey: new byte[32]), Config(3, kemId: 0x0010), OtherVersion(), Config(4, suites: [new(1, 3), new(1, 1)]))));

        var keys = EchKeyFileLoader.Load(path);

        CollectionAssert.AreEqual(new byte[] { 1, 4 }, keys.Select(key => key.Config.Contents!.ConfigId).ToArray());
    }

    [TestMethod]
    public void Load_NistKeyWhoseScalarLostItsLeadingZeros_IsReadAsTheSameKey()
    {
        var scalar = new byte[] { 2 };
        var padded = new byte[32];
        padded[^1] = 2;
        var publicKey = new HpkeKeyPair(HpkeKem.DhKemP256HkdfSha256, padded).PublicKey.ToArray();
        var file = System.Text.Encoding.ASCII.GetBytes(KeyFile(EcPkcs8(scalar), List(Config(1, publicKey, kemId: 0x0010))));

        var keys = EchKeyFileLoader.Load("ech.pem", _ => file);

        Assert.HasCount(1, keys);
    }

    [TestMethod]
    [DataRow("another curve")]
    [DataRow("a scalar of zero")]
    [DataRow("a scalar too long")]
    [DataRow("bytes after the private key")]
    public void Load_EcKeyItCannotServe_IsEchKeyUnusable(string fault)
    {
        var scalar = new byte[32];
        scalar[^1] = 2;
        var pkcs8 = fault switch
        {
            "another curve" => EcPkcs8(scalar, curve: "1.3.132.0.10"),
            "a scalar of zero" => EcPkcs8(new byte[32]),
            "a scalar too long" => EcPkcs8(new byte[33]),
            _ => EcPkcs8(scalar, trailing: true),
        };
        var file = System.Text.Encoding.ASCII.GetBytes(KeyFile(pkcs8, List(Config(1, kemId: 0x0010))));

        AssertUnusable(() => EchKeyFileLoader.Load("ech.pem", _ => file));
    }

    private static byte[] EcPkcs8(byte[] scalar, string curve = "1.2.840.10045.3.1.7", bool trailing = false)
    {
        var inner = new AsnWriter(AsnEncodingRules.DER);
        using (inner.PushSequence())
        {
            inner.WriteInteger(1);
            inner.WriteOctetString(scalar);
        }

        if (trailing)
        {
            inner.WriteNull();
        }

        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(0);
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier("1.2.840.10045.2.1");
                writer.WriteObjectIdentifier(curve);
            }

            writer.WriteOctetString(inner.Encode());
        }

        return writer.Encode();
    }

    [TestMethod]
    public void Load_MissingFile_IsEchKeyUnusable()
    {
        using var files = new TemporaryTlsFiles();

        var failure = AssertUnusable(() => EchKeyFileLoader.Load(files.PathOf("absent.pem")));

        StringAssert.Contains(failure.Message, "--ech-key");
    }

    [TestMethod]
    public void Load_UnreadableFile_IsEchKeyUnusable() =>
        AssertUnusable(() => EchKeyFileLoader.Load("ech.pem", _ => throw new UnauthorizedAccessException("denied")));

    [TestMethod]
    public void Load_NullPath_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => EchKeyFileLoader.Load(null!));

    [TestMethod]
    [DataRow("empty")]
    [DataRow("no key")]
    [DataRow("no configuration")]
    [DataRow("two keys")]
    [DataRow("two configuration blocks")]
    [DataRow("configuration before the key")]
    [DataRow("key that is not PKCS #8")]
    [DataRow("key of another algorithm")]
    [DataRow("key of another length")]
    [DataRow("algorithm with parameters")]
    [DataRow("bytes after the key")]
    [DataRow("malformed configuration list")]
    [DataRow("another key's configuration")]
    [DataRow("unsupported KDF")]
    [DataRow("unsupported AEAD")]
    public void Load_FileThatDoesNotServeItsKey_IsEchKeyUnusable(string fault)
    {
        var key = Pem("PRIVATE KEY", Pkcs8(PrivateKey));
        var list = Pem("ECHCONFIG", List(Config(1)));
        var text = fault switch
        {
            "empty" => string.Empty,
            "no key" => list,
            "no configuration" => key,
            "two keys" => key + key + list,
            "two configuration blocks" => key + list + list,
            "configuration before the key" => list + key,
            "key that is not PKCS #8" => Pem("PRIVATE KEY", [1, 2, 3]) + list,
            "key of another algorithm" => Pem("PRIVATE KEY", Pkcs8(PrivateKey, "1.3.101.112")) + list,
            "key of another length" => Pem("PRIVATE KEY", Pkcs8(new byte[31])) + list,
            "algorithm with parameters" => Pem("PRIVATE KEY", Pkcs8(PrivateKey, parameters: true)) + list,
            "bytes after the key" => Pem("PRIVATE KEY", [.. Pkcs8(PrivateKey), 0]) + list,
            "malformed configuration list" => key + Pem("ECHCONFIG", [0, 9, 1]),
            "another key's configuration" => key + Pem("ECHCONFIG", List(Config(1, publicKey: new byte[32]))),
            "unsupported KDF" => key + Pem("ECHCONFIG", List(Config(1), Config(2, suites: [new(4, 1)]))),
            _ => key + Pem("ECHCONFIG", List(Config(1, suites: [new(1, 1), new(1, 0xFFFF)]))),
        };

        var failure = AssertUnusable(() => EchKeyFileLoader.Load("ech.pem", _ => System.Text.Encoding.ASCII.GetBytes(text)));

        StringAssert.Contains(failure.Message, "ech.pem");
        Assert.DoesNotContain(Convert.ToBase64String(Pkcs8(PrivateKey)), failure.ToString());
    }

    private static TlsFileLoadException AssertUnusable(Func<object> load)
    {
        var failure = Assert.ThrowsExactly<TlsFileLoadException>(() => load());
        Assert.AreEqual(TlsFileLoadFailure.EchKeyUnusable, failure.Failure);

        return failure;
    }

    private static string Pem(string label, byte[] der) => new string(PemEncoding.Write(label, der)) + "\n";

    private static string KeyFile(byte[] privateKey, byte[] list) => Pem("PRIVATE KEY", privateKey) + Pem("ECHCONFIG", list);

    private static byte[] Pkcs8(byte[] privateKey, string algorithm = X25519Oid, bool parameters = false)
    {
        var inner = new AsnWriter(AsnEncodingRules.DER);
        inner.WriteOctetString(privateKey);
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteInteger(0);
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(algorithm);
                if (parameters)
                {
                    writer.WriteNull();
                }
            }

            writer.WriteOctetString(inner.Encode());
        }

        return writer.Encode();
    }

    private static EchConfig Config(byte configId, byte[]? publicKey = null, ushort kemId = 0x0020, EchCipherSuite[]? suites = null) =>
        EchConfig.Create(new EchConfigContents(
            configId, kemId, publicKey ?? PublicKey, suites ?? [new(1, 1)], 64, "public.test", []));

    private static EchConfig OtherVersion()
    {
        var encoded = Config(9).Encoded.ToArray();
        encoded[1] = 0x0C;

        return EchConfigList.Read([0, (byte)encoded.Length, .. encoded])[0];
    }

    private static byte[] List(params EchConfig[] configs) => EchConfigList.Write(configs);
}
