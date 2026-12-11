namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] ExitCodesSectionLines =>
    [
        "EXIT CODES",
        "",
        "    - 0: help, an --aihelp answer, the manual or the version was written, or",
        "      surl was stopped by Ctrl+C or SIGTERM.",
        "    - 1: a listen URL names a scheme this build does not serve.",
        "    - 2: the command line cannot be used: an option refused, a malformed",
        "      --user-file, --authorized-keys or --keytab file, a --keytab with no key",
        "      surl can use, a --hostkey or --hostcert file surl cannot use, an scp or",
        "      sftp listen URL with no host key, or a --cacert file that does not exist.",
        "    - 3: a listen URL is malformed.",
        "    - 6: a listen URL names a host that resolves to nothing.",
        "    - 23: the .surl folder or its lock file cannot be created, a log or trace",
        "      file cannot be opened, or the trace file is the --log-file file.",
        "    - 37: the data directory cannot be opened, or the --user-file, an",
        "      --authorized-keys, --keytab, --hostkey or --hostcert file, a message",
        "      bus file or the mail store cannot be read.",
        "    - 45: a listener cannot bind its address and port.",
        "    - 58: a secure listen URL has no certificate and TLS-SRP does not secure",
        "      it, or the --cert or --key file cannot be used.",
        "    - 77: the --cacert file cannot be read.",
        "    - 124: another surl holds the data directory.",
        "    - 125: surl failed while serving.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheExitCodesSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(ExitCodesSectionLines.Select(line => line + NewLine)));
}
