namespace Surl.WebDav;

/// <summary>What a write does to the resource it names, which decides whose lock tokens it must submit (RFC 4918 section 7).</summary>
public enum WebDavWriteKind
{
    /// <summary>It changes a resource that exists (<c>PROPPATCH</c>, a <c>PUT</c> over a file): the locks on it and above it.</summary>
    ChangesResource,

    /// <summary>It adds a member to a collection (<c>MKCOL</c>, a <c>PUT</c> of a new file): those, and the locks on the collection it joins.</summary>
    AddsMember,

    /// <summary>It removes a resource and all under it (<c>DELETE</c>): those, the locks on the collection it leaves, and the locks on everything below.</summary>
    RemovesTree,
}
