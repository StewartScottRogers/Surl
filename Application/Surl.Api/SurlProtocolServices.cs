using Surl.Authentication;
using Surl.Composition;
using Surl.Composition.Stores;
using Surl.Content;
using Surl.MailStore;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

/// <summary>
/// What a test's own protocol server (<see cref="SurlProtocolServer"/>) is built from: the instance's stores, its
/// accounts and its clock (ADR-0124, decision 2), the same objects the built-in servers share, so a cross-protocol
/// test sees one store.
/// </summary>
public sealed class SurlProtocolServices
{
    private readonly IAdditionalStoreServices services;

    internal SurlProtocolServices(IAdditionalStoreServices services)
    {
        this.services = services;
        ContentStore = services.GetStore<Surl.Content.ContentStore>();
        MailStore = services.GetStore<Surl.MailStore.MailboxStore>();
        MessageBus = services.GetStore<MessageBus.MessageBus>();
        AuthenticationPolicy = services.AuthenticationPolicy;
        TimeProvider = services.TimeProvider;
        Events = services.Events;
    }

    /// <summary>Gets the content store the file-serving servers serve.</summary>
    public ContentStore ContentStore { get; }

    /// <summary>Gets the mail store the SMTP server delivers into and the IMAP and POP3 servers serve.</summary>
    public MailboxStore MailStore { get; }

    /// <summary>Gets the message bus the messaging servers share.</summary>
    public MessageBus.MessageBus MessageBus { get; }

    /// <summary>Gets the instance's event stream: a test's own store publishes its changes here (a <see cref="StoreChangedEvent"/> with its own change name), so they reach the record, the hooks and the control endpoint like any store's.</summary>
    public ISurlEventPublisher Events { get; }

    /// <summary>Gets the policy logins are judged by: every account, as <see cref="SurlServerOptions.Accounts"/> and the rest give them.</summary>
    public AuthenticationPolicy AuthenticationPolicy { get; }

    /// <summary>Finds the one store of the instance that is a <typeparamref name="T"/> (ADR-0200, decision 4): a test's own store, or the domain object of a built-in one.</summary>
    /// <typeparam name="T">The type of the store.</typeparam>
    /// <returns>The matching store.</returns>
    /// <exception cref="InvalidOperationException">No store is a <typeparamref name="T"/>, or several are.</exception>
    public T GetStore<T>()
        where T : class => services.GetStore<T>();

    /// <summary>Gets the one clock, <see cref="SurlServerOptions.TimeProvider"/>.</summary>
    public TimeProvider TimeProvider { get; }
}
