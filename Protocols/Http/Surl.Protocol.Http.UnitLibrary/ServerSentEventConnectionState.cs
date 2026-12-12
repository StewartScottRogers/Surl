namespace Surl.Protocol.Http;

/// <summary>Where one response to an event stream stands (ADR-0220 decision 7, <c>read_connections</c>).</summary>
public enum ServerSentEventConnectionState
{
    /// <summary>The response is still being written.</summary>
    Open,

    /// <summary>A finite stream sent its last item and the response ended cleanly.</summary>
    Finished,

    /// <summary>The stream ended (or was reset or restored) and the response ended cleanly.</summary>
    Ended,

    /// <summary>The response stopped without finishing: a fault cut it or the client left.</summary>
    Dropped,
}
