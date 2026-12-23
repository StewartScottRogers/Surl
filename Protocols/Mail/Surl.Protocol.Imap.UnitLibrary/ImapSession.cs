using System.Globalization;
using System.Text;
using Surl.LineProtocol;
using Surl.MailStore;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Imap;

/// <summary>
/// One IMAP connection's session (ADR-0055): the greeting, then every command answered in order
/// until <c>LOGOUT</c>, the peer's close, or a limit.
/// </summary>
internal sealed partial class ImapSession
{
    // STATUS's items (ADR-0055, decision 5): RECENT is always 0, since \Recent is not kept.
    private static readonly Dictionary<string, Func<MailboxSnapshot, long>> StatusItems = new(StringComparer.Ordinal)
    {
        ["MESSAGES"] = snapshot => snapshot.Messages.Count,
        ["RECENT"] = _ => 0,
        ["UIDNEXT"] = snapshot => snapshot.NextUid,
        ["UIDVALIDITY"] = snapshot => snapshot.UidValidity,
        ["UNSEEN"] = snapshot => snapshot.Messages.Count(message => !message.Flags.HasFlag(MailFlags.Seen)),
    };

    private static readonly ImapResponse InvalidArguments = ImapResponse.Only(ImapResponses.InvalidArguments);
    private static readonly string LoginCompleted = ImapResponses.Completed("LOGIN");

    private readonly IConnection connection;
    private readonly ExchangeContext context;
    private readonly ImapCommandReader commandReader;
    private readonly IAuthenticationPolicy authenticationPolicy;
    private readonly IMailAuthenticationPolicy mailAuthenticationPolicy;
    private readonly MailboxStore mailStore;
    private readonly CrlfLineReader lineReader;
    private readonly bool isTlsUpgradeAvailable;
    private readonly bool isSpecialUseOffered;
    private readonly Dictionary<string, (ImapCommandState State, Func<ImapArguments, ValueTask<bool>> Answer)> commands;
    private readonly Dictionary<string, Func<ImapArguments, ValueTask<bool>>> uidCommands;
    private readonly MailUpstreamTestCaseReplies? caseReplies;
    private MailView? view;
    private PasswordLoginVerdict? anonymousVerdict;
    private ImapSelectedMailbox? selected;
    private string tag = string.Empty;

    public ImapSession(
        IConnection connection,
        ExchangeContext context,
        CrlfLineReader lineReader,
        IAuthenticationPolicy authenticationPolicy,
        IMailAuthenticationPolicy mailAuthenticationPolicy,
        MailboxStore mailStore,
        bool isTlsUpgradeAvailable,
        bool isSpecialUseOffered,
        MailUpstreamTestCaseReplies? caseReplies = null)
    {
        this.caseReplies = caseReplies;
        this.connection = connection;
        this.context = context;
        commandReader = new ImapCommandReader(lineReader, connection, context.Limits);
        this.authenticationPolicy = authenticationPolicy;
        this.mailAuthenticationPolicy = mailAuthenticationPolicy;
        this.mailStore = mailStore;
        this.lineReader = lineReader;
        this.isTlsUpgradeAvailable = isTlsUpgradeAvailable;
        this.isSpecialUseOffered = isSpecialUseOffered;
        commands = new(StringComparer.Ordinal)
        {
            ["CAPABILITY"] = (ImapCommandState.Any, arguments => RespondAsync(Capability(arguments))),
            ["NOOP"] = (ImapCommandState.Any, arguments => RespondAsync(WithoutArguments(arguments, "NOOP"))),
            ["LOGOUT"] = (ImapCommandState.Any, AnswerLogoutAsync),
            ["ID"] = (ImapCommandState.Any, _ => RespondAsync(new ImapResponse([ImapResponses.Id], ImapResponses.Completed("ID")))),
            ["LOGIN"] = (ImapCommandState.NotAuthenticated, AnswerLoginAsync),
            ["STARTTLS"] = (ImapCommandState.NotAuthenticated, AnswerStartTlsAsync),
            ["AUTHENTICATE"] = (ImapCommandState.NotAuthenticated, AnswerAuthenticateAsync),
            ["SELECT"] = (ImapCommandState.Authenticated, arguments => RespondAsync(Select(arguments, isReadOnly: false))),
            ["EXAMINE"] = (ImapCommandState.Authenticated, arguments => RespondAsync(Select(arguments, isReadOnly: true))),
            ["LIST"] = (ImapCommandState.Authenticated, arguments => RespondAsync(List(arguments, "LIST"))),
            ["LSUB"] = (ImapCommandState.Authenticated, arguments => RespondAsync(List(arguments, "LSUB"))),
            ["STATUS"] = (ImapCommandState.Authenticated, arguments => RespondAsync(Status(arguments))),
            ["NAMESPACE"] = (ImapCommandState.Authenticated, arguments => RespondAsync(Namespace(arguments))),
            ["CHECK"] = (ImapCommandState.Selected, arguments => RespondAsync(WithoutArguments(arguments, "CHECK"))),
            ["CLOSE"] = (ImapCommandState.Selected, AnswerCloseAsync),
            ["UNSELECT"] = (ImapCommandState.Selected, arguments => RespondAsync(Unselect(arguments))),
            ["FETCH"] = (ImapCommandState.Selected, arguments => AnswerFetchAsync(arguments, isUid: false)),
            ["SEARCH"] = (ImapCommandState.Selected, arguments => AnswerSearchAsync(arguments, isUid: false)),
            ["UID"] = (ImapCommandState.Selected, AnswerUidAsync),

            // APPEND with its message's literal is read apart (AnswerAppendAsync); one without is malformed.
            ["APPEND"] = (ImapCommandState.Authenticated, _ => RespondAsync(InvalidArguments)),
            ["CREATE"] = (ImapCommandState.Authenticated, arguments => RespondAfterSavingAsync(CreateMailbox(arguments))),
            ["DELETE"] = (ImapCommandState.Authenticated, arguments => RespondAfterSavingAsync(DeleteMailbox(arguments))),
            ["RENAME"] = (ImapCommandState.Authenticated, arguments => RespondAfterSavingAsync(RenameMailbox(arguments))),
            ["SUBSCRIBE"] = (ImapCommandState.Authenticated, arguments => RespondAsync(Subscribe(arguments))),
            ["UNSUBSCRIBE"] = (ImapCommandState.Authenticated, arguments => RespondAsync(Unsubscribe(arguments))),
            ["STORE"] = (ImapCommandState.Selected, arguments => AnswerStoreAsync(arguments, isUid: false)),
            ["COPY"] = (ImapCommandState.Selected, arguments => AnswerCopyAsync(arguments, isUid: false, isMove: false)),
            ["MOVE"] = (ImapCommandState.Selected, arguments => AnswerCopyAsync(arguments, isUid: false, isMove: true)),
            ["EXPUNGE"] = (ImapCommandState.Selected, arguments => AnswerExpungeAsync(arguments, isUid: false)),
        };
        uidCommands = new(StringComparer.Ordinal)
        {
            ["FETCH"] = arguments => AnswerFetchAsync(arguments, isUid: true),
            ["SEARCH"] = arguments => AnswerSearchAsync(arguments, isUid: true),
            ["STORE"] = arguments => AnswerStoreAsync(arguments, isUid: true),
            ["COPY"] = arguments => AnswerCopyAsync(arguments, isUid: true, isMove: false),
            ["MOVE"] = arguments => AnswerCopyAsync(arguments, isUid: true, isMove: true),
            ["EXPUNGE"] = arguments => AnswerExpungeAsync(arguments, isUid: true),
        };
        if (caseReplies is not null)
        {
            AnswerAsTheUpstreamTestCaseSays(caseReplies);
        }
    }

    private CancellationToken CancellationToken => context.CancellationToken;

    // Asked afresh each time: it changes with the login and with TLS (ADR-0055, decision 2).
    private string Capabilities =>
        ImapCapabilities.List(view is null ? mailAuthenticationPolicy.GetMailLoginOffer(connection.TlsSession) : null, context.Limits.MaxUploadBytes, CanUpgrade, isSpecialUseOffered);

    // STARTTLS is offered, and answered, only on a plaintext connection of a server that can
    // upgrade (ADR-0055, decision 11).
    private bool CanUpgrade => isTlsUpgradeAvailable && connection.TlsSession is null;

    /// <summary>
    /// Sends the greeting, then answers every command until the session ends. An exchange the
    /// engine cancels for a limit - the idle timeout or the maximum exchange duration - is answered
    /// <c>* BYE</c> and closed, except during the <c>STARTTLS</c> handshake, where the session ends
    /// with nothing more written; one cancelled at shutdown ends with no farewell (ADR-0059).
    /// </summary>
    /// <returns>A task that completes when the session is over.</returns>
    public async Task RunAsync()
    {
        try
        {
            await GreetAsync();
            while (await AnswerNextCommandAsync())
            {
            }
        }
        catch (OperationCanceledException) when (context.IsCancelledForALimit)
        {
            await CloseWithAsync((ImapResponses.TimedOut, "The exchange was cancelled for a limit; answered * BYE and closed."));
        }
    }

    private async ValueTask<bool> AnswerNextCommandAsync()
    {
        var read = await commandReader.ReadCommandAsync(CancellationToken);
        if (caseReplies is not null && read.Command is { } text && await AnswerFromTheUpstreamTestCaseAsync(caseReplies, text, read.MessageLength))
        {
            return true;
        }

        return await AnswerReadOutcomeAsync(read);
    }

    // The answer to one read command by what the reader found: a command, an APPEND literal, a limit or the end.
    private async ValueTask<bool> AnswerReadOutcomeAsync(ImapCommandReadResult read)
    {
        if (caseReplies is not null && read.Outcome == ImapCommandReadOutcome.AppendMessage)
        {
            return await AnswerUpstreamTestCaseAppendAsync(caseReplies, read);
        }

        if (read.Outcome == ImapCommandReadOutcome.CommandRead)
        {
            return await AnswerCommandAsync(read.Command!);
        }

        if (read.Outcome == ImapCommandReadOutcome.AppendMessage)
        {
            return await AnswerAppendAsync(read);
        }

        if (read.Outcome == ImapCommandReadOutcome.LiteralTooLong)
        {
            return await ReplyAsync($"{read.Tag} {ImapResponses.LiteralTooLong}");
        }

        return read.Outcome != ImapCommandReadOutcome.Closed && await CloseWithAsync(LimitResponse(read));
    }

    // The response and the note that end the session at a limit (ADR-0055, decisions 9 and 12).
    private (string Line, string Note) LimitResponse(ImapCommandReadResult read) => read.Outcome switch
    {
        ImapCommandReadOutcome.NonSynchronizingLiteral => (
            $"{read.Tag} {ImapResponses.NonSynchronizingLiteral}", "A non-synchronizing literal was refused; the connection was closed."),
        ImapCommandReadOutcome.LineTooLong => (
            read.Tag is null ? ImapResponses.LineTooLongBye : $"{read.Tag} {ImapResponses.LineTooLong}",
            $"A command was longer than {context.Limits.MaxLineBytes} bytes; answered and closed."),
        _ => (ImapResponses.HeadTimedOut, "A command was not complete within the head timeout; answered * BYE and closed."),
    };

    private async ValueTask<bool> AnswerCommandAsync(ImapCommandText text)
    {
        var arguments = new ImapArguments(text);
        if (arguments.ReadTag() is not { } commandTag)
        {
            return await ReplyAsync(ImapResponses.InvalidTag);
        }

        tag = commandTag;
        var name = arguments.TryReadSpace() ? arguments.ReadAtom() : null;
        if (name is null || !commands.TryGetValue(name, out var command))
        {
            return await RespondAsync(ImapResponse.Only(ImapResponses.NotRecognized));
        }

        if (await RefuseForStateAsync(command.State, name) is { } refusal)
        {
            return await RespondAsync(ImapResponse.Only(refusal));
        }

        return await AnswerUnlessFaultedAsync(name, text, () => command.Answer(arguments));
    }

    private async ValueTask<string?> RefuseForStateAsync(ImapCommandState state, string name) => state switch
    {
        ImapCommandState.NotAuthenticated => view is null ? null : ImapResponses.AlreadyAuthenticated,
        ImapCommandState.Authenticated => await IsLoggedInOrAnonymousAsync(name) ? null : ImapResponses.LoginRequired,
        ImapCommandState.Selected => selected is null ? ImapResponses.NoMailboxSelected : null,
        _ => null,
    };

    // Before any login, asks the policy once about the login that carries no credentials; only
    // AcceptedUnchecked (--allow-anonymous) logs the session in (ADR-0055, decision 10).
    private async ValueTask<bool> IsLoggedInOrAnonymousAsync(string name)
    {
        if (view is not null)
        {
            return true;
        }

        anonymousVerdict ??= await authenticationPolicy.CheckPasswordLoginAsync(
            new PasswordLogin(context.Scheme, null, null, connection.TlsSession, LoginExchange.Of(context)), CancellationToken);
        if (anonymousVerdict == PasswordLoginVerdict.AcceptedUnchecked)
        {
            view = mailStore.ViewFor(null);
            return true;
        }

        context.Log.Note($"{name} refused: log in first, or give --allow-anonymous");
        return false;
    }

    private ImapResponse Capability(ImapArguments arguments) =>
        arguments.IsAtEnd ? new ImapResponse(["* CAPABILITY " + Capabilities], ImapResponses.Completed("CAPABILITY")) : InvalidArguments;

    private static ImapResponse WithoutArguments(ImapArguments arguments, string command) =>
        arguments.IsAtEnd ? ImapResponse.Only(ImapResponses.Completed(command)) : InvalidArguments;

    // RFC 2342's shared namespace is named only for a member of a shared folder (ADR-0102, decision 1.6).
    private ImapResponse Namespace(ImapArguments arguments) =>
        arguments.IsAtEnd
            ? new ImapResponse([view!.SharedFolders.Count > 0 ? ImapResponses.NamespaceWithShared : ImapResponses.Namespace], ImapResponses.Completed("NAMESPACE"))
            : InvalidArguments;

    private async ValueTask<bool> AnswerLogoutAsync(ImapArguments arguments)
    {
        if (!arguments.IsAtEnd)
        {
            return await RespondAsync(InvalidArguments);
        }

        await WriteLineAsync(ImapResponses.Bye, CancellationToken);
        await WriteLineAsync($"{tag} {ImapResponses.Completed("LOGOUT")}", CancellationToken);
        await connection.CompleteWritesAsync(CancellationToken);
        return false;
    }

    private async ValueTask<bool> AnswerLoginAsync(ImapArguments arguments) =>
        await RespondAsync(ImapResponse.Only(await LogInAsync(arguments)));

    private async ValueTask<string> LogInAsync(ImapArguments arguments)
    {
        var user = arguments.ReadSpacedAString();
        var password = user is null ? null : arguments.ReadSpacedAString();
        if (password is null || !arguments.IsAtEnd)
        {
            return ImapResponses.InvalidArguments;
        }

        // LOGINDISABLED was advertised, so the password is not even looked at (ADR-0055, decision 10).
        if (!mailAuthenticationPolicy.GetMailLoginOffer(connection.TlsSession).IsClearPasswordLoginOffered)
        {
            return ImapResponses.EncryptionRequired;
        }

        var userName = Encoding.UTF8.GetString(user!);
        var verdict = await authenticationPolicy.CheckPasswordLoginAsync(
            new PasswordLogin(context.Scheme, userName, password, connection.TlsSession, LoginExchange.Of(context)), CancellationToken);
        return AcceptLogin(userName, verdict);
    }

    // Only a checked login says what the credentials were worth, before the response (ADR-0038;
    // ADR-0049, section 7); the method is the scheme. The note names the user, never the password.
    private string AcceptLogin(string userName, PasswordLoginVerdict verdict)
    {
        if (verdict is PasswordLoginVerdict.Accepted or PasswordLoginVerdict.RefusedCredentials)
        {
            context.Log.Note(new CheckedLogin(context.Scheme, userName, verdict == PasswordLoginVerdict.Accepted).Note);
        }

        var response = LoginResponse(verdict);
        view = response == LoginCompleted ? mailStore.ViewFor(userName) : null;
        accountName = view is null ? null : userName;
        return response;
    }

    private static string LoginResponse(PasswordLoginVerdict verdict) => verdict switch
    {
        PasswordLoginVerdict.Accepted or PasswordLoginVerdict.AcceptedUnchecked => LoginCompleted,
        PasswordLoginVerdict.RefusedPlaintext => ImapResponses.EncryptionRequired,
        _ => ImapResponses.LoginFailed,
    };

    private ImapResponse Select(ImapArguments arguments, bool isReadOnly)
    {
        var mailbox = arguments.ReadSpacedAString();
        if (mailbox is null || !arguments.IsAtEnd)
        {
            return InvalidArguments;
        }

        // A SELECT or EXAMINE that fails leaves the authenticated state (RFC 3501, section 6.3.1).
        selected = null;
        if (ReadMailbox(mailbox, out var snapshot) is { } refusal)
        {
            return refusal;
        }

        selected = ImapSelectedMailbox.Open(snapshot!, isReadOnly, out var lines);
        return new ImapResponse(lines, isReadOnly ? "OK [READ-ONLY] EXAMINE completed" : "OK [READ-WRITE] SELECT completed");
    }

    private ImapResponse List(ImapArguments arguments, string command)
    {
        var reference = arguments.ReadSpacedAString();
        var pattern = reference is null ? null : arguments.ReadSpacedListMailbox();
        if (pattern is null || !arguments.IsAtEnd)
        {
            return InvalidArguments;
        }

        var decodedReference = ImapMailboxName.Decode(reference!);
        var decodedPattern = ImapMailboxName.Decode(pattern);
        return decodedReference is null || decodedPattern is null
            ? ImapResponse.Only(ImapResponses.InvalidMailboxName)
            : new ImapResponse(ImapMailboxList.Lines(command, mailStore.ListMailboxes(view!), decodedReference + decodedPattern, mailStore.ReadMailboxUses(view!)), ImapResponses.Completed(command));
    }

    private ImapResponse Status(ImapArguments arguments)
    {
        var mailbox = arguments.ReadSpacedAString();
        var items = mailbox is null ? null : arguments.ReadSpacedAtomList();
        if (items is null || !arguments.IsAtEnd || !items.All(StatusItems.ContainsKey))
        {
            return InvalidArguments;
        }

        if (ReadMailbox(mailbox!, out var snapshot) is { } refusal)
        {
            return refusal;
        }

        var values = items.Select(item => item + " " + StatusItems[item](snapshot!).ToString(CultureInfo.InvariantCulture));
        return new ImapResponse([$"* STATUS {ImapMailboxName.ToWire(snapshot!.Name)} ({string.Join(' ', values)})"], ImapResponses.Completed("STATUS"));
    }

    // The mailbox a SELECT, EXAMINE or STATUS names, or the response refusing it.
    private ImapResponse? ReadMailbox(byte[] mailbox, out MailboxSnapshot? snapshot)
    {
        snapshot = null;
        var name = ImapMailboxName.Decode(mailbox);
        if (name is null || !ImapMailboxName.IsMailboxName(name))
        {
            return ImapResponse.Only(ImapResponses.InvalidMailboxName);
        }

        return mailStore.ReadMailbox(view!, name, out snapshot) == MailStoreOutcome.Succeeded ? null : ImapResponse.Only(ImapResponses.MailboxMissing);
    }

    // CLOSE expunges a read-write mailbox's \Deleted messages with no untagged EXPUNGE (RFC 3501,
    // section 6.4.2), and an EXAMINEd one's not at all.
    private async ValueTask<bool> AnswerCloseAsync(ImapArguments arguments)
    {
        if (!arguments.IsAtEnd)
        {
            return await RespondAsync(InvalidArguments);
        }

        var closing = selected!;
        selected = null;
        IReadOnlyList<uint> expunged = [];
        if (!closing.IsReadOnly)
        {
            mailStore.Expunge(view!, closing.Name, out expunged, context);
        }

        await SaveMailStoreIfChangedAsync(expunged.Count);
        return await RespondAsync(ImapResponse.Only(ImapResponses.Completed("CLOSE")));
    }

    private ImapResponse Unselect(ImapArguments arguments)
    {
        if (!arguments.IsAtEnd)
        {
            return InvalidArguments;
        }

        selected = null;
        return ImapResponse.Only(ImapResponses.Completed("UNSELECT"));
    }

    // UID FETCH, SEARCH, STORE, COPY, MOVE and EXPUNGE.
    private ValueTask<bool> AnswerUidAsync(ImapArguments arguments) =>
        (arguments.TryReadSpace() ? arguments.ReadAtom() : null) is { } name && uidCommands.TryGetValue(name, out var answer)
            ? answer(arguments)
            : RespondAsync(ImapResponse.Only(ImapResponses.NotRecognized));

    // One untagged FETCH per message, then the tagged completion, with no pending updates
    // between them (ADR-0055, decisions 4 and 5).
    private async ValueTask<bool> AnswerFetchAsync(ImapArguments arguments, bool isUid)
    {
        var request = ImapFetchRequest.Read(arguments);
        var messages = request is null ? null : selected!.Resolve(request.Set, isUid);
        if (messages is null)
        {
            return await ReplyAsync($"{tag} {(request is null ? ImapResponses.InvalidArguments : ImapResponses.InvalidSequenceNumber)}");
        }

        var (last, completion) = await FetchEachAsync(messages, request!.Items, isUid);
        return await ReplyAfterDataAsync(last, completion);
    }

    // Writes each message's FETCH response but the last and saves the \Seen flags set, also when a write ends the session; returns
    // the last response, still to be written, and the tagged completion, NO once a message cannot
    // be read.
    private async ValueTask<(byte[] Last, string Completion)> FetchEachAsync(IReadOnlyList<(int Number, uint Uid)> messages, IReadOnlyList<ImapFetchItem> items, bool isUid)
    {
        var summaries = ReadSummaries();
        var seenCount = 0;
        var completion = ImapResponses.Completed("FETCH");
        byte[] unwritten = [];
        foreach (var (number, uid) in messages)
        {
            if (unwritten.Length > 0)
            {
                await WriteBetweenFetchesAsync(unwritten, seenCount);
                unwritten = [];
            }

            if (TryFetch(number, uid, summaries, items) is not { } fetched)
            {
                completion = ImapResponses.ReadFailed;
                break;
            }

            seenCount += fetched.IsSeenSet ? 1 : 0;
            unwritten = ImapFetchResponse.Write(fetched, items, isUid);
        }

        await SaveMailStoreIfChangedAsync(seenCount);
        return (unwritten, completion);
    }

    // A write that fails or is cancelled ends the session, so the \Seen flags set so far are saved
    // first (BL-2969); the write's own exception is then thrown as it was.
    private async ValueTask WriteBetweenFetchesAsync(byte[] response, int seenCount)
    {
        var write = WriteResponseAsync(response);
        await write.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (!write.IsCompletedSuccessfully)
        {
            await SaveMailStoreIfChangedAsync(seenCount);
        }

        await write;
    }

    private async Task WriteResponseAsync(byte[] response) => await connection.WriteAsync(response, CancellationToken);

    // The selected mailbox's messages as they are now; none when another session deleted it.
    private Dictionary<uint, MailMessageSummary> ReadSummaries()
    {
        mailStore.ReadMailbox(view!, selected!.Name, out var snapshot);
        return snapshot?.Messages.ToDictionary(message => message.Uid) ?? [];
    }

    // The message to answer, \Seen set first when an item asks for it; null when its bytes
    // could not be read.
    private ImapFetchedMessage? TryFetch(int number, uint uid, Dictionary<uint, MailMessageSummary> summaries, IReadOnlyList<ImapFetchItem> items)
    {
        if (!summaries.TryGetValue(uid, out var summary))
        {
            context.Log.Note($"Message {uid} in {selected!.Name} was expunged by another session");
            return new ImapFetchedMessage(number, uid, MailFlags.None, false, DateTimeOffset.UnixEpoch, 0, ImapBodyPart.ReadMessage(ReadOnlyMemory<byte>.Empty));
        }

        if (TryReadMessage(uid, items.Any(item => item.ReadsMessage)) is not { } message)
        {
            return null;
        }

        var isSeenSet = MarkSeen(uid, summary.Flags, items);
        return new ImapFetchedMessage(number, uid, summary.Flags | (isSeenSet ? MailFlags.Seen : MailFlags.None), isSeenSet, summary.InternalDate, summary.Size, message);
    }

    // Sets \Seen when a non-peek body item asks for it in a read-write mailbox and it is not set;
    // returns whether it did.
    private bool MarkSeen(uint uid, MailFlags flags, IReadOnlyList<ImapFetchItem> items)
    {
        var isSeenSet = !selected!.IsReadOnly && items.Any(item => item.SetsSeen) && !flags.HasFlag(MailFlags.Seen);
        if (isSeenSet)
        {
            mailStore.ChangeFlags(view!, selected.Name, uid, MailFlagChange.Add, MailFlags.Seen, out _, context);
        }

        return isSeenSet;
    }

    // The message read from its bytes (empty when it is not needed); null, with the store's
    // exception in a note, when they cannot be read.
    private ImapBodyPart? TryReadMessage(uint uid, bool isNeeded)
    {
        try
        {
            return isNeeded ? ReadMessage(uid) : ImapBodyPart.ReadMessage(ReadOnlyMemory<byte>.Empty);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            context.Log.Note($"Mail store: {exception.Message}");
            return null;
        }
    }

    // A message another session expunged meanwhile reads as no bytes.
    private ImapBodyPart ReadMessage(uint uid)
    {
        mailStore.FetchMessage(view!, selected!.Name, uid, out var bytes);
        return ImapBodyPart.ReadMessage(bytes);
    }

    // "* SEARCH" and the numbers (or UIDs) that match in ascending order, then the tagged
    // completion; a message another session expunged matches nothing (ADR-0055, decision 7).
    private async ValueTask<bool> AnswerSearchAsync(ImapArguments arguments, bool isUid)
    {
        var parse = new ImapSearchParser(arguments, (uint)selected!.Uids.Count, selected.HighestUid).Read(out var criteria);
        if (parse != ImapSearchParse.Read)
        {
            return await ReplyAsync($"{tag} {(parse == ImapSearchParse.Invalid ? ImapResponses.InvalidArguments : ImapResponses.BadCharset)}");
        }

        var summaries = ReadSummaries();
        var candidates = selected.Uids
            .Select((uid, index) => (Uid: uid, Number: index + 1))
            .Where(message => summaries.ContainsKey(message.Uid))
            .Select(message => new ImapSearchCandidate(message.Number, summaries[message.Uid], () => ReadMessage(message.Uid)));
        if (TrySearch(candidates, criteria!, isUid) is not { } found)
        {
            return await ReplyAsync($"{tag} {ImapResponses.ReadFailed}");
        }

        await WriteLineAsync("* SEARCH" + found, CancellationToken);
        return await ReplyAsync($"{tag} {ImapResponses.Completed("SEARCH")}");
    }

    private string? TrySearch(IEnumerable<ImapSearchCandidate> candidates, Func<ImapSearchCandidate, bool> criteria, bool isUid)
    {
        try
        {
            return string.Concat(candidates.Where(criteria).Select(candidate => " " + (isUid ? candidate.Summary.Uid : (uint)candidate.Number).ToString(CultureInfo.InvariantCulture)));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            context.Log.Note($"Mail store: {exception.Message}");
            return null;
        }
    }

    // A store that cannot be written keeps the change in memory; the next save writes it (ADR-0050, decision 7).
    // Never cancelled: the change is already made, and shutdown must not keep it out of the files (BL-2969).
    private async Task SaveMailStoreIfChangedAsync(int changeCount)
    {
        if (changeCount == 0)
        {
            return;
        }

        try
        {
            await mailStore.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            context.Log.Note($"Mail store: {exception.Message}");
        }
    }

    // The untagged lines, then the selected mailbox's expunges and additions by other sessions,
    // then the tagged completion (ADR-0055, decision 5).
    private async ValueTask<bool> RespondAsync(ImapResponse response)
    {
        IReadOnlyList<string> updates = [];
        if (selected is not null)
        {
            // A mailbox another session deleted has no snapshot, which is every message expunged.
            mailStore.ReadMailbox(view!, selected.Name, out var snapshot);
            updates = selected.Update(snapshot);
        }

        foreach (var line in response.Untagged.Concat(updates))
        {
            await WriteLineAsync(line, CancellationToken);
        }

        return await ReplyAsync($"{tag} {response.Completion}");
    }

    private async ValueTask<bool> ReplyAsync(string line)
    {
        await WriteLineAsync(line, CancellationToken);
        return true;
    }

    // Untagged data and the tagged completion in one write: upstream curl ends a custom request
    // once it has a literal's bytes, and a tagged line still on the way then makes it close
    // without LOGOUT. The tag was read as an atom, so the line is printable ASCII.
    private async ValueTask<bool> ReplyAfterDataAsync(ReadOnlyMemory<byte> data, string completion)
    {
        await connection.WriteAsync((byte[])[.. data.Span, .. Encoding.ASCII.GetBytes($"{tag} {completion}\r\n")], CancellationToken);
        return true;
    }

    private ValueTask WriteLineAsync(string line, CancellationToken cancellationToken) =>
        ReplyLineWriter.WriteAsync(connection, line, cancellationToken);

    // A limit's response gets ImapProtocolServer.LimitReplyWriteDeadline to be written, and then
    // writes are completed; a peer that does not read it in time is closed all the same, never
    // aborted (ADR-0006, section 5). The deadline is linked to shutdown, never to the exchange's
    // token, which a limit may already have cancelled (ADR-0059).
    private async ValueTask<bool> CloseWithAsync((string Line, string Note) limit)
    {
        context.Log.Note(limit.Note);
        using var deadline = new CancellationTokenSource(ImapProtocolServer.LimitReplyWriteDeadline, context.TimeProvider);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(context.ShutdownToken, deadline.Token);
        try
        {
            await WriteLineAsync(limit.Line, cancellation.Token);
            await connection.CompleteWritesAsync(cancellation.Token);
        }
        catch (OperationCanceledException) when (!context.ShutdownToken.IsCancellationRequested)
        {
            context.Log.Note("The response was not written within the one-second write deadline; the connection was closed.");
        }

        return false;
    }
}
