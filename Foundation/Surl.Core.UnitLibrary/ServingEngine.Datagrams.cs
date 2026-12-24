using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Core;

// Datagram flows: the listen URLs whose scheme belongs to an IDatagramProtocolServer (ADR-0004,
// sections 3 and 4). A flow counts as one connection against the connection limits and is
// timed like one (ADR-0006, sections 1 and 5); a flow has no Abort, so a failed exchange's
// flow is only disposed.
public sealed partial class ServingEngine
{
    private async Task<StartedListener> StartDatagramListenerAsync(
        ListenUrl listenUrl, IDatagramProtocolServer server, CancellationToken cancellationToken)
    {
        var listener = await listenerFactory.StartDatagramListenerAsync(listenUrl, cancellationToken);

        return StartedDatagramListener(listener, server);
    }

    private StartedListener StartedDatagramListener(IDatagramListener listener, IDatagramProtocolServer server) =>
        new(
            listener,
            state =>
            {
                var route = new AcceptedFlowRoute(listener.ListenUrl, server, state.Admission, state.ShutdownToken);

                return AcceptUntilStoppedAsync(listener.ListenUrl, token => AcceptFlowAsync(listener, route, token), state);
            });

    // Accepts one flow and hands back what to run for it. A flow past a connection limit is
    // refused, uncounted, and never becomes an exchange.
    private async Task<Func<Task>> AcceptFlowAsync(
        IDatagramListener listener, AcceptedFlowRoute route, CancellationToken cancellationToken)
    {
        var flow = await listener.AcceptFlowAsync(cancellationToken);
        var remoteEndPoint = flow.RemoteEndPoint;

        return route.Admission.TryAdmit(remoteEndPoint) is { } refusal
            ? () => RefuseFlowAsync(flow, route, refusal)
            : () => RunFlowExchangeAsync(flow, remoteEndPoint, route);
    }

    // The flow gets the server's refusal, if it writes one, within the refusal deadline, and is
    // disposed whatever the writer did (ADR-0006, section 5).
    private async Task RefuseFlowAsync(IDatagramFlow flow, AcceptedFlowRoute route, ConnectionRefusal refusal)
    {
        NoteRefusal("a flow", flow.RemoteEndPoint, refusal);

        if (route.Server is IDatagramRefusalWriter writer)
        {
            await CaptureFailureAsync(() => WaitWithinRefusalDeadlineAsync(
                token => writer.WriteRefusalAsync(flow, refusal, token), route.ShutdownToken));
        }

        await CaptureFailureAsync(() => flow.DisposeAsync().AsTask());
    }

    // Whatever the server or the log throws, the flow is disposed; then, whatever happened, it
    // stops counting against the connection limits.
    private async Task RunFlowExchangeAsync(IDatagramFlow flow, EndPoint remoteEndPoint, AcceptedFlowRoute route)
    {
        try
        {
            using var deadlines = new ExchangeDeadlines(connectionLimits, timeProvider, route.ShutdownToken);

            await CaptureFailureAsync(() => ServeAndLogFlowExchangeAsync(flow, route, deadlines));
            await CaptureFailureAsync(() => flow.DisposeAsync().AsTask());
        }
        finally
        {
            route.Admission.Release(remoteEndPoint);
        }
    }

    // The first datagram crossed the transport before the server was handed the flow, so the
    // engine logs it as received when the exchange opens (ADR-0004, section 5).
    private async Task ServeAndLogFlowExchangeAsync(IDatagramFlow flow, AcceptedFlowRoute route, ExchangeDeadlines deadlines)
    {
        var (exchangeId, log, context, bytesLog, redaction) = OpenExchange(
            route.ListenUrl, route.Server, flow.LocalEndPoint, flow.RemoteEndPoint, deadlines);

        try
        {
            bytesLog.BytesReceived(flow.FirstDatagram.Span);

            var recordingFlow = new RecordingDatagramFlow(flow, bytesLog);
            var failure = await CaptureFailureAsync(() => FaultThenServeFlowAsync(recordingFlow, route, deadlines, context));

            _ = NoteHowTheExchangeEnded(failure?.SourceException, log, exchangeId, deadlines.Reason);
            log.Note($"Exchange {exchangeId} ended; closing the flow.");
        }
        finally
        {
            PublishExchangeEnded(exchangeId, bytesLog, redaction);
        }
    }

    // The Accept-stage fault acts before the server sees the flow (ADR-0124, decision 4): a drop
    // without after-bytes leaves the flow unanswered; one with after-bytes lets the server send
    // that many bytes and then cuts the flow.
    private async Task FaultThenServeFlowAsync(
        IDatagramFlow flow, AcceptedFlowRoute route, ExchangeDeadlines deadlines, ExchangeContext context)
    {
        var (drop, _) = await ApplyAcceptDelayOrFindDropAsync(context, deadlines, null);

        if (drop is null)
        {
            await route.Server.ServeAsync(new IdleClockRestartingDatagramFlow(flow, deadlines), context);
        }
        else if (drop.AfterBytes is long afterBytes and > 0)
        {
            await route.Server.ServeAsync(CutAfterBytes(flow, drop, afterBytes, route, deadlines, context), context);
        }
        else
        {
            NoteAndPublishDrop(drop, context, "before any byte");
        }
    }

    // A close=graceful drop on a server with a graceful close of its own (QUIC), on a listen URL
    // it says carries one, hands it a flow that tells it when to close (ADR-0188, amendments 5
    // and 6); every other drop with after-bytes only stops the flow being heard, and its event
    // says Reset.
    private IDatagramFlow CutAfterBytes(
        IDatagramFlow flow, FaultRule drop, long afterBytes, AcceptedFlowRoute route, ExchangeDeadlines deadlines,
        ExchangeContext context)
    {
        var graceful = drop.Close == FaultClose.Graceful
            && route.Server is IGracefulCutDatagramProtocolServer cuttable
            && cuttable.ClosesCutFlowsGracefully(route.ListenUrl);
        Action onCut = () => NoteAndPublishAfterBytes(drop, context, afterBytes, graceful);

        return graceful
            ? new GracefullyCutAfterBytesDatagramFlow(new IdleClockRestartingDatagramFlow(flow, deadlines), afterBytes, onCut)
            : new IdleClockRestartingDatagramFlow(new SilencedAfterBytesDatagramFlow(flow, afterBytes, onCut), deadlines);
    }

    // Where one datagram listener's flows go: the listen URL and server they are served under,
    // the counts they are admitted against, and the token cancelled at shutdown.
    private sealed record AcceptedFlowRoute(
        ListenUrl ListenUrl,
        IDatagramProtocolServer Server,
        ConnectionAdmission Admission,
        CancellationToken ShutdownToken);
}
