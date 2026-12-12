using Surl.Core;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;

namespace Surl.Composition.Stores;

/// <summary>
/// Joins the resumable uploads in progress (<see cref="ResumableUploads"/>) to whole-instance reset, snapshot and restore and
/// describes their operations as data (ADR-0221 decisions 8 and 10): the <c>uploads</c> store, held by an instance that was given
/// <c>--resumable-uploads</c>. Reset empties the book; snapshot keeps every upload with its staged bytes, protocol, metadata and
/// expiry instant, and restore puts them back. Its operations reach every host through the generic store operations
/// (<c>--seed 'uploads:seed_upload;path=/a.bin;length=10;bytes=abc'</c>). No event carries an upload's bytes or metadata.
/// </summary>
public static class ResumableUploadStoreRegistration
{
    private const long ReadLimitBytes = 1024 * 1024;

    private static readonly StoreChangeName Cancelled = new("cancelled");
    private static readonly StoreChangeName Expired = new("expired");

    /// <summary>The store's name, <c>uploads</c>.</summary>
    public static StoreName Name { get; } = new("uploads");

    /// <summary>
    /// Describes the operations over <paramref name="book"/>: <c>seed_upload</c>, <c>cancel_upload</c>, <c>expire_uploads</c>
    /// and <c>clear</c> (seed), <c>list_uploads</c> and <c>read_upload</c> (list, read).
    /// </summary>
    /// <param name="book">The instance's resumable uploads.</param>
    /// <param name="time">The clock that judges expiry.</param>
    /// <param name="identifiers">Where a seeded upload's id comes from, seedable by <c>--random-seed</c>.</param>
    /// <param name="events">Where the store's changes are published.</param>
    /// <returns>The operations.</returns>
    public static IReadOnlyList<StoreOperation> Operations(ResumableUploads book, TimeProvider time, IIdentifierRandom identifiers, ISurlEventPublisher events) =>
    [
        new(
            "seed_upload",
            StoreOperationKind.Seed,
            "Creates a half-uploaded file as a client's creation request and appends would, so a client has something to resume; reports its url and offset.",
            [
                new StoreArgument("path", StoreArgumentType.Text, true, "The request path the finished file is stored at, beginning with a slash."),
                new StoreArgument("length", StoreArgumentType.Integer, true, "The declared length in bytes, 1 or more and more than the bytes given."),
                new StoreArgument("bytes", StoreArgumentType.Bytes, false, "The bytes already staged: the text as UTF-8, or base64 when base64 is true; none when not given."),
                new StoreArgument("base64", StoreArgumentType.Flag, false, "Whether bytes is base64 text."),
                new StoreArgument("protocol", StoreArgumentType.Text, false, "tus (the default) or draft."),
                new StoreArgument("metadata", StoreArgumentType.Text, false, "The tus Upload-Metadata value as a client sends it."),
            ],
            (values, writer, cancellationToken) => Run(cancellationToken, () => Seed(book, time, identifiers, events, values, writer))),
        new(
            "list_uploads",
            StoreOperationKind.List,
            "Lists every upload in progress: url, destination path, protocol, offset, length and the instant it expires; never its bytes.",
            [],
            (_, writer, cancellationToken) => Run(cancellationToken, () => List(book, time, events, writer))),
        new(
            "read_upload",
            StoreOperationKind.List,
            "Reads one upload: its state and its staged bytes as base64, the first 1 MiB at most.",
            [new StoreArgument("id", StoreArgumentType.Text, true, "The upload's url or its id, as list_uploads gives it.")],
            (values, writer, cancellationToken) => Run(cancellationToken, () => Read(book, time, events, values, writer))),
        new(
            "cancel_upload",
            StoreOperationKind.Seed,
            "Removes one upload, as a DELETE of its url does.",
            [new StoreArgument("id", StoreArgumentType.Text, true, "The upload's url or its id.")],
            (values, _, cancellationToken) => Run(cancellationToken, () => Cancel(book, time, events, values))),
        new(
            "expire_uploads",
            StoreOperationKind.Seed,
            "Removes every upload, as an elapsed lifetime would, for a host with no control of the clock; each is published as expired.",
            [],
            (_, _, cancellationToken) => Run(cancellationToken, () => Publish(events, Expired, book.Clear()))),
        new(
            "clear",
            StoreOperationKind.Seed,
            "Removes every upload with its staged bytes, publishing each as cancelled.",
            [],
            (_, _, cancellationToken) => Run(cancellationToken, () => Publish(events, Cancelled, book.Clear()))),
    ];

    /// <summary>Builds the store that resets, snapshots and restores <paramref name="book"/> and publishes every change to it.</summary>
    /// <param name="book">The instance's resumable uploads.</param>
    /// <param name="time">The clock that judges expiry.</param>
    /// <param name="identifiers">Where a seeded upload's id comes from.</param>
    /// <param name="events">Where the store's changes are published.</param>
    /// <returns>The store, which also describes the operations.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static DelegateStoreAdapter For(ResumableUploads book, TimeProvider time, IIdentifierRandom identifiers, ISurlEventPublisher events)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(identifiers);
        ArgumentNullException.ThrowIfNull(events);

        return new DelegateStoreAdapter(
            Name,
            _ =>
            {
                book.Clear();
                events.Publish(new StoreChangedEvent(Name, StoreChange.Reset, string.Empty, null, null));
                return Task.CompletedTask;
            },
            (_, _) =>
            {
                var taken = book.Snapshot();
                return Task.FromResult(new TakenSnapshot(
                    Name,
                    taken.Sum(upload => (long)upload.StagedBytes.Length),
                    _ =>
                    {
                        book.Restore(taken);
                        events.Publish(new StoreChangedEvent(Name, StoreChange.Restored, string.Empty, null, null));
                        return Task.CompletedTask;
                    }));
            })
        {
            Operations = Operations(book, time, identifiers, events),
            Subject = book,
        };
    }

    private static Task Run(CancellationToken cancellationToken, Action run)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            run();
            return Task.CompletedTask;
        }
        catch (ArgumentException refusal)
        {
            throw new StoreOperationRefusedException(refusal.Message);
        }
    }

    private static void Seed(ResumableUploads book, TimeProvider time, IIdentifierRandom identifiers, ISurlEventPublisher events, StoreArgumentValues values, IStoreResultWriter writer)
    {
        var path = values.Text("path")!;
        var length = values.Integer("length")!.Value;
        var protocol = values.Text("protocol") ?? ResumableUploadState.TusProtocol;
        var bytes = StagedBytesOf(values);
        if (!path.StartsWith('/'))
        {
            throw new ArgumentException("The path must begin with a slash.");
        }

        if (protocol is not (ResumableUploadState.TusProtocol or ResumableUploadState.DraftProtocol))
        {
            throw new ArgumentException("The protocol must be tus or draft.");
        }

        if (length < 1 || bytes.Length >= length)
        {
            throw new ArgumentException("The length must be 1 or more and more than the bytes given: a finished upload is a file, not an upload.");
        }

        DropExpired(book, time, events);
        var now = time.GetUtcNow();
        var created = book.Create(NewId(identifiers), path, length, values.Text("metadata"), now, protocol)
            ?? throw new ArgumentException($"{ResumableUploads.MaxUploads} uploads are in progress.");
        if (bytes.Length > 0 && book.Append(created.Id, 0, bytes, now).Outcome != ResumableAppendOutcome.Appended)
        {
            book.Remove(created.Id);
            throw new ArgumentException("The bytes would take the staged bytes of all uploads past their limit.");
        }

        events.Publish(new StoreChangedEvent(Name, StoreChange.Seeded, created.Url, bytes.Length, null));
        writer.Text("url", created.Url);
        writer.Number("offset", bytes.Length);
    }

    private static byte[] StagedBytesOf(StoreArgumentValues values)
    {
        var given = values.Bytes("bytes");
        if (!values.Flag("base64"))
        {
            return given.ToArray();
        }

        try
        {
            return Convert.FromBase64String(System.Text.Encoding.UTF8.GetString(given.Span));
        }
        catch (FormatException)
        {
            throw new ArgumentException("The bytes are not base64 text.");
        }
    }

    private static string NewId(IIdentifierRandom identifiers)
    {
        Span<byte> bytes = stackalloc byte[16];
        identifiers.NextBytes(bytes);

        return Convert.ToHexStringLower(bytes);
    }

    private static void List(ResumableUploads book, TimeProvider time, ISurlEventPublisher events, IStoreResultWriter writer)
    {
        DropExpired(book, time, events);
        writer.BeginList("uploads");
        foreach (var upload in book.Snapshot().Select(kept => kept.State))
        {
            writer.BeginItem();
            WriteState(writer, upload);
            writer.EndItem();
        }

        writer.EndList();
    }

    private static void Read(ResumableUploads book, TimeProvider time, ISurlEventPublisher events, StoreArgumentValues values, IStoreResultWriter writer)
    {
        DropExpired(book, time, events);
        var id = IdOf(values);
        var state = book.Find(id) ?? throw new ArgumentException("There is no such upload.");
        var staged = book.ReadStaged(id)!;
        WriteState(writer, state);
        writer.Flag("truncated", staged.Length > ReadLimitBytes);
        writer.Text("bytes_base64", Convert.ToBase64String(staged, 0, (int)Math.Min(staged.Length, ReadLimitBytes)));
    }

    private static void Cancel(ResumableUploads book, TimeProvider time, ISurlEventPublisher events, StoreArgumentValues values)
    {
        DropExpired(book, time, events);
        var id = IdOf(values);
        if (!book.Remove(id))
        {
            throw new ArgumentException("There is no such upload.");
        }

        Publish(events, Cancelled, [id]);
    }

    private static string IdOf(StoreArgumentValues values)
    {
        var given = values.Text("id")!;

        return given.StartsWith(ResumableUploadState.UrlPrefix, StringComparison.Ordinal) ? given[ResumableUploadState.UrlPrefix.Length..] : given;
    }

    private static void DropExpired(ResumableUploads book, TimeProvider time, ISurlEventPublisher events) =>
        Publish(events, Expired, book.RemoveExpired(time.GetUtcNow()));

    private static void Publish(ISurlEventPublisher events, StoreChangeName change, IReadOnlyList<string> ids)
    {
        foreach (var id in ids)
        {
            events.Publish(new StoreChangedEvent(Name, change, ResumableUploadState.UrlPrefix + id, null, null));
        }
    }

    private static void WriteState(IStoreResultWriter writer, ResumableUploadState state)
    {
        writer.Text("url", state.Url);
        writer.Text("path", state.DestinationPath);
        writer.Text("protocol", state.Protocol);
        writer.Number("offset", state.Offset);
        writer.Number("length", state.Length);
        writer.Text("expires_at", state.ExpiresAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
    }
}
