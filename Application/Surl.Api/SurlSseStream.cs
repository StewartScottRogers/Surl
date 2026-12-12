namespace Surl.Api;

/// <summary>
/// A server-sent events stream the <c>http</c> or <c>https</c> server holds before any listener binds, held in
/// <see cref="SurlServerOptions.EventStreams"/> and applied as the <c>sse</c> store's <c>add_stream</c> operation (ADR-0220,
/// decision 11). A reset returns the stream to the events it started with, not ended. A start refuses a null path or text
/// with an <see cref="ArgumentException"/>; a path or text the store refuses, or any stream when no <c>http</c> or
/// <c>https</c> listen URL is served, refuses the start with a <see cref="SurlServerStartException"/> and starts nothing.
/// </summary>
/// <param name="Path">The request path the stream answers, beginning with a slash.</param>
/// <param name="Events">The stream's events as <c>text/event-stream</c> text (each event, the last included, ends in a blank
/// line); empty for none. It is not held to the 4,096-character limit of a <c>--seed</c> item.</param>
/// <param name="Open">Whether a response stays open after the events held and sends each event the store's
/// <c>add_event</c> appends, until <c>end_stream</c>.</param>
/// <param name="RetryMilliseconds">The reconnection time written at the head of each response, 0 to 3,600,000; the text's own
/// <c>retry:</c> when <see langword="null"/>.</param>
/// <param name="KeepAliveMilliseconds">How long an open stream sits with nothing written before a keep-alive comment: 0 for
/// none or 100 to 3,600,000; the store's default when <see langword="null"/>.</param>
/// <param name="PaceMilliseconds">How long a response waits, on the instance's clock, between the events it replays, 0 to
/// 60,000; the store's default when <see langword="null"/>.</param>
public sealed record SurlSseStream(
    string Path,
    string Events = "",
    bool Open = false,
    int? RetryMilliseconds = null,
    int? KeepAliveMilliseconds = null,
    int? PaceMilliseconds = null);
