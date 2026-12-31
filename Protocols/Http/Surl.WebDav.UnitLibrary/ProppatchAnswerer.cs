using System.Xml.Linq;
using Surl.Content;

namespace Surl.WebDav;

/// <summary>
/// Answers a <c>PROPPATCH</c> by setting and removing dead properties of a served resource (RFC 4918 section 9.2,
/// ADR-0213 decisions 5 and 6).
/// </summary>
/// <remarks>
/// <para>
/// The answer is <c>207 Multi-Status</c>: one <c>D:response</c> for the resource, with one <c>propstat</c> per status, in
/// ascending status order. All or nothing (section 9.2.1): when every instruction can be applied each is <c>200</c> and
/// the properties are changed; otherwise nothing changes, the instruction that cannot be applied has its own status and
/// every other one is <c>424 Failed Dependency</c>. A property in the <c>DAV:</c> namespace is a live (protected)
/// property and is <c>403</c> with the <c>cannot-modify-protected-property</c> precondition. A dead property past a limit
/// of <see cref="WebDavState"/> is <c>507</c>. A <c>remove</c> of a property the resource lacks succeeds.
/// </para>
/// <para>
/// A body over 1 MiB is <c>413</c>; a body that is not a <c>propertyupdate</c> is <c>400</c>; a malformed path is
/// <c>400</c>, an overlong one <c>414</c>, a refused one <c>403</c> and a path that maps to nothing <c>404</c>. A resource
/// that is locked is <c>423</c> unless the <c>If</c> field submits the lock's token (<see cref="WebDavLockGuard"/>). A plain
/// error has no body: the HTTP server writes its own error text. Whether writes are allowed at all
/// (<c>--allow-uploads</c>, the login) is the HTTP server's rule, applied before this answerer runs.
/// </para>
/// </remarks>
/// <param name="store">The content store the path is checked against.</param>
/// <param name="state">The dead properties.</param>
public sealed class ProppatchAnswerer(ContentStore store, WebDavState state)
{
    private readonly ContentStore store = store ?? throw new ArgumentNullException(nameof(store));
    private readonly WebDavState state = state ?? throw new ArgumentNullException(nameof(state));
    private readonly WebDavLockGuard guard = new(state, store);

    /// <summary>
    /// Answers a <c>PROPPATCH</c>.
    /// </summary>
    /// <param name="request">The path and body; the <c>Depth</c> field is not read.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
    public WebDavAnswer Answer(WebDavRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Body.Length > WebDavXml.MaxBodyBytes)
        {
            return WebDavWriteTarget.Plain(413);
        }

        if (ProppatchBodyReader.Read(request.Body) is not { } instructions)
        {
            return WebDavWriteTarget.Plain(400);
        }

        if (WebDavWriteTarget.RefusalOf(store, request, out ContentPathMapping mapping) is { } refusal)
        {
            return refusal;
        }

        if (store.GetEntryStatus(mapping) is not { } status)
        {
            return WebDavWriteTarget.Plain(404);
        }

        return guard.RefusalOf(request, WebDavWriteKind.ChangesResource, WebDavWriteTarget.ETagOf(status))
            ?? Multistatus(request.RequestPath, status.Kind == ContentEntryKind.Directory, instructions, StatusesOf(request, instructions));
    }

    private int[] StatusesOf(WebDavRequest request, IReadOnlyList<DeadPropertyInstruction> instructions)
    {
        int[] statuses = [.. instructions.Select(instruction => instruction.Property.Name.Namespace == WebDavNames.Dav ? 403 : 424)];
        if (statuses.Contains(403))
        {
            return statuses;
        }

        string key = WebDavPlace.Of(store, request.RequestPath, request.Caller).ResourceKey;
        int refused = state.Apply(key, instructions, exchangeId: request.Caller.ExchangeId);
        if (refused >= 0)
        {
            statuses[refused] = 507;
            return statuses;
        }

        return [.. statuses.Select(_ => 200)];
    }

    private static WebDavAnswer Multistatus(string requestPath, bool isCollection, IReadOnlyList<DeadPropertyInstruction> instructions, int[] statuses)
    {
        IEnumerable<XElement> propstats = Enumerable.Range(0, instructions.Count)
            .GroupBy(index => statuses[index])
            .OrderBy(group => group.Key)
            .Select(group => Propstat(group.Key, group.Select(index => instructions[index].Property.Name)));
        XElement response = new(WebDavNames.Response, new XElement(WebDavNames.Href, WebDavHref.Of(requestPath, isCollection)), propstats);
        return WebDavWriteTarget.Xml(207, MultistatusWriter.Write([response]));
    }

    private static XElement Propstat(int statusCode, IEnumerable<XName> names)
    {
        var propstat = new XElement(
            WebDavNames.Propstat,
            new XElement(WebDavNames.Prop, names.Select(name => new XElement(name))),
            new XElement(WebDavNames.Status, StatusLineOf(statusCode)));
        if (statusCode == 403)
        {
            propstat.Add(new XElement(WebDavNames.Error, new XElement(WebDavNames.CannotModifyProtectedProperty)));
        }

        return propstat;
    }

    private static string StatusLineOf(int statusCode) => statusCode switch
    {
        200 => "HTTP/1.1 200 OK",
        403 => "HTTP/1.1 403 Forbidden",
        424 => "HTTP/1.1 424 Failed Dependency",
        _ => "HTTP/1.1 507 Insufficient Storage",
    };
}
