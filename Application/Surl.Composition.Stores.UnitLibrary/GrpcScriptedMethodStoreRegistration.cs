using Surl.Core;
using Surl.Extended.Protocol.Grpc;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// Joins the scripted gRPC methods to whole-instance reset, snapshot and restore and describes their operations as data
/// (ADR-0116 amendment 3): the <c>grpc</c> store, held by an instance that serves <c>grpc</c> or <c>grpcs</c>. Its seed
/// <c>add_method</c> reaches every host through the generic store operations (<c>--seed</c>, <c>Surl.Api</c>'s
/// <c>Seeds</c> and store operations, the control endpoint and <c>surl-mcp</c>); <c>list_methods</c> gives the methods back.
/// </summary>
public static class GrpcScriptedMethodStoreRegistration
{
    /// <summary>The store's name, <c>grpc</c>.</summary>
    public static StoreName Name { get; } = new("grpc");

    /// <summary>
    /// Describes the operations of <paramref name="methods"/>: <c>add_method</c> (seed) and <c>list_methods</c> (list).
    /// </summary>
    /// <param name="methods">The scripted methods the operations run against.</param>
    /// <param name="events">Where a method added is published as a store change.</param>
    /// <returns>The operations.</returns>
    public static IReadOnlyList<StoreOperation> Operations(GrpcScriptedMethods methods, SurlEventStream events) =>
    [
        new(
            "add_method",
            StoreOperationKind.Seed,
            "Scripts a unary gRPC or gRPC-Web method, whatever the request holds: it answers the one reply message given as protobuf bytes and ends with the status given; a method already scripted by that service and name is replaced.",
            [
                new StoreArgument("service", StoreArgumentType.Text, true, "The fully qualified service name, such as greet.v1.Greeter: letters, digits, _ and ., at most 255."),
                new StoreArgument("method", StoreArgumentType.Text, true, "The method name, such as SayHello: letters, digits and _, at most 255."),
                new StoreArgument("message_base64", StoreArgumentType.Text, false, "The reply message's protobuf bytes as base64 (up to 1 MiB decoded); an empty value is the empty message. Not given: one empty message with status_code 0, and no message with a failing status_code (a Trailers-Only answer)."),
                new StoreArgument("status_code", StoreArgumentType.Integer, false, "The grpc-status the call ends with, 0 to 16; 0 (OK) when not given."),
                new StoreArgument("status_message", StoreArgumentType.Text, false, "The grpc-message the call ends with, up to 1024 characters; not with status_code 0."),
                new StoreArgument("keep_on_reset", StoreArgumentType.Flag, false, "Whether a reset keeps the method."),
            ],
            (values, _, cancellationToken) => AddMethodOrRefuseAsync(methods, events, values, cancellationToken)),
        new(
            "list_methods",
            StoreOperationKind.List,
            "Lists the scripted methods in the order they were first added.",
            [],
            (_, writer, _) => WriteMethods(methods.Methods, writer)),
    ];

    /// <summary>
    /// Builds the store that resets, snapshots and restores <paramref name="methods"/>.
    /// </summary>
    /// <param name="methods">The scripted methods the composed gRPC server asks.</param>
    /// <param name="events">Where the store's changes are published.</param>
    /// <returns>The store, which also describes the operations.</returns>
    public static DelegateStoreAdapter For(GrpcScriptedMethods methods, SurlEventStream events) =>
        new(
            Name,
            _ =>
            {
                methods.Reset();
                events.Publish(new StoreChangedEvent(Name, StoreChange.Reset, string.Empty, null, null));
                return Task.CompletedTask;
            },
            (_, _) =>
            {
                var (restore, byteCount) = methods.TakeSnapshot();
                return Task.FromResult(new TakenSnapshot(
                    Name,
                    byteCount,
                    _ =>
                    {
                        restore();
                        events.Publish(new StoreChangedEvent(Name, StoreChange.Restored, string.Empty, null, null));
                        return Task.CompletedTask;
                    }));
            })
        {
            Operations = Operations(methods, events),
            Subject = methods,
        };

    // A method the book cannot hold is the store's own refusal, in the book's text.
    private static Task AddMethodOrRefuseAsync(GrpcScriptedMethods methods, SurlEventStream events, StoreArgumentValues values, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var statusCode = (int)Math.Clamp(values.Integer("status_code") ?? 0, int.MinValue, int.MaxValue);
            var scripted = methods.Add(
                values.Text("service")!,
                values.Text("method")!,
                values.Text("message_base64") is { } messageBase64 ? DecodeBase64Message(messageBase64) : null,
                statusCode,
                values.Text("status_message"),
                values.Flag("keep_on_reset"));
            events.Publish(new StoreChangedEvent(Name, StoreChange.Seeded, scripted.Id, scripted.Reply?.Length, null));
            return Task.CompletedTask;
        }
        catch (ArgumentException refusal)
        {
            throw new StoreOperationRefusedException(refusal.Message);
        }
    }

    // The length is bounded before the bytes are allocated; a refusal names the argument, never its value.
    private static byte[] DecodeBase64Message(string messageBase64)
    {
        if (messageBase64.Length > (GrpcScriptedMethods.MaxReplyBytes / 3 * 4) + 4)
        {
            throw new ArgumentException($"message_base64 decodes to more than the {GrpcScriptedMethods.MaxReplyBytes} bytes a method holds.");
        }

        try
        {
            return Convert.FromBase64String(messageBase64);
        }
        catch (FormatException)
        {
            throw new ArgumentException("message_base64 is not valid base64.");
        }
    }

    private static Task WriteMethods(IReadOnlyList<GrpcScriptedMethod> methods, IStoreResultWriter writer)
    {
        writer.BeginList("methods");
        foreach (var method in methods)
        {
            writer.BeginItem();
            writer.Text("service", method.Service);
            writer.Text("method", method.Method);
            writer.Number("status_code", (int)method.Status.Code);
            writer.Text("status_message", method.Status.Message);
            writer.Number("message_bytes", method.Reply?.Length ?? -1);
            writer.EndItem();
        }

        writer.EndList();
        return Task.CompletedTask;
    }
}
