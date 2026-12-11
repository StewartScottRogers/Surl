namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] DeploymentChecklistSectionLines =>
    [
        "DEPLOYMENT CHECKLIST",
        "",
        "    Before running surl where others can reach it:",
        "",
        "    1. Bind a specific address rather than 0.0.0.0 or [::], unless every",
        "       interface should answer.",
        "    2. Give --directory for files and state that must survive a restart.",
        "    3. Give --cert and --key for secure schemes, never --self-signed, unless",
        "       TLS-SRP secures them (see TLS-SRP OPTIONS).",
        "    4. Configure accounts with --user-file rather than --user, which other",
        "       local users can read in the process list, and let only the user surl",
        "       runs as read the file.",
        "    5. Leave --allow-uploads, --list-directories, --follow-symlinks and",
        "       --serve-dot-files off unless they are needed.",
        "    6. Review the limits (see LIMITS).",
        "    7. Start with no loosening option, and treat any \"surl: warning:\" line at",
        "       start as one left on.",
        "    8. Pick a log level and a --log-file.",
        "    9. Stop surl with Ctrl+C or SIGTERM; it exits 0.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheDeploymentChecklistSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(DeploymentChecklistSectionLines.Select(line => line + NewLine)));
}
