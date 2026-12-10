using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2531: a config file that cannot be read keeps its reason in the start failure's text.
public sealed partial class SurlServerArgumentsTests
{
    [TestMethod]
    public void Parse_AConfigFileThatCannotBeRead_KeepsTheReasonInTheFailureText()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.ConfigFiles.Add("locked.conf");

        var exception = Assert.ThrowsExactly<SurlServerStartException>(
            () => SurlServerArguments.Parse(options, [], _ => throw new UnauthorizedAccessException("access to locked.conf was denied"), CustomProtocolServers.Of(options)));

        Assert.AreEqual(SurlExitCode.CouldNotReadFile, exception.ExitCode);
        Assert.AreEqual("(37) Could not read config file locked.conf: access to locked.conf was denied", exception.Lines[0]);
    }
}
