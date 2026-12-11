using System.Text;
using Surl.Content;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.S3;

/// <summary>
/// NFR-019 (ADR-0207 layer 2) for the S3 server: behind a refused login, a missing object, a file system that
/// fails with an exception carrying <see cref="PlantedPeerSecrets"/>, and every limit refusal, no byte sent to
/// the peer holds a planted path, user name, exception message or version string. S3 sends no version
/// number at all.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const string Head = "Host: s3.test\r\n";

    private const string SignedAuthorization = "AWS4-HMAC-SHA256 Credential=AKIAIOSFODNN7EXAMPLE/20130524/us-east-1/s3/aws4_request,SignedHeaders=host,Signature=00";

    private static async Task<byte[]> SendAsync(S3ProtocolServer server, S3ServerHarness harness, string request, ExchangeLimits? limits = null)
    {
        var connection = new InMemoryConnection([Encoding.Latin1.GetBytes(request)]);
        await server.ServeAsync(connection, harness.Context(limits));

        return connection.WrittenBytes;
    }

    // A fault the server does not answer leaves it as an exception, which the listener logs for the operator and
    // answers with a closed connection; the bytes already sent are what the peer learns.
    private static async Task<byte[]> SendOnFailingStoreAsync(S3ProtocolServer server, S3ServerHarness harness, string request)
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

    private static S3ServerHarness HarnessWithObject(UnitTestUnsignedRequests unsignedRequests = UnitTestUnsignedRequests.LoggedIn, ContentExposureOptions? exposure = null)
    {
        var harness = new S3ServerHarness(exposure: exposure ?? S3ServerHarness.Writable, policy: new UnitTestS3AuthenticationPolicy(unsignedRequests));
        harness.CreateFolder("bucket");
        harness.WriteFile("bucket/a.txt", "hello world");

        return harness;
    }

    private static S3ProtocolServer ServerOnFailingStore(S3ServerHarness harness, bool failsEverywhere)
    {
        var failing = new UnitTestPlantedFailureContentFileSystem(harness.FileSystem, failsEverywhere);
        var store = new ContentStore(S3ServerHarness.Root, failing, S3ServerHarness.Writable, [], []);

        return new S3ProtocolServer(store, harness.Index, harness.Policy, harness.TimeProvider);
    }

    private static void AssertNoPlantedValue(byte[] sent, string because)
    {
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(sent), $"{because}: a planted value reached the peer: {Encoding.UTF8.GetString(sent)}");
    }

    [TestMethod]
    [DataRow("GET /bucket/a.txt HTTP/1.1\r\n" + Head + "Connection: close\r\n\r\n", DisplayName = "GetObject")]
    [DataRow("GET /bucket/a.txt HTTP/1.1\r\n" + Head + "Authorization: " + SignedAuthorization + "\r\nConnection: close\r\n\r\n", DisplayName = "a signed GetObject")]
    public async Task ServeAsync_RefusedLogin_SendsNoPlantedValue(string request)
    {
        var harness = HarnessWithObject(UnitTestUnsignedRequests.Refused);
        harness.Policy.Refusals[SignedAuthorization] = HttpAuthenticationRefusal.BadSignature;

        var sent = await SendAsync(harness.Server, harness, request);

        AssertNoPlantedValue(sent, "a refused login");
        StringAssert.StartsWith(Encoding.UTF8.GetString(sent), "HTTP/1.1 403 ");
    }

    [TestMethod]
    [DataRow("GET /bucket/missing.txt HTTP/1.1\r\n" + Head + "Connection: close\r\n\r\n", DisplayName = "GetObject")]
    [DataRow("HEAD /bucket/missing.txt HTTP/1.1\r\n" + Head + "Connection: close\r\n\r\n", DisplayName = "HeadObject")]
    [DataRow("GET /nobucket/a.txt HTTP/1.1\r\n" + Head + "Connection: close\r\n\r\n", DisplayName = "a missing bucket")]
    [DataRow("DELETE /bucket/missing.txt HTTP/1.1\r\n" + Head + "Connection: close\r\n\r\n", DisplayName = "DeleteObject")]
    [DataRow("GET /bucket?list-type=2&prefix=missing/ HTTP/1.1\r\n" + Head + "Connection: close\r\n\r\n", DisplayName = "ListObjectsV2")]
    public async Task ServeAsync_MissingObject_SendsNoPlantedValue(string request)
    {
        var harness = HarnessWithObject();

        var sent = await SendAsync(harness.Server, harness, request);

        AssertNoPlantedValue(sent, "a missing object");
    }

    [TestMethod]
    [DataRow(false, "GET /bucket/a.txt HTTP/1.1\r\n" + Head + "Connection: close\r\n\r\n", DisplayName = "GetObject on an unreadable file")]
    [DataRow(false, "HEAD /bucket/a.txt HTTP/1.1\r\n" + Head + "Connection: close\r\n\r\n", DisplayName = "HeadObject on an unreadable file")]
    [DataRow(false, "PUT /bucket/b.txt HTTP/1.1\r\n" + Head + "Content-Length: 5\r\nConnection: close\r\n\r\nhello", DisplayName = "PutObject on a failing store")]
    [DataRow(false, "DELETE /bucket/a.txt HTTP/1.1\r\n" + Head + "Connection: close\r\n\r\n", DisplayName = "DeleteObject on a failing store")]
    [DataRow(false, "GET /bucket?list-type=2 HTTP/1.1\r\n" + Head + "Connection: close\r\n\r\n", DisplayName = "ListObjectsV2 on a failing store")]
    [DataRow(false, "GET / HTTP/1.1\r\n" + Head + "Connection: close\r\n\r\n", DisplayName = "ListBuckets on a failing store")]
    [DataRow(true, "GET /bucket/a.txt HTTP/1.1\r\n" + Head + "Connection: close\r\n\r\n", DisplayName = "GetObject when every lookup fails")]
    [DataRow(true, "PUT /bucket/b.txt HTTP/1.1\r\n" + Head + "Content-Length: 5\r\nConnection: close\r\n\r\nhello", DisplayName = "PutObject when every lookup fails")]
    [DataRow(true, "GET /bucket?list-type=2 HTTP/1.1\r\n" + Head + "Connection: close\r\n\r\n", DisplayName = "ListObjectsV2 when every lookup fails")]
    public async Task ServeAsync_FailingStoreCarryingPlantedValues_SendsNoPlantedValue(bool failsEverywhere, string request)
    {
        var harness = HarnessWithObject();
        var server = ServerOnFailingStore(harness, failsEverywhere);

        var sent = await SendOnFailingStoreAsync(server, harness, request);

        AssertNoPlantedValue(sent, "a failing store");
    }

    [TestMethod]
    [DataRow("PUT /bucket/b.txt HTTP/1.1\r\n" + Head + "Content-Length: 11\r\n\r\nhello world", DisplayName = "PutObject announced past the limit")]
    [DataRow("GET /bucket/a.txt HTTP/1.1\r\n" + Head + "X-Padding: ppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppp\r\n\r\n", DisplayName = "a head past the limit")]
    public async Task ServeAsync_LimitRefusal_SendsNoPlantedValue(string request)
    {
        var harness = HarnessWithObject(exposure: S3ServerHarness.Writable with { MaxUploadBytes = 10 });
        var limits = ExchangeLimits.Default with { MaxRequestHeadBytes = 100 };

        var sent = await SendAsync(harness.Server, harness, request, limits);

        AssertNoPlantedValue(sent, "a limit refusal");
    }
}
