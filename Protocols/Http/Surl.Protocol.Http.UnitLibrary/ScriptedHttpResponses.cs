using System.Globalization;
using Surl.HttpServing;

namespace Surl.Protocol.Http;

/// <summary>
/// The scripted HTTP answers of one instance and the requests they answered (ADR-0201): routes a test adds, matched in
/// the order added against each request after faults, the login and the upload limit and before the content store.
/// With no route every request is answered as it always was. Safe for use from many connections.
/// </summary>
public sealed class ScriptedHttpResponses
{
    /// <summary>The most routes held at once.</summary>
    public const int MaxRoutes = 1000;

    /// <summary>The longest response body of a route, in bytes.</summary>
    public const int MaxResponseBodyBytes = 1024 * 1024;

    /// <summary>The most request body bytes kept for one request; more is cut.</summary>
    public const int MaxRequestBodyBytes = 1024 * 1024;

    /// <summary>The most requests kept; the oldest is dropped past it.</summary>
    public const int MaxRecordedRequests = 1000;

    /// <summary>The most interim responses one route sends.</summary>
    public const int MaxInterimResponses = 8;

    /// <summary>The most fields one interim response holds.</summary>
    public const int MaxInterimFields = 16;

    /// <summary>The most characters the interim responses of one route hold, counted as the argument text would be.</summary>
    public const int MaxInterimCharacters = 8192;

    private static readonly string[] InterimRefusedFields =
    [
        "content-length", "content-type", "content-encoding", "content-range", "trailer",
        "connection", "keep-alive", "proxy-connection", "transfer-encoding", "te", "upgrade",
    ];

    private static readonly string[] ReservedHeaders = ["content-length", "transfer-encoding", "connection", "content-type"];

    private readonly object gate = new();
    private readonly List<Held> routes = [];
    private readonly List<ScriptedHttpRequest> requests = [];
    private int added;

    /// <summary>Adds a route after the ones held.</summary>
    /// <param name="method">The method to match, any case, or <c>*</c>.</param>
    /// <param name="pathPattern">The path pattern, starting with <c>/</c>, or <c>*</c> alone.</param>
    /// <param name="status">The status, 200 to 599.</param>
    /// <param name="body">The response body text; null or empty for none.</param>
    /// <param name="contentType">The body's content type; null for plain text.</param>
    /// <param name="headers">Header fields, one <c>Name: value</c> per line; null for none.</param>
    /// <param name="times">How many requests it answers; null for all.</param>
    /// <param name="keepOnReset">Whether a reset keeps it.</param>
    /// <returns>The route added.</returns>
    /// <exception cref="ArgumentException">An argument is one a route cannot hold; the message says which.</exception>
    public ScriptedHttpRoute Add(string method, string pathPattern, int status, string? body, string? contentType, string? headers, int? times, bool keepOnReset)
    =>
        Add(method, pathPattern, status, body, contentType, headers, times, keepOnReset, null);

    /// <summary>Adds a route after the ones held that sends interim (1xx) responses before its final answer (ADR-0201 amendment, BL-2825).</summary>
    /// <param name="method">The method to match, any case, or <c>*</c>.</param>
    /// <param name="pathPattern">The path pattern, starting with <c>/</c>, or <c>*</c> alone.</param>
    /// <param name="status">The status, 200 to 599.</param>
    /// <param name="body">The response body text; null or empty for none.</param>
    /// <param name="contentType">The body's content type; null for plain text.</param>
    /// <param name="headers">Header fields, one <c>Name: value</c> per line; null for none.</param>
    /// <param name="times">How many requests it answers; null for all.</param>
    /// <param name="keepOnReset">Whether a reset keeps it.</param>
    /// <param name="interim">The interim responses in the order sent; null or empty for none. At most <see cref="MaxInterimResponses"/>, each 100 to 199 except 101 with at most <see cref="MaxInterimFields"/> fields.</param>
    /// <returns>The route added.</returns>
    /// <exception cref="ArgumentException">An argument is one a route cannot hold; the message says which.</exception>
    public ScriptedHttpRoute Add(string method, string pathPattern, int status, string? body, string? contentType, string? headers, int? times, bool keepOnReset, IReadOnlyList<HttpInterimResponse>? interim) =>
        AddRoute(method, pathPattern, status, System.Text.Encoding.UTF8.GetBytes(body ?? string.Empty), contentType, headers, times, keepOnReset, interim);

    /// <summary>Adds a route after the ones held whose response body is exactly the bytes given, whatever they hold.</summary>
    /// <param name="method">The method to match, any case, or <c>*</c>.</param>
    /// <param name="pathPattern">The path pattern, starting with <c>/</c>, or <c>*</c> alone.</param>
    /// <param name="status">The status, 200 to 599.</param>
    /// <param name="body">The response body bytes, copied; empty for none.</param>
    /// <param name="contentType">The body's content type; null for plain text.</param>
    /// <param name="headers">Header fields, one <c>Name: value</c> per line; null for none.</param>
    /// <param name="times">How many requests it answers; null for all.</param>
    /// <param name="keepOnReset">Whether a reset keeps it.</param>
    /// <returns>The route added.</returns>
    /// <exception cref="ArgumentException">An argument is one a route cannot hold; the message says which.</exception>
    public ScriptedHttpRoute AddBytesBody(string method, string pathPattern, int status, ReadOnlyMemory<byte> body, string? contentType, string? headers, int? times, bool keepOnReset) =>
        AddBytesBody(method, pathPattern, status, body, contentType, headers, times, keepOnReset, null);

    /// <summary>Adds a route after the ones held whose response body is exactly the bytes given and that sends interim (1xx) responses before its final answer.</summary>
    /// <param name="method">The method to match, any case, or <c>*</c>.</param>
    /// <param name="pathPattern">The path pattern, starting with <c>/</c>, or <c>*</c> alone.</param>
    /// <param name="status">The status, 200 to 599.</param>
    /// <param name="body">The response body bytes, copied; empty for none.</param>
    /// <param name="contentType">The body's content type; null for plain text.</param>
    /// <param name="headers">Header fields, one <c>Name: value</c> per line; null for none.</param>
    /// <param name="times">How many requests it answers; null for all.</param>
    /// <param name="keepOnReset">Whether a reset keeps it.</param>
    /// <param name="interim">The interim responses in the order sent; null or empty for none, with the limits of <see cref="Add(string, string, int, string?, string?, string?, int?, bool, IReadOnlyList{HttpInterimResponse}?)"/>.</param>
    /// <returns>The route added.</returns>
    /// <exception cref="ArgumentException">An argument is one a route cannot hold; the message says which.</exception>
    public ScriptedHttpRoute AddBytesBody(string method, string pathPattern, int status, ReadOnlyMemory<byte> body, string? contentType, string? headers, int? times, bool keepOnReset, IReadOnlyList<HttpInterimResponse>? interim) =>
        AddRoute(method, pathPattern, status, body.ToArray(), contentType, headers, times, keepOnReset, interim);

    private ScriptedHttpRoute AddRoute(string method, string pathPattern, int status, byte[] bodyBytes, string? contentType, string? headers, int? times, bool keepOnReset, IReadOnlyList<HttpInterimResponse>? interimResponses)
    {
        var upperMethod = ReadMethod(method);
        ReadPathPattern(pathPattern);
        if (status is < 200 or > 599)
        {
            throw new ArgumentException("The status must be 200 to 599.", nameof(status));
        }

        if (bodyBytes.Length > MaxResponseBodyBytes)
        {
            throw new ArgumentException($"The body holds {bodyBytes.Length} bytes, more than the {MaxResponseBodyBytes} a route holds.", "body");
        }

        if (bodyBytes.Length > 0 && status is 204 or 205 or 304)
        {
            throw new ArgumentException($"A {status} answer has no body.", "body");
        }

        if (contentType is not null && !IsFieldValue(contentType))
        {
            throw new ArgumentException("The content type must be one line of text.", nameof(contentType));
        }

        if (times is < 1)
        {
            throw new ArgumentException("The times must be 1 or more.", nameof(times));
        }

        var fields = ReadHeaders(headers);
        var interim = ReadInterimResponses(interimResponses);
        lock (gate)
        {
            if (routes.Count >= MaxRoutes)
            {
                throw new ArgumentException($"The instance already holds {MaxRoutes} routes.", nameof(method));
            }

            added++;
            var route = new ScriptedHttpRoute(
                "r" + added.ToString(CultureInfo.InvariantCulture), upperMethod, pathPattern, status, bodyBytes, contentType, fields, times, keepOnReset, interim);
            routes.Add(new Held(route, times));
            return route;
        }
    }

    /// <summary>The routes held, in the order they are matched, each with the answers it has left (null for no limit).</summary>
    public IReadOnlyList<(ScriptedHttpRoute Route, int? Remaining)> Routes
    {
        get
        {
            lock (gate)
            {
                return [.. routes.Select(held => (held.Route, held.Remaining))];
            }
        }
    }

    /// <summary>The requests the routes answered, oldest first.</summary>
    public IReadOnlyList<ScriptedHttpRequest> Requests
    {
        get
        {
            lock (gate)
            {
                return [.. requests];
            }
        }
    }

    /// <summary>Finds the first route that matches and still has answers left, and counts the answer against it.</summary>
    /// <param name="method">The request's method.</param>
    /// <param name="path">The request's path, without its query.</param>
    /// <returns>The route, or <see langword="null"/> when none matches.</returns>
    public ScriptedHttpRoute? Match(string method, string path)
    {
        lock (gate)
        {
            foreach (var held in routes)
            {
                if (held.Remaining != 0 && MatchesMethod(held.Route.Method, method) && MatchesPath(held.Route.PathPattern, path))
                {
                    held.Remaining--;
                    return held.Route;
                }
            }

            return null;
        }
    }

    /// <summary>Keeps a request a route answered, dropping the oldest past <see cref="MaxRecordedRequests"/>.</summary>
    /// <param name="request">The request.</param>
    public void Record(ScriptedHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        lock (gate)
        {
            requests.Add(request);
            if (requests.Count > MaxRecordedRequests)
            {
                requests.RemoveAt(0);
            }
        }
    }

    /// <summary>Drops every route not kept on reset, restores the counts of those kept and forgets every recorded request.</summary>
    public void Reset()
    {
        lock (gate)
        {
            routes.RemoveAll(held => !held.Route.KeepOnReset);
            routes.ForEach(held => held.Remaining = held.Route.Times);
            requests.Clear();
        }
    }

    /// <summary>Takes the routes with what is left of their counts, and the recorded requests.</summary>
    /// <returns>The way to put them back, and the snapshot's size in bytes.</returns>
    public (Action Restore, long ByteCount) TakeSnapshot()
    {
        lock (gate)
        {
            var heldRoutes = routes.Select(held => new Held(held.Route, held.Remaining)).ToList();
            var heldRequests = requests.ToList();
            var heldAdded = added;
            var bytes = routes.Sum(held => (long)held.Route.Body.Length) + requests.Sum(request => (long)request.Body.Length);
            return (() => Restore(heldRoutes, heldRequests, heldAdded), bytes);
        }
    }

    private void Restore(List<Held> heldRoutes, List<ScriptedHttpRequest> heldRequests, int heldAdded)
    {
        lock (gate)
        {
            routes.Clear();
            routes.AddRange(heldRoutes.Select(held => new Held(held.Route, held.Remaining)));
            requests.Clear();
            requests.AddRange(heldRequests);
            added = heldAdded;
        }
    }

    private static bool MatchesMethod(string routeMethod, string method) =>
        routeMethod == "*" || routeMethod == method || (routeMethod == "GET" && method == "HEAD");

    internal static bool MatchesPath(string pattern, string path)
    {
        var patternAt = 0;
        var pathAt = 0;
        var starAt = -1;
        var resumeAt = 0;
        while (pathAt < path.Length)
        {
            if (patternAt < pattern.Length && pattern[patternAt] == '*')
            {
                starAt = patternAt++;
                resumeAt = pathAt;
            }
            else if (patternAt < pattern.Length && pattern[patternAt] == path[pathAt])
            {
                patternAt++;
                pathAt++;
            }
            else if (starAt >= 0)
            {
                patternAt = starAt + 1;
                pathAt = ++resumeAt;
            }
            else
            {
                return false;
            }
        }

        while (patternAt < pattern.Length && pattern[patternAt] == '*')
        {
            patternAt++;
        }

        return patternAt == pattern.Length;
    }

    private static string ReadMethod(string method)
    {
        ArgumentNullException.ThrowIfNull(method);
        if (method == "*")
        {
            return method;
        }

        return method.Length > 0 && method.All(character => char.IsAsciiLetterOrDigit(character) || character == '-')
            ? method.ToUpperInvariant()
            : throw new ArgumentException("The method must be a token such as GET or POST, or *.", nameof(method));
    }

    private static void ReadPathPattern(string pathPattern)
    {
        ArgumentNullException.ThrowIfNull(pathPattern);
        var isPath = pathPattern.StartsWith('/') && pathPattern.All(character => character is > ' ' and < (char)127 && character != '?');
        if (pathPattern != "*" && !isPath)
        {
            throw new ArgumentException("The path must start with / and hold no space, control character or ?, or be * alone.", nameof(pathPattern));
        }
    }

    private static List<KeyValuePair<string, string>> ReadHeaders(string? headers)
    {
        var fields = new List<KeyValuePair<string, string>>();
        foreach (var line in (headers ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = line.TrimEnd('\r');
            var colon = trimmed.IndexOf(':', StringComparison.Ordinal);
            var name = colon > 0 ? trimmed[..colon] : string.Empty;
            if (name.Length == 0 || !name.All(character => char.IsAsciiLetterOrDigit(character) || character == '-'))
            {
                throw new ArgumentException($"The header line '{trimmed}' must be Name: value.", nameof(headers));
            }

            if (ReservedHeaders.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"The header {name} is set by the server (use content_type for Content-Type).", nameof(headers));
            }

            var value = trimmed[(colon + 1)..].Trim();
            fields.Add(new(name, IsFieldValue(value) ? value : throw new ArgumentException($"The value of {name} must be one line of text.", nameof(headers))));
        }

        return fields;
    }

    private static List<HttpInterimResponse>? ReadInterimResponses(IReadOnlyList<HttpInterimResponse>? interimResponses)
    {
        if (interimResponses is null || interimResponses.Count == 0)
        {
            return null;
        }

        if (interimResponses.Count > MaxInterimResponses)
        {
            throw new ArgumentException($"The interim holds {interimResponses.Count} responses, more than the {MaxInterimResponses} a route holds.", "interim");
        }

        var characters = 0;
        var kept = new List<HttpInterimResponse>();
        for (var position = 0; position < interimResponses.Count; position++)
        {
            var response = interimResponses[position] ?? throw new ArgumentException($"Interim response {position + 1} is missing.", "interim");
            var fields = ReadInterimFields(response, position + 1);
            characters += 3 + fields.Sum(field => field.Key.Length + field.Value.Length + 3);
            kept.Add(new HttpInterimResponse(response.Status, fields));
        }

        return characters > MaxInterimCharacters
            ? throw new ArgumentException($"The interim holds {characters} characters, more than the {MaxInterimCharacters} a route holds.", "interim")
            : kept;
    }

    private static List<KeyValuePair<string, string>> ReadInterimFields(HttpInterimResponse response, int position)
    {
        if (response.Status.Code is < 100 or > 199 or 101)
        {
            throw new ArgumentException($"Interim response {position} has a status outside 100 to 199 or is 101, which is not interim.", "interim");
        }

        if (response.Fields.Count > MaxInterimFields)
        {
            throw new ArgumentException($"Interim response {position} holds {response.Fields.Count} fields, more than the {MaxInterimFields} it may.", "interim");
        }

        var fields = new List<KeyValuePair<string, string>>();
        foreach (var field in response.Fields)
        {
            var validName = field.Key.Length > 0 && field.Key.All(character => char.IsAsciiLetterOrDigit(character) || character == '-');
            if (!validName)
            {
                throw new ArgumentException($"Interim response {position} has a field with a bad name.", "interim");
            }

            if (InterimRefusedFields.Contains(field.Key, StringComparer.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"Interim response {position} has the field {field.Key}, which a 1xx response cannot carry.", "interim");
            }

            if (!IsFieldValue(field.Value))
            {
                throw new ArgumentException($"The value of {field.Key} in interim response {position} must be one line of text.", "interim");
            }

            fields.Add(new(field.Key, field.Value.Trim()));
        }

        return fields;
    }

    private static bool IsFieldValue(string value) => value.All(character => character is not ('\r' or '\n' or '\0'));

    private sealed class Held(ScriptedHttpRoute route, int? remaining)
    {
        public ScriptedHttpRoute Route { get; } = route;

        public int? Remaining { get; set; } = remaining;
    }
}
