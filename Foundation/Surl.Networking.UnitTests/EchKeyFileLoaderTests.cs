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
            "unsupported KDF" => key + Pem("ECHCONFIG", List(Config(1), Config(2, suites: [new(2, 1)]))),
            _ => key + Pem("ECHCONFIG", List(Config(1, suites: [new(1, 1), new(1, 2)]))),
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
