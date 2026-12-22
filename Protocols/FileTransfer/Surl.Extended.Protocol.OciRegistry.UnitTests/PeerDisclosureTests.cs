using System.Text;
using Surl.Content;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.OciRegistry;

/// <summary>
/// NFR-019 (ADR-0207 layer 2) for the OCI registry server: behind a refused login, a missing blob, manifest or
/// repository, a file system that fails with an exception carrying <see cref="PlantedPeerSecrets"/>, and
/// every limit refusal, no byte sent to the peer holds a planted path, user name, exception message or
/// version string. The registry sends no version number but the API version
/// <c>Docker-Distribution-API-Version: registry/2.0</c>, the protocol name of the distribution specification.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const string Head = "Host: registry.test\r\n";

    private static string Request(string method, string target, string authorization, string extraFields = "", string body = "") =>
        $"{method} {target} HTTP/1.1\r\n{Head}{authorization}{(authorization.Length > 0 ? "\r\n" : string.Empty)}{extraFields}"
        + $"Content-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n{body}";

    private static async Task<byte[]> SendAsync(OciRegistryProtocolServer server, OciRegistryServerHarness harness, string request)
    {
        var connection = new InMemoryConnection([Encoding.Latin1.GetBytes(request)]);
        await server.ServeAsync(connection, harness.Context());

        return connection.WrittenBytes;
    }

    // Fetches the bearer token the registry issues to the test account for the "app" repository, from the same server.
    private static async Task<string> BearerAsync(OciRegistryProtocolServer server, OciRegistryServerHarness harness)
    {
        var answer = Encoding.UTF8.GetString(await SendAsync(
            server,
            harness,
            Request("GET", "/token?service=surl&scope=repository%3Aapp%3A*", UnitTestAuthenticationPolicy.BasicAuthorization)));
        StringAssert.StartsWith(answer, "HTTP/1.1 200 OK\r\n");

        return "Authorization: Bearer " + OciRegistryServerHarness.TokenIn(Encoding.UTF8.GetBytes(answer));
    }

    // A fault the server does not answer leaves it as an exception, which the listener logs for the operator and
    // answers with a closed connection; the bytes already sent are what the peer learns.
    private static async Task<byte[]> SendOnFailingStoreAsync(OciRegistryProtocolServer server, OciRegistryServerHarness harness, string request)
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

    private static OciRegistryServerHarness HarnessWithRepository()
    {
        var harness = OciRegistryServerHarness.AllowingUploads();
        harness.CreateRepository("app");
        harness.WriteBlob("app", "hello world");

        return harness;
    }

    private static OciRegistryProtocolServer ServerOnFailingStore(OciRegistryServerHarness harness, bool failsEverywhere)
    {
        var failing = new UnitTestPlantedFailureContentFileSystem(harness.FileSystem, failsEverywhere);
        var store = new ContentStore(InMemoryContentFileSystem.RootPath, failing, new ContentExposureOptions { AllowUploads = true }, [], []);

        return new OciRegistryProtocolServer(store, harness.Policy, harness.TimeProvider);
    }

    private static void AssertNoPlantedValue(byte[] sent, string because) =>
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(sent), $"{because}: a planted value reached the peer: {Encoding.UTF8.GetString(sent)}");

    [TestMethod]
    [DataRow("/v2/", "", DisplayName = "no credentials")]
    [DataRow("/v2/", "Authorization: Bearer not-a-token", DisplayName = "a bearer token the registry never issued")]
    [DataRow("/token?service=surl&scope=repository%3Aapp%3A*", "Authorization: Basic cGxhbnRlZC1wZWVyLXVzZXI6d3Jvbmc=", DisplayName = "a wrong password at the token endpoint")]
    [DataRow("/token?service=surl&scope=repository%3Aapp%3A*", "", DisplayName = "no credentials at the token endpoint")]
    public async Task ServeAsync_RefusedLogin_SendsNoPlantedValue(string target, string authorization)
    {
        var harness = HarnessWithRepository();

        var sent = await SendAsync(harness.Server, harness, Request("GET", target, authorization));

        AssertNoPlantedValue(sent, "a refused login");
        StringAssert.StartsWith(Encoding.UTF8.GetString(sent), "HTTP/1.1 401 ");
    }

    [TestMethod]
    [DataRow("/v2/app/blobs/sha256:0000000000000000000000000000000000000000000000000000000000000000", DisplayName = "a missing blob")]
    [DataRow("/v2/app/manifests/missing", DisplayName = "a missing manifest")]
    [DataRow("/v2/nowhere/manifests/latest", DisplayName = "a missing repository")]
    [DataRow("/v2/nowhere/tags/list", DisplayName = "the tags of a missing repository")]
    public async Task ServeAsync_MissingBlobManifestOrRepository_SendsNoPlantedValue(string target)
    {
        var harness = HarnessWithRepository();
        var bearer = await BearerAsync(harness.Server, harness);

        var sent = await SendAsync(harness.Server, harness, Request("GET", target, bearer));

        AssertNoPlantedValue(sent, "a missing object");
        StringAssert.StartsWith(Encoding.UTF8.GetString(sent), "HTTP/1.1 4");
    }

    [TestMethod]
    [DataRow(false, "GET", "/v2/app/tags/list", DisplayName = "the tag list on a failing store")]
    [DataRow(false, "GET", "/v2/_catalog", DisplayName = "the catalog on a failing store")]
    [DataRow(false, "POST", "/v2/app/blobs/uploads/", DisplayName = "an upload start on a failing store")]
    [DataRow(false, "GET", "/v2/app/manifests/latest", DisplayName = "a manifest on a failing store")]
    [DataRow(true, "GET", "/v2/app/tags/list", DisplayName = "the tag list when every lookup fails")]
    [DataRow(true, "GET", "/v2/_catalog", DisplayName = "the catalog when every lookup fails")]
    [DataRow(true, "POST", "/v2/app/blobs/uploads/", DisplayName = "an upload start when every lookup fails")]
    [DataRow(true, "GET", "/v2/app/manifests/latest", DisplayName = "a manifest when every lookup fails")]
    public async Task ServeAsync_FailingStoreCarryingPlantedValues_SendsNoPlantedValue(bool failsEverywhere, string method, string target)
    {
        var harness = HarnessWithRepository();
        var server = ServerOnFailingStore(harness, failsEverywhere);
        var bearer = await BearerAsync(server, harness);

        var sent = await SendOnFailingStoreAsync(server, harness, Request(method, target, bearer));

        AssertNoPlantedValue(sent, "a failing store");
    }

    [TestMethod]
    public async Task ServeAsync_BlobDownloadOnAnUnreadableFile_SendsNoPlantedValue()
    {
        var harness = HarnessWithRepository();
        var digest = harness.WriteBlob("app", "another blob");
        var server = ServerOnFailingStore(harness, failsEverywhere: false);
        var bearer = await BearerAsync(server, harness);

        var sent = await SendOnFailingStoreAsync(server, harness, Request("GET", "/v2/app/blobs/" + digest, bearer));

        AssertNoPlantedValue(sent, "a failing store");
    }

    [TestMethod]
    public async Task ServeAsync_UploadAnnouncedPastTheLimit_SendsNoPlantedValue()
    {
        var harness = HarnessWithRepository();
        harness.Limits = OciRegistryServerHarness.LimitsWithMaxUpload(4);
        var bearer = await BearerAsync(harness.Server, harness);
        var started = Encoding.UTF8.GetString(await SendAsync(harness.Server, harness, Request("POST", "/v2/app/blobs/uploads/", bearer)));
        var location = started.Split("\r\nLocation: ")[1].Split("\r\n")[0];

        var sent = await SendAsync(harness.Server, harness, $"PATCH {location} HTTP/1.1\r\n{Head}{bearer}\r\nTransfer-Encoding: chunked\r\nConnection: close\r\n\r\nb\r\nhello world\r\n0\r\n\r\n");

        AssertNoPlantedValue(sent, "a limit refusal");
        StringAssert.StartsWith(Encoding.UTF8.GetString(sent), "HTTP/1.1 4");
    }

    [TestMethod]
    public async Task ServeAsync_HeadPastTheLimit_SendsNoPlantedValue()
    {
        var harness = HarnessWithRepository();
        var bearer = await BearerAsync(harness.Server, harness);
        harness.Limits = ExchangeLimits.Default with { MaxRequestHeadBytes = 100 };

        var sent = await SendAsync(harness.Server, harness, Request("GET", "/v2/app/tags/list", bearer, "X-Padding: " + new string('p', 100) + "\r\n"));

        AssertNoPlantedValue(sent, "a limit refusal");
        StringAssert.StartsWith(Encoding.UTF8.GetString(sent), "HTTP/1.1 4");
    }
}
