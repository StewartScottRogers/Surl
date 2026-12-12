namespace Surl.WebSocketSubprotocol.GraphqlTransportWs;

/// <summary>
/// A client message that passed the format <c>PROTOCOL.md</c> gives it.
/// </summary>
/// <param name="Type">The <c>type</c> field.</param>
/// <param name="Id">The <c>id</c> field when it is a string; always set for <c>subscribe</c> and <c>complete</c>.</param>
/// <param name="Operation">The <c>subscribe</c> payload; <see langword="null"/> for any other type.</param>
internal sealed record GraphqlTransportWsMessage(string Type, string? Id, GraphqlTransportWsOperation? Operation);

/// <summary>
/// The payload of a <c>subscribe</c> message.
/// </summary>
/// <param name="Query">The <c>query</c> text.</param>
/// <param name="OperationName">The <c>operationName</c>, or <see langword="null"/> when absent or null.</param>
internal sealed record GraphqlTransportWsOperation(string Query, string? OperationName);

/// <summary>
/// What reading a client message gave: the message, or why it is invalid.
/// </summary>
/// <param name="Message">The message, or <see langword="null"/> when it is invalid.</param>
/// <param name="Problem">Why it is invalid, short enough for a close reason; <see langword="null"/> when it is valid.</param>
internal sealed record GraphqlTransportWsReading(GraphqlTransportWsMessage? Message, string? Problem);
