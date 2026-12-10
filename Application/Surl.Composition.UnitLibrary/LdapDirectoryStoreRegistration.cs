using Surl.Authentication;
using Surl.Content;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Ldap;

namespace Surl.Composition;

/// <summary>
/// Joins the composed LDAP server's directory to whole-instance reset, snapshot and restore
/// (ADR-0158 decisions 4 to 6), and describes its seed and read operations as data (ADR-0200, decision 5). A
/// directory loaded from <c>--directory</c> is an in-memory copy of a file read once, so reset returns to that
/// copy and nothing is ever written to the file.
/// </summary>
internal static class LdapDirectoryStoreRegistration
{
    private const string NoDirectoryReason = "This instance holds no LDAP directory.";

    /// <summary>
    /// Builds the entry that controls <paramref name="ldapServer"/>'s directory; the directory itself
    /// publishes one <see cref="StoreChange.Reset"/> or <see cref="StoreChange.Restored"/> per run.
    /// </summary>
    /// <param name="ldapServer">The composed LDAP server.</param>
    /// <returns>The entry.</returns>
    public static ComposedStoreRegistration For(LdapProtocolServer ldapServer) =>
        new(
            StoreKind.Directory,
            _ =>
            {
                ldapServer.ResetDirectory();
                return Task.CompletedTask;
            },
            (_, _) =>
            {
                var snapshot = ldapServer.TakeDirectorySnapshot();
                return Task.FromResult(new TakenSnapshot(
                    StoreKind.Directory,
                    snapshot.ByteCount,
                    _ =>
                    {
                        ldapServer.RestoreDirectory(snapshot);
                        return Task.CompletedTask;
                    }));
            })
        {
            LoadsAfter = [StoreName.Mail],
            Operations = [AddEntriesOperation(ldapServer), ReadLdifOperation(ldapServer)],
            Subject = ldapServer,
        };

    /// <summary>
    /// Builds the LDAP server over the directory its <see cref="StoreLoadContext.Folder"/> holds
    /// (<c>directory.ldif</c> in <c>&lt;data directory&gt;/.surl/ldap</c>, ADR-0200 decision 2): the same entries
    /// <see cref="SurlServerComposition.LoadLdapServerAsync"/> loads, empty when the folder holds no file.
    /// </summary>
    /// <param name="context">The folders to read from.</param>
    /// <param name="authenticationPolicy">Judges every bind.</param>
    /// <param name="isTlsUpgradeAvailable">Whether the server offers <c>StartTLS</c>.</param>
    /// <param name="timeProvider">The clock a search's time limit is measured by.</param>
    /// <param name="events">Where the directory publishes its changes; nowhere when <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The server.</returns>
    /// <exception cref="StoreLoadException">The file cannot be read or cannot be the directory.</exception>
    public static async Task<LdapProtocolServer> LoadAsync(
        StoreLoadContext context,
        AuthenticationPolicy authenticationPolicy,
        bool isTlsUpgradeAvailable,
        TimeProvider timeProvider,
        ISurlEventPublisher? events,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var filePath = Path.Join(context.Folder.Description, LdapDirectoryFile.FileName);
        try
        {
            var file = await CopyIntoMemoryAsync(context.Folder, timeProvider, cancellationToken);
            return await LdapProtocolServer.LoadAsync(
                file, authenticationPolicy, authenticationPolicy, timeProvider, isTlsUpgradeAvailable, cancellationToken, events);
        }
        catch (Exception failure) when (failure is LdapDirectoryLoadException or IOException or UnauthorizedAccessException)
        {
            throw new StoreLoadException(filePath, failure.Message);
        }
    }

    private static async Task<LdapDirectoryFile> CopyIntoMemoryAsync(
        IStoreFolder folder, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        using var bytes = new MemoryStream();
        await using (var source = await folder.OpenReadAsync(LdapDirectoryFile.FileName, cancellationToken))
        {
            if (source is not null)
            {
                await source.CopyToAsync(bytes, cancellationToken);
            }
        }

        var fileSystem = new InMemoryContentFileSystem(timeProvider, bytes.Length + InMemoryContentFileSystem.DefaultMaxTotalBytes);
        var file = new LdapDirectoryFile(fileSystem, InMemoryContentFileSystem.RootPath);
        if (bytes.Length > 0)
        {
            await using var target = fileSystem.CreateFileForAsyncWrite(file.FilePath);
            await target.WriteAsync(bytes.ToArray(), cancellationToken);
        }

        return file;
    }

    /// <summary>
    /// Reads the directory back as LDIF, every <c>userPassword</c> omitted.
    /// </summary>
    /// <param name="ldapServer">The composed LDAP server, or <see langword="null"/> when none is served.</param>
    /// <returns>The LDIF, <see cref="ComposedReadOutcome.NotFound"/> without a server or
    /// <see cref="ComposedReadOutcome.TooLarge"/> over <see cref="ComposedStores.MaxReadBytes"/> bytes.</returns>
    public static ComposedReadResult<string> ReadLdif(LdapProtocolServer? ldapServer)
    {
        if (ldapServer is null)
        {
            return ComposedReadResult<string>.Failed(ComposedReadOutcome.NotFound, NoDirectoryReason);
        }

        var ldif = ldapServer.ExportDirectoryLdif();
        var byteCount = System.Text.Encoding.UTF8.GetByteCount(ldif);
        return byteCount > ComposedStores.MaxReadBytes
            ? ComposedReadResult<string>.Failed(ComposedReadOutcome.TooLarge, $"The directory holds {byteCount} bytes of LDIF, more than the {ComposedStores.MaxReadBytes} a read returns.")
            : ComposedReadResult<string>.Of(ldif);
    }

    /// <summary>
    /// Adds LDIF content records to the directory, all or none, never consulting the fault plan.
    /// </summary>
    /// <param name="ldapServer">The composed LDAP server, or <see langword="null"/> when none is served.</param>
    /// <param name="ldif">LDIF content records.</param>
    /// <param name="keepOnReset">Whether a reset returns to a directory holding these entries too.</param>
    /// <param name="cancellationToken">Cancels the seed before it starts.</param>
    /// <returns>A completed task.</returns>
    /// <exception cref="InvalidOperationException">The text cannot be added, or no directory is served.</exception>
    public static Task SeedEntries(LdapProtocolServer? ldapServer, string ldif, bool keepOnReset, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var server = ldapServer ?? throw new InvalidOperationException(NoDirectoryReason);
        server.SeedDirectoryEntries(ldif, keepOnReset);
        return Task.CompletedTask;
    }

    private static StoreOperation AddEntriesOperation(LdapProtocolServer ldapServer) =>
        new(
            "add_entries",
            StoreOperationKind.Seed,
            "Adds LDIF content records to the directory, all or none; keep_on_reset makes a reset return to them too.",
            [
                new StoreArgument("ldif", StoreArgumentType.Text, true, "LDIF content records (RFC 2849), at most 16 MiB."),
                new StoreArgument("keep_on_reset", StoreArgumentType.Flag, false, "Whether a reset returns to a directory holding these entries too."),
            ],
            (arguments, _, cancellationToken) =>
            {
                try
                {
                    return SeedEntries(ldapServer, arguments.Text("ldif")!, arguments.Flag("keep_on_reset"), cancellationToken);
                }
                catch (InvalidOperationException refusal)
                {
                    throw new StoreOperationRefusedException(refusal.Message);
                }
            });

    private static StoreOperation ReadLdifOperation(LdapProtocolServer ldapServer) =>
        new(
            "read_ldif",
            StoreOperationKind.Read,
            "Reads the directory back as LDIF, every userPassword value omitted.",
            [],
            (_, writer, _) =>
            {
                var read = ReadLdif(ldapServer);
                if (!read.IsFound)
                {
                    throw new StoreOperationRefusedException(read.Reason!);
                }

                writer.Text("ldif", read.Value);
                return Task.CompletedTask;
            });
}
