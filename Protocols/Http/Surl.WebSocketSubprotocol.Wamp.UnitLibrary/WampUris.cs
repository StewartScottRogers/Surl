using Surl.MessageBus;

namespace Surl.WebSocketSubprotocol.Wamp;

/// <summary>
/// The error and close URIs of the WAMP Basic Profile ("Basic Profile URIs") a broker answers with, and the rule for a loose URI.
/// </summary>
internal static class WampUris
{
    public const string ProtocolViolation = "wamp.error.protocol_violation";
    public const string InvalidUri = "wamp.error.invalid_uri";
    public const string NotAuthorized = "wamp.error.not_authorized";
    public const string AuthorizationFailed = "wamp.error.authorization_failed";
    public const string NoSuchSubscription = "wamp.error.no_such_subscription";
    public const string NoSuchRegistration = "wamp.error.no_such_registration";
    public const string NoSuchProcedure = "wamp.error.no_such_procedure";
    public const string PayloadSizeExceeded = "wamp.error.payload_size_exceeded";
    public const string GoodbyeAndOut = "wamp.close.goodbye_and_out";

    /// <summary>
    /// The error URI for a refusal of the message bus; WAMP defines none for a full store or a subscription limit, so those are
    /// <see cref="AuthorizationFailed"/>.
    /// </summary>
    /// <param name="outcome">What the bus did.</param>
    public static string ReasonFor(MessageBusOutcome outcome) => outcome switch
    {
        MessageBusOutcome.AccessDenied => NotAuthorized,
        MessageBusOutcome.InvalidTopic => InvalidUri,
        MessageBusOutcome.MessageTooLarge => PayloadSizeExceeded,
        _ => AuthorizationFailed,
    };

    /// <summary>
    /// Whether <paramref name="uri"/> is a loose URI ("Relaxed/Loose URIs"): one or more components between dots, none empty
    /// and none holding <c>#</c> or whitespace.
    /// </summary>
    /// <param name="uri">The text to judge.</param>
    public static bool IsLooseUri(string uri) =>
        uri.Split('.').All(component => component.Length > 0 && !component.Any(character => character == '#' || char.IsWhiteSpace(character)));
}
