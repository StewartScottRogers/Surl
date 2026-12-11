using Surl.Cli;
using Surl.Content;
using Surl.MailStore;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// <c>MailStoreRegistration.LoadAsync</c> refuses a mail route the store cannot hold. The routes come from the command
/// line through <see cref="MailboxComposition"/>, which is why this one load test stays beside the composition
/// (ADR-0200 decision 2, BL-2507); the loads that need no command line are in <c>MailStoreLoadTests</c> in Composition.Stores.UnitTests.
/// </summary>
[TestClass]
public sealed class MailStoreLoadRouteTests
{
    private const string Url = "imap://127.0.0.1:0/";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task LoadAsync_ARouteTheStoreRefuses_ThrowsMailRouteException()
    {
        var commandLine = MailboxCompositionTests.WithMail(
            StartTestSeams.Parse(Url), ["example.com"], [new ConfiguredMailbox("ann@example.com", "a", null)]) with
        {
            MailCatchAlls = [new ConfiguredMailCatchAll("example.com", "x@elsewhere.example")],
        };
        var domains = MailboxComposition.Compose(commandLine, _ => throw new FileNotFoundException(), [], ["gopher"]).Composition!.MailDomains;
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var context = new StoreLoadContext(
            new ForwardingStoreFolder(ContentFileSystemStoreFolder.ForStore(fileSystem, InMemoryContentFileSystem.RootPath, "mail", true)),
            new ForwardingStoreFolder(ContentFileSystemStoreFolder.ForStateRoot(fileSystem, InMemoryContentFileSystem.RootPath, true)));

        var exception = await Assert.ThrowsExactlyAsync<MailRouteException>(
            () => MailStoreRegistration.LoadAsync(
                context,
                new MailStoreSettings(commandLine.AllowAnonymous, commandLine.Limits.MaxUploadBytes, commandLine.DeliveredTo),
                ["ann"],
                TimeProvider.System,
                DiscardingSurlEventPublisher.Instance,
                EmptyFaultPlan.Instance,
                TestContext.CancellationToken,
                domains));

        StringAssert.StartsWith(MailboxComposition.DescribeRouteFailure(exception), "(2) ");
    }
}
