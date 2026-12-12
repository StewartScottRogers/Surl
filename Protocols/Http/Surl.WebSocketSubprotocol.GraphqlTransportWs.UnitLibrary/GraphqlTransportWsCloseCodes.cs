namespace Surl.WebSocketSubprotocol.GraphqlTransportWs;

/// <summary>
/// The close codes <c>PROTOCOL.md</c> names, with the reason each carries.
/// </summary>
internal static class GraphqlTransportWsCloseCodes
{
    /// <summary>A message of a type or format the protocol does not specify.</summary>
    public const ushort InvalidMessage = 4400;

    /// <summary>A <c>subscribe</c> before <c>connection_ack</c>.</summary>
    public const ushort Unauthorized = 4401;

    /// <summary>No <c>connection_init</c> within the wait.</summary>
    public const ushort ConnectionInitialisationTimeout = 4408;

    /// <summary>A <c>subscribe</c> reusing the id of a live operation.</summary>
    public const ushort SubscriberAlreadyExists = 4409;

    /// <summary>A second <c>connection_init</c>.</summary>
    public const ushort TooManyInitialisationRequests = 4429;

    // A close reason holds at most 123 bytes; "Subscriber for  already exists" is 30, so the id gets 93:
    // 29 characters of at most 3 bytes each, then an ellipsis of 3.
    private const int MaxIdCharactersInReason = 29;

    /// <summary>The reason for <see cref="SubscriberAlreadyExists"/>, naming <paramref name="id"/> cut to fit a close reason.</summary>
    /// <param name="id">The operation id.</param>
    /// <returns>The reason, at most 123 bytes as UTF-8.</returns>
    public static string SubscriberAlreadyExistsReason(string id) =>
        id.Length > MaxIdCharactersInReason
            ? $"Subscriber for {id[..MaxIdCharactersInReason]}… already exists"
            : $"Subscriber for {id} already exists";
}
