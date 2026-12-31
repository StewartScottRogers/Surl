namespace Surl.Content;

/// <summary>
/// What became of a link <see cref="ContentStore.CreateLink(ContentPathMapping, ReadOnlySpan{byte})"/>
/// or <see cref="ContentStore.CreateLinkForTheTest(string, string)"/> was asked to make (ADR-0242
/// decision 7). Each member but <see cref="Created"/> makes and publishes nothing.
/// </summary>
public enum ContentLinkResult
{
    /// <summary>The link is kept.</summary>
    Created = 0,

    /// <summary><see cref="ContentExposureOptions.AllowPeerLinks"/> is off.</summary>
    LinksOff = 1,

    /// <summary>
    /// Uploads are off, or the link's path is hidden, lies under <c>/.surl</c>, ends in <c>/</c>, or
    /// is in a share the caller may not write.
    /// </summary>
    NotPermitted = 2,

    /// <summary>The link's path was refused, or the directory it belongs in does not exist.</summary>
    NoSuchDirectory = 3,

    /// <summary>A file, directory or link is already at the link's path.</summary>
    Exists = 4,

    /// <summary>The target is one a link may not have (ADR-0242 decision 4).</summary>
    RefusedTarget = 5,

    /// <summary>The store already keeps <see cref="ContentStore.MaxPeerLinks"/> links.</summary>
    TooManyLinks = 6,
}
