using System.Collections.Frozen;
using System.Globalization;

namespace Surl.WebSocketSubprotocol.Wamp;

/// <summary>
/// The message type codes of WAMP's "Message Codes and Direction" table.
/// </summary>
internal static class WampMessageTypes
{
    public const int Hello = 1;
    public const int Welcome = 2;
    public const int Abort = 3;
    public const int Authenticate = 5;
    public const int Goodbye = 6;
    public const int Error = 8;
    public const int Publish = 16;
    public const int Published = 17;
    public const int Subscribe = 32;
    public const int Subscribed = 33;
    public const int Unsubscribe = 34;
    public const int Unsubscribed = 35;
    public const int Event = 36;
    public const int Call = 48;
    public const int Register = 64;
    public const int Unregister = 66;

    /// <summary>The name WAMP gives a message type code; the code itself, as text, for one this broker does not name.</summary>
    /// <param name="typeCode">The message type code.</param>
    public static string NameOf(int typeCode) =>
        Names.TryGetValue(typeCode, out var name) ? name : typeCode.ToString(CultureInfo.InvariantCulture);

    private static readonly FrozenDictionary<int, string> Names = new Dictionary<int, string>
    {
        [Hello] = "HELLO",
        [Welcome] = "WELCOME",
        [Abort] = "ABORT",
        [Authenticate] = "AUTHENTICATE",
        [Goodbye] = "GOODBYE",
        [Error] = "ERROR",
        [Publish] = "PUBLISH",
        [Published] = "PUBLISHED",
        [Subscribe] = "SUBSCRIBE",
        [Subscribed] = "SUBSCRIBED",
        [Unsubscribe] = "UNSUBSCRIBE",
        [Unsubscribed] = "UNSUBSCRIBED",
        [Event] = "EVENT",
        [Call] = "CALL",
        [Register] = "REGISTER",
        [Unregister] = "UNREGISTER",
    }.ToFrozenDictionary();
}
