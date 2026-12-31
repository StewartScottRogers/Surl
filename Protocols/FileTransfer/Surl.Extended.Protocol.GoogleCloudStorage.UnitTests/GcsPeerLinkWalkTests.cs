using System.Text.RegularExpressions;
using Surl.Content;

namespace Surl.Extended.Protocol.GoogleCloudStorage;

/// <summary>List Objects never enters a folder reached through a peer-made link (ADR-0242 decision 5).</summary>
[TestClass]
public sealed class GcsPeerLinkWalkTests
{
    [TestMethod]
    public async Task ServeAsync_BucketWithALinkToItsOwnParent_ListsNothingThroughIt()
    {
        var harness = new GcsServerHarness(exposure: GcsServerHarness.Writable with { AllowPeerLinks = true });
        harness.CreateFolder("photos");
        harness.CreateFolder("photos/d");
        harness.WriteFile("photos/d/a.txt", "a");
        Assert.AreEqual(ContentLinkResult.Created, harness.Store.CreateLinkForTheTest("/photos/d/up", "/photos/d"));

        var response = await harness.SendWithBearerAsync("GET", "/photos");

        CollectionAssert.AreEqual(
            new[] { "d/a.txt" },
            Regex.Matches(response, "<Key>([^<]*)</Key>").Select(match => match.Groups[1].Value).ToArray());
    }
}
