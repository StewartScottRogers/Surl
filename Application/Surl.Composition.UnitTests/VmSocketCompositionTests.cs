using Surl.Cli;
using Surl.Output;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>The start warning for a <c>--vm-socket</c> that accepts every partition (ADR-0218 decision 6, BL-2847).</summary>
[TestClass]
public sealed class VmSocketCompositionTests
{
    private static readonly Guid Service = VmSocketAddress.ServiceIdForPort(2761);

    [TestMethod]
    public void WriteLooseningWarning_VsockAny_WarnsAboutEveryPartition()
    {
        using var log = new StringWriter();
        var commandLine = new SurlCommandLine { LogLevel = LogLevel.Info, VmSocket = VmSocketAddress.ForVsock(VmSocketAddress.AnyCid, 5) };

        VmSocketComposition.WriteLooseningWarning(commandLine, log);

        Assert.AreEqual(
            "surl: warning: --vm-socket vsock:any:5 accepts connections from every partition" + Environment.NewLine, log.ToString());
    }

    [TestMethod]
    public void WriteLooseningWarning_HyperVAny_WarnsAboutEveryPartition()
    {
        using var log = new StringWriter();
        var commandLine = new SurlCommandLine
        {
            LogLevel = LogLevel.Verbose,
            VmSocket = VmSocketAddress.ForHyperV(VmSocketAddress.AnyVmId, Service),
        };

        VmSocketComposition.WriteLooseningWarning(commandLine, log);

        Assert.AreEqual(
            $"surl: warning: --vm-socket hyperv:any:{Service:D} accepts connections from every partition" + Environment.NewLine,
            log.ToString());
    }

    [TestMethod]
    public void WriteLooseningWarning_NarrowFormsQuietLevelOrNoEndpoint_WriteNothing()
    {
        using var log = new StringWriter();

        VmSocketComposition.WriteLooseningWarning(
            new SurlCommandLine { LogLevel = LogLevel.Info, VmSocket = VmSocketAddress.ForVsock(VmSocketAddress.LocalCid, 5) }, log);
        VmSocketComposition.WriteLooseningWarning(
            new SurlCommandLine { LogLevel = LogLevel.Info, VmSocket = VmSocketAddress.ForHyperV(VmSocketAddress.ChildrenVmId, Service) }, log);
        VmSocketComposition.WriteLooseningWarning(
            new SurlCommandLine { LogLevel = LogLevel.None, VmSocket = VmSocketAddress.ForVsock(VmSocketAddress.AnyCid, 5) }, log);
        VmSocketComposition.WriteLooseningWarning(new SurlCommandLine { LogLevel = LogLevel.Info }, log);

        Assert.AreEqual(string.Empty, log.ToString());
    }
}
