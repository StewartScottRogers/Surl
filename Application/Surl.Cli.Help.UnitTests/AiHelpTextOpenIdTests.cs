namespace Surl.Cli.Help;

[TestClass]
public sealed class AiHelpTextOpenIdTests
{
    [TestMethod]
    public void Answer_Auth_NamesEveryOpenIdEndpointAndStoreOperation()
    {
        var page = AiHelpText.Answer("auth").Output;

        string[] named =
        [
            "/.well-known/openid-configuration", "/oauth2/jwks", "/oauth2/authorize", "/oauth2/device",
            "urn:ietf:params:oauth:grant-type:device_code", "grant_type=refresh_token", "code_challenge_method=S256",
            "`add_client`", "`remove_client`", "`list_clients`", "`issue_token`", "`revoke_token`", "`list_tokens`", "`list_codes`",
            "`list_device_codes`", "`approve_device`", "`deny_device`", "`revoke_refresh_token`",
            "Given: `token.txt` is a `--control-token-file`.",
        ];
        foreach (var name in named)
        {
            StringAssert.Contains(page, name);
        }
    }

    [TestMethod]
    public void Answer_Testing_SaysHowATestApprovesADeviceCode()
    {
        var page = AiHelpText.Answer("testing").Output;

        StringAssert.Contains(page, "POST /v1/stores/oauth2/operations/approve_device");
        StringAssert.Contains(page, "`deny_device`");
    }
}
