namespace Surl.Cli;

/// <summary>
/// One <c>--sse</c> item (ADR-0220 decision 11): the request path of an event stream and the local file holding its events.
/// <c>Surl.Composition</c> reads the file at start and gives the HTTP servers the stream.
/// </summary>
/// <param name="StreamPath">The request path: it starts with <c>/</c> and holds no <c>*</c>, <c>?</c>, <c>#</c>, space or control character.</param>
/// <param name="File">The local event file, as written on the command line.</param>
public sealed record ConfiguredEventStream(string StreamPath, string File);
