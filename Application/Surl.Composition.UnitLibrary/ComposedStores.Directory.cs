using Surl.Protocol.Abstractions;
using Surl.Protocol.Ldap;

namespace Surl.Composition;

public sealed partial class ComposedStores
{
    /// <summary>
    /// Reads the LDAP directory back as LDIF, as <see cref="LdapProtocolServer.ExportDirectoryLdif"/> does, every
    /// <c>userPassword</c> value omitted. Publishes nothing and asks no fault rule (ADR-0164, decisions 2, 3 and 9).
    /// </summary>
    /// <returns><see cref="ComposedReadOutcome.Found"/> with the LDIF text;
    /// <see cref="ComposedReadOutcome.NotFound"/> when no <c>ldap</c> or <c>ldaps</c> listen URL is served;
    /// <see cref="ComposedReadOutcome.TooLarge"/> when the text is over <see cref="MaxReadBytes"/> bytes.</returns>
    public ComposedReadResult<string> ReadDirectoryLdif()
    {
        if (ldapServer is null)
        {
            return ComposedReadResult<string>.Failed(ComposedReadOutcome.NotFound, "This instance holds no LDAP directory.");
        }

        var ldif = ldapServer.ExportDirectoryLdif();
        var byteCount = System.Text.Encoding.UTF8.GetByteCount(ldif);
        return byteCount > MaxReadBytes
            ? ComposedReadResult<string>.Failed(ComposedReadOutcome.TooLarge, $"The directory holds {byteCount} bytes of LDIF, more than the {MaxReadBytes} a read returns.")
            : ComposedReadResult<string>.Of(ldif);
    }

    /// <summary>
    /// Adds LDIF content records to the LDAP directory, all or none, as
    /// <see cref="LdapProtocolServer.SeedDirectoryEntries"/> does: never consults the fault plan; publishes
    /// <see cref="StoreChange.Seeded"/> for each entry (ADR-0158 decision 3). A reset drops them.
    /// </summary>
    /// <param name="ldif">LDIF content records (RFC 2849), at most 16 MiB.</param>
    /// <param name="cancellationToken">Cancels the seed before it starts.</param>
    /// <returns>A task that completes once the entries are added.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="ldif"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The text is not LDIF content the directory can add, or no
    /// <c>ldap</c> or <c>ldaps</c> listen URL is served.</exception>
    public Task SeedEntriesAsync(string ldif, CancellationToken cancellationToken) =>
        SeedEntriesAsync(ldif, keepOnReset: false, cancellationToken);

    /// <summary>
    /// Adds LDIF content records to the LDAP directory, all or none, as
    /// <see cref="LdapProtocolServer.SeedDirectoryEntries"/> does, saying whether a reset of
    /// <see cref="StoreKind.Directory"/> returns to them: never consults the fault plan; publishes
    /// <see cref="StoreChange.Seeded"/> for each entry (ADR-0158 decisions 3 and 4).
    /// </summary>
    /// <param name="ldif">LDIF content records (RFC 2849), at most 16 MiB.</param>
    /// <param name="keepOnReset">Whether a reset returns to a directory holding these entries too, beside the
    /// entries loaded at start; they must then be addable to that directory, parents included.
    /// <see langword="false"/> means a reset drops them. No file is written either way.</param>
    /// <param name="cancellationToken">Cancels the seed before it starts.</param>
    /// <returns>A task that completes once the entries are added.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="ldif"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The text is not LDIF content the directory, or for a kept seed
    /// the directory a reset returns to, can add, or no <c>ldap</c> or <c>ldaps</c> listen URL is served.</exception>
    public Task SeedEntriesAsync(string ldif, bool keepOnReset, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var server = ldapServer ?? throw new InvalidOperationException("This instance holds no LDAP directory.");
        server.SeedDirectoryEntries(ldif, keepOnReset);
        return Task.CompletedTask;
    }
}
