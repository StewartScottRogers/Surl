using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The <c>--seed</c> items are applied in order after the stores are composed and before any listener binds, and a
/// refused one ends the start with exit 2 (ADR-0200 decision 5, BL-2489).
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    private const string AliceDelivery = "mail:deliver;recipient=alice@example.com;message=Subject: hi";

    private async Task<SurlServerStart> StartWithSeedsAsync(params string[] seeds)
    {
        var options = seeds.SelectMany(seed => new[] { "--seed", seed });
        return await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "-u", "alice:secret", "http://127.0.0.1:0/"]),
            new StartTestSeams().Seams with { ContentWithoutDataDirectory = new InMemoryContentFileSystem(TimeProvider.System) },
            TestContext.CancellationToken);
    }

    private async Task AssertRefusedAsync(string reason, params string[] seeds)
    {
        var start = await StartWithSeedsAsync(seeds);

        Assert.IsNull(start.Serving);
        Assert.AreEqual(SurlExitCode.FailedInit, start.Failure!.ExitCode);
        CollectionAssert.AreEqual(new[] { reason }, start.Failure.Lines.ToArray());
    }

    [TestMethod]
    public async Task ComposeAsync_TwoSeeds_AreHeldInOrderBeforeAnyListenerBinds()
    {
        var start = await StartWithSeedsAsync(AliceDelivery, "content:put_file;request_path=/a.txt;contents=first", "content:put_file;request_path=/a.txt;contents=second");
        await using var serving = start.Serving!;

        var file = await serving.Stores.ReadFileAsync("/a.txt", TestContext.CancellationToken);
        Assert.AreEqual(1, serving.Stores.ListMessages("alice", "inbox").Value!.Messages.Count);
        Assert.AreEqual("second", System.Text.Encoding.ASCII.GetString(file.Value!.Bytes.Span));
        Assert.AreEqual(3, serving.Events.LastSequence);
    }

    [TestMethod]
    public async Task ComposeAsync_AWholeInstanceReset_DropsEverySeedThatAskedNotToBeKept()
    {
        var start = await StartWithSeedsAsync(AliceDelivery, "content:put_file;request_path=/a.txt;contents=x");
        await using var serving = start.Serving!;

        await serving.Stores.ResetAsync(TestContext.CancellationToken);

        Assert.IsFalse((await serving.Stores.ReadFileAsync("/a.txt", TestContext.CancellationToken)).IsFound);
        Assert.IsEmpty(serving.Stores.ListMessages("alice", "inbox").Value!.Messages);
    }

    [TestMethod]
    public async Task ComposeAsync_AnUnknownMailRecipient_EndsTheStartAndBindsNothing() =>
        await AssertRefusedAsync(
            "--seed mail:deliver: the store answered recipient 'no_such_account'",
            "mail:deliver;recipient=bob@example.com;message=x");

    [TestMethod]
    public async Task ComposeAsync_AFileTheContentStoreWillNotWrite_EndsTheStart() =>
        await AssertRefusedAsync(
            "--seed content:put_file: the store answered outcome 'not_permitted'",
            "content:put_file;request_path=/.surl/x;contents=x");

    [TestMethod]
    public async Task ComposeAsync_AnUnknownStore_IsRefused() =>
        await AssertRefusedAsync(
            "--seed nothing:put: no store named 'nothing' is held by this instance",
            "nothing:put");

    [TestMethod]
    public async Task ComposeAsync_AStoreNotHeld_IsRefused() =>
        await AssertRefusedAsync(
            "--seed keyspace:set_key: no store named 'keyspace' is held by this instance",
            "keyspace:set_key");

    [TestMethod]
    [DataRow("accounts:add_account;user_name=bob;password=", "A password may not be empty.")]
    [DataRow("accounts:add_account;user_name=b:ob;password=pw", "A user name may not hold ':'.")]
    [DataRow("accounts:set_password;user_name=alice;password=", "A password may not be empty.")]
    public async Task ComposeAsync_AnAccountSeedWithAnEmptyPasswordOrAColonInTheName_IsRefused(string seed, string reason)
    {
        var operation = seed[..seed.IndexOf(';')];
        await AssertRefusedAsync($"--seed {operation}: {reason}", seed);
    }

    [TestMethod]
    [DataRow("proxy_accounts:add_account;user_name=carl;password=", "A password may not be empty.")]
    [DataRow("proxy_accounts:add_account;user_name=c:arl;password=pw", "A user name may not hold ':'.")]
    [DataRow("proxy_accounts:set_password;user_name=bob;password=", "A password may not be empty.")]
    [DataRow("tls_srp_accounts:add_account;user_name=carol;password=", "A password may not be empty.")]
    [DataRow("tls_srp_accounts:add_account;user_name=ca:rol;password=pw", "A user name may not hold ':'.")]
    [DataRow("tls_srp_accounts:set_password;user_name=jsmith;password=", "A password may not be empty.")]
    public async Task ComposeAsync_AProxyOrTlsSrpAccountSeedWithAnEmptyPasswordOrAColonInTheName_IsRefused(string seed, string reason)
    {
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse(["--seed", seed, "-u", "alice:secret", "-U", "bob:pw", "--tlsuser", "jsmith", "--tlspassword", "abc", "https://127.0.0.1:0/"]),
            new StartTestSeams().Seams with { ContentWithoutDataDirectory = new InMemoryContentFileSystem(TimeProvider.System) },
            TestContext.CancellationToken);

        Assert.IsNull(start.Serving);
        Assert.AreEqual(SurlExitCode.FailedInit, start.Failure!.ExitCode);
        CollectionAssert.AreEqual(new[] { $"--seed {seed[..seed.IndexOf(';')]}: {reason}" }, start.Failure.Lines.ToArray());
    }

    [TestMethod]
    public async Task ComposeAsync_AnUnknownOperation_IsRefused() =>
        await AssertRefusedAsync(
            "--seed content:nothing: the store 'content' has no operation 'nothing'",
            "content:nothing");

    [TestMethod]
    public async Task ComposeAsync_AReadOperation_IsRefusedAsNotASeed() =>
        await AssertRefusedAsync(
            "--seed content:read_file: the operation 'read_file' of the store 'content' is a read, not a seed",
            "content:read_file;request_path=/a.txt");

    [TestMethod]
    public async Task ComposeAsync_AnUnknownArgumentAndARepeatedOne_AreRefused()
    {
        await AssertRefusedAsync(
            "--seed content:create_folder: unknown argument 'x'",
            "content:create_folder;request_path=/d;x=1");
        await AssertRefusedAsync(
            "--seed content:create_folder: argument 'request_path' is given twice",
            "content:create_folder;request_path=/d;request_path=/e");
    }
}
