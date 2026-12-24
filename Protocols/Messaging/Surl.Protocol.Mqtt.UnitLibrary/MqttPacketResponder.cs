using System.Diagnostics.CodeAnalysis;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Mqtt;

/// <summary>
/// Answers the packets of one MQTT connection, one at a time, and says after each whether
/// the connection stays open. <see cref="MqttProtocolServer"/> documents the answers.
/// </summary>
internal sealed partial class MqttPacketResponder : IAsyncDisposable
{
    private const int QualityOfServiceMask = 0x06;
    private const int DuplicateFlag = 0x08;
    private const int RetainFlag = 0x01;
    private const byte SubscriptionFailure = 0x80;
    private const byte GrantedQualityOfService = 0x00;

    private readonly IConnection connection;
    private readonly ExchangeContext context;
    private readonly MessageBus.MessageBus bus;
    private readonly IAuthenticationPolicy authenticationPolicy;
    private readonly int? holdSubscriptionCount;
    private readonly PublishingConnectionProgress progress;
    private bool connected;

    // The account the bus checks every publish and subscribe against (ADR-0102, decision 3.4):
    // the CONNECT's user name when the policy checked it and found an account, otherwise
    // null, an anonymous caller - a login accepted unchecked proves no account.
    private string? account;

    /// <summary>
    /// Creates a responder for one connection.
    /// </summary>
    /// <param name="connection">Where the answers go.</param>
    /// <param name="context">The exchange's context: its log and cancellation token.</param>
    /// <param name="bus">The message bus publishes go to and subscribes read retained messages from.</param>
    /// <param name="authenticationPolicy">Judges the user name and password of the <c>CONNECT</c>.</param>
    /// <param name="holdSubscriptionCount">How many <c>PUBLISH</c> packets end a held
    /// subscription, 0 for no count; <see langword="null"/> holds none.</param>
    /// <param name="progress">Where the connection stands with what its client has sent.</param>
    public MqttPacketResponder(
        IConnection connection,
        ExchangeContext context,
        MessageBus.MessageBus bus,
        IAuthenticationPolicy authenticationPolicy,
        int? holdSubscriptionCount,
        PublishingConnectionProgress progress)
    {
        this.progress = progress;
        this.connection = connection;
        this.context = context;
        this.bus = bus;
        this.authenticationPolicy = authenticationPolicy;
        this.holdSubscriptionCount = holdSubscriptionCount;
    }

    /// <summary>
    /// Ends the held subscription, if there is one.
    /// </summary>
    /// <returns>A task that completes when it is gone.</returns>
    public ValueTask DisposeAsync() => held?.DisposeAsync() ?? ValueTask.CompletedTask;

    /// <summary>
    /// Answers <paramref name="packet"/>.
    /// </summary>
    /// <param name="packet">The packet the client sent.</param>
    /// <returns>Whether the connection stays open for another packet.</returns>
    public ValueTask<bool> AnswerAsync(MqttPacket packet)
    {
        if (DescribeFixedHeaderViolation(packet) is { } violation)
        {
            return CloseForViolation(violation);
        }

        if (packet.Type == MqttPacketType.Connect)
        {
            return AnswerConnectAsync(packet);
        }

        return connected
            ? AnswerConnectedAsync(packet)
            : CloseForViolation($"The first packet was {packet.Type}, not CONNECT");
    }

    private static string? DescribeFixedHeaderViolation(MqttPacket packet)
    {
        if ((int)packet.Type is 0 or 15)
        {
            return $"A packet of reserved type {(int)packet.Type} arrived";
        }

        return HasWrongFixedHeaderFlags(packet) ? $"A {packet.Type} packet had fixed header flags {packet.Flags}" : null;
    }

    private static bool HasWrongFixedHeaderFlags(MqttPacket packet) => packet.Type switch
    {
        MqttPacketType.Publish => false,
        MqttPacketType.PublishRelease or MqttPacketType.Subscribe or MqttPacketType.Unsubscribe => packet.Flags != 0x02,
        _ => packet.Flags != 0x00,
    };

    /// <summary>
    /// QoS 3 is malformed (section 3.3.1.2), and so is DUP on a QoS 0 message (section 3.3.1.1).
    /// </summary>
    private static bool ArePublishFlagsValid(int flags, int qualityOfService) =>
        qualityOfService != 3 && (qualityOfService != 0 || (flags & DuplicateFlag) == 0);

    private static bool TryReadPublishIdentifier(MqttBodyReader reader, int qualityOfService, out ushort packetIdentifier)
    {
        packetIdentifier = 0;
        return qualityOfService == 0 || (reader.TryReadUInt16(out packetIdentifier) && packetIdentifier != 0);
    }

    // Each filter as sent, or null for one that is not a valid MQTT topic filter.
    private static bool TryReadSubscriptions(MqttBodyReader reader, List<string?> filters)
    {
        while (!reader.IsAtEnd)
        {
            if (!TryReadSubscription(reader, out var filter))
            {
                return false;
            }

            filters.Add(MqttTopicNames.ToCanonicalFilter(filter).IsMapped ? filter : null);
        }

        return true;
    }

    // SUBACK's return code for each filter, in order: granted at QoS 0, or 0x80 for a filter
    // that is invalid or that the bus refused (MQTT 3.1.1, section 3.9.3).
    private static List<byte> ReturnCodesFor(List<string?> filters, IReadOnlyList<bool> validFiltersGranted)
    {
        var returnCodes = new List<byte>(filters.Count);
        var validIndex = 0;
        foreach (var filter in filters)
        {
            var granted = filter is not null && validFiltersGranted[validIndex++];
            returnCodes.Add(granted ? GrantedQualityOfService : SubscriptionFailure);
        }

        return returnCodes;
    }

    private static bool TryReadSubscription(MqttBodyReader reader, out string filter) =>
        reader.TryReadString(out filter) && reader.TryReadByte(out var requestedQualityOfService) && requestedQualityOfService <= 2;

    private static bool TryReadUnsubscribeFilters(MqttBodyReader reader, List<string> filters)
    {
        do
        {
            if (!reader.TryReadString(out var filter) || filter.Length == 0)
            {
                return false;
            }

            filters.Add(filter);
        }
        while (!reader.IsAtEnd);

        return true;
    }

    private static bool TryReadNonZeroPacketIdentifier(MqttBodyReader reader, out ushort packetIdentifier) =>
        reader.TryReadUInt16(out packetIdentifier) && packetIdentifier != 0;

    // The canonical topic the PUBLISH's topic name means on this scheme: a --topic-map alias's
    // target, otherwise the name itself (ADR-0102, decision 3.3).
    private bool TryReadTopicName(MqttBodyReader reader, [NotNullWhen(true)] out string? topic)
    {
        topic = reader.TryReadString(out var name) ? bus.Names.ToCanonicalTopic(context.Scheme, name).Name : null;
        return topic is not null;
    }

    // The canonical filter of each filter not refused, in order; a --topic-map applies to a filter
    // that is exactly an aliased name, never to a wildcard one (ADR-0102, decision 3.3).
    private List<string> CanonicalFiltersOf(List<string?> filters) =>
        [.. filters.OfType<string>().Select(filter => bus.Names.ToCanonicalFilter(context.Scheme, filter).Name!)];

    // Each message under the name this scheme gives its canonical topic; a topic a --topic-map
    // hides from the scheme has no name here and is left out (ADR-0102, BL-1703 amendment).
    private List<(string TopicName, byte[] Payload)> NamedForThisScheme(IReadOnlyList<KeyValuePair<string, byte[]>> messages)
    {
        var named = new List<(string TopicName, byte[] Payload)>(messages.Count);
        foreach (var (topic, payload) in messages)
        {
            var mapping = bus.Names.FromCanonicalTopic(context.Scheme, topic);
            if (mapping.IsMapped)
            {
                named.Add((mapping.Name, payload));
            }
        }

        return named;
    }

    private ValueTask<bool> AnswerConnectedAsync(MqttPacket packet) => packet.Type switch
    {
        MqttPacketType.Publish => AnswerPublishAsync(packet),
        MqttPacketType.PublishRelease => AnswerPublishReleaseAsync(packet),
        MqttPacketType.Subscribe => AnswerSubscribeAsync(packet),
        MqttPacketType.Unsubscribe => AnswerUnsubscribeAsync(packet),
        _ => AnswerSessionControlAsync(packet),
    };

    private ValueTask<bool> AnswerSessionControlAsync(MqttPacket packet) => packet.Type switch
    {
        MqttPacketType.PingRequest => SendAndStayOpenAsync(MqttPacketEncoder.PingResponse),
        MqttPacketType.Disconnect => ValueTask.FromResult(false),
        _ => CloseForViolation($"A client sent {packet.Type}, which only a server sends"),
    };

    private async ValueTask<bool> AnswerConnectAsync(MqttPacket packet)
    {
        if (connected)
        {
            return await CloseForViolation("A second CONNECT arrived");
        }

        var judgement = MqttConnectJudge.Judge(packet);
        var verdict = judgement.Verdict == MqttConnectVerdict.LoginToCheck
            ? await CheckLoginAsync(judgement)
            : judgement.Verdict;

        return await AnswerConnectVerdictAsync(verdict);
    }

    // The policy decides everything (ADR-0032, sections 5 and 6): the server passes the login
    // as sent and the connection's TLS session, which is null over mqtt://.
    private async ValueTask<MqttConnectVerdict> CheckLoginAsync(MqttConnectJudgement judgement)
    {
        var login = new PasswordLogin(context.Scheme, judgement.UserName, judgement.Password, connection.TlsSession, LoginExchange.Of(context));
        var loginVerdict = await authenticationPolicy.CheckPasswordLoginAsync(login, context.CancellationToken);
        NoteCheckedLogin(login, loginVerdict);
        account = loginVerdict == PasswordLoginVerdict.Accepted ? login.UserName : null;

        return loginVerdict switch
        {
            PasswordLoginVerdict.Accepted or PasswordLoginVerdict.AcceptedUnchecked => MqttConnectVerdict.Accepted,
            PasswordLoginVerdict.RefusedCredentials => MqttConnectVerdict.BadUserNameOrPassword,
            _ => MqttConnectVerdict.NotAuthorized,
        };
    }

    // Only an accepted login or a refused credential says what the credentials were worth
    // (ADR-0032, section 8); a login refused unchecked (no user name, a clear password over
    // mqtt://) is noted by its CONNACK line alone. The note names the user, never the password.
    private void NoteCheckedLogin(PasswordLogin login, PasswordLoginVerdict loginVerdict)
    {
        if (loginVerdict is PasswordLoginVerdict.Accepted or PasswordLoginVerdict.RefusedCredentials)
        {
            var checkedLogin = new CheckedLogin(login.Scheme, login.UserName, loginVerdict == PasswordLoginVerdict.Accepted);
            context.Log.Note(checkedLogin.Note);
        }
    }

    private ValueTask<bool> AnswerConnectVerdictAsync(MqttConnectVerdict verdict)
    {
        switch (verdict)
        {
            case MqttConnectVerdict.Accepted:
                return AnswerAcceptedConnectAsync();
            case MqttConnectVerdict.UnacceptableProtocolLevel:
                context.Log.Note("CONNECT asked for a protocol level other than 4 (MQTT 3.1.1); answered CONNACK 1 and closed.");
                return SendAndCloseAsync(MqttPacketEncoder.ConnectRefusedUnacceptableProtocolLevel);
            case MqttConnectVerdict.IdentifierRejected:
                context.Log.Note("CONNECT had an empty client identifier without CleanSession; answered CONNACK 2 and closed.");
                return SendAndCloseAsync(MqttPacketEncoder.ConnectRefusedIdentifierRejected);
            case MqttConnectVerdict.BadUserNameOrPassword:
                context.Log.Note("CONNECT's user name and password match no account; answered CONNACK 4 and closed.");
                return SendAndCloseAsync(MqttPacketEncoder.ConnectRefusedBadUserNameOrPassword);
            case MqttConnectVerdict.NotAuthorized:
                context.Log.Note("CONNECT carried no user name, or a password over an unencrypted connection; answered CONNACK 5 and closed.");
                return SendAndCloseAsync(MqttPacketEncoder.ConnectRefusedNotAuthorized);
            default:
                return CloseForViolation("CONNECT was malformed");
        }
    }

    private ValueTask<bool> AnswerPublishAsync(MqttPacket packet)
    {
        var qualityOfService = (packet.Flags & QualityOfServiceMask) >> 1;
        var reader = new MqttBodyReader(packet.Body);
        if (!ArePublishFlagsValid(packet.Flags, qualityOfService) || !TryReadTopicName(reader, out var topic))
        {
            return CloseForViolation("PUBLISH was malformed");
        }

        if (!TryReadPublishIdentifier(reader, qualityOfService, out var packetIdentifier))
        {
            return CloseForViolation("PUBLISH had no packet identifier");
        }

        return PublishUnlessAFaultAnswersAsync(topic, qualityOfService, packetIdentifier, reader.Remaining.ToArray(), (packet.Flags & RetainFlag) != 0);
    }

    // A publish a chosen-error rule matches closes the connection with nothing published, since
    // MQTT 3.1.1 has no negative acknowledgement (ADR-0139, decision 1); a drop rule aborts it
    // with nothing published (ADR-0141).
    private async ValueTask<bool> PublishUnlessAFaultAnswersAsync(string topic, int qualityOfService, ushort packetIdentifier, byte[] payload, bool retain)
    {
        if (await IsPublishAnsweredByAFaultAsync(topic))
        {
            return false;
        }

        return await PublishAsync(topic, qualityOfService, packetIdentifier, payload, retain);
    }

    private ValueTask<bool> PublishAsync(string topic, int qualityOfService, ushort packetIdentifier, byte[] payload, bool retain)
    {
        // Only a RETAIN 1 publish is retained (MQTT 3.1.1 section 3.3.1.3, ADR-0176); a RETAIN 0 one is
        // delivered to live subscribers and neither replaces nor removes a retained message. A
        // --topic ...;retain declaration still makes the bus retain a matching one.
        var message = new BusMessage(topic, payload)
        {
            Retain = retain,
            QualityOfService = (BusQualityOfService)qualityOfService,
        };
        return bus.Publish(message, account, BusExchange.Of(context)).Outcome switch
        {
            MessageBusOutcome.Succeeded => SaveAndAcknowledgePublishAsync(qualityOfService, packetIdentifier),
            MessageBusOutcome.AccessDenied => DropDeniedPublishAsync(topic, qualityOfService, packetIdentifier),
            var outcome => CloseForViolation($"PUBLISH would take the retained messages past their bounds ({outcome})"),
        };
    }

    // MQTT 3.1.1 has no negative acknowledgement, so a publish --topic-access refuses is dropped
    // - nothing retained, delivered or logged - noted, and acknowledged as any other at its QoS,
    // and the connection goes on (ADR-0102, decision 3.4; measured R14).
    private ValueTask<bool> DropDeniedPublishAsync(string topic, int qualityOfService, ushort packetIdentifier)
    {
        context.Log.Note($"PUBLISH to '{topic}' refused by --topic-access for {CallerDescription}; dropped.");
        return AcknowledgePublishAsync(qualityOfService, packetIdentifier);
    }

    private async ValueTask<bool> SaveAndAcknowledgePublishAsync(int qualityOfService, ushort packetIdentifier)
    {
        await SaveBusAsync();
        return await AcknowledgePublishAsync(qualityOfService, packetIdentifier);
    }

    // A write that fails keeps the change in memory and the connection open; the next save
    // writes it (ADR-0100, decision 3.7). The exchange being cancelled does not cancel the write:
    // the message has been received and published, and at shutdown there is no next save, so it
    // would be gone after a restart (BL-2950). The engine waits for the exchange to end.
    private async ValueTask SaveBusAsync()
    {
        var saved = await bus.SaveChangesAsync(CancellationToken.None);
        if (saved.Outcome == MessageBusOutcome.StorageFailed)
        {
            context.Log.Note($"The retained messages could not be written to their file ({saved.FailureMessage}); the change is kept in memory.");
        }
    }

    private ValueTask<bool> AcknowledgePublishAsync(int qualityOfService, ushort packetIdentifier) => qualityOfService switch
    {
        1 => SendAndStayOpenAsync(MqttPacketEncoder.PacketIdentifierAcknowledgement(MqttPacketType.PublishAcknowledgement, packetIdentifier)),
        2 => SendAndStayOpenAsync(MqttPacketEncoder.PacketIdentifierAcknowledgement(MqttPacketType.PublishReceived, packetIdentifier)),
        _ => ValueTask.FromResult(true),
    };

    private ValueTask<bool> AnswerPublishReleaseAsync(MqttPacket packet)
    {
        var reader = new MqttBodyReader(packet.Body);
        return TryReadNonZeroPacketIdentifier(reader, out var packetIdentifier) && reader.IsAtEnd
            ? SendAndStayOpenAsync(MqttPacketEncoder.PacketIdentifierAcknowledgement(MqttPacketType.PublishComplete, packetIdentifier))
            : CloseForViolation($"{packet.Type} was malformed");
    }

    private ValueTask<bool> AnswerSubscribeAsync(MqttPacket packet)
    {
        var reader = new MqttBodyReader(packet.Body);
        if (!TryReadNonZeroPacketIdentifier(reader, out var packetIdentifier))
        {
            return CloseForViolation("SUBSCRIBE had no packet identifier");
        }

        if (reader.IsAtEnd)
        {
            return CloseForViolation("SUBSCRIBE had no topic filter");
        }

        var filters = new List<string?>();
        return TryReadSubscriptions(reader, filters)
            ? AnswerFiltersAsync(packetIdentifier, filters)
            : CloseForViolation("SUBSCRIBE was malformed");
    }

    private async ValueTask<bool> AnswerFiltersAsync(ushort packetIdentifier, List<string?> filters)
    {
        await RefuseChosenFiltersAsync(filters);
        if (isDroppedByAFault)
        {
            return false;
        }

        return holdSubscriptionCount is { } publishCount
            ? await HoldSubscriptionAsync(packetIdentifier, filters, publishCount)
            : await DeliverRetainedAndDisconnectAsync(packetIdentifier, filters);
    }

    // This subscriber gets only what is retained when it is answered, so it is answered after every
    // earlier connection has handled what its client has sent - a publisher that sent PUBLISH,
    // DISCONNECT and closed just before this client connected included.
    private async ValueTask WaitForEarlierConnectionsAsync()
    {
        if (!await progress.WaitForEarlierConnectionsAsync(context.TimeProvider, context.CancellationToken))
        {
            context.Log.Note("An earlier connection was still handling what its client sent after 2 seconds; the SUBSCRIBE is answered without waiting longer.");
        }
    }

    private async ValueTask<bool> DeliverRetainedAndDisconnectAsync(ushort packetIdentifier, List<string?> filters)
    {
        await WaitForEarlierConnectionsAsync();
        var reading = MqttBusRetainedMessages.Read(bus, account, CanonicalFiltersOf(filters), BusExchange.Of(context));
        await WriteAsync(MqttPacketEncoder.SubscribeAcknowledgement(packetIdentifier, ReturnCodesFor(filters, reading.Granted)));
        var deliverable = NamedForThisScheme(reading.Matching);
        foreach (var (topicName, payload) in deliverable)
        {
            await WriteAsync(MqttPacketEncoder.RetainedPublish(topicName, payload));
        }

        NoteDeniedSubscriptions(reading.Granted.Count(granted => !granted));
        context.Log.Note($"SUBSCRIBE: {deliverable.Count} retained messages delivered; sent DISCONNECT and closed.");
        return await SendAndCloseAsync(MqttPacketEncoder.Disconnect);
    }

    private void NoteDeniedSubscriptions(int deniedCount)
    {
        if (deniedCount > 0)
        {
            context.Log.Note($"SUBSCRIBE: {deniedCount} topic filters refused by --topic-access for {CallerDescription}; answered SUBACK 0x80 for each.");
        }
    }

    private string CallerDescription => account is null ? "an anonymous caller" : $"account '{account}'";

    private ValueTask<bool> AnswerUnsubscribeAsync(MqttPacket packet)
    {
        var reader = new MqttBodyReader(packet.Body);
        var filters = new List<string>();
        return TryReadNonZeroPacketIdentifier(reader, out var packetIdentifier) && !reader.IsAtEnd && TryReadUnsubscribeFilters(reader, filters)
            ? UnsubscribeAndAcknowledgeAsync(packetIdentifier, filters)
            : CloseForViolation("UNSUBSCRIBE was malformed");
    }

    private ValueTask<bool> UnsubscribeAndAcknowledgeAsync(ushort packetIdentifier, List<string> filters)
    {
        held?.Unsubscribe(filters);
        return SendAndStayOpenAsync(MqttPacketEncoder.PacketIdentifierAcknowledgement(MqttPacketType.UnsubscribeAcknowledgement, packetIdentifier));
    }

    private async ValueTask<bool> SendAndStayOpenAsync(byte[] packet)
    {
        await WriteAsync(packet);
        return true;
    }

    private async ValueTask<bool> SendAndCloseAsync(byte[] packet)
    {
        await WriteAsync(packet);
        return false;
    }

    private ValueTask<bool> CloseForViolation(string what)
    {
        context.Log.Note($"{what}; closed with no reply (MQTT 3.1.1, section 4.8).");
        return ValueTask.FromResult(false);
    }

    // A held subscription's backlog passing its bounds cancels a write the client is not reading.
    private ValueTask WriteAsync(byte[] packet) => connection.WriteAsync(packet, held?.Stopped ?? context.CancellationToken);
}
