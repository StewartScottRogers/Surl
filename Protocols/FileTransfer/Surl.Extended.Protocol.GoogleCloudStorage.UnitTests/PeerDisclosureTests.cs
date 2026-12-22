using System.Text;
using Surl.Content;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.GoogleCloudStorage;

/// <summary>
/// NFR-019 (ADR-0207 layer 2) for the Google Cloud Storage server: behind a refused login, a missing object,
/// a file system that fails with an exception carrying <see cref="PlantedPeerSecrets"/>, and every limit
/// refusal, no byte sent to the peer holds a planted path, user name, exception message or version string.
/// Google Cloud Storage sends no version number at all.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const string Head = "Host: 127.0.0.1:4443\r\n";

    private static string Request(string method, string target, string extraFields = "", string body = "", bool signedIn = true) =>
        $"{method} {target} HTTP/1.1\r\n{Head}{(signedIn ? GcsServerHarness.BearerField + "\r\n" : string.Empty)}{extraFields}"
        + $"Content-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n{body}";

    private static async Task<byte[]> SendAsync(GoogleCloudStorageProtocolServer server, GcsServerHarness harness, string request, ExchangeLimits? limits = null)
    {
        var connection = new InMemoryConnection([Encoding.Latin1.GetBytes(request)]);
        await server.ServeAsync(connection, harness.Context(limits));

        return connection.WrittenBytes;
    }

    // A fault the server does not answer leaves it as an exception, which the listener logs for the operator and
    // answers with a closed connection; the bytes already sent are what the peer learns.
    private static async Task<byte[]> SendOnFailingStoreAsync(GoogleCloudStorageProtocolServer server, GcsServerHarness harness, string request)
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

    private static GcsServerHarness HarnessWithObject(ContentExposureOptions? exposure = null)
    {
        var harness = new GcsServerHarness(exposure: exposure ?? GcsServerHarness.Writable);
        harness.CreateFolder("photos");
        harness.WriteFile("photos/a.txt", "hello world");

        return harness;
    }

    private static GoogleCloudStorageProtocolServer ServerOnFailingStore(GcsServerHarness harness, bool failsEverywhere)
    {
        var failing = new UnitTestPlantedFailureContentFileSystem(harness.FileSystem, failsEverywhere);
        var store = new ContentStore(GcsServerHarness.Root, failing, GcsServerHarness.Writable, [], []);

        return new GoogleCloudStorageProtocolServer(store, harness.Index, harness.Policy, harness.TimeProvider);
    }

    private static void AssertNoPlantedValue(byte[] sent, string because) =>
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(sent), $"{because}: a planted value reached the peer: {Encoding.UTF8.GetString(sent)}");

    [TestMethod]
    [DataRow("Authorization: Bearer wrong-token\r\n", DisplayName = "a bearer token no account holds")]
    [DataRow("Authorization: Basic cGxhbnRlZDpwbGFudGVk\r\n", DisplayName = "an authorization scheme the server does not take")]
    [DataRow("", DisplayName = "no credentials")]
    public async Task ServeAsync_RefusedLogin_SendsNoPlantedValue(string authorization)
    {
        var harness = HarnessWithObject();

        var sent = await SendAsync(harness.Server, harness, Request("GET", "/photos/a.txt", authorization, signedIn: false));

        AssertNoPlantedValue(sent, "a refused login");
        StringAssert.StartsWith(Encoding.UTF8.GetString(sent), "HTTP/1.1 4");
    }

    [TestMethod]
    [DataRow("GET", "/photos/missing.txt", DisplayName = "an object download")]
    [DataRow("HEAD", "/photos/missing.txt", DisplayName = "an object head")]
    [DataRow("GET", "/nobucket/a.txt", DisplayName = "a missing bucket")]
    [DataRow("DELETE", "/photos/missing.txt", DisplayName = "an object delete")]
    [DataRow("GET", "/storage/v1/b/photos/o/missing.txt", DisplayName = "the JSON object resource")]
    [DataRow("GET", "/storage/v1/b/photos/o?prefix=missing/", DisplayName = "the JSON object list")]
    public async Task ServeAsync_MissingObject_SendsNoPlantedValue(string method, string target)
    {
        var harness = HarnessWithObject();

        var sent = await SendAsync(harness.Server, harness, Request(method, target));

        AssertNoPlantedValue(sent, "a missing object");
    }

    [TestMethod]
    [DataRow(false, "GET", "/photos/a.txt", "", DisplayName = "an object download on an unreadable file")]
    [DataRow(false, "HEAD", "/photos/a.txt", "", DisplayName = "an object head on an unreadable file")]
    [DataRow(false, "PUT", "/photos/b.txt", "hello", DisplayName = "an object upload on a failing store")]
    [DataRow(false, "DELETE", "/photos/a.txt", "", DisplayName = "an object delete on a failing store")]
    [DataRow(false, "GET", "/storage/v1/b/photos/o", "", DisplayName = "the JSON object list on a failing store")]
    [DataRow(false, "GET", "/storage/v1/b/photos/o/a.txt", "", DisplayName = "the JSON object resource on a failing store")]
    [DataRow(false, "GET", "/storage/v1/b", "", DisplayName = "the JSON bucket list on a failing store")]
    [DataRow(true, "GET", "/photos/a.txt", "", DisplayName = "an object download when every lookup fails")]
    [DataRow(true, "PUT", "/photos/b.txt", "hello", DisplayName = "an object upload when every lookup fails")]
    [DataRow(true, "GET", "/storage/v1/b/photos/o", "", DisplayName = "the JSON object list when every lookup fails")]
    public async Task ServeAsync_FailingStoreCarryingPlantedValues_SendsNoPlantedValue(bool failsEverywhere, string method, string target, string body)
    {
        var harness = HarnessWithObject();
        var server = ServerOnFailingStore(harness, failsEverywhere);

        var sent = await SendOnFailingStoreAsync(server, harness, Request(method, target, body: body));

        AssertNoPlantedValue(sent, "a failing store");
    }

    [TestMethod]
    public async Task ServeAsync_UploadAnnouncedPastTheLimit_SendsNoPlantedValue()
    {
        var harness = HarnessWithObject(GcsServerHarness.Writable with { MaxUploadBytes = 10 });

        var sent = await SendAsync(harness.Server, harness, Request("PUT", "/photos/b.txt", body: "hello world"));

        AssertNoPlantedValue(sent, "a limit refusal");
        StringAssert.StartsWith(Encoding.UTF8.GetString(sent), "HTTP/1.1 4");
    }

    [TestMethod]
    public async Task ServeAsync_HeadPastTheLimit_SendsNoPlantedValue()
    {
        var harness = HarnessWithObject();
        var limits = ExchangeLimits.Default with { MaxRequestHeadBytes = 100 };

        var sent = await SendAsync(harness.Server, harness, Request("GET", "/photos/a.txt", "X-Padding: " + new string('p', 100) + "\r\n"), limits);

        AssertNoPlantedValue(sent, "a limit refusal");
        StringAssert.StartsWith(Encoding.UTF8.GetString(sent), "HTTP/1.1 4");
    }
}
