namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] LooseningOptionsSectionLines =>
    [
        "LOOSENING OPTIONS",
        "",
        "    --allow-anonymous, --allow-plaintext-auth, --auth, --az-plaintext,",
        "    --gs-plaintext, --oci-plaintext, --s3-plaintext, --self-signed and",
        "    --throwaway-hostkey each loosen a secure default for tests, and each",
        "    writes a \"surl: warning:\" line on start (--self-signed and",
        "    --throwaway-hostkey only when they make their certificate or key).",
        "    What each one loosens, and why none is the default, is written by:",
        "",
        "        surl --help testing",
        "",
        "    --random-seed <n> (0 to 9223372036854775807) sets the seed for the",
        "    non-secret identifiers a server draws, so a test can make them repeat.",
        "    Nothing secret is drawn from it, and it writes no warning.",
        "",
        "    --seed <store>:<operation>[;<argument>=<value>]... (repeatable) seeds a",
        "    store before surl serves: each seed runs in the order given, after every",
        "    store is composed and before any listener binds. The operation must be a",
        "    seed operation of the store, for example",
        "    --seed accounts:add_account;user_name=alice;password=secret. A refused",
        "    seed (no such store, operation or argument, not a seed, or the store",
        "    refuses) writes \"surl: --seed <store>:<operation>: <reason>\" and",
        "    exits 2. surl --aihelp testing says more.",
        "",
        "    --allow-peer-links is for links a peer makes in the served content (SFTP",
        "    \"ln\" and \"symlink\"). It is off by default. A start that gives it turns the",
        "    content store's own links on and writes a warning. With uploads allowed",
        "    too, either command makes a link, kept by surl and never on the host.",
        "",
        "    --haproxy-protocol is for a PROXY protocol header (curl",
        "    --haproxy-protocol, or a load balancer in front). It is off by default.",
        "    Every connection must then start with that header, one without it is",
        "    closed, and surl believes the client address each peer claims in it, so",
        "    let only your proxy reach those listeners. A start that gives it writes",
        "    a warning. Datagram and QUIC listeners read no header.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheLooseningOptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(LooseningOptionsSectionLines.Select(line => line + NewLine)));
}
