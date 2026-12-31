using System.Globalization;
using System.Text;
using Surl.Http3;
using Surl.Protocol.Abstractions;
using Surl.Qpack;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// Asks the exchange's fault plan once for each <c>CONNECT</c> that passed the origin, login and path checks and before the
/// flow is opened (ADR-0216 decision 6 item 4; ADR-0124), with scheme <c>masque</c>, <c>CONNECT</c> as the command and the
/// request's path, and answers what it finds.
/// </summary>
/// <remarks>
/// A <see cref="FaultKind.RefuseLogin"/> rule matched at the login point (scoped by listener, account or scheme) answers
/// <c>407</c> and publishes one <see cref="FaultAppliedEvent"/>. At the command point (<c>stage=command</c>, <c>command=CONNECT</c>
/// or no command) a <see cref="FaultKind.Delay"/> rule holds the answer on the injected clock, a <see cref="FaultKind.Drop"/> rule
/// is handed back to reset the request stream <c>H3_REQUEST_REJECTED</c> with no answer, and a <see cref="FaultKind.Error"/> rule
/// whose reply is a status 400 to 599 and optional text is answered as chosen. Any other kind, or an error rule without a
/// usable reply, is noted as not applied and the request is served as without it. Over HTTP/3, a client that abandons its
/// request stream (<c>RESET_STREAM</c> or <c>STOP_SENDING</c>) ends a delay's hold, and nothing is answered
/// (<see cref="FindOnStreamAsync"/>). On an upgraded connection, a client that closes or resets the connection ends it the
/// same way.
/// </remarks>
internal static class MasqueConnectFaults
{
    /// <summary>The <c>command</c> a <c>CONNECT</c> is matched by.</summary>
    public const string ConnectCommand = "CONNECT";

    /// <summary>What a rule makes of one <c>CONNECT</c>.</summary>
    /// <param name="Status">The status to answer, 0 to end the request stream with no answer, or -1 for <see cref="Abandoned"/>.</param>
    /// <param name="Text">The plain text sent as the body, or <see langword="null"/> for none.</param>
    public sealed record Answer(int Status, string? Text)
    {
        /// <summary>The client abandoned the request stream, or left the upgraded connection, during a delay's hold: there is nobody to answer.</summary>
        public static Answer Abandoned { get; } = new(-1, null);

        /// <summary>Whether the request stream is reset and nothing is answered.</summary>
        public bool IsDrop => Status == 0;

        /// <summary>Whether the client abandoned the request stream or left the connection, so nothing is written to it.</summary>
        public bool IsAbandoned => Status < 0;
    }

    /// <summary>Finds what to do with one <c>CONNECT</c>.</summary>
    /// <param name="context">The exchange: its fault plan, event stream, listen URL and log.</param>
    /// <param name="path">The request's path, as sent.</param>
    /// <param name="accountName">The account that logged in, or <see langword="null"/>.</param>
    /// <param name="upgradedConnection">
    /// The upgraded connection, watched during a delay's hold and aborted by a drop rule; <see langword="null"/> over HTTP/3.
    /// </param>
    /// <returns>The answer, <see cref="Answer.Abandoned"/>, or <see langword="null"/> to serve the request as usual.</returns>
    public static async ValueTask<Answer?> FindAsync(ExchangeContext context, string path, string? accountName, IConnection? upgradedConnection = null)
    {
        if (await FindLoginRefusalAsync(context, accountName))
        {
            return new Answer(MasqueStatuses.ProxyAuthenticationRequired, null);
        }

        var point = new FaultPoint(FaultStage.Command)
        {
            ExchangeId = context.ExchangeId,
            ListenUrl = ReportedListenUrl.Format(context.ListenUrl),
            Scheme = context.Scheme,
            Account = accountName,
            Path = path,
            Command = ConnectCommand,
        };
        var (rule, clientLeft) = upgradedConnection is null
            ? new CommandStageFaultResult(await CommandStageFaults.FindAndApplyAsync(context, point, path), PeerWatchOutcome.NotWatched)
            : await CommandStageFaults.FindAndApplyWithClientOutcomeAsync(context, upgradedConnection, point, path);
        if (clientLeft != PeerWatchOutcome.NotWatched)
        {
            return Answer.Abandoned;
        }

        return rule is null || rule.Kind == FaultKind.Delay ? null : Read(context, rule, path);
    }

    /// <summary>
    /// <see cref="FindAsync"/> for an HTTP/3 <c>CONNECT</c>: a delay's hold also ends when the client abandons the request
    /// stream. The login, judged before this, is not cut short by that.
    /// </summary>
    /// <param name="context">The exchange.</param>
    /// <param name="stream">The request stream.</param>
    /// <param name="path">The request's path, as sent.</param>
    /// <param name="accountName">The account that logged in, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancelled when the connection ends.</param>
    /// <returns>The answer, <see cref="Answer.Abandoned"/>, or <see langword="null"/> to serve the request as usual.</returns>
    public static async ValueTask<Answer?> FindOnStreamAsync(ExchangeContext context, Http3RequestStream stream, string path, string? accountName, CancellationToken cancellationToken)
    {
        using var cutOff = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, cancellationToken);
        try
        {
            return await stream.UntilClientAbandonsAsync(
                token => FindAsync(context with { CancellationToken = token }, path, accountName).AsTask(),
                cutOff.Token);
        }
        catch (OperationCanceledException) when (!cutOff.IsCancellationRequested)
        {
            context.Log.Note("The client abandoned the stream during a fault rule's hold.");
            return Answer.Abandoned;
        }
    }

    /// <summary>
    /// Answers a <c>CONNECT</c> as <paramref name="answer"/> says and publishes it as refused: no flow is opened. An
    /// <see cref="Answer.IsAbandoned"/> one has no answer: nothing is written or published.
    /// </summary>
    /// <param name="context">The exchange.</param>
    /// <param name="session">The extended <c>CONNECT</c> session.</param>
    /// <param name="answer">What <see cref="FindOnStreamAsync"/> found.</param>
    /// <param name="tunnelKind">The <see cref="MasqueTunnelEvent.TunnelKind"/> of the request.</param>
    /// <param name="target">The target the request names, as the event reports it.</param>
    /// <param name="cancellationToken">Cancelled when the connection ends.</param>
    /// <returns>A task that completes when the request stream has been answered or reset.</returns>
    public static async Task AnswerAsync(ExchangeContext context, Http3ExtendedConnectSession session, Answer answer, string tunnelKind, string target, CancellationToken cancellationToken)
    {
        if (answer.IsAbandoned)
        {
            return;
        }

        context.Events.Publish(new MasqueTunnelEvent(context.ExchangeId, tunnelKind, target, MasqueTunnelEvent.Refused, 0, 0, 0, 0));
        if (answer.IsDrop)
        {
            await session.RequestStream.ResetAsync(Http3ErrorCode.RequestRejected, "dropped by a fault rule", cancellationToken);
        }
        else
        {
            QpackFieldLine[] fields = [new(":status", answer.Status.ToString(CultureInfo.InvariantCulture))];
            var hasText = !string.IsNullOrEmpty(answer.Text);
            await session.RequestStream.WriteHeadersAsync(hasText ? [.. fields, new("content-type", "text/plain; charset=utf-8")] : fields, endStream: !hasText, cancellationToken);
            if (hasText)
            {
                await session.RequestStream.WriteDataAsync(Encoding.UTF8.GetBytes(answer.Text!), endStream: true, cancellationToken);
            }
        }
    }

    private static async ValueTask<bool> FindLoginRefusalAsync(ExchangeContext context, string? accountName)
    {
        var point = new FaultPoint(FaultStage.Login)
        {
            ExchangeId = context.ExchangeId,
            ListenUrl = ReportedListenUrl.Format(context.ListenUrl),
            Scheme = context.Scheme,
            Account = accountName,
        };
        if (await context.Faults.FindAsync(point, context.CancellationToken) is not { Kind: FaultKind.RefuseLogin } rule)
        {
            return false;
        }

        context.Events.Publish(new FaultAppliedEvent(rule.Id, rule.Kind, FaultStage.Login, context.ExchangeId, accountName ?? string.Empty));
        context.Log.Note($"CONNECT login refused by fault rule {rule.Id}.");
        return true;
    }

    private static Answer? Read(ExchangeContext context, FaultRule rule, string path)
    {
        if (rule.Kind == FaultKind.Drop)
        {
            return new Answer(0, null);
        }

        if (rule.Kind == FaultKind.Error && TryReadReply(rule.Reply) is { } answer)
        {
            context.Events.Publish(new FaultAppliedEvent(rule.Id, FaultKind.Error, FaultStage.Command, context.ExchangeId, path));
            context.Log.Note($"CONNECT to {path} was answered {answer.Status} by fault rule {rule.Id}.");
            return answer;
        }

        var why = rule.Kind == FaultKind.Error ? "its reply is not a status 400 to 599" : $"a {rule.Kind} rule is not applied at a CONNECT";
        context.Log.Note($"Fault rule {rule.Id} not applied to CONNECT {path}: {why}.");
        return null;
    }

    private static Answer? TryReadReply(string? reply)
    {
        var space = reply?.IndexOf(' ', StringComparison.Ordinal) ?? -1;
        var digits = space < 0 ? reply : reply![..space];
        if (digits is not { Length: 3 } || !int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var status) || status is < 400 or > 599)
        {
            return null;
        }

        return new Answer(status, space < 0 || space == reply!.Length - 1 ? null : reply[(space + 1)..]);
    }
}
