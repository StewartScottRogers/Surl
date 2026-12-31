using Surl.Content;
using Surl.Protocol.Abstractions;
using Surl.WebDav;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>A <c>PUT</c> through a peer-made link is judged against the locks of the link's target (ADR-0242 decision 8).</summary>
public sealed partial class HttpRequestAnswererTests
{
    [TestMethod]
    public async Task AnswerAsync_PutThroughALinkToALockedFile_Is423WithoutTheTokenAnd204WithIt()
    {
        var fileSystem = new InMemoryContentFileSystem(new FixedTimeProvider(Now));
        WriteStored(fileSystem, LockedFileName, "original");
        var store = new ContentStore(UploadRoot, fileSystem, new ContentExposureOptions { AllowUploads = true, AllowPeerLinks = true });
        Assert.AreEqual(ContentLinkResult.Created, store.CreateLinkForTheTest("/link.bin", "/" + LockedFileName));
        var state = new WebDavState(new FixedTimeProvider(Now));
        var answerer = new HttpRequestAnswerer(
            Context(new RecordingExchangeLog(), new FixedTimeProvider(Now), TestContext.CancellationToken),
            store,
            new AnonymousAuthenticationPolicy().StartHttpConnection(null),
            webDav: new PropfindAnswerer(store),
            webDavState: state);
        var token = GrantLock(state, "/" + LockedFileName, deep: false);

        var refused = await PutLockedAsync(answerer, "/link.bin", null);
        CollectionAssert.AreEqual(OriginalLockedBytes, ReadStored(fileSystem, LockedFileName));
        var stored = await PutLockedAsync(answerer, "/link.bin", $"(<{token}>)");

        Assert.AreEqual(423, refused.Status.Code);
        Assert.AreEqual(204, stored.Status.Code);
        CollectionAssert.AreEqual(RecordedUpload, ReadStored(fileSystem, LockedFileName));
    }
}
