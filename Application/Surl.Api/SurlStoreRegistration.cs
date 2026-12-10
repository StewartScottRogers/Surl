using Surl.Protocol.Abstractions;

namespace Surl.Api;

/// <summary>
/// A test's own store (ADR-0200, decision 4), given in <see cref="SurlServerOptions.Stores"/>. It joins the built-in
/// stores after they are built, is loaded, reset, snapshotted and restored with them by its name, and a test's own
/// protocol server (<see cref="SurlProtocolServer"/>) reaches it through <see cref="SurlProtocolServices.GetStore{T}"/>.
/// Add only: a built-in store's name, or a name given twice, is refused at start.
/// </summary>
/// <param name="Name">The store's name, such as <c>calendar</c>; the store <paramref name="Create"/> makes has this name.</param>
/// <param name="Create">
/// Builds the store, once per start, in the order the stores are listed, from the instance's services; it runs after the
/// built-in stores are built and before any test protocol server is created, so it may call
/// <see cref="SurlProtocolServices.GetStore{T}"/> for a built-in store or an earlier one.
/// </param>
public sealed record SurlStoreRegistration(StoreName Name, Func<SurlProtocolServices, ISurlStore> Create);
