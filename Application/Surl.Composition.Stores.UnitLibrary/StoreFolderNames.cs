using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The folder names under <c>.surl</c> a built-in store or the data directory's lock owns, and the rule a host's own store's
/// folder name follows (ADR-0200, decisions 2 and 4): a folder name is a <see cref="StoreName"/>, so it cannot leave
/// <c>.surl</c>, and it is not one a built-in store loads from or saves to.
/// </summary>
public static class StoreFolderNames
{
    /// <summary>The mail store's folder under <c>.surl</c>: <c>mail</c>.</summary>
    public const string Mail = "mail";

    /// <summary>The LDAP directory's folder under <c>.surl</c>: <c>ldap</c>.</summary>
    public const string Ldap = "ldap";

    /// <summary>The DNS zones' folder under <c>.surl</c>: <c>dns</c>.</summary>
    public const string Dns = "dns";

    /// <summary>The content store's owner records file under <c>.surl</c>: <c>owners</c>.</summary>
    public const string OwnersFile = "owners";

    /// <summary>The content store's link records file under <c>.surl</c>: <c>links</c>.</summary>
    public const string LinksFile = "links";

    /// <summary>The data directory's lock file under <c>.surl</c>: <c>lock</c>.</summary>
    public const string LockFile = "lock";

    // Each built-in store's folder, then the owner and link records files and the data directory lock's file. A built-in store with no folder of its own takes its
    // name as the folder (the load walk's rule), so the well-known store names are reserved as folders too.
    private static readonly HashSet<string> Reserved = new(StringComparer.Ordinal)
    {
        MessageBus.MessageBusFiles.StateFolderName,
        Mail,
        Ldap,
        ObjectMetadataIndex.ObjectsFolderName,
        Dns,
        Extended.Protocol.Amqp0.Amqp0ExchangeFiles.StateFolderName,
        OwnersFile,
        LinksFile,
        LockFile,
    };

    /// <summary>Says why a store's folder under <c>.surl</c> is refused.</summary>
    /// <param name="store">The store a host adds.</param>
    /// <returns>The refusal's text, or <see langword="null"/> when the store's folder is its own.</returns>
    public static string? RefusalFor(ISurlStore store)
    {
        var folder = store.FolderName ?? store.Name.Text;
        if (!StoreName.TryCreate(folder, out _))
        {
            return $"The store '{store.Name.Text}' has the folder name '{folder}', which is not snake_case ASCII "
                + $"(a-z, 0-9, _), starting with a letter, 1 to {StoreName.MaximumLength} characters.";
        }

        return Reserved.Contains(folder) || StoreName.WellKnown.Any(known => known.Text == folder)
            ? $"The store '{store.Name.Text}' has the folder name '{folder}', which a built-in store uses."
            : null;
    }
}
