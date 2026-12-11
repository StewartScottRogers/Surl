namespace Surl.Cli.Help;

public static partial class ManualText
{
    /// <summary>The manual's <c>RTSP OPTIONS</c> section, one line per element.</summary>
    private static IReadOnlyList<string> RtspOptionsSection =>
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
}
