namespace Surl.Protocol.Http;

/// <summary>How a response to an event stream began, from the request's <c>Last-Event-ID</c> (ADR-0220 decisions 5 and 7).</summary>
public enum ServerSentEventResume
{
    /// <summary>The request named no usable <c>Last-Event-ID</c>: a new reader.</summary>
    Fresh,

    /// <summary>The <c>Last-Event-ID</c> is one the stream holds: the response resumes after that event.</summary>
    AfterEvent,

    /// <summary>The <c>Last-Event-ID</c> is not one the stream holds: the response starts from the first item.</summary>
    Restarted,
}
