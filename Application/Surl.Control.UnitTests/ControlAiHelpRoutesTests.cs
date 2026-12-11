using System.Text.RegularExpressions;
using Surl.Cli;
using Surl.Cli.Help;
using static Surl.Control.ControlHarness;

namespace Surl.Control;

/// <summary>The <c>control</c> <c>--aihelp</c> topic names every route the endpoint maps (BL-2532).</summary>
[TestClass]
public sealed partial class ControlAiHelpRoutesTests
{
    [GeneratedRegex(@"<[^<>\s/]+\.\.\.>")]
    private static partial Regex RestOfPath();

    [GeneratedRegex(@"<[^<>\s/]+>")]
    private static partial Regex OneSegment();

    [TestMethod]
    public void ControlTopic_NamesEveryRouteTheEndpointMaps()
    {
        var page = AiHelpText.Answer("control").Output;
        var normalised = OneSegment().Replace(RestOfPath().Replace(page, "{*}"), "{}");
        var routes = Endpoint(new FakeControlTarget()).Routes(new ControlAnswers(TimeProvider.System), TimeProvider.System);

        Assert.IsNotEmpty(routes);
        foreach (var route in routes)
        {
            var written = $"`{route.Method} /v1/{string.Join('/', route.Template)}`";
            StringAssert.Contains(normalised, written);
        }
    }
}
