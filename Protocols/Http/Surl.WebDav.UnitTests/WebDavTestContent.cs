using System.Text;
using System.Xml.Linq;
using Surl.Content;

namespace Surl.WebDav;

/// <summary>
/// A served folder in memory and the helpers that read a multistatus answer, for the tests of this project.
/// </summary>
internal static class WebDavTestContent
{
    public static readonly DateTimeOffset Modified = new(2026, 12, 11, 1, 2, 3, 456, TimeSpan.Zero);

    public static readonly ContentCaller Caller = ContentCaller.Anonymous("http");

    private static readonly XNamespace Dav = "DAV:";

    /// <summary>
    /// A store serving <c>/readme.txt</c> (5 bytes), <c>/a b.txt</c> (2 bytes), <c>/.hidden</c> and <c>/docs/note.md</c>.
    /// </summary>
    public static ContentStore Store(ContentExposureOptions? options = null, Action<InMemoryContentFileSystem>? arrange = null)
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        string root = InMemoryContentFileSystem.RootPath;
        fileSystem.CreateDirectory(Path.Join(root, "docs"));
        fileSystem.SetLastWriteTimeUtc(Path.Join(root, "docs"), Modified);
        AddFile(fileSystem, Path.Join(root, "readme.txt"), "hello");
        AddFile(fileSystem, Path.Join(root, "a b.txt"), "hi");
        AddFile(fileSystem, Path.Join(root, ".hidden"), "x");
        AddFile(fileSystem, Path.Join(root, "docs", "note.md"), "# note");
        arrange?.Invoke(fileSystem);
        return new ContentStore(root, fileSystem, options ?? new ContentExposureOptions());
    }

    public static void AddFile(InMemoryContentFileSystem fileSystem, string path, string text)
    {
        using (Stream stream = fileSystem.CreateFileForAsyncWrite(path))
        {
            stream.Write(Encoding.UTF8.GetBytes(text));
        }

        fileSystem.SetLastWriteTimeUtc(path, Modified);
    }

    public static WebDavRequest Request(string path, string? depth, string? body = null) =>
        new(path, depth, body is null ? [] : Encoding.UTF8.GetBytes(body), Caller);

    public static XDocument Parse(WebDavAnswer answer) => XDocument.Parse(Encoding.UTF8.GetString(answer.Body));

    public static string FieldOf(WebDavAnswer answer, string name) => answer.Fields.Single(field => field.Key == name).Value;

    /// <summary>The hrefs of the answer's responses, in order.</summary>
    public static string[] Hrefs(WebDavAnswer answer) =>
        [.. Parse(answer).Root!.Elements(Dav + "response").Select(response => response.Element(Dav + "href")!.Value)];

    /// <summary>The one response of the answer whose href is <paramref name="href"/>.</summary>
    public static XElement ResponseOf(WebDavAnswer answer, string href) =>
        Parse(answer).Root!.Elements(Dav + "response").Single(response => response.Element(Dav + "href")!.Value == href);

    /// <summary>The names of the properties in the propstat of <paramref name="response"/> that has <paramref name="status"/>.</summary>
    public static string[] PropertyNames(XElement response, string status) =>
        [.. PropstatOf(response, status).Element(Dav + "prop")!.Elements().Select(property => property.Name.LocalName)];

    public static XElement Property(XElement response, string status, string localName) =>
        PropstatOf(response, status).Element(Dav + "prop")!.Elements().Single(property => property.Name == Dav + localName);

    public static XElement PropstatOf(XElement response, string status) =>
        response.Elements(Dav + "propstat").Single(propstat => propstat.Element(Dav + "status")!.Value == status);
}
