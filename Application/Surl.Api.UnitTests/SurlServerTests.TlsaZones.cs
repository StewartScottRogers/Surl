using System.Text;

namespace Surl.Api;

// BL-2755: a TLSA line (RFC 6698 section 2.2) in a zone given in SurlServerOptions.DnsZones reaches a DNS answer.
public sealed partial class SurlServerTests
{
    private const string TlsaDigest = "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF";

    private const string TlsaZone =
        "$TTL 3600\n@ IN SOA ns.example.com. host.example.com. 1 7200 3600 1209600 300\n"
        + "_443._tcp.www IN TLSA 3 1 1 " + TlsaDigest + "\n";

    [TestMethod]
    public async Task StartAsync_DnsZoneWithATlsaLine_IsAnsweredToATlsaQueryWithTheThreeOctetsThenTheDigest()
    {
        var seams = new ApiTestSeams();
        var options = LookupOptions(DnsUrl);
        options.DnsZones = [new SurlDnsZone("example.com", TlsaZone)];
        byte[] rdata = [3, 1, 1, .. Convert.FromHexString(TlsaDigest)];

        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        var answer = await ServeBytesAsync(seams, "dns", TlsaQuery("_443._tcp.www.example.com"));

        Assert.IsTrue(Contains(answer, rdata), Convert.ToHexString(answer));
        Assert.IsTrue(Contains(answer, [0, 52, 0, 1]), Convert.ToHexString(answer));
    }

    // Length-prefixed, id 0x1234, RD, one question: the name, type TLSA (52), class IN.
    private static byte[] TlsaQuery(string name)
    {
        var labels = name.Split('.').SelectMany(label => new[] { (byte)label.Length }.Concat(Encoding.ASCII.GetBytes(label)));
        byte[] message = [0x12, 0x34, 0x01, 0x00, 0, 1, 0, 0, 0, 0, 0, 0, .. labels, 0, 0, 52, 0, 1];
        return [(byte)(message.Length >> 8), (byte)message.Length, .. message];
    }
}
