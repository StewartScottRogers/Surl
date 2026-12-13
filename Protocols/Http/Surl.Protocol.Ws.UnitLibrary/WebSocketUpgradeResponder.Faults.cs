using Surl.HttpMessage;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;

namespace Surl.Protocol.Ws;

/// <summary>
/// How the responder answers an upgrade with a fault rule's chosen close (ADR-0124 decision 4,
/// ADR-0134 decision 3): the <c>101</c>, then a <c>CLOSE</c> carrying the rule's close code and
/// reason as the server's first and only frame.
/// </summary>
internal sealed partial class WebSocketUpgradeResponder
{
    // The 101 as for any upgrade, then the chosen CLOSE, the half-close and the lingering close;
    // the content store is never touched and the connection never stays open.
    // No subprotocol is chosen for it: the connection ends before any message.
    private async Task<bool> AcceptAndCloseAsync(LetInUpgrade upgrade, WebSocketChosenClose chosenClose)
    {
        var accepted = AcceptanceOf(upgrade, []);
        policy.PublishNegotiated(upgrade.AccountName, upgrade.Offer, null);
        HttpCommandFaults.PublishApplied(context, chosenClose.Rule, upgrade.Head.Method, chosenClose.Path, $"101 then CLOSE {chosenClose.Code}");
        await connection.WriteAsync(accepted.ToBytes(), context.CancellationToken);
        await connection.WriteAsync(WebSocketFrameEncoder.EncodeClose(chosenClose.Code, chosenClose.Reason), context.CancellationToken);
        await connection.CompleteWritesAsync(context.CancellationToken);
        await lingeringClose.LingerAsync(context.CancellationToken);

        return false;
    }

}
