using Surl.Cli;
using Surl.Core;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// ADR-0218 decisions 3 and 5: how a refused bind of a Hyper-V socket or a vsock is worded and ended.
/// </summary>
[TestClass]
public sealed class VmSocketBindFailureTests
{
    private static readonly VmSocketAddress HyperV = VmSocketAddress.ForHyperV(
        VmSocketAddress.ParentVmId, new Guid("11111111-2222-3333-4444-555555555555"));

    private static readonly VmSocketAddress Vsock = VmSocketAddress.ForVsock(VmSocketAddress.HostCid, 5000);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(true, ListenerBindFailure.VmSocketUnsupported, "(45) Hyper-V sockets exist only on Windows")]
    [DataRow(false, ListenerBindFailure.VmSocketUnsupported, "(45) vsock sockets exist only on Linux")]
    [DataRow(true, ListenerBindFailure.VmSocketFamilyUnavailable,
        "(45) The Hyper-V address family is not available on this machine; enable the Hyper-V feature")]
    [DataRow(false, ListenerBindFailure.VmSocketFamilyUnavailable,
        "(45) The vsock address family is not available on this machine; load the vsock modules")]
    public void FormatBindFailure_VmSocketRefusedBeforeOrWhileBinding_SaysWhy(bool hyperV, ListenerBindFailure failure, string expected)
    {
        var bindFailure = BindFailureFor(hyperV, failure, null);

        Assert.AreEqual(expected, SurlServerComposition.FormatBindFailure(bindFailure));
    }

    [TestMethod]
    public void FormatBindFailure_HyperVServiceNotRegistered_NamesTheEndpointTheSystemMessageAndTheRegistration()
    {
        var bindFailure = BindFailureFor(true, ListenerBindFailure.VmSocketServiceNotRegistered, new InvalidOperationException("access denied"));

        Assert.AreEqual(
            "(45) Could not bind hyperv:parent:11111111-2222-3333-4444-555555555555: access denied"
            + "; register the service GUID under GuestCommunicationServices first (see --aihelp listen-urls)",
            SurlServerComposition.FormatBindFailure(bindFailure));
    }

    [TestMethod]
    public void FormatBindFailure_ServiceNotRegisteredWithNoSystemMessage_SaysTheSystemRefused()
    {
        var bindFailure = BindFailureFor(true, ListenerBindFailure.VmSocketServiceNotRegistered, null);

        Assert.AreEqual(
            "(45) Could not bind hyperv:parent:11111111-2222-3333-4444-555555555555: the system refused the bind"
            + "; register the service GUID under GuestCommunicationServices first (see --aihelp listen-urls)",
            SurlServerComposition.FormatBindFailure(bindFailure));
    }

    [TestMethod]
    public void FormatBindFailure_VmSocketPermissionDenied_KeepsTheUsualMessage()
    {
        var bindFailure = BindFailureFor(false, ListenerBindFailure.PermissionDenied, null);

        Assert.AreEqual(
            "(45) Could not bind http://localhost:80/: Permission denied",
            SurlServerComposition.FormatBindFailure(bindFailure));
    }

    [TestMethod]
    [DataRow(true, ListenerBindFailure.VmSocketUnsupported)]
    [DataRow(false, ListenerBindFailure.VmSocketUnsupported)]
    [DataRow(true, ListenerBindFailure.VmSocketFamilyUnavailable)]
    [DataRow(false, ListenerBindFailure.VmSocketFamilyUnavailable)]
    [DataRow(true, ListenerBindFailure.VmSocketServiceNotRegistered)]
    public async Task ServeAsync_AVmSocketListenerCannotBind_EndsWith45AndTheFormattedMessage(bool hyperV, ListenerBindFailure failure)
    {
        var bindFailure = BindFailureFor(hyperV, failure, null);
        var seams = new StartTestSeams(new FakeListenerFactory { BindFailure = bindFailure });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("http://127.0.0.1:80"), seams.Seams, TestContext.CancellationToken);
        await using var serving = start.Serving!;
        using var log = new StringWriter();

        var outcome = await serving.ServeAsync(StartTestSeams.Outputs(log), TestContext.CancellationToken);

        Assert.AreEqual(SurlExitCode.BindFailed, outcome.ExitCode);
        Assert.AreEqual(SurlExitCode.BindFailed, outcome.Failure!.ExitCode);
        CollectionAssert.AreEqual(new[] { SurlServerComposition.FormatBindFailure(bindFailure) }, outcome.Failure.Lines.ToArray());
    }

    private static ListenerBindException BindFailureFor(bool hyperV, ListenerBindFailure failure, Exception? inner) =>
        new(new ListenUrl("http", "localhost", 80) { VmSocket = hyperV ? HyperV : Vsock }, null, failure, inner);
}
