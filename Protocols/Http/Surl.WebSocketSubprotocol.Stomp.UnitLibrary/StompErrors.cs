using System.Globalization;
using System.Text;

namespace Surl.WebSocketSubprotocol.Stomp;

/// <summary>
/// The fixed <c>message</c> texts the session answers <c>ERROR</c> with (STOMP 1.2, "ERROR"), and the frames that carry them. No
/// text names an account, a destination or a path.
/// </summary>
internal static class StompErrors
{
    public const string UnsupportedProtocolVersion = "Unsupported protocol version";
    public const string InvalidHeartBeat = "Invalid heart-beat";
    public const string HeartBeatTimeout = "Heart-beat timeout";
    public const string NotConnected = "Not connected";
    public const string AlreadyConnected = "Already connected";
    public const string UnknownCommand = "Unknown command";
    public const string MalformedFrame = "Malformed frame";
    public const string TooManyHeaders = "Too many headers";
    public const string UnexpectedBody = "Frame must not have a body";
    public const string NotText = "Message is not text";
    public const string MissingDestinationHeader = "Missing destination header";
    public const string MissingIdHeader = "Missing id header";
    public const string MissingTransactionHeader = "Missing transaction header";
    public const string UnknownDestination = "Unknown destination";
    public const string QueueNotServed = "Queue destinations are not served";
    public const string AccessRefused = "Access refused";
    public const string DuplicateSubscriptionId = "Duplicate subscription id";
    public const string InvalidAckMode = "Invalid ack mode";
    public const string DuplicateTransaction = "Duplicate transaction";
    public const string UnknownTransaction = "Unknown transaction";
    public const string TooManySubscriptions = "Too many subscriptions";
    public const string ResourceLimitExceeded = "Resource limit exceeded";

    /// <summary>
    /// An <c>ERROR</c> with <paramref name="message"/>, the <c>receipt-id</c> of the frame at fault when it carried a
    /// <c>receipt</c>, any <paramref name="extraHeaders"/>, and <paramref name="detail"/> as a plain-text body.
    /// </summary>
    /// <param name="message">One of this class's texts.</param>
    /// <param name="detail">What was wrong, as the body; empty for none.</param>
    /// <param name="receipt">The <c>receipt</c> of the frame at fault, or <see langword="null"/>.</param>
    /// <param name="extraHeaders">Headers written after <c>message</c>, or <see langword="null"/>.</param>
    public static StompFrame Frame(string message, string detail, string? receipt, IReadOnlyList<KeyValuePair<string, string>>? extraHeaders)
    {
        var headers = new List<KeyValuePair<string, string>> { new("message", message) };
        if (receipt is not null)
        {
            headers.Add(new("receipt-id", receipt));
        }

        if (extraHeaders is not null)
        {
            headers.AddRange(extraHeaders);
        }

        if (detail.Length == 0)
        {
            return new StompFrame("ERROR", headers, ReadOnlyMemory<byte>.Empty);
        }

        var body = Encoding.UTF8.GetBytes(detail);
        headers.Add(new("content-type", "text/plain"));
        headers.Add(new("content-length", body.Length.ToString(CultureInfo.InvariantCulture)));

        return new StompFrame("ERROR", headers, body);
    }
}
