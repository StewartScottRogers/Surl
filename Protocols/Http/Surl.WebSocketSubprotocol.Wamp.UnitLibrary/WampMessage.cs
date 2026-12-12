using System.Globalization;

namespace Surl.WebSocketSubprotocol.Wamp;

/// <summary>
/// One message a client sends a broker, read from its JSON array (WAMP Basic Profile, "Messages").
/// </summary>
/// <param name="TypeCode">The message type code, the array's first element.</param>
internal abstract record WampMessage(int TypeCode)
{
    /// <summary>The message's type name, such as <c>SUBSCRIBE</c>, or its code when WAMP names none here.</summary>
    public string TypeName => WampMessageTypes.NameOf(TypeCode);

    /// <summary>The request id the message carries, which the event stream shows as the message's id; empty when it has none.</summary>
    public virtual string MessageId => string.Empty;

    /// <summary>A request id as the event stream shows it.</summary>
    /// <param name="request">The request id.</param>
    protected static string Show(long request) => request.ToString(CultureInfo.InvariantCulture);
}

/// <summary><c>[HELLO, Realm|uri, Details|dict]</c>.</summary>
/// <param name="Realm">The realm the client asks to attach to.</param>
internal sealed record WampHello(string Realm) : WampMessage(WampMessageTypes.Hello);

/// <summary><c>[ABORT, Details|dict, Reason|uri]</c>; it is never answered.</summary>
internal sealed record WampAbort() : WampMessage(WampMessageTypes.Abort);

/// <summary><c>[GOODBYE, Details|dict, Reason|uri]</c>.</summary>
internal sealed record WampGoodbye() : WampMessage(WampMessageTypes.Goodbye);

/// <summary><c>[SUBSCRIBE, Request|id, Options|dict, Topic|uri]</c>.</summary>
/// <param name="Request">The request id.</param>
/// <param name="Topic">The topic, as the client wrote it; whether it is a URI is for the session to judge.</param>
internal sealed record WampSubscribe(long Request, string Topic) : WampMessage(WampMessageTypes.Subscribe)
{
    /// <inheritdoc />
    public override string MessageId => Show(Request);
}

/// <summary><c>[UNSUBSCRIBE, Request|id, SUBSCRIBED.Subscription|id]</c>.</summary>
/// <param name="Request">The request id.</param>
/// <param name="Subscription">The subscription to end.</param>
internal sealed record WampUnsubscribe(long Request, long Subscription) : WampMessage(WampMessageTypes.Unsubscribe)
{
    /// <inheritdoc />
    public override string MessageId => Show(Request);
}

/// <summary><c>[PUBLISH, Request|id, Options|dict, Topic|uri, Arguments|list, ArgumentsKw|dict]</c>, the last two optional.</summary>
/// <param name="Request">The request id.</param>
/// <param name="Topic">The topic, as the client wrote it.</param>
/// <param name="Acknowledge">Whether <c>Options.acknowledge</c> is <see langword="true"/>.</param>
/// <param name="ArgumentsJson">The <c>Arguments</c> list as JSON text, or <see langword="null"/> when the message has none.</param>
/// <param name="ArgumentsKwJson">The <c>ArgumentsKw</c> dictionary as JSON text, or <see langword="null"/> when the message has none.</param>
internal sealed record WampPublish(long Request, string Topic, bool Acknowledge, string? ArgumentsJson, string? ArgumentsKwJson)
    : WampMessage(WampMessageTypes.Publish)
{
    /// <inheritdoc />
    public override string MessageId => Show(Request);
}

/// <summary>A dealer's message: <c>CALL</c>, <c>REGISTER</c> or <c>UNREGISTER</c>, which a broker-only router refuses.</summary>
/// <param name="TypeCode">The message type code.</param>
/// <param name="Request">The request id.</param>
/// <param name="Procedure">The procedure's URI, as the client wrote it; empty for <c>UNREGISTER</c>, which names a registration.</param>
internal sealed record WampDealerRequest(int TypeCode, long Request, string Procedure) : WampMessage(TypeCode)
{
    /// <inheritdoc />
    public override string MessageId => Show(Request);
}

/// <summary>A message of a type a client does not send a broker, such as <c>WELCOME</c>, <c>ERROR</c> or <c>YIELD</c>, or one WAMP does not define.</summary>
/// <param name="TypeCode">The message type code.</param>
internal sealed record WampUnexpected(int TypeCode) : WampMessage(TypeCode);
