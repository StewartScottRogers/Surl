using Surl.Content;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>
/// The IETF resumable-upload draft at interop version 6 over HTTP/3 (BL-2888): the answerer is the one HTTP/1.1 and
/// HTTP/2 use, so these prove the 104 interim response and the PATCH bodies cross the HTTP/3 stream writer (ADR-0201).
/// </summary>
public sealed partial class Http3ConnectionServerTests
{
    private static readonly byte[] TenBytes = Ascii("0123456789");

    private Http3TestClient StartDraftUploadClient()
    {
        var client = new Http3TestClient();
        var context = Context(client.Log, client.Time, Token);
        var fileSystem = new UnitTestReadOnlyMarkingContentFileSystem(new InMemoryContentFileSystem(new FixedTimeProvider(Now)));
        var store = new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, ContentExposureOptions.ServeEverythingInsideTheRoot with { AllowUploads = true });
        client.Handler = new HttpRequestAnswerer(
            context,
            store,
            new AnonymousAuthenticationPolicy().StartHttpConnection(null),
            resumableUploads: new ResumableUploads(ResumableUploads.DefaultLifetime, ResumableUploads.MaxStagedBytes));
        return client;
    }

    private async Task<string> CreateDraftUploadAsync(Http3TestClient client)
    {
        client.Send(0, client.Request("PUT", "/new.bin", ("upload-complete", "?0"), ("upload-draft-interop-version", "6")), fin: true);
        await client.UntilAsync(() => client.HasEnded(0), Token);
        return client.Response(0).RegularFields.Single(field => field.StartsWith("location: ", StringComparison.Ordinal))["location: ".Length..];
    }

    private async Task<Http3TestResponse> PatchDraftUploadAsync(Http3TestClient client, ulong stream, string location, string offset, string complete, byte[] bytes)
    {
        client.Send(
            stream,
            [
                .. client.Request("PATCH", location, ("content-type", "application/partial-upload"), ("upload-offset", offset), ("upload-complete", complete), ("content-length", bytes.Length.ToString(System.Globalization.CultureInfo.InvariantCulture))),
                .. Http3TestClient.Frame(Http3FrameType.Data, bytes),
            ],
            fin: true);
        await client.UntilAsync(() => client.HasEnded(stream), Token);
        return client.Response(stream);
    }

    [TestMethod]
    public async Task ServeAsync_DraftCreationNamingInteropVersion6_SendsThe104BeforeThe201()
    {
        using var client = StartDraftUploadClient();
        await client.StartAsync(Token);

        client.Send(0, client.Request("PUT", "/new.bin", ("upload-complete", "?0"), ("upload-draft-interop-version", "6")), fin: true);
        await client.UntilAsync(() => client.HasEnded(0), Token);

        var response = client.Response(0);
        Assert.AreEqual<ulong?>(null, client.ResetCode(0), string.Join(" | ", client.Log.Notes.ToArray()));
        Assert.HasCount(2, response.FieldSections);
        Assert.AreEqual("104", response.FieldSections[0][0].Value);
        Assert.IsTrue(response.FieldSections[0].Any(field => field.Name == "location"));
        Assert.IsTrue(response.FieldSections[0].Any(field => field.Name == "upload-draft-interop-version" && field.Value == "6"));
        Assert.AreEqual("201", response.Status);
        CollectionAssert.Contains(response.RegularFields, "upload-offset: 0");
        CollectionAssert.Contains(response.RegularFields, "upload-complete: ?0");
    }

    [TestMethod]
    public async Task ServeAsync_DraftUploadResumedByAppend_AnswersTheNewOffsetAndStoresTheFileOnCompletion()
    {
        using var client = StartDraftUploadClient();
        await client.StartAsync(Token);
        var location = await CreateDraftUploadAsync(client);

        var first = await PatchDraftUploadAsync(client, 4, location, "0", "?0", TenBytes[..4]);
        var second = await PatchDraftUploadAsync(client, 8, location, "4", "?1", TenBytes[4..]);
        client.Send(12, client.Request("GET", "/new.bin"), fin: true);
        await client.UntilAsync(() => client.HasEnded(12), Token);

        Assert.AreEqual("201", first.Status);
        CollectionAssert.Contains(first.RegularFields, "upload-offset: 4");
        Assert.AreEqual("201", second.Status);
        CollectionAssert.Contains(second.RegularFields, "upload-offset: 10");
        CollectionAssert.Contains(second.RegularFields, "upload-complete: ?1");
        Assert.AreEqual("200", client.Response(12).Status);
        Assert.AreEqual("0123456789", client.Response(12).BodyText);
        Assert.IsNull(client.CloseCode);
    }

    [TestMethod]
    public async Task ServeAsync_DraftPatchAtTheWrongOffset_Answers409WithTheRealOffset()
    {
        using var client = StartDraftUploadClient();
        await client.StartAsync(Token);
        var location = await CreateDraftUploadAsync(client);
        await PatchDraftUploadAsync(client, 4, location, "0", "?0", TenBytes[..4]);

        var wrong = await PatchDraftUploadAsync(client, 8, location, "2", "?0", TenBytes[2..4]);

        Assert.AreEqual("409", wrong.Status);
        CollectionAssert.Contains(wrong.RegularFields, "upload-offset: 4");
        CollectionAssert.Contains(wrong.RegularFields, "content-type: application/problem+json");
        StringAssert.Contains(wrong.BodyText, "mismatching-upload-offset");
    }
}
