namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] RtspOptionsSectionLines =>
    [
        "RTSP OPTIONS",
        "",
        "    The RTSP server answers rtsp listen URLs: every served file is a",
        "    presentation of one stream whose RTP payloads are its bytes, played over",
        "    interleaved TCP only. ANNOUNCE and RECORD are uploads and need",
        "    --allow-uploads. Logins are judged as HTTP's are. curl has no rtsps.",
        "    surl --aihelp rtsp says how each request is answered.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheRtspOptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(RtspOptionsSectionLines.Select(line => line + NewLine)));
}
