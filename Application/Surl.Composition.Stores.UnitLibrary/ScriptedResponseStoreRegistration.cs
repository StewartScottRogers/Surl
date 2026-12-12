using System.Globalization;
using System.Text;
using Surl.Core;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;

namespace Surl.Composition.Stores;

/// <summary>
/// Joins the scripted HTTP answers to whole-instance reset, snapshot and restore and describes their operations as data
/// (ADR-0201): the <c>routes</c> store, held by an instance that serves <c>http</c> or <c>https</c>. Its seed
/// <c>add_route</c> reaches every host through the generic store operations (<c>--seed</c>, <c>Surl.Api</c>'s store
/// operations, the control endpoint and <c>surl-mcp</c>); its reads give back the routes and the requests they answered.
/// </summary>
public static class ScriptedResponseStoreRegistration
{
    /// <summary>The store's name, <c>routes</c>.</summary>
    public static StoreName Name { get; } = new("routes");

    /// <summary>
    /// Describes the operations of <paramref name="responses"/>: <c>add_route</c> (seed), <c>list_routes</c> and
    /// <c>read_requests</c>.
    /// </summary>
    /// <param name="responses">The scripted answers the operations run against.</param>
    /// <param name="events">Where a route added is published as a store change.</param>
    /// <returns>The operations.</returns>
    public static IReadOnlyList<StoreOperation> Operations(ScriptedHttpResponses responses, SurlEventStream events) =>
    [
        new(
            "add_route",
            StoreOperationKind.Seed,
            "Scripts the answer to the requests that match a method and a path pattern; the first route added that matches answers, and a request no route matches is answered as ever.",
            [
                new StoreArgument("method", StoreArgumentType.Text, true, "The request method to match, such as POST, or * for every method; a GET route also answers HEAD."),
                new StoreArgument("path", StoreArgumentType.Text, true, "The request path to match, without its query: literal text in which * matches any run of characters."),
                new StoreArgument("status", StoreArgumentType.Integer, false, "The response status, 200 to 599; 200 when not given."),
                new StoreArgument("body", StoreArgumentType.Text, false, "The response body, UTF-8; none when not given."),
                new StoreArgument("body_base64", StoreArgumentType.Text, false, "The response body as base64, for bytes that are not UTF-8 text (up to 1 MiB decoded); not with body; the Content-Type is application/octet-stream unless content_type is given."),
                new StoreArgument("content_type", StoreArgumentType.Text, false, "The Content-Type of the body; text/plain; charset=utf-8 when not given."),
                new StoreArgument("headers", StoreArgumentType.Text, false, "More response header fields, one Name: value per line."),
                new StoreArgument("times", StoreArgumentType.Integer, false, "How many requests the route answers before it stops matching; every request when not given."),
                new StoreArgument("keep_on_reset", StoreArgumentType.Flag, false, "Whether a reset keeps the route, with its count restored."),
                new StoreArgument("interim", StoreArgumentType.Text, false, "Interim (1xx) responses sent before the answer: each a status 100 to 199 except 101, then Name: value lines, with a blank line between responses; at most 8 responses of 16 fields."),
            ],
            (values, _, cancellationToken) => AddRouteOrRefuseAsync(responses, events, values, cancellationToken)),
        new(
            "list_routes",
            StoreOperationKind.List,
            "Lists the routes in the order they are matched, each with the answers it has left.",
            [],
            (_, writer, _) => WriteRoutes(responses.Routes, writer)),
        new(
            "read_requests",
            StoreOperationKind.Read,
            "Reads back the requests the routes answered, oldest first: method, target, header fields and body.",
            [],
            (_, writer, _) => WriteRequests(responses.Requests, writer)),
    ];

    /// <summary>
    /// Builds the store that resets, snapshots and restores <paramref name="responses"/>.
    /// </summary>
    /// <param name="responses">The scripted answers the composed HTTP servers ask.</param>
    /// <param name="events">Where the store's changes are published.</param>
    /// <returns>The store, which also describes the operations.</returns>
    public static DelegateStoreAdapter For(ScriptedHttpResponses responses, SurlEventStream events) =>
        new(
            Name,
            _ =>
            {
                responses.Reset();
                events.Publish(new StoreChangedEvent(Name, StoreChange.Reset, string.Empty, null, null));
                return Task.CompletedTask;
            },
            (_, _) =>
            {
                var (restore, byteCount) = responses.TakeSnapshot();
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
            Operations = Operations(responses, events),
            Subject = responses,
        };

    // A route the book cannot hold is the store's own refusal, in the book's text.
    private static Task AddRouteOrRefuseAsync(ScriptedHttpResponses responses, SurlEventStream events, StoreArgumentValues values, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var route = AddRoute(responses, values);
            events.Publish(new StoreChangedEvent(Name, StoreChange.Seeded, route.Id, route.Body.Length, null));
            return Task.CompletedTask;
        }
        catch (ArgumentException refusal)
        {
            throw new StoreOperationRefusedException(refusal.Message);
        }
    }

    // body_base64 is Text the store decodes (ADR-0201 amendment 2026-12-11); a refusal names the argument, never its value.
    private static ScriptedHttpRoute AddRoute(ScriptedHttpResponses responses, StoreArgumentValues values)
    {
        var status = (int)Math.Clamp(values.Integer("status") ?? 200, int.MinValue, int.MaxValue);
        var times = values.Integer("times") is { } timesGiven ? (int)Math.Clamp(timesGiven, int.MinValue, int.MaxValue) : (int?)null;
        var interim = values.Text("interim") is { } interimText ? ScriptedInterimResponseText.Read(interimText) : null;
        var bodyBase64 = values.Text("body_base64");
        if (bodyBase64 is null)
        {
            return responses.Add(values.Text("method")!, values.Text("path")!, status, values.Text("body"), values.Text("content_type"), values.Text("headers"), times, values.Flag("keep_on_reset"), interim);
        }

        if (values.Text("body") is not null)
        {
            throw new ArgumentException("Give body or body_base64, not both.");
        }

        return responses.AddBytesBody(
            values.Text("method")!,
            values.Text("path")!,
            status,
            DecodeBase64Body(bodyBase64),
            values.Text("content_type") ?? "application/octet-stream",
            values.Text("headers"),
            times,
            values.Flag("keep_on_reset"),
            interim);
    }

    private static byte[] DecodeBase64Body(string bodyBase64)
    {
        byte[] decoded;
        try
        {
            decoded = Convert.FromBase64String(bodyBase64);
        }
        catch (FormatException)
        {
            throw new ArgumentException("body_base64 is not valid base64.");
        }

        return decoded.Length > ScriptedHttpResponses.MaxResponseBodyBytes
            ? throw new ArgumentException($"body_base64 decodes to more than the {ScriptedHttpResponses.MaxResponseBodyBytes} bytes a route holds.")
            : decoded;
    }

    private static Task WriteRoutes(IReadOnlyList<(ScriptedHttpRoute Route, int? Remaining)> routes, IStoreResultWriter writer)
    {
        writer.BeginList("routes");
        foreach (var (route, remaining) in routes)
        {
            writer.BeginItem();
            writer.Text("id", route.Id);
            writer.Text("method", route.Method);
            writer.Text("path", route.PathPattern);
            writer.Number("status", route.Status);
            if (remaining is { } left)
            {
                writer.Number("remaining", left);
            }

            if (route.InterimResponses is { } interim)
            {
                writer.Text("interim", ScriptedInterimResponseText.Write(interim));
            }

            writer.EndItem();
        }

        writer.EndList();
        return Task.CompletedTask;
    }

    private static Task WriteRequests(IReadOnlyList<ScriptedHttpRequest> requests, IStoreResultWriter writer)
    {
        writer.BeginList("requests");
        foreach (var request in requests)
        {
            writer.BeginItem();
            writer.Text("route", request.RouteId);
            writer.Text("method", request.Method);
            writer.Text("target", request.Target);
            writer.Text("headers", string.Join('\n', request.Headers.Select(field => string.Create(CultureInfo.InvariantCulture, $"{field.Key}: {field.Value}"))));
            writer.Text("body", Encoding.UTF8.GetString(request.Body));
            writer.Flag("body_truncated", request.IsBodyTruncated);
            writer.EndItem();
        }

        writer.EndList();
        return Task.CompletedTask;
    }
}
