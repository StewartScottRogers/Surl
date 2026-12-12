namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// The gRPC methods of one instance that a test scripted (ADR-0116 amendment 3): each answers one chosen reply message and ends
/// with one chosen status, whatever the request holds. They are asked before the built-in services, so a test may script a method
/// of <c>surl.test.Echo</c> too. With none, every call is answered as it always was. Safe for use from many connections.
/// </summary>
public sealed class GrpcScriptedMethods
{
    /// <summary>The most methods held at once.</summary>
    public const int MaxMethods = 1000;

    /// <summary>The longest reply message of a method, in bytes.</summary>
    public const int MaxReplyBytes = 1024 * 1024;

    /// <summary>The longest <c>grpc-message</c> of a method, in characters.</summary>
    public const int MaxStatusMessageLength = 1024;

    private const int LongestName = 255;
    private const int LastStatusCode = 16;

    private readonly object gate = new();
    private readonly List<GrpcScriptedMethod> methods = [];

    /// <summary>The methods held, in the order they were first added.</summary>
    public IReadOnlyList<GrpcScriptedMethod> Methods
    {
        get
        {
            lock (gate)
            {
                return [.. methods];
            }
        }
    }

    /// <summary>
    /// Scripts a method, replacing the one of the same service and name when there is one.
    /// </summary>
    /// <param name="service">The fully qualified service name: letters, digits, <c>_</c> and <c>.</c>, at most 255.</param>
    /// <param name="method">The method name: letters, digits and <c>_</c>, at most 255.</param>
    /// <param name="reply">
    /// The reply message's protobuf bytes, copied, up to <see cref="MaxReplyBytes"/>; <see langword="null"/> for none, which
    /// with status 0 means one empty message (the proto3 default message).
    /// </param>
    /// <param name="statusCode">The <c>grpc-status</c> the call ends with, 0 to 16.</param>
    /// <param name="statusMessage">The <c>grpc-message</c>, unencoded, up to <see cref="MaxStatusMessageLength"/>; none for status 0.</param>
    /// <param name="keepOnReset">Whether a reset keeps it.</param>
    /// <returns>The method scripted.</returns>
    /// <exception cref="ArgumentException">An argument is one a method cannot hold; the message says which.</exception>
    public GrpcScriptedMethod Add(string service, string method, byte[]? reply, int statusCode, string? statusMessage, bool keepOnReset)
    {
        ReadName(service, "service", allowsDot: true);
        ReadName(method, "method", allowsDot: false);
        var status = ReadStatus(statusCode, statusMessage);
        if (reply is { Length: > MaxReplyBytes })
        {
            throw new ArgumentException($"The reply holds {reply.Length} bytes, more than the {MaxReplyBytes} a method holds.", nameof(reply));
        }

        var replyBytes = reply?.ToArray() ?? (status.Code == GrpcStatusCode.Ok ? [] : null);
        var scripted = new GrpcScriptedMethod(service, method, replyBytes, status, keepOnReset);
        lock (gate)
        {
            var at = methods.FindIndex(held => held.Id == scripted.Id);
            if (at >= 0)
            {
                methods[at] = scripted;
            }
            else if (methods.Count >= MaxMethods)
            {
                throw new ArgumentException($"The instance already holds {MaxMethods} methods.", nameof(method));
            }
            else
            {
                methods.Add(scripted);
            }
        }

        return scripted;
    }

    /// <summary>Finds the scripted method a request path names.</summary>
    /// <param name="service">The service segment of <c>:path</c>.</param>
    /// <param name="method">The method segment of <c>:path</c>.</param>
    /// <returns>The method ready to serve, or <see langword="null"/> when none is scripted by that name.</returns>
    public GrpcMethod? Find(string service, string method)
    {
        lock (gate)
        {
            var held = methods.Find(candidate => candidate.Service == service && candidate.Method == method);
            return held is null
                ? null
                : new GrpcMethod(held.Method, IsClientStreaming: false, IsServerStreaming: false, (call, _) => AnswerAsync(held, call));
        }
    }

    /// <summary>Whether any method of the named service is scripted.</summary>
    /// <param name="service">The service segment of <c>:path</c>.</param>
    /// <returns><see langword="true"/> when the service has a scripted method.</returns>
    public bool HasService(string service)
    {
        lock (gate)
        {
            return methods.Exists(held => held.Service == service);
        }
    }

    /// <summary>Drops every method not kept on reset.</summary>
    public void Reset()
    {
        lock (gate)
        {
            methods.RemoveAll(held => !held.KeepOnReset);
        }
    }

    /// <summary>Takes the methods held.</summary>
    /// <returns>The way to put them back, and the snapshot's size in bytes.</returns>
    public (Action Restore, long ByteCount) TakeSnapshot()
    {
        lock (gate)
        {
            var held = methods.ToList();
            return (() => Restore(held), held.Sum(method => (long)(method.Reply?.Length ?? 0)));
        }
    }

    private void Restore(List<GrpcScriptedMethod> held)
    {
        lock (gate)
        {
            methods.Clear();
            methods.AddRange(held);
        }
    }

    private static async Task<GrpcStatus> AnswerAsync(GrpcScriptedMethod method, GrpcCall call)
    {
        if (method.Reply is { } reply)
        {
            await call.WriteReplyAsync(reply);
        }

        return method.Status;
    }

    private static void ReadName(string name, string argument, bool allowsDot)
    {
        ArgumentNullException.ThrowIfNull(name);
        var isName = name.Length is > 0 and <= LongestName
            && name.All(character => char.IsAsciiLetterOrDigit(character) || character == '_' || (allowsDot && character == '.'));
        if (!isName)
        {
            throw new ArgumentException($"The {argument} must be 1 to {LongestName} letters, digits or _{(allowsDot ? ", or ." : string.Empty)}.", argument);
        }
    }

    private static GrpcStatus ReadStatus(int statusCode, string? statusMessage)
    {
        if (statusCode is < 0 or > LastStatusCode)
        {
            throw new ArgumentException($"The status code must be 0 to {LastStatusCode}.", nameof(statusCode));
        }

        var message = statusMessage ?? string.Empty;
        if (message.Length > MaxStatusMessageLength)
        {
            throw new ArgumentException($"The status message holds {message.Length} characters, more than the {MaxStatusMessageLength} a method holds.", nameof(statusMessage));
        }

        return statusCode == 0 && message.Length > 0
            ? throw new ArgumentException("A status 0 (OK) has no message.", nameof(statusMessage))
            : new GrpcStatus((GrpcStatusCode)statusCode, message);
    }
}
