using System.Text;

namespace Surl.WebSocketSubprotocol.Stomp;

/// <summary>
/// Writes a frame as the text of one WebSocket message: the command, each header <c>name:value</c>, an empty line, the body and a
/// NUL, every line ended with a bare LF.
/// </summary>
internal static class StompFrameWriter
{
    /// <summary>
    /// The frame's text.
    /// </summary>
    /// <param name="frame">The frame; its body is valid UTF-8.</param>
    public static string Encode(StompFrame frame)
    {
        // CONNECTED is the one server frame whose headers are never escaped ("Value Encoding").
        var escaped = frame.Command != "CONNECTED";
        var builder = new StringBuilder(frame.Command).Append('\n');
        foreach (var header in frame.Headers)
        {
            builder.Append(escaped ? StompHeaderEscaping.Encode(header.Key) : header.Key)
                .Append(':')
                .Append(escaped ? StompHeaderEscaping.Encode(header.Value) : header.Value)
                .Append('\n');
        }

        return builder.Append('\n').Append(Encoding.UTF8.GetString(frame.Body.Span)).Append('\0').ToString();
    }
}
