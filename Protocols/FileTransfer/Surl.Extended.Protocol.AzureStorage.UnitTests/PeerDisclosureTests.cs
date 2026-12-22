using System.Text;
using System.Text.RegularExpressions;
using Surl.Content;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.AzureStorage;

/// <summary>
/// NFR-019 (ADR-0207 layer 2) for the Azure Blob and Data Lake server (<c>az</c>, <c>abfs</c>, <c>abfss</c>
/// answer through the same server): behind a refused login, a missing blob, a file system that fails with an
/// exception carrying <see cref="PlantedPeerSecrets"/>, and every limit refusal, no byte sent to the peer holds
/// a planted path, user name, exception message or version string. The one version it sends is
/// <c>x-ms-version</c>, the protocol-semantics literal Amendment 9 decision 2 allows, from
/// <see cref="AzureReply.Version"/>; no other version number is sent.
/// </summary>
[TestClass]
public sealed partial class PeerDisclosureTests
{
    private const string Head = "Host: account.blob.core.windows.net\r\n";

    private static string Request(string method, string target, string extraFields = "", string body = "", bool signedIn = true) =>
        $"{method} {target} HTTP/1.1\r\n{Head}{(signedIn ? string.Concat(AzureServerHarness.Bearer.Select(field => field + "\r\n")) : string.Empty)}{extraFields}"
        + $"Content-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n{body}";

    private static async Task<byte[]> SendAsync(AzureStorageProtocolServer server, AzureServerHarness harness, string request, ExchangeLimits? limits = null)
    {
        var connection = new InMemoryConnection([Encoding.Latin1.GetBytes(request)]);
        await server.ServeAsync(connection, harness.Context(limits));

        return connection.WrittenBytes;
    }

    // A fault the server does not answer leaves it as an exception, which the listener logs for the operator and
    // answers with a closed connection; the bytes already sent are what the peer learns.
    private static async Task<byte[]> SendOnFailingStoreAsync(AzureStorageProtocolServer server, AzureServerHarness harness, string request)
    {
        var connection = new InMemoryConnection([Encoding.Latin1.GetBytes(request)]);
        try
        {
            await server.ServeAsync(connection, harness.Context());
        }
        catch (IOException failure)
        {
            StringAssert.Contains(failure.Message, PlantedPeerSecrets.ExceptionMessage);
        }

        return connection.WrittenBytes;
    }

    private static AzureServerHarness HarnessWithBlob(ContentExposureOptions? exposure = null)
    {
        var harness = new AzureServerHarness(exposure: exposure ?? AzureServerHarness.Writable);
        harness.CreateFolder("photos");
        harness.WriteFile("photos/a.txt", "hello world");

        return harness;
    }

    private static AzureStorageProtocolServer ServerOnFailingStore(AzureServerHarness harness, bool failsEverywhere)
    {
        var failing = new UnitTestPlantedFailureContentFileSystem(harness.FileSystem, failsEverywhere);
        var store = new ContentStore(AzureServerHarness.Root, failing, AzureServerHarness.Writable, [], []);

        return new AzureStorageProtocolServer(store, harness.Index, harness.Policy, harness.TimeProvider);
    }

    private static void AssertNoPlantedValue(byte[] sent, string because) =>
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(sent), $"{because}: a planted value reached the peer: {Encoding.UTF8.GetString(sent)}");

    private static void AssertOnlyTheProtocolVersionIsSent(byte[] sent)
    {
        var text = Encoding.UTF8.GetString(sent);

        Assert.IsFalse(Regex.IsMatch(text, "\r\nx-ms-version: (?!" + Regex.Escape(AzureReply.Version) + "\r\n)"), text);
        Assert.IsFalse(Regex.IsMatch(text, @"\r\nServer: (?!surl\r\n)"), text);
    }

    [TestMethod]
    [DataRow("Authorization: Bearer wrong-token\r\n", DisplayName = "a bearer token no account holds")]
    [DataRow("Authorization: Basic cGxhbnRlZDpwbGFudGVk\r\n", DisplayName = "an authorization scheme the server does not take")]
    [DataRow("", DisplayName = "no credentials")]
    public async Task ServeAsync_RefusedLogin_SendsNoPlantedValue(string authorization)
    {
        var harness = HarnessWithBlob();

        var sent = await SendAsync(harness.Server, harness, Request("GET", "/photos/a.txt", authorization + "x-ms-version: " + AzureReply.Version + "\r\n", signedIn: false));

        AssertNoPlantedValue(sent, "a refused login");
        AssertOnlyTheProtocolVersionIsSent(sent);
        StringAssert.StartsWith(Encoding.UTF8.GetString(sent), "HTTP/1.1 4");
    }

    [TestMethod]
    [DataRow("GET", "/photos/missing.txt", DisplayName = "Get Blob")]
    [DataRow("HEAD", "/photos/missing.txt", DisplayName = "Get Blob Properties")]
    [DataRow("GET", "/nocontainer/a.txt", DisplayName = "a missing container")]
    [DataRow("DELETE", "/photos/missing.txt", DisplayName = "Delete Blob")]
    [DataRow("GET", "/photos?restype=container&comp=list&prefix=missing/", DisplayName = "List Blobs")]
    public async Task ServeAsync_MissingBlob_SendsNoPlantedValue(string method, string target)
    {
        var harness = HarnessWithBlob();

        var sent = await SendAsync(harness.Server, harness, Request(method, target));

        AssertNoPlantedValue(sent, "a missing blob");
        AssertOnlyTheProtocolVersionIsSent(sent);
    }

    [TestMethod]
    [DataRow(false, "GET", "/photos/a.txt", "", DisplayName = "Get Blob on an unreadable file")]
    [DataRow(false, "HEAD", "/photos/a.txt", "", DisplayName = "Get Blob Properties on an unreadable file")]
    [DataRow(false, "PUT", "/photos/b.txt", "hello", DisplayName = "Put Blob on a failing store")]
    [DataRow(false, "DELETE", "/photos/a.txt", "", DisplayName = "Delete Blob on a failing store")]
    [DataRow(false, "GET", "/photos?restype=container&comp=list", DisplayName = "List Blobs on a failing store")]
    [DataRow(false, "GET", "/?comp=list", DisplayName = "List Containers on a failing store")]
    [DataRow(true, "GET", "/photos/a.txt", "", DisplayName = "Get Blob when every lookup fails")]
    [DataRow(true, "PUT", "/photos/b.txt", "hello", DisplayName = "Put Blob when every lookup fails")]
    [DataRow(true, "GET", "/photos?restype=container&comp=list", "", DisplayName = "List Blobs when every lookup fails")]
    public async Task ServeAsync_FailingStoreCarryingPlantedValues_SendsNoPlantedValue(bool failsEverywhere, string method, string target, string body = "")
    {
        var harness = HarnessWithBlob();
        var server = ServerOnFailingStore(harness, failsEverywhere);

        var sent = await SendOnFailingStoreAsync(server, harness, Request(method, target, method == "PUT" ? "x-ms-blob-type: BlockBlob\r\n" : string.Empty, body));

        AssertNoPlantedValue(sent, "a failing store");
        AssertOnlyTheProtocolVersionIsSent(sent);
    }

    [TestMethod]
    public async Task ServeAsync_PutBlobAnnouncedPastTheLimit_SendsNoPlantedValue()
    {
        var harness = HarnessWithBlob(AzureServerHarness.Writable with { MaxUploadBytes = 10 });

        var sent = await SendAsync(harness.Server, harness, Request("PUT", "/photos/b.txt", "x-ms-blob-type: BlockBlob\r\n", "hello world"));

        AssertNoPlantedValue(sent, "a limit refusal");
        AssertOnlyTheProtocolVersionIsSent(sent);
        StringAssert.StartsWith(Encoding.UTF8.GetString(sent), "HTTP/1.1 4");
    }

    [TestMethod]
    public async Task ServeAsync_HeadPastTheLimit_SendsNoPlantedValue()
    {
        var harness = HarnessWithBlob();
        var limits = ExchangeLimits.Default with { MaxRequestHeadBytes = 100 };

        var sent = await SendAsync(harness.Server, harness, Request("GET", "/photos/a.txt", "X-Padding: " + new string('p', 100) + "\r\n"), limits);

        AssertNoPlantedValue(sent, "a limit refusal");
        AssertOnlyTheProtocolVersionIsSent(sent);
    }
}
