using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Surl.Cryptography.Curve25519;
using static Surl.Protocol.Ssh.SshTestExchange;

namespace Surl.Protocol.Ssh;

/// <summary>
/// Each key exchange method's shared secret and public values in the shapes that turn up about
/// one time in 256 or in two: a leading zero byte, and the top bit set (BL-3054). Every private
/// value is fixed, so each shape is there on every run. The expected bytes are written out from
/// RFC 4251 section 5 (<c>mpint</c>), RFC 4253 section 8, RFC 4419 section 3, RFC 5656 section 4
/// and RFC 8731 section 3, not with the server's own writer.
/// </summary>
[TestClass]
public sealed class SshKeyExchangeRareShapeTests
{
    private const int FiniteFieldExponentBytes = 64;

    private const byte Filler = 0xA5;

    private static readonly byte[] ClientIdentification = "SSH-2.0-libssh2_1.11.1"u8.ToArray();

    private static readonly byte[] ServerIdentification = "SSH-2.0-surl"u8.ToArray();

    private static readonly byte[] ClientKexInit = [20, 1, 2];

    private static readonly byte[] ServerKexInit = [20, 3, 4];

    // NIST keys, each as D, X, Y and, for a key the client below agrees with, the shared x coordinate
    // K (SEC 1, section 3.3.1). The names say which value has the rare shape.
    private static readonly Dictionary<string, EllipticShapes> Shapes = new()
    {
        ["nistp256"] = EllipticShapes.NistP256,
        ["nistp384"] = EllipticShapes.NistP384,
        ["nistp521"] = EllipticShapes.NistP521,
    };

    public TestContext TestContext { get; set; } = null!;

    private static SshHostKey HostKey => SshTestKeys.Ed25519HostKey;

    [TestMethod]
    [DataRow("diffie-hellman-group1-sha1")]
    [DataRow("diffie-hellman-group14-sha1")]
    [DataRow("diffie-hellman-group14-sha256")]
    [DataRow("diffie-hellman-group16-sha512")]
    [DataRow("diffie-hellman-group18-sha512")]
    [DataRow("diffie-hellman-group-exchange-sha1")]
    [DataRow("diffie-hellman-group-exchange-sha256")]
    public async Task FiniteFieldSharedSecret_InEveryRareShape_IsHashedAsItsCanonicalMpint(string method)
    {
        var (group, _) = GroupOf(method);
        var y = Exponent(0xA5A5);

        // With p = 2q + 1 a safe prime and K a power of 2, a quadratic residue, e = K^(1/y mod q)
        // makes e^y = K, so K's shape is chosen.
        var inverse = InverseModulo(y, (group.Prime - 1) / 2);
        foreach (var power in new[] { group.Bits - 1, group.Bits - 9, group.Bits - 10, 2 })
        {
            var sharedSecret = BigInteger.One << power;
            var clientValue = BigInteger.ModPow(sharedSecret, inverse, group.Prime);

            await CheckFiniteFieldExchangeAsync(method, 0xA5A5, Canonical(FixedWidth(clientValue, group)), Canonical(FixedWidth(sharedSecret, group)));
        }
    }

    [TestMethod]
    [DataRow("diffie-hellman-group1-sha1")]
    [DataRow("diffie-hellman-group14-sha1")]
    [DataRow("diffie-hellman-group14-sha256")]
    [DataRow("diffie-hellman-group16-sha512")]
    [DataRow("diffie-hellman-group18-sha512")]
    [DataRow("diffie-hellman-group-exchange-sha1")]
    [DataRow("diffie-hellman-group-exchange-sha256")]
    public async Task FiniteFieldClientValue_InEveryRareShape_IsHashedAsSent(string method)
    {
        var (group, _) = GroupOf(method);
        foreach (var power in new[] { group.Bits - 1, group.Bits - 9, group.Bits - 10, 2 })
        {
            var clientValue = BigInteger.One << power;
            var sharedSecret = BigInteger.ModPow(clientValue, Exponent(0xA5A5), group.Prime);

            await CheckFiniteFieldExchangeAsync(method, 0xA5A5, Canonical(FixedWidth(clientValue, group)), Canonical(FixedWidth(sharedSecret, group)));
        }
    }

    // The counters give y's last two bytes; each was found by trying them in order until
    // f = 2^y mod p had the shape, which the test asserts before using it.
    [TestMethod]
    [DataRow("diffie-hellman-group1-sha1", 239, 0)]
    [DataRow("diffie-hellman-group14-sha1", 647, 0)]
    [DataRow("diffie-hellman-group14-sha256", 647, 0)]
    [DataRow("diffie-hellman-group16-sha512", 513, 3)]
    [DataRow("diffie-hellman-group18-sha512", 46, 2)]
    [DataRow("diffie-hellman-group-exchange-sha1", 513, 3)]
    [DataRow("diffie-hellman-group-exchange-sha256", 513, 3)]
    public async Task FiniteFieldServerValue_WithALeadingZeroByteOrItsTopBitSet_IsSentAsItsCanonicalMpint(
        string method, int leadingZeroCounter, int topBitCounter)
    {
        var (group, _) = GroupOf(method);
        foreach (var (counter, hasShape) in new (int, Func<byte, bool>)[]
        {
            (leadingZeroCounter, first => first == 0),
            (topBitCounter, first => first >= 0x80),
        })
        {
            var serverValue = FixedWidth(BigInteger.ModPow(2, Exponent(counter), group.Prime), group);
            Assert.IsTrue(hasShape(serverValue[0]), $"f of counter {counter} starts {serverValue[0]:x2}.");
            var sharedSecret = BigInteger.ModPow(4, Exponent(counter), group.Prime);

            await CheckFiniteFieldExchangeAsync(method, counter, Canonical([4]), Canonical(FixedWidth(sharedSecret, group)));
        }
    }

    [TestMethod]
    [DataRow("curve25519-sha256")]
    [DataRow("curve25519-sha256@libssh.org")]
    public async Task Curve25519SharedSecret_InEveryRareShape_IsHashedAsItsCanonicalMpint(string method)
    {
        var serverPrivate = Filled(0x5C);
        var serverPublic = PublicKeyOf(serverPrivate);
        foreach (var hasShape in new Func<byte[], bool>[]
        {
            secret => secret[0] == 0 && secret[1] < 0x80,
            secret => secret[0] == 0 && secret[1] >= 0x80,
            secret => secret[0] >= 0x80,
        })
        {
            var clientPrivate = FirstPrivateKey(candidate => hasShape(Agree(candidate, serverPublic)));

            await CheckCurve25519ExchangeAsync(method, serverPrivate, PublicKeyOf(clientPrivate), Agree(clientPrivate, serverPublic));
        }
    }

    [TestMethod]
    [DataRow("curve25519-sha256")]
    [DataRow("curve25519-sha256@libssh.org")]
    public async Task Curve25519PublicKeys_InEveryRareShape_AreSentAndHashedAsTheirThirtyTwoBytes(string method)
    {
        Func<byte[], bool>[] shapes = [key => key[0] == 0, key => key[0] >= 0x80, key => key[31] == 0];
        var serverPrivate = Filled(0x5C);
        foreach (var hasShape in shapes)
        {
            var clientPrivate = FirstPrivateKey(candidate => hasShape(PublicKeyOf(candidate)));
            await CheckCurve25519ExchangeAsync(method, serverPrivate, PublicKeyOf(clientPrivate), Agree(clientPrivate, PublicKeyOf(serverPrivate)));

            var shapedServerPrivate = FirstPrivateKey(candidate => hasShape(PublicKeyOf(candidate)));
            var clientPublic = PublicKeyOf(serverPrivate);
            await CheckCurve25519ExchangeAsync(method, shapedServerPrivate, clientPublic, Agree(shapedServerPrivate, clientPublic));
        }
    }

    // RFC 7748 section 5: the receiver masks bit 255 of u, while H covers Q_C as sent.
    [TestMethod]
    [DataRow("curve25519-sha256")]
    [DataRow("curve25519-sha256@libssh.org")]
    public async Task Curve25519ClientKey_WithItsUnusedTopBitSet_AgreesTheSameSecretAndIsHashedAsSent(string method)
    {
        var serverPrivate = Filled(0x5C);
        var clientPrivate = Filled(0x11);
        var clientPublic = PublicKeyOf(clientPrivate);
        clientPublic[31] |= 0x80;

        await CheckCurve25519ExchangeAsync(method, serverPrivate, clientPublic, Agree(clientPrivate, PublicKeyOf(serverPrivate)));
    }

    // Each shaped key is used twice: as the server's, so Q_S has its shape, and as the client's,
    // so Q_C does. K is the same both ways.
    [TestMethod]
    [DataRow("nistp256")]
    [DataRow("nistp384")]
    [DataRow("nistp521")]
    public async Task EllipticCurveExchange_WithEveryRareShape_SendsFixedWidthPointsAndHashesKAsItsCanonicalMpint(string curveName)
    {
        var curve = SshNistCurve.All.Single(candidate => candidate.Identifier == curveName);
        var shapes = Shapes[curveName];
        foreach (var (name, shaped) in shapes.Keys)
        {
            var sharedSecret = Convert.FromHexString(shaped.SharedSecret);
            AssertHasShape(name, curve, shaped, sharedSecret);

            await CheckEllipticExchangeAsync(curve, server: shaped, client: shapes.Client, sharedSecret);
            await CheckEllipticExchangeAsync(curve, server: shapes.Client, client: shaped, sharedSecret);
        }
    }

    private static void AssertHasShape(string name, SshNistCurve curve, FixedEllipticKey key, byte[] sharedSecret)
    {
        var x = Convert.FromHexString(key.X);
        var y = Convert.FromHexString(key.Y);
        Assert.AreEqual(curve.FieldLength, sharedSecret.Length);
        var holds = name switch
        {
            "K stripped" => sharedSecret[0] == 0 && sharedSecret[1] < 0x80,
            "K zero then top bit" => sharedSecret[0] == 0 && sharedSecret[1] >= 0x80,
            "K top bit" => sharedSecret[0] >= 0x80,
            "X leading zero" => x[0] == 0,
            "Y leading zero" => y[0] == 0,

            // P-521's field is 521 bits, so X's first byte is 0 or 1.
            _ => curve.FieldLength == 66 ? x[0] == 1 : x[0] >= 0x80,
        };
        Assert.IsTrue(holds, $"{curve.Identifier} {name} does not have its shape.");
    }

    private static (SshModpGroup Group, bool IsGroupExchange) GroupOf(string method) => method switch
    {
        "diffie-hellman-group1-sha1" => (SshModpGroup.Oakley2, false),
        "diffie-hellman-group14-sha1" or "diffie-hellman-group14-sha256" => (SshModpGroup.Group14, false),
        "diffie-hellman-group16-sha512" => (SshModpGroup.Group16, false),
        "diffie-hellman-group18-sha512" => (SshModpGroup.Group18, false),
        _ => (SshModpGroup.Group16, true),
    };

    private static byte[] ExponentBytes(int counter)
    {
        var bytes = new byte[FiniteFieldExponentBytes];
        bytes.AsSpan().Fill(Filler);
        bytes[^2] = (byte)(counter >> 8);
        bytes[^1] = (byte)counter;

        return bytes;
    }

    private static BigInteger Exponent(int counter) => Unsigned(ExponentBytes(counter));

    private static BigInteger Unsigned(byte[] bigEndian) => new(bigEndian, isUnsigned: true, isBigEndian: true);

    // The extended Euclidean algorithm, for a value coprime with a prime modulus.
    private static BigInteger InverseModulo(BigInteger value, BigInteger modulus)
    {
        var (remainder, nextRemainder) = (modulus, value % modulus);
        var (coefficient, nextCoefficient) = (BigInteger.Zero, BigInteger.One);
        while (!nextRemainder.IsZero)
        {
            var quotient = remainder / nextRemainder;
            (remainder, nextRemainder) = (nextRemainder, remainder - (quotient * nextRemainder));
            (coefficient, nextCoefficient) = (nextCoefficient, coefficient - (quotient * nextCoefficient));
        }

        return coefficient.Sign < 0 ? coefficient + modulus : coefficient;
    }

    // A value as the fixed-width big-endian buffer a platform's Diffie-Hellman returns it in.
    private static byte[] FixedWidth(BigInteger value, SshModpGroup group)
    {
        var magnitude = value.ToByteArray(isUnsigned: true, isBigEndian: true);
        var buffer = new byte[group.Bits / 8];
        magnitude.CopyTo(buffer, buffer.Length - magnitude.Length);

        return buffer;
    }

    // RFC 4251 section 5: a positive mpint has no leading zero byte, except the one that keeps a
    // value whose top bit is set from reading as negative.
    private static byte[] Canonical(byte[] magnitude)
    {
        var significant = magnitude.SkipWhile(value => value == 0).ToArray();
        byte[] body = significant.Length > 0 && significant[0] >= 0x80 ? [0, .. significant] : significant;

        return Str(body);
    }

    private static byte[] Str(byte[] bytes) => Concat(UInt32((uint)bytes.Length), bytes);

    private static byte[] Filled(byte value) => [.. Enumerable.Repeat(value, X25519.KeySize)];

    private static byte[] PublicKeyOf(byte[] privateKey)
    {
        var publicKey = new byte[X25519.KeySize];
        X25519.ComputePublicKey(privateKey, publicKey);

        return publicKey;
    }

    private static byte[] Agree(byte[] privateKey, byte[] publicKey)
    {
        var secret = new byte[X25519.KeySize];
        X25519.ScalarMultiply(privateKey, publicKey, secret);

        return secret;
    }

    private static byte[] FirstPrivateKey(Func<byte[], bool> wanted)
    {
        for (var counter = 0; counter < 100_000; counter++)
        {
            var candidate = Filled(0x42);
            BitConverter.TryWriteBytes(candidate.AsSpan(8), counter);
            if (wanted(candidate))
            {
                return candidate;
            }
        }

        throw new AssertFailedException("No private key gave the shape.");
    }

    private async Task CheckFiniteFieldExchangeAsync(string method, int counter, byte[] clientMpint, byte[] sharedSecretMpint)
    {
        var (group, isGroupExchange) = GroupOf(method);
        var keyExchange = SshKeyExchangeMethod.ForName(method, new BytesRandomSource(ExponentBytes(counter)))!;
        var serverMpint = Canonical(FixedWidth(BigInteger.ModPow(2, Exponent(counter), group.Prime), group));
        byte[] request = Concat(UInt32(2048), UInt32(4096), UInt32(4096));
        var channel = isGroupExchange ? new ScriptedChannel(request, clientMpint) : new ScriptedChannel(clientMpint);
        byte[] methodFields = isGroupExchange
            ? Concat(request, Canonical(FixedWidth(group.Prime, group)), Canonical([2]), clientMpint, serverMpint)
            : Concat(clientMpint, serverMpint);

        await CheckExchangeAsync(keyExchange, channel, methodFields, serverMpint, sharedSecretMpint);
    }

    private Task CheckCurve25519ExchangeAsync(string method, byte[] serverPrivate, byte[] clientPublic, byte[] sharedSecret)
    {
        var serverPublic = PublicKeyOf(serverPrivate);

        return CheckExchangeAsync(
            SshKeyExchangeMethod.ForName(method, new BytesRandomSource(serverPrivate))!,
            new ScriptedChannel(Str(clientPublic)),
            Concat(Str(clientPublic), Str(serverPublic)),
            Str(serverPublic),
            Canonical(sharedSecret));
    }

    private Task CheckEllipticExchangeAsync(SshNistCurve curve, FixedEllipticKey server, FixedEllipticKey client, byte[] sharedSecret)
    {
        var serverPoint = server.Point();
        var clientPoint = client.Point();

        return CheckExchangeAsync(
            new SshEcdhKeyExchange(curve, () => server.Create(curve)),
            new ScriptedChannel(Str(clientPoint)),
            Concat(Str(clientPoint), Str(serverPoint)),
            Str(serverPoint),
            Canonical(sharedSecret));
    }

    // Runs the server's side and checks its reply, its H and its K against the bytes built here.
    private async Task CheckExchangeAsync(
        SshKeyExchangeMethod method,
        ScriptedChannel channel,
        byte[] methodFields,
        byte[] serverField,
        byte[] sharedSecretMpint)
    {
        var hostKeyBlob = HostKey.PublicKeyBlob.ToArray();
        var hashInput = new SshExchangeHashInput(ClientIdentification, ServerIdentification, ClientKexInit, ServerKexInit, hostKeyBlob);

        var output = await method.RunAsync(channel, hashInput, HostKey, "ssh-ed25519", TestContext.CancellationToken);

        var exchangeHash = CryptographicOperations.HashData(method.HashAlgorithm, Concat(
            Str(ClientIdentification),
            Str(ServerIdentification),
            Str(ClientKexInit),
            Str(ServerKexInit),
            Str(hostKeyBlob),
            methodFields,
            sharedSecretMpint));
        CollectionAssert.AreEqual(exchangeHash, output.ExchangeHash);
        CollectionAssert.AreEqual(sharedSecretMpint, Canonical(output.SharedSecret.ToByteArray(isUnsigned: true, isBigEndian: true)));
        var reply = channel.Written[^1];
        CollectionAssert.AreEqual(
            Concat(Str(hostKeyBlob), serverField, Str(HostKey.Sign("ssh-ed25519", exchangeHash))),
            reply[1..]);
    }

    // The client's messages after their message numbers, handed to the method one at a time.
    private sealed class ScriptedChannel(params byte[][] inbound) : ISshKeyExchangeChannel
    {
        private readonly Queue<byte[]> messages = new(inbound);

        public List<byte[]> Written { get; } = [];

        public ValueTask<SshWireReader> ReadAsync(byte messageNumber, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new SshWireReader(messages.Dequeue()));

        public ValueTask WriteAsync(byte[] payload, CancellationToken cancellationToken)
        {
            Written.Add(payload);

            return ValueTask.CompletedTask;
        }
    }

    private sealed class BytesRandomSource(byte[] bytes) : ISshRandomSource
    {
        public void Fill(Span<byte> destination) => bytes.CopyTo(destination);
    }

    private sealed record FixedEllipticKey(string D, string X, string Y, string SharedSecret = "")
    {
        public byte[] Point() => [4, .. Convert.FromHexString(X), .. Convert.FromHexString(Y)];

        public ECDiffieHellman Create(SshNistCurve curve) => ECDiffieHellman.Create(new ECParameters
        {
            Curve = curve.Curve,
            D = Convert.FromHexString(D),
            Q = new ECPoint { X = Convert.FromHexString(X), Y = Convert.FromHexString(Y) },
        });
    }

    private sealed record EllipticShapes(FixedEllipticKey Client, (string Name, FixedEllipticKey Key)[] Keys)
    {
                public static EllipticShapes NistP256 { get; } = new(
            new(
                "4587830B2E1CC7214C570B56D405DF78A4DF5A367088B943D8B253BA94DBAE84",
                "847970DB737C313C3CD460D875283932EC303F37265F7C21556CFEA79B575150",
                "07C7ECE2713EE6D696A0A8ADFFFDB5EEC7E411EE63D10A406D79FDFC5E5A278F"),
            [
                ("K top bit", new(
                    "63E31251F3A2E2AD43FB2006EA22C0413F53BB7736FBBEED422735F567CF31F9",
                    "904B718BD1EB78BAF6A6F04C35B8BABDA93E10CCE3D75537A3D487711B93044C",
                    "3D2B62A768973AEB1DFA807ED65FBA9C37DFA88225481EC16B7AA6B8E6318BC5",
                    "B37C6E73511AC427068A2BD74AB72F4ED146EBEDC60482F80BDCE12B2766C95D")),
                ("X top bit", new(
                    "0278E1E92A19612C8EBD1652113D8E7AC2A844DFC282A648DD3E73CACED947EC",
                    "DEF514DAEE2857CB643BB1E3A635FDC4723E4135E694E010D1EC5A02AC94E31E",
                    "7A4FAFEFF58FFE07AE8FFE6146A4F5CFA9A9B0EBB8CD0D79406A2B031C6761EA",
                    "8D97271DA60E2B183524028E08BA669942480CBD3BD50B7869567564B01CA286")),
                ("X leading zero", new(
                    "38DA2CDB259B161FE2F63B0A87F390FCA0DDEC6FFBD1DDC29FBC1710E1DA979A",
                    "00460353D68AE334412AFE73770304FCAA7E3D184F4081D606383572AF790B47",
                    "79C92DA5A5D2EB620E92578FD794EAD531B7B8121D0937F8C634D2CED3B4193E",
                    "B7222F0C6BE3681EC13654D293F8D88415B60EDDF56FD079BADE1E2942505EDD")),
                ("Y leading zero", new(
                    "72FC4EBC9D8468538565E76AD94CD0E51E583360A31D828773380935FE9AA855",
                    "983B0F27924BB025A4F474F4689794BF82134870A984264EFC80A6C3B5D17819",
                    "0026DA9D85D7D502D771B2D3E0555B798BA8AEFC57164C85D05BC0D3A26DA20B",
                    "4D198CAA793902718A7CE322BF6ACBF6BDC6B2F9FB23126D62F0F49ADD95A2FE")),
                ("K stripped", new(
                    "2B063C70CE31115045ED44B35915D7A448A631342E00FC7EB5928AE28AC25E45",
                    "E4D756A78A313703D62A45689CCE4CFA2E828C8B3C9907413FDDB3DD838AFC89",
                    "86CFA652955C51F1D1A7516E60E1BD6E10760739CDAF4065425B8864FC52C659",
                    "0017CBDF1F8BF4F5DBFDE738F8DBE6EED53D17F77CC9772F3CDCCF8E611B83CD")),
                ("K zero then top bit", new(
                    "418BA132E050100CABBA6A9C95C5B4DDE070AE676C15715CD5E3FAC1F51582A0",
                    "B9E4EF6322EAEE788DBA80D69478AA5D9755FE4D9E75878F38C7A36FA08EA408",
                    "E0F515217CF98C6E2516E86AD48F21D7E48504F23A954190242310D7DC41530C",
                    "00F2487A37064AC63BCA0AB3D8D5ADAD02AE4B1371B8B457B3C263D3FF6DF30A")),
            ]);

        public static EllipticShapes NistP384 { get; } = new(
            new(
                "EB4708A61B22F5DDE53C1048F5B4E2ED83D80B454C6CFFBE61A9D37C2187B973862D752CC230686D503FBD5FDB8CA938",
                "4A47742CF3C9CBA565DC0372A2E210A83D0E638D9AF7CF73619D118A16691EBBA0A8FD6F0FA494AEE9558F7D7AF5A864",
                "E18A2F319B0CDBE1C7AC03157DE7312370FAB9A11D94BC19DDE3F7BEB09833AE4806F90CE40705254E9DDE6BCB543981"),
            [
                ("K top bit", new(
                    "935B4B5EAD210DBBAC5704B08841C48EB216CD82D3B69055879FAD737945A9877C37BAA01BBB5445AC07A0278FD5E755",
                    "63487836777F81B09F55383CB7A4C53C43C10E7CB740F8B12AE46F49D12016AE2F4ACC62B7A41737BA537243B1E58D18",
                    "DDEBF9EF7CFBD916093F569C8F5BB9D9D8E0F5A91CE258E3449474AC3F179050DECBE05C5A012ED63DFC729E737132B8",
                    "D39D6625D8B40997A44228674A5C592E599756907BC6A89D13B83ED44FCA0E2D1D4EA167F9AD9686821623A46E847B4C")),
                ("X top bit", new(
                    "73213CD71EDA8B8C605FE65245C5934F2FC057BB0EC8FE550ACFA1AE48E083313C0E06687E1B7D0199D7C9F5CAF064C5",
                    "9C7DFD1947CB2F41A29EA5990F2D1EF9B763406EF833B69C2F8D79DBCBB3787C923F90D67254070DD843646AF2BAE468",
                    "5E735098A6F91A1439861842BB45C606CEA00F3025632D67C288F144CB0ACF3534409200C610DBACEEB5DBBAF8B4A765",
                    "47FB4FDF8022DCECAD762AE50D56F594D7CDBF5704F1DF589B9B33BD3B4F44F6A5AD5CAFCACE4113E9CD71EBF7FB6D5E")),
                ("Y leading zero", new(
                    "BADEF89030AD55C8817B580E171E4BFBCDAE664FEC443F66BFE4C2CDAA8936190836CFCA8CF2140AFDE154F77AEF8199",
                    "B344C52021BB64A6F7024B2F5A086BDC3A1BA5335148A7CF87ADF15AE6235FE00219F97D3A60FCDFDF141B2808DD2948",
                    "006DD7F58F96178CEFDAF32FBF407CCD335585E866483555EF0169E6C71C7FD4C1B2F88BA9F0BE0D35EE5E62A7CC145C",
                    "8B889EBBCF9574F7C39DFF060FCF917AE757F0996A3A08705FF0B4217A48127CF08DD6AB703A750E42EDDDEA90030447")),
                ("K stripped", new(
                    "7756238BBA017FD8AB21C928966D67787CC8ECBAB27A77A813427D4FA61A1B75D5205FC9BF399E889556909C59A30DF0",
                    "488026A131A88C726D4FAF7A8B3F0D0DE079D16ED3A375E599354C358194E1E6B51EF51DCD96C344487D5474D01E9F15",
                    "B1C1DC0BD8961BEFCAE368F00DF10FB30CBC00E4F48F7A78A7D3F0CAC6FEBB5BE7AA58A430D74DD91B2C040C6099C17D",
                    "004AADA26644275BEF1F6065292A8996AFF929F1211C586C26426DAAB5E53FC63D802E1F24CBA2237965D0F707DA5561")),
                ("K zero then top bit", new(
                    "B0E1E4D9526648AC67FB4C9232ED894BCFFF8E96FCF5FE897074B352335EACCF5EB7E726F6E56B9B148CC04340CA868E",
                    "349360AA0138808839054966A0DD83AD292BE9968372DCC74B9992FFD8F4DC296F73E43C5F792C3F0A99967D0F6E0B54",
                    "BDA91709D00A3AD61B26B39842657EB560020EBBA87CA19AB1DC91A2753CB1D3412FA339B3A25885CC5F3CE2F94D599A",
                    "009E3C8C47FC7DDCE264DE8FC09ED4BF0241FDE2593E890BA8C82223FB23818AE0C3EA1A43B3DD16EADD0D2D7B37AEAA")),
                ("X leading zero", new(
                    "2763F660F573FE16BD81E246A2BA0C9AB2BE2111D0D9C643586AFFFCF83F393E6D1B6589F3FC9F9B5C839EF25225822C",
                    "0034886DA45D3281BC8A9521334D5410EC9AD8B2A925849E2BB758280E2322D25B5575F610CE905FDFC54873DB992CFE",
                    "E0F9924CDEC3832627822046910D6008A0A993D47F5666C98529F4353CD8430DAEC4B9EDA4F55C534B3EC8FC18299550",
                    "DFCE6975B75E0028F0067F936C4189C26F2C3BC2230B92357CA2EE203B8A47EEBD6DC61446608254C8882F61DD2922B8")),
            ]);

        public static EllipticShapes NistP521 { get; } = new(
            new(
                "0068DAD207DDF64CEBC1CB7AFD49CA0B4F16C831746E0F279B50190404C054F68A9F659DC5EB93736759401F83C14CEF5701064FE27B4AD95DD6B8DF83C619E42029",
                "00C7836A31DE4954AB939DF66635FEA0AFD69BA1384746F3A74587FCEE7873719772DCC7190F0C66B93DB9D0FE0E516FE2A12AB03EDE34F0BC824ED95B730C88A185",
                "000766DAA76B5BADFABB51D05222662F32F7DA2977973C5DCE9A9AC33C928FACF07B058A4630AA2113EACFE40489FC6C81395A2E3468975E2F2F1E4F04C142E1E103"),
            [
                ("K stripped", new(
                    "01A1AC6D5CC3CAA200083B4D8A10AC4F1FF7526594058B334A62A396342C3A607043C75C4130DC18F4C6C0983317CA8012CA6914D5C9B12B59CFB4CBF90DE64B7C89",
                    "0188B8ED15CF14404FC896056D19997F3E9A29959BD8B139E7014ADC7E9BC46FBA856EDC325AD1957C8EDDD67F79B108F5EAF2C86DF107F69E45188B2779178BB847",
                    "00EC1D731D2F7267E566D15919407B3B9E67520F0218452C673A58676D43FC77D126537B496EB25214F53A58B2BA89D488D48DFD9563E518AE34671523C2F17899E9",
                    "006464056AFDB4FED48CDF8E95FA75BE7677BA84B71B21DF2B95E73742E00A8778EA7F4E1F38465ED363EC307EB61E9FE477713064F3B91DD40E8C95577A46EAB049")),
                ("X top bit", new(
                    "01C3884AC71E996DDBAA96145A9570D8F2AFD43F0026386CE450BA3C4EE27DDD2D319CB0732790AE5342F02C64E868F8AACC5A199C19C3584D30C1A0E10BD0BA456D",
                    "011F26259CCF7F3F7098C9FB126E96FBE98508DDB672705A720C324A0396EF6D739ABF45E5C133E41B334118A07BCC41A61FAE05DE2A84FC12ED00118F9062E85F73",
                    "01ED7EC3EA74768D65CEB08746B1748B74031CA14740A4200738BFF59692717EFC499A9DE7A621D0F445340FD653E95E1334E3FCEDD62F9AFD976EA413A368CD7EE3",
                    "013D65B21301CC11A919B339D9FF6A1543EBD8BEBB126655C48E6F54046BECDF0FF0DC3B772BC579562608D5F86E510C108E3934A9145E6BF2A737EB053DB5058874")),
                ("K zero then top bit", new(
                    "016F06003D44F7AB5005597FD2548A53D8457C9C6E77D9CBC65F38086EDC8B21F947BDDB82AAF290DDDC6978D86A1B0BA4EADC06985CE147FCFB31119E3177441718",
                    "0050ABB6CB78C75E70B9B3FCB1E70FCFE9D1934DE1348AF47E2CF3C994CCE768F5C8701004756E073F3A0CAC86B45B8475B5C7994CDA627BB43B0FC7EA18DF8DB527",
                    "0187680AC940047CF11C7D537FEFC3F1B4FC1879A0AAB0F9473094CA19025F3871B9CB630F0ECBD50AFBF27D39567B517FAF9CF16BA78D089218546B5E55214C5EE8",
                    "00C6640F7A06C9DCDEA9205CC552B120F4707ED4E4CED930DBE10BED477B2E181158D5F8CE7E1108254DD407BF54389FABCE7525E8312913B03C23231B22A5AC2390")),
                ("X leading zero", new(
                    "01E3BBD0D3378F22EA80BA6DC5BDBD4AE24C8445734D1FB30A4A26E45EF13E8514A02FC008D72B5EF32EA26874C00B984A8959768A8A63E20C76F8C2A81A30B00D4C",
                    "00E59B7FAA7B3FFC63CCF63DFA0AB955C8D41B727B54AA5AAA494DB29D543BF725822567955E9E9F6FE07ABC2877837A15B6E408ACCD5167B4A130AC79F975EF9233",
                    "01B9CC2F326A37D7AFD33CDA40E41C924EC8C5DDD323E967F8BE15B39CA1DEC5B71EC0F98C26778A3BA53239ABE8A47F601E08083C0C686A963404F692FD562D06F4",
                    "00EEE84AA41A36940BABDE226B48F13DFD0AA9F0090C30B78FE89DD0251DD9AF4E1CBDAC17E2E87ECEEE1CB73F0910D19DFE6C98951155EED53F927FE8DF28B511B3")),
                ("Y leading zero", new(
                    "013A5D25254A5A0EF811620E519944CD773FBA03B023D534CC6195F4A82584E04274B3922CCE69AFBF27C04DFC6E92434F9CA8010C593E27FD552DC458F90B32AF83",
                    "011FC89B6DE808D18837697CD1D372293EEEC65609DEBF54B64795C39B77DB7B792C96A841BD451C045BE78BA50E1C8FB58D0A0836E45FFC6779F8C04E3593BF9330",
                    "00A703D03ED02CE2E88B455A3CC6DAC65ABF3F246D2B4616FB9E045F1D2FB22BCA81886E55F279E0A42CB7796AA9B810BA8D057D453D2E51893E3148F8018457D910",
                    "00B5993F060AB0E34F12DE94AB86C941596E48C6075CA924396ACBFC9D775ACCBDCF07CBC773A7EF54974C9CDEDDAD57C3474A9824297B695A363C1093601DBBF4E7")),
            ]);
    }
}
