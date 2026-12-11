namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] LdapOptionsSectionLines =>
    [
        "LDAP OPTIONS",
        "",
        "    The LDAP server answers ldap and ldaps listen URLs with LDAPv3: curl's",
        "    searches are answered from one directory that LDAP clients cannot change,",
        "    every search but the root DSE's after a bind. A simple bind over ldap",
        "    without StartTLS needs --allow-plaintext-auth; the Windows curl's NTLM and",
        "    DIGEST-MD5 binds need --auth and an account. StartTLS and ldaps need",
        "    --cert, --self-signed or TLS-SRP. surl --aihelp ldap says how each request",
        "    is answered.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheLdapOptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(LdapOptionsSectionLines.Select(line => line + NewLine)));
}
