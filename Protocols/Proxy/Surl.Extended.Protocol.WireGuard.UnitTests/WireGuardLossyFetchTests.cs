using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Surl.Cryptography.Noise;
using Surl.Protocol.Abstractions;
using Surl.TunnelIp;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// A whole HTTP fetch through the WireGuard tunnel (BL-2788), the library's own initiator on one side and the tunnel's TCP on the other, in memory:
/// the peer's <c>drop</c> and <c>delay</c> faults (ADR-0219 decision 6) lose and hold transport datagrams in both directions and the tunnel's
/// retransmission (BL-2710) brings every byte through. Time is a manual clock a loop moves in steps, so no test waits on a real timer and a fetch of
/// minutes of tunnel time takes a moment; the drop plan is seeded, so a run loses the same datagrams as the next.
/// </summary>
[TestClass]
public sealed class WireGuardLossyFetchTests
{
    private const int BodyLength = 100 * 1024;
    private const int Seed = 2788;
    private const uint ClientIndex = 0x01020304;
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(20);
    private static readonly IPAddress ClientAddress = IPAddress.Parse("10.77.0.2");
    private static readonly IPAddress TunnelAddress = IPAddress.Parse("10.77.0.1");

    private readonly RecordingExchangeLog log = new();
    private readonly RecordingSurlEventPublisher events = new();
    private readonly LockedManualClock clock = new();

    [TestMethod]
    [Timeout(60000)]
    public async Task Fetch_EveryFifthDatagramDropped_StillDeliversTheWholeBodyByteForByte()
    {
        var plan = new LossPlan(Seed, delay: null);
        await using var tunnel = NewTunnel();
        var (client, serving) = await StartFetchAsync(tunnel, plan);

        await PumpUntilFetchedAsync(client, serving);

        CollectionAssert.AreEqual(Body(), client.Body());
        await serving;
        Assert.IsGreaterThan(0, plan.Dropped);
        Assert.IsGreaterThanOrEqualTo(plan.Seen / 5, plan.Dropped);
        Assert.IsLessThanOrEqualTo(plan.Seen / 5 + 1, plan.Dropped);
        Assert.AreEqual(plan.Dropped, events.Events.OfType<FaultAppliedEvent>().Count(applied => applied.Kind == FaultKind.Drop));
    }

    [TestMethod]
    [Timeout(60000)]
    public async Task Fetch_EveryDatagramDelayedThreeHundredMilliseconds_CompletesAndTheTimingsShowTheDelay()
    {
        var plan = new LossPlan(Seed, delay: TimeSpan.FromMilliseconds(300));
        await using var tunnel = NewTunnel();
        var (client, serving) = await StartFetchAsync(tunnel, plan);
        var started = clock.GetTimestamp();

        await PumpUntilFetchedAsync(client, serving);

        CollectionAssert.AreEqual(Body(), client.Body());
        await serving;
        TimeSpan elapsed = clock.GetElapsedTime(started);
        // The SYN and its SYN-ACK are each held 300 ms; the request and the first answer to it are held as long again.
        Assert.IsGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(600), client.SynAckAfter!.Value);
        Assert.IsGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(1200), elapsed);
        Assert.IsNotEmpty(events.Events.OfType<FaultAppliedEvent>().Where(applied => applied.Kind == FaultKind.Delay).ToList());
        Assert.IsTrue(log.Notes.Any(note => note.Contains("held for 0.3 s by fault rule", StringComparison.Ordinal)));
        Assert.IsEmpty(events.Events.OfType<FaultAppliedEvent>().Where(applied => applied.Kind == FaultKind.Drop).ToList());
    }

    [TestMethod]
    [Timeout(10000)]
    public async Task Handshake_RefuseLoginRule_LeavesTheInitiationUnansweredAndPublishesTheRefusal()
    {
        await using var tunnel = NewTunnel();
        var initiator = WireGuardTestKit.Initiator(1, tunnel.Server.PublicKey, ephemeralStart: 101);
        byte[] initiation = WireGuardTestKit.Initiation(initiator, clock.GetUtcNow(), ClientIndex, tunnel.Server.PublicKey);
        var flow = new LossyFlow();
        var rule = new FaultRule("refuse-1", FaultKind.RefuseLogin);
        var context = WireGuardTestKit.Context(log, events, new SingleRuleFaultPlan(rule), timeProvider: clock);

        var outcome = await tunnel.Server.AnswerAsync(initiation, flow, context);

        Assert.AreEqual(WireGuardInitiationOutcome.RefusedByFault, outcome);
        Assert.IsTrue(flow.Sent.IsEmpty);
        Assert.AreEqual(0, tunnel.Server.SessionCount);
        var judged = events.Events.OfType<LoginJudgedEvent>().Single();
        Assert.IsFalse(judged.IsAccepted);
        Assert.IsTrue(judged.IsRefusedByFault);
        Assert.AreEqual("refuse-1", events.Events.OfType<FaultAppliedEvent>().Single().RuleId);
    }

    private WireGuardTunnel NewTunnel() =>
        new(
            WireGuardTestKit.Key(7),
            [new WireGuardPeer(WireGuardTestKit.Initiator(1, WireGuardTestKit.Key(9)).StaticPublicKey, null, ClientAddress)],
            new FixedWireGuardRandom(5),
            TunnelAddress,
            clock,
            new CountingIdentifierRandom());

    private static byte[] Body()
    {
        byte[] body = new byte[BodyLength];
        new Random(Seed).NextBytes(body);

        return body;
    }

    /// <summary>Handshakes and confirms the session before the faults start, starts the server's side of the fetch, and returns the client ready to pump.</summary>
    private async Task<(LossyFetchClient Client, Task Serving)> StartFetchAsync(WireGuardTunnel tunnel, LossPlan plan)
    {
        var listener = await tunnel.Listeners.StartConnectionListenerAsync(new ListenUrl("http", "10.77.0.1", 80), CancellationToken.None);
        var client = new LossyFetchClient(tunnel, clock, WireGuardTestKit.Context(log, events, plan, timeProvider: clock));
        await client.HandshakeAsync();
        plan.Active = true;
        client.Begin();

        return (client, ServeAsync(listener));
    }

    /// <summary>A server that reads a request up to its blank line and answers with a fixed body; a stand-in for the HTTP server, which a tunnel test may not reference.</summary>
    private async Task ServeAsync(IConnectionListener listener)
    {
        await using var _listener = listener;
        await using var connection = await listener.AcceptAsync(CancellationToken.None);
        var request = new List<byte>();
        byte[] buffer = new byte[256];
        while (!Encoding.ASCII.GetString([.. request]).EndsWith("\r\n\r\n", StringComparison.Ordinal))
        {
            int count = await connection.ReadAsync(buffer, CancellationToken.None);
            Assert.IsGreaterThan(0, count);
            request.AddRange(buffer.AsSpan(0, count).ToArray());
        }

        byte[] head = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {BodyLength}\r\n\r\n");
        byte[] response = [.. head, .. Body()];
        await connection.WriteAsync(response, CancellationToken.None);
        await connection.CompleteWritesAsync(CancellationToken.None);
    }

    /// <summary>
    /// Moves the manual clock a step at a time and lets the loss-prone world run between steps, until the client has read the server's FIN. The
    /// loop has a bound on tunnel time (not on real time) so a tunnel that never recovers fails the test instead of hanging it.
    /// </summary>
    private async Task PumpUntilFetchedAsync(LossyFetchClient client, Task serving)
    {
        const int MaximumSteps = 400_000;
        const int YieldsPerStep = 6;
        var pending = new List<Task>();
        for (int step = 0; step < MaximumSteps && !client.Finished; step++)
        {
            if (serving.IsFaulted)
            {
                Assert.Fail("The server's side faulted: " + serving.Exception!.GetBaseException().Message + " " + client.Describe());
            }

            pending.AddRange(client.ReadAndAnswer());
            pending.AddRange(client.RetransmitWhenDue());
            clock.Advance(Step);
            for (int yielded = 0; yielded < YieldsPerStep; yielded++)
            {
                await Task.Yield();
            }

            foreach (Task done in pending.Where(task => task.IsCompleted).ToList())
            {
                await done;
                pending.Remove(done);
            }
        }

        Assert.IsTrue(client.Finished, "The fetch did not finish within the tunnel-time bound. " + client.Describe() + " serving=" + serving.Status);
    }

    /// <summary>The peer's fault plan: from the moment it is active it drops one datagram in every five (a seeded choice within each block of five) or holds each for a delay.</summary>
    private sealed class LossPlan(int seed, TimeSpan? delay) : IFaultPlan
    {
        private static readonly FaultRule DropRule = new("drop-fifth", FaultKind.Drop) { Stage = FaultStage.Command };
        private readonly Random random = new(seed);
        private readonly Lock gate = new();
        private readonly FaultRule? delayRule = delay is { } hold
            ? new FaultRule("delay-hold", FaultKind.Delay) { Stage = FaultStage.Command, DelayMilliseconds = (int)hold.TotalMilliseconds }
            : null;
        private int position;
        private int dropPosition;
        private int seen;
        private int dropped;

        public volatile bool Active;

        public int Seen => Volatile.Read(ref seen);

        public int Dropped => Volatile.Read(ref dropped);

        public ValueTask<FaultRule?> FindAsync(FaultPoint point, CancellationToken cancellationToken)
        {
            bool isTransport = point.Stage == FaultStage.Command
                && point.Command is WireGuardProtocolServer.ReceiveCommand or WireGuardProtocolServer.SendCommand;
            if (!Active || !isTransport)
            {
                return ValueTask.FromResult<FaultRule?>(null);
            }

            if (delayRule is not null)
            {
                return ValueTask.FromResult<FaultRule?>(delayRule);
            }

            lock (gate)
            {
                seen++;
                if (position == 0)
                {
                    dropPosition = random.Next(5);
                }

                bool drop = position == dropPosition;
                position = (position + 1) % 5;
                dropped += drop ? 1 : 0;

                return ValueTask.FromResult<FaultRule?>(drop ? DropRule : null);
            }
        }
    }

    /// <summary>A datagram flow whose sends are kept, safe to fill from the tunnel's own concurrent sends.</summary>
    private sealed class LossyFlow : IDatagramFlow
    {
        private int sentTotal;

        public EndPoint LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 51820);

        public EndPoint RemoteEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 40000);

        public ReadOnlyMemory<byte> FirstDatagram => default;

        public ConcurrentQueue<byte[]> Sent { get; } = new();

        public int SentTotal => Volatile.Read(ref sentTotal);

        public ValueTask<ReadOnlyMemory<byte>> ReceiveAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask SendAsync(ReadOnlyMemory<byte> datagram, CancellationToken cancellationToken)
        {
            Sent.Enqueue(datagram.ToArray());
            Interlocked.Increment(ref sentTotal);

            return ValueTask.CompletedTask;
        }

        public ValueTask MoveToNewLocalPortAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    /// <summary>
    /// A WireGuard client with a small TCP of its own: it opens a connection, sends one request, takes the answer in order from whatever order the
    /// tunnel delivers it, acknowledges cumulatively, retransmits its own SYN and request on a timer of the manual clock, and ends when the server's FIN is in.
    /// </summary>
    private sealed class LossyFetchClient(WireGuardTunnel tunnel, LockedManualClock clock, ExchangeContext context)
    {
        private const ushort ClientPort = 40000;
        private const ushort ServerPort = 80;
        private const uint InitialSequence = 1000;
        private static readonly byte[] Request = Encoding.ASCII.GetBytes("GET /body HTTP/1.1\r\nHost: 10.77.0.1\r\n\r\n");
        private static readonly TimeSpan LongestTimeout = TimeSpan.FromSeconds(8);

        private readonly LossyFlow flow = new();
        private readonly SortedDictionary<uint, byte[]> ahead = [];
        private readonly MemoryStream received = new();
        private readonly List<Task> starting = [];
        private NoiseTransportKeys? keys;
        private uint peerIndex;
        private ulong counter;
        private ushort identification;
        private bool established;
        private uint serverNext;
        private uint? finSequence;
        private TimeSpan timeout = TimeSpan.FromSeconds(1);
        private TimeSpan? retransmitAt;
        private long beganAt;
        private TcpFlags lastFlags;

        public bool Finished { get; private set; }

        /// <summary>How long after the SYN the SYN-ACK arrived, on the manual clock.</summary>
        public TimeSpan? SynAckAfter { get; private set; }

        /// <summary>What the client holds, for the message of a fetch that did not finish.</summary>
        public string Describe() =>
            $"established={established} received={received.Length} serverNext={serverNext} ahead={ahead.Count} fin={finSequence} " +
            $"lastFlags={lastFlags} retransmitAt={retransmitAt} serverDatagramsSent={flow.SentTotal} tunnelTime={clock.GetTimestamp() / TimeSpan.TicksPerSecond}s";

        /// <summary>The response body: what follows the blank line that ends the head.</summary>
        public byte[] Body()
        {
            byte[] all = received.ToArray();
            int headEnd = Encoding.ASCII.GetString(all).IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4;

            return all[headEnd..];
        }

        public async Task HandshakeAsync()
        {
            var initiator = WireGuardTestKit.Initiator(1, tunnel.Server.PublicKey, ephemeralStart: 101);
            byte[] initiation = WireGuardTestKit.Initiation(initiator, clock.GetUtcNow(), ClientIndex, tunnel.Server.PublicKey);
            await tunnel.Server.AnswerAsync(initiation, flow, context);
            flow.Sent.TryDequeue(out byte[]? response);
            keys = initiator.ReadResponse(response!.AsSpan(12, 48)).TransportKeys!;
            peerIndex = BinaryPrimitives.ReadUInt32LittleEndian(response.AsSpan(4));
            await SendIpAsync([]); // a keepalive confirms the session's key
        }

        /// <summary>Sends the SYN.</summary>
        public void Begin()
        {
            beganAt = clock.GetTimestamp();
            ArmTimer();
            starting.Add(SendSegment(Syn()));
        }

        /// <summary>Takes in every datagram the peer sent, and sends what the TCP answers; returns the sends, still in flight when a delay holds them.</summary>
        public List<Task> ReadAndAnswer()
        {
            List<Task> sends = [.. starting];
            starting.Clear();
            while (flow.Sent.TryDequeue(out byte[]? message))
            {
                ulong messageCounter = BinaryPrimitives.ReadUInt64LittleEndian(message.AsSpan(8));
                byte[] padded = TestAead.OpenCounter(keys!.ReceiveKey, messageCounter, message[16..])!;
                if (padded.Length == 0)
                {
                    continue; // the peer's passive keepalive (whitepaper section 6.5): nothing for the TCP
                }

                byte[] packet = padded[..BinaryPrimitives.ReadUInt16BigEndian(padded.AsSpan(2))];
                sends.AddRange(Take(TunnelClient.ParseSegment(packet)));
            }

            return sends;
        }

        /// <summary>Resends the SYN or the request when its timer has run out; the timeout doubles each time, to a bound.</summary>
        public List<Task> RetransmitWhenDue()
        {
            if (Finished || retransmitAt is not { } due || clock.GetElapsedTime(beganAt) < due)
            {
                return [];
            }

            timeout = TimeSpan.FromTicks(Math.Min(timeout.Ticks * 2, LongestTimeout.Ticks));
            ArmTimer();

            return [SendSegment(established ? RequestSegment() : Syn())];
        }

        private List<Task> Take(TcpSegment segment)
        {
            lastFlags = segment.Flags;
            if (!established)
            {
                return TakeSynAck(segment);
            }

            if ((segment.Flags & TcpFlags.Syn) != 0)
            {
                return [SendSegment(RequestSegment())]; // the SYN-ACK again: our ACK or request was lost
            }

            if (segment.Acknowledgement == InitialSequence + 1 + (uint)Request.Length)
            {
                retransmitAt = null;
            }

            bool carriesSequence = segment.Payload.Length > 0 || (segment.Flags & TcpFlags.Fin) != 0;
            if (!carriesSequence)
            {
                return [];
            }

            Accept(segment);

            return [SendSegment(Acknowledgement())];
        }

        private List<Task> TakeSynAck(TcpSegment segment)
        {
            bool isSynAck = segment.Flags == (TcpFlags.Syn | TcpFlags.Ack) && segment.Acknowledgement == InitialSequence + 1;
            if (!isSynAck)
            {
                return [];
            }

            established = true;
            SynAckAfter = clock.GetElapsedTime(beganAt);
            serverNext = segment.Sequence + 1;
            timeout = TimeSpan.FromSeconds(1);
            ArmTimer();

            return [SendSegment(RequestSegment())];
        }

        private void Accept(TcpSegment segment)
        {
            uint sequence = segment.Sequence;
            byte[] payload = segment.Payload.ToArray();
            if (payload.Length > 0 && (int)(sequence - serverNext) > 0)
            {
                ahead[sequence] = payload;
            }
            else
            {
                TakeInOrder(sequence, payload);
            }

            if ((segment.Flags & TcpFlags.Fin) != 0)
            {
                finSequence = sequence + (uint)payload.Length;
            }

            DrainAhead();
            if (finSequence == serverNext && !Finished)
            {
                serverNext++;
                Finished = true;
            }
        }

        /// <summary>Appends the part of a payload that is new, whatever the overlap with what was already taken.</summary>
        private void TakeInOrder(uint sequence, byte[] payload)
        {
            if ((int)(sequence + (uint)payload.Length - serverNext) <= 0 || (int)(sequence - serverNext) > 0)
            {
                return;
            }

            byte[] fresh = payload[(int)(serverNext - sequence)..];
            received.Write(fresh);
            serverNext += (uint)fresh.Length;
        }

        private void DrainAhead()
        {
            while (ahead.Count > 0 && (int)(ahead.Keys.First() - serverNext) <= 0)
            {
                uint sequence = ahead.Keys.First();
                byte[] payload = ahead[sequence];
                ahead.Remove(sequence);
                TakeInOrder(sequence, payload);
            }
        }

        private void ArmTimer() => retransmitAt = clock.GetElapsedTime(beganAt) + timeout;

        private static TcpSegment Syn() =>
            new(ClientPort, ServerPort, InitialSequence, 0, TcpFlags.Syn, 65535, 1460, default);

        private TcpSegment RequestSegment() =>
            new(ClientPort, ServerPort, InitialSequence + 1, serverNext, TcpFlags.Psh | TcpFlags.Ack, 65535, null, Request);

        private TcpSegment Acknowledgement() =>
            new(ClientPort, ServerPort, InitialSequence + 1 + (uint)Request.Length, serverNext,
                Finished ? TcpFlags.Fin | TcpFlags.Ack : TcpFlags.Ack, 65535, null, default);

        private Task SendSegment(TcpSegment segment)
        {
            byte[] segmentBytes = TcpSegmentWriter.Write(segment, ClientAddress, TunnelAddress);

            return SendIpAsync(Ipv4PacketWriter.Write(new Ipv4Packet(ClientAddress, TunnelAddress, Ipv4Protocols.Tcp, identification++, 64, segmentBytes)));
        }

        private Task SendIpAsync(byte[] packet)
        {
            byte[] padded = [.. packet, .. new byte[(16 - packet.Length % 16) % 16]];
            byte[] sealedPacket = TestAead.SealCounter(keys!.SendKey, counter, padded);
            byte[] header = new byte[16];
            header[0] = 4;
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), peerIndex);
            BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(8), counter++);

            byte[] datagram = [.. header, .. sealedPacket];

            return tunnel.Server.ReceiveTransportAsync(datagram, flow, context).AsTask();
        }
    }

    /// <summary>A clock a test moves by hand that is safe to use from the tunnel's own threads; its timers fire, earliest first, on the thread that calls <see cref="Advance"/>.</summary>
    private sealed class LockedManualClock : TimeProvider
    {
        private readonly Lock gate = new();
        private readonly List<LockedTimer> timers = [];
        private long now;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp()
        {
            lock (gate)
            {
                return now;
            }
        }

        /// <summary>
        /// The wall clock stands still at the epoch while timers and <see cref="GetTimestamp"/> move. The tunnel's session lifetime (REJECT_AFTER_TIME,
        /// 180 s, proved by BL-2707's tests) is read from the wall clock, and the step loop may run far ahead of a thread the machine has not yet
        /// scheduled; a session must not end because of that, since this test is about datagram loss.
        /// </summary>
        public override DateTimeOffset GetUtcNow() => WireGuardTestKit.Epoch;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new LockedTimer(this, callback, state);
            lock (gate)
            {
                timers.Add(timer);
                timer.Change(dueTime, period);
            }

            return timer;
        }

        public void Advance(TimeSpan span)
        {
            long target = GetTimestamp() + span.Ticks;
            while (true)
            {
                LockedTimer? next;
                lock (gate)
                {
                    next = timers.Where(timer => timer.Due <= target).OrderBy(timer => timer.Due).FirstOrDefault();
                    if (next is null)
                    {
                        now = target;

                        return;
                    }

                    now = Math.Max(now, next.Due!.Value);
                    next.Due = null;
                }

                next.Fire();
            }
        }

        private sealed class LockedTimer(LockedManualClock owner, TimerCallback callback, object? state) : ITimer
        {
            public long? Due { get; set; }

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                lock (owner.gate)
                {
                    Due = dueTime == Timeout.InfiniteTimeSpan ? null : owner.now + dueTime.Ticks;
                }

                return true;
            }

            public void Fire() => callback(state);

            public void Dispose()
            {
                lock (owner.gate)
                {
                    Due = null;
                    owner.timers.Remove(this);
                }
            }

            public ValueTask DisposeAsync()
            {
                Dispose();

                return ValueTask.CompletedTask;
            }
        }
    }
}
