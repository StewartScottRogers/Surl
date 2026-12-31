namespace Surl.Content;

public sealed partial class ContentStore
{
    /// <summary>
    /// Whether a copy or a move from <paramref name="source"/> to <paramref name="destination"/> would take an entry
    /// onto or into itself: after every peer-made link on the way is followed, the two are one location, or one lies
    /// inside the other.
    /// </summary>
    /// <remarks>
    /// The destination is the entry itself: a link that is its last segment is replaced, so its own place counts and
    /// not its target's. Locations on two file systems never overlap. Spelling is compared ordinally, as a rename does.
    /// </remarks>
    /// <param name="source">A mapping this content store returned.</param>
    /// <param name="followsSourceLink">Whether a link that is the source's last segment is read through, as a copy
    /// does, rather than taken itself, as a move does.</param>
    /// <param name="destination">A mapping this content store returned.</param>
    /// <returns><see langword="true"/> when they overlap.</returns>
    /// <exception cref="ArgumentException">A mapping is a refusal.</exception>
    public bool DoPlacesOverlap(ContentPathMapping source, bool followsSourceLink, ContentPathMapping destination)
    {
        RequireLocation(source);
        RequireLocation(destination);
        ContentPathMapping from = followsSourceLink ? source : source.PeerLink ?? source;
        ContentPathMapping to = destination.PeerLink ?? destination;
        return FileSystemOf(from) == FileSystemOf(to)
            && (IsInsideOrAt(from.Location!, to.Location!) || IsInsideOrAt(to.Location!, from.Location!));
    }
}
