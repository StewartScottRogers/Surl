using Surl.Content;
using Surl.Extended.Protocol.DnsQuery;
using Surl.MailStore;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Ldap;

namespace Surl.Composition.Stores;

/// <summary>
/// What the protocol servers keep across connections, loaded after the data directory's lock: the registry holding the
/// one message bus, the mail store, the LDAP server over its directory and the DNS server's zones, which are reached
/// through <see cref="GetStore{T}"/> (ADR-0200 decision 4), and the object metadata index of the content store's served
/// root, which is not a store and stays typed.
/// </summary>
/// <param name="Stores">The registry the stores were loaded into.</param>
/// <param name="ObjectMetadataIndex">The one object metadata index of the content store's served
/// root, which the object-store servers (the S3 server) keep each object's metadata and ETag in.</param>
public sealed record ServiceState(StoreRegistry Stores, ObjectMetadataIndex ObjectMetadataIndex)
{
    /// <summary>Finds the one store whose instance is a <typeparamref name="T"/>, as <see cref="StoreRegistry.GetStore{T}"/> does.</summary>
    /// <typeparam name="T">The type of the store, or of the domain object a built-in registration returns.</typeparam>
    /// <returns>The matching store.</returns>
    public T GetStore<T>()
        where T : class => Stores.GetStore<T>();

    /// <summary>
    /// Makes the state over already-made stores, registered under the names and load order the start gives them.
    /// </summary>
    /// <param name="messageBus">The message bus.</param>
    /// <param name="mailStore">The mail store.</param>
    /// <param name="ldapServer">The LDAP server.</param>
    /// <param name="objectMetadataIndex">The object metadata index.</param>
    /// <param name="dnsZones">The zones the DNS server answers from; none when <see langword="null"/>.</param>
    /// <returns>The state, over a registry of its own.</returns>
    public static ServiceState Of(
        MessageBus.MessageBus messageBus,
        MailboxStore mailStore,
        LdapProtocolServer ldapServer,
        ObjectMetadataIndex objectMetadataIndex,
        DnsZoneSet? dnsZones = null)
    {
        var stores = new StoreRegistry();
        stores.AddBuiltIn(new LoadedServiceStore<MessageBus.MessageBus>(StoreName.Bus, [], messageBus));
        stores.AddBuiltIn(new LoadedServiceStore<MailboxStore>(StoreName.Mail, [StoreName.Bus], mailStore));
        stores.AddBuiltIn(new LoadedServiceStore<LdapProtocolServer>(StoreName.Directory, [StoreName.Mail], ldapServer));
        stores.AddBuiltIn(new LoadedServiceStore<ObjectMetadataIndex>(StoreName.Content, [StoreName.Directory], objectMetadataIndex));
        stores.AddBuiltIn(new LoadedServiceStore<DnsZoneSet>(StoreName.Zones, [StoreName.Content], dnsZones ?? new DnsZoneSet()));
        return new ServiceState(stores, objectMetadataIndex);
    }
}
