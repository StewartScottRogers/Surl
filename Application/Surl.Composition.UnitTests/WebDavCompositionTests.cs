using Surl.Cli;
using Surl.Content;
using Surl.Core;
using Surl.Output;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary><c>--webdav</c> composed into the WebDAV answerer and the start warning (ADR-0213 decision 3, BL-2653).</summary>
[TestClass]
public sealed class WebDavCompositionTests
{
    [TestMethod]
    public void Compose_WithoutWebDav_GivesNoAnswerer() =>
        Assert.IsNull(WebDavComposition.Compose(new SurlCommandLine(), SurlServerComposition.ComposeContentStore(new SurlCommandLine(), TimeProvider.System), null));

    [TestMethod]
    public void Compose_WithWebDav_GivesAnAnswerer()
    {
        var commandLine = new SurlCommandLine { WebDav = true };

        Assert.IsNotNull(WebDavComposition.Compose(commandLine, SurlServerComposition.ComposeContentStore(commandLine, TimeProvider.System), null));
    }

    [TestMethod]
    public void WriteLooseningWarning_WebDavWithoutListDirectories_WritesTheConstantLine()
    {
        using var log = new StringWriter();

        WebDavComposition.WriteLooseningWarning(new SurlCommandLine { LogLevel = LogLevel.Info, WebDav = true }, log);

        Assert.AreEqual(WebDavComposition.ListingWarning + Environment.NewLine, log.ToString());
        StringAssert.Contains(WebDavComposition.ListingWarning, "--webdav lists folders to PROPFIND although --list-directories is not given");
    }

    [TestMethod]
    public void WriteLooseningWarning_QuietLevelNoWebDavOrListDirectoriesGiven_WritesNothing()
    {
        using var log = new StringWriter();

        WebDavComposition.WriteLooseningWarning(new SurlCommandLine { LogLevel = LogLevel.None, WebDav = true }, log);
        WebDavComposition.WriteLooseningWarning(new SurlCommandLine { LogLevel = LogLevel.Info }, log);
        WebDavComposition.WriteLooseningWarning(new SurlCommandLine { LogLevel = LogLevel.Info, WebDav = true, ListDirectories = true }, log);

        Assert.AreEqual(string.Empty, log.ToString());
    }
}
