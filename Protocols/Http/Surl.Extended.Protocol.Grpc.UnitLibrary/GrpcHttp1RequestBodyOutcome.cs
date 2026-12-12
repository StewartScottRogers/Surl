namespace Surl.Extended.Protocol.Grpc;

/// <summary>How reading a gRPC-Web request's body from an HTTP/1.1 connection ended.</summary>
internal enum GrpcHttp1RequestBodyOutcome
{
    /// <summary>The whole body was read.</summary>
    Complete,

    /// <summary>The body is longer than the limit; the bytes read are the first <c>limit + 1</c>.</summary>
    PastTheLimit,

    /// <summary>The chunked framing is not RFC 9112 section 7.1's.</summary>
    Malformed,

    /// <summary>The client half-closed or closed the connection before the body ended.</summary>
    ClientLeft,
}
