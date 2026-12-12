using System.Text;
using Surl.Cli;
using Surl.Core;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// <c>--resumable-uploads</c> and <c>--resumable-upload-lifetime</c> as <c>surl</c> composes them (ADR-0221 decision 2, BL-2726): one book
/// shared by the HTTP servers and the <c>uploads</c> store, and nothing at all without the option. Over <see cref="FakeListenerFactory"/> with no network.
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    private const string ResumableUploadsOptionsRequest = "OPTIONS /f.bin HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n";

    private async Task<(string Reply, bool HoldsUploadsStore)> ResumableUploadsExchangeAsync(params string[] options)
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(ResumableUploadsOptionsRequest));
        var seams = new StartTestSeams(new FakeListenerFactory
        {
            ConnectionsByScheme = new Dictionary<string, Task<FakeConnection>> { ["http"] = Task.FromResult(connection) },
        });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "--allow-anonymous", "http://127.0.0.1:0/"]), seams.Seams, TestContext.CancellationToken);
        Assert.IsNull(start.Failure, start.Failure?.Lines[0]);
        await using var serving = start.Serving!;
        var holdsStore = serving.Stores.DescribeStores().Any(description => description.Store.Text == "uploads");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        await connection.Disposed.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;

        return (Encoding.ASCII.GetString(connection.WrittenBytes), holdsStore);
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithResumableUploads_AnswersTusOptionsAndHoldsTheUploadsStore()
    {
        var (reply, holdsStore) = await ResumableUploadsExchangeAsync("--allow-uploads", "--resumable-uploads");

        StringAssert.Contains(reply, "Tus-Version");
        Assert.IsTrue(holdsStore);
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithAResumableUploadLifetime_ReportsThatLifetime()
    {
        var (reply, _) = await ResumableUploadsExchangeAsync("--allow-uploads", "--resumable-uploads", "--resumable-upload-lifetime", "90");

        StringAssert.Contains(reply, "90");
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithUploadsButNotResumableUploads_IsAsBefore()
    {
        var (reply, holdsStore) = await ResumableUploadsExchangeAsync("--allow-uploads");

        Assert.DoesNotContain("Tus-Version", reply);
        Assert.IsFalse(holdsStore);
    }
}
