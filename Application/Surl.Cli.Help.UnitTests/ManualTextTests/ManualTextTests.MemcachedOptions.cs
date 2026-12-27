namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] MemcachedOptionsSectionLines =>
    [
        "MEMCACHED OPTIONS",
        "",
        "    The extended memcached server answers memcached and memcacheds listen URLs",
        "    with the memcached text protocol; both default to port 11211. memcached is",
        "    plain TCP; memcacheds is TLS from the first byte and needs --cert,",
        "    --self-signed or TLS-SRP. A client logs in by storing \"<user> <password>\"",
        "    as its first set, judged by the accounts allowed on memcached; over",
        "    memcached that needs --allow-plaintext-auth. --allow-anonymous needs no",
        "    login. The items are held in memory only. A test seeds them with --seed",
        "    memcached:set_item, and seeds, reads and lists them while surl runs with",
        "    the memcached store's set_item, read_item and list_items operations.",
        "    surl --aihelp memcached says how each request is answered.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheMemcachedOptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(MemcachedOptionsSectionLines.Select(line => line + NewLine)));
}
