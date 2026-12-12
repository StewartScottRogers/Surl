namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// One method a test scripted (ADR-0116 amendment 3): the unary method <paramref name="Method"/> of the service
/// <paramref name="Service"/>, answering the protobuf bytes the test chose and ending with the status the test chose.
/// </summary>
/// <param name="Service">The fully qualified service name, such as <c>greet.v1.Greeter</c>.</param>
/// <param name="Method">The method name, such as <c>SayHello</c>.</param>
/// <param name="Reply">
/// The protobuf bytes of the one reply message, or <see langword="null"/> for no reply message (the call is then Trailers-Only).
/// </param>
/// <param name="Status">The status the call ends with.</param>
/// <param name="KeepOnReset">Whether a reset keeps the method.</param>
public sealed record GrpcScriptedMethod(string Service, string Method, byte[]? Reply, GrpcStatus Status, bool KeepOnReset)
{
    /// <summary>The identity of the method as the request path names it, <c>service/method</c>.</summary>
    public string Id => Service + "/" + Method;
}
