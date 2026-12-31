namespace Surl.Content;

/// <content>
/// Keeping the link records in <c>&lt;served root&gt;/.surl/links</c> (ADR-0242 decision 9), which a
/// host turns on for a data directory. The file is under <c>.surl</c>, so it is never served.
/// </content>
public sealed partial class ContentStore
{
    /// <summary>
    /// The reason a link records file that does not parse is refused with:
    /// <c>not a link record file</c>.
    /// </summary>
    public const string MalformedLinkRecordsReason = "not a link record file";

    private const string LinkRecordsFileName = "links";

    private const string TemporaryLinkRecordsPrefix = ".links-";

    // Both are read and written only under linksGate.
    private string? linkRecordsPath;
    private Exception? linkRecordsWriteFailure;

    /// <summary>
    /// The full path of the file the link records are kept in; <see langword="null"/> while they are
    /// held in memory only.
    /// </summary>
    public string? LinkRecordsPath
    {
        get
        {
            lock (linksGate)
            {
                return linkRecordsPath;
            }
        }
    }

    /// <summary>
    /// Loads <c>&lt;served root&gt;/.surl/links</c>, when there is one, in place of the links held,
    /// and from then on rewrites it after every change of a link, through <c>.links-&lt;guid&gt;</c>
    /// beside it and <see cref="IContentFileSystem.MoveFileReplacing"/>. A host calls it once, before
    /// it serves, for a data directory only. Its bytes are <see cref="LinkRecordsFormat"/>'s.
    /// </summary>
    /// <remarks>
    /// While <see cref="ContentExposureOptions.AllowPeerLinks"/> is off the file is still checked,
    /// but no link is held or followed and the file is left as it is. A rewrite that fails never
    /// fails the change that caused it: the change stays in memory, the next change writes the whole
    /// file again, and <see cref="SaveUnsavedLinks"/> reports a file still behind.
    /// </remarks>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="LinkRecordsLoadException">The file cannot be read (its message is
    /// <c>The link records could not be read.</c>) or does not parse (its message is
    /// <see cref="MalformedLinkRecordsReason"/>).</exception>
    public async Task LoadAndPersistLinksAsync(CancellationToken cancellationToken)
    {
        string path = StateFilePath(LinkRecordsFileName);
        Dictionary<string, PeerLink> loaded = await ReadLinkRecordsAsync(path, cancellationToken);
        if (!ExposureOptions.AllowPeerLinks)
        {
            return;
        }

        lock (linksGate)
        {
            ReplaceLinks(loaded);
            linkRecordsPath = path;
        }
    }

    /// <summary>
    /// Writes the link records file again when its last rewrite failed, so a host can say so as it
    /// stops. Does nothing when the file is up to date or the links are held in memory only.
    /// </summary>
    /// <exception cref="IOException">The file still cannot be written.</exception>
    public void SaveUnsavedLinks()
    {
        lock (linksGate)
        {
            if (linkRecordsWriteFailure is null)
            {
                return;
            }

            WriteLinkRecords();
            if (linkRecordsWriteFailure is not null)
            {
                throw new IOException($"The link records file {linkRecordsPath} could not be written.", linkRecordsWriteFailure);
            }
        }
    }

    private async Task<Dictionary<string, PeerLink>> ReadLinkRecordsAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            byte[]? bytes = await ReadStateFileAsync(path, cancellationToken);
            return bytes is null ? new Dictionary<string, PeerLink>(StringComparer.Ordinal) : LinkRecordsFormat.Decode(bytes);
        }
        catch (InvalidDataException exception)
        {
            throw new LinkRecordsLoadException(path, MalformedLinkRecordsReason, exception);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new LinkRecordsLoadException(path, "The link records could not be read.", exception);
        }
    }

    // Called under linksGate after a link changed, so the file always ends as the latest change left
    // the links.
    private void WriteLinkRecords()
    {
        if (linkRecordsPath is not null)
        {
            linkRecordsWriteFailure = TryRewriteStateFile(linkRecordsPath, TemporaryLinkRecordsPrefix, LinkRecordsFormat.Encode(linksByKey));
        }
    }
}
