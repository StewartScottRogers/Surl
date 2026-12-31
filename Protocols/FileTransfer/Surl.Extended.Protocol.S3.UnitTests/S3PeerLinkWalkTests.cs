using System.Text.RegularExpressions;
using Surl.Content;

namespace Surl.Extended.Protocol.S3;

/// <summary>ListObjectsV2 never enters a folder reached through a peer-made link (ADR-0242 decision 5).</summary>
[TestClass]
public sealed class S3PeerLinkWalkTests
{
    [TestMethod]
    public async Task ServeAsync_BucketWithALinkToItsOwnParent_ListsNothingThroughIt()
    {
        var harness = new S3ServerHarness(exposure: S3ServerHarness.Writable with { AllowPeerLinks = true });
        harness.CreateFolder("bucket");
        harness.CreateFolder("bucket/d");
        harness.WriteFile("bucket/d/a.txt", "a");
        Assert.AreEqual(ContentLinkResult.Created, harness.Store.CreateLinkForTheTest("/bucket/d/up", "/bucket/d"));

        var response = await harness.SendAsync("GET", "/bucket?list-type=2");

        CollectionAssert.AreEqual(
            new[] { "d/a.txt" },
            Regex.Matches(response, "<Key>([^<]*)</Key>").Select(match => match.Groups[1].Value).ToArray());
    }
}
