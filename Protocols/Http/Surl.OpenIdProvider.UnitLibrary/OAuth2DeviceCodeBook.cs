using System.Security.Cryptography;
using System.Text;

namespace Surl.OpenIdProvider;

/// <summary>
/// The device codes the provider has issued (RFC 8628; ADR-0211, decision 5). A device code lives 600 seconds on the injected
/// <see cref="TimeProvider"/> and is kept only as a SHA-256; a listing shows user codes, never a device code. Nobody approves a code
/// through a browser: a test approves or denies it by its user code (<see cref="Decide"/>).
/// </summary>
/// <param name="timeProvider">The clock a code's lifetime and the polling interval are counted on.</param>
/// <param name="random">Where device codes and user codes are drawn from.</param>
public sealed class OAuth2DeviceCodeBook(TimeProvider timeProvider, IProviderRandom random)
{
    /// <summary>
    /// How long a device code lives, in seconds (ADR-0211, decision 4: fixed).
    /// </summary>
    public const int DeviceCodeLifetimeSeconds = 600;

    /// <summary>
    /// The interval a device code starts with, in seconds.
    /// </summary>
    public const int InitialIntervalSeconds = 5;

    /// <summary>
    /// How many seconds a <c>slow_down</c> adds to the interval (RFC 8628 section 3.5).
    /// </summary>
    public const int SlowDownStepSeconds = 5;

    /// <summary>
    /// The characters of a user code (RFC 8628 section 6.1): twenty consonants, none a vowel and none easily mistaken for another.
    /// </summary>
    public const string UserCodeAlphabet = "BCDFGHJKLMNPQRSTVWXZ";

    private const int DeviceCodeByteCount = 32;
    private const int UserCodeLength = 8;

    private readonly Dictionary<string, DeviceEntry> entriesByDeviceCodeHash = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DeviceEntry> entriesByUserCode = new(StringComparer.Ordinal);
    private readonly object gate = new();
    private long issuedCount;

    /// <summary>
    /// Raised after a device code is issued, decided or collected, named <c>device/&lt;user code&gt;</c>; never a device code.
    /// </summary>
    public event Action<OAuth2BookChange>? Changed;

    /// <summary>
    /// Issues a device code and its user code for a client.
    /// </summary>
    /// <param name="clientId">The client that asked.</param>
    /// <param name="scope">The scope asked for, or <see langword="null"/>.</param>
    /// <param name="exchangeId">The exchange of the request that asks, which the change names; <see langword="null"/> when no request does.</param>
    /// <returns>The codes, with the device code's value.</returns>
    public OAuth2IssuedDeviceCode Issue(string clientId, string? scope, long? exchangeId = null)
    {
        var deviceCode = Convert.ToBase64String(random.NextBytes(ProviderRandomKind.DeviceCode, DeviceCodeByteCount))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        string userCode;
        lock (gate)
        {
            do
            {
                userCode = DrawUserCode();
            }
            while (entriesByUserCode.ContainsKey(userCode));

            var entry = new DeviceEntry(++issuedCount, userCode, clientId, scope, timeProvider.GetUtcNow().AddSeconds(DeviceCodeLifetimeSeconds));
            entriesByDeviceCodeHash[HashValue(deviceCode)] = entry;
            entriesByUserCode[userCode] = entry;
        }

        var shown = Show(userCode);
        Changed?.Invoke(new OAuth2BookChange(OAuth2BookChangeKind.Written, NameOf(shown), exchangeId));

        return new OAuth2IssuedDeviceCode(deviceCode, shown, DeviceCodeLifetimeSeconds, InitialIntervalSeconds);
    }

    /// <summary>
    /// Polls a device code (RFC 8628 section 3.4). The first poll is never too fast; a later poll that comes sooner than the
    /// interval after the last one is <see cref="OAuth2DevicePollOutcome.SlowDown"/> and makes the interval five seconds longer.
    /// An approved code gives its tokens to one poll only.
    /// </summary>
    /// <param name="deviceCode">The device code polled with.</param>
    /// <param name="clientId">The authenticated client polling.</param>
    /// <param name="exchangeId">The exchange of the request that asks, which the change names; <see langword="null"/> when no request does.</param>
    /// <returns>What the poll found.</returns>
    public OAuth2DevicePoll Poll(string deviceCode, string clientId, long? exchangeId = null)
    {
        OAuth2DevicePoll poll;
        string? collectedUserCode = null;
        lock (gate)
        {
            if (!entriesByDeviceCodeHash.TryGetValue(HashValue(deviceCode), out var entry) || entry.ClientId != clientId)
            {
                return Without(OAuth2DevicePollOutcome.Unknown);
            }

            poll = PollEntry(entry, timeProvider.GetUtcNow());
            if (poll.Outcome == OAuth2DevicePollOutcome.Approved)
            {
                collectedUserCode = entry.UserCode;
            }
        }

        if (collectedUserCode is not null)
        {
            Changed?.Invoke(new OAuth2BookChange(OAuth2BookChangeKind.Written, NameOf(Show(collectedUserCode)), exchangeId));
        }

        return poll;
    }

    /// <summary>
    /// Approves or denies a device code by its user code. Case, hyphens and spaces in the user code do not matter (RFC 8628 section 6.1).
    /// </summary>
    /// <param name="userCode">The user code as shown to the user.</param>
    /// <param name="approve"><see langword="true"/> to approve, <see langword="false"/> to deny.</param>
    /// <param name="subject">Who approves, or <see langword="null"/> for the client that asked; ignored for a denial.</param>
    /// <returns>Whether the decision was recorded.</returns>
    public OAuth2DeviceDecisionOutcome Decide(string userCode, bool approve, string? subject)
    {
        string name;
        lock (gate)
        {
            if (!entriesByUserCode.TryGetValue(Normalize(userCode), out var entry))
            {
                return OAuth2DeviceDecisionOutcome.UnknownUserCode;
            }

            var now = timeProvider.GetUtcNow();
            if (StateOf(entry, now) != OAuth2DeviceCodeState.Pending)
            {
                return OAuth2DeviceDecisionOutcome.NotPending;
            }

            entry.State = approve ? OAuth2DeviceCodeState.Approved : OAuth2DeviceCodeState.Denied;
            entry.Subject = approve ? subject ?? entry.ClientId : null;
            entry.DecidedAt = now;
            name = NameOf(Show(entry.UserCode));
        }

        Changed?.Invoke(new OAuth2BookChange(OAuth2BookChangeKind.Written, name));

        return OAuth2DeviceDecisionOutcome.Recorded;
    }

    /// <summary>
    /// Lists every device code the book holds, without a device code, in the order issued.
    /// </summary>
    /// <returns>One summary per device code.</returns>
    public IReadOnlyList<OAuth2DeviceCodeSummary> List()
    {
        lock (gate)
        {
            var now = timeProvider.GetUtcNow();

            return [.. entriesByUserCode.Values
                .OrderBy(entry => entry.Sequence)
                .Select(entry => new OAuth2DeviceCodeSummary(Show(entry.UserCode), entry.ClientId, entry.Scope, StateOf(entry, now), entry.Subject))];
        }
    }

    /// <summary>
    /// Drops every device code.
    /// </summary>
    public void Reset()
    {
        lock (gate)
        {
            entriesByDeviceCodeHash.Clear();
            entriesByUserCode.Clear();
            issuedCount = 0;
        }
    }

    private static OAuth2DevicePoll Without(OAuth2DevicePollOutcome outcome) => new(outcome, null, null, null);

    private OAuth2DevicePoll PollEntry(DeviceEntry entry, DateTimeOffset now)
    {
        switch (StateOf(entry, now))
        {
            case OAuth2DeviceCodeState.Expired:
                return Without(OAuth2DevicePollOutcome.Expired);
            case OAuth2DeviceCodeState.Used:
                return Without(OAuth2DevicePollOutcome.Unknown);
            case OAuth2DeviceCodeState.Denied:
                return Without(OAuth2DevicePollOutcome.Denied);
            case OAuth2DeviceCodeState.Approved:
                entry.State = OAuth2DeviceCodeState.Used;
                return new OAuth2DevicePoll(OAuth2DevicePollOutcome.Approved, entry.Subject, entry.Scope, entry.DecidedAt);
            default:
                return PollPending(entry, now);
        }
    }

    private static OAuth2DevicePoll PollPending(DeviceEntry entry, DateTimeOffset now)
    {
        var isTooFast = entry.LastPollAt is { } last && now - last < TimeSpan.FromSeconds(entry.IntervalSeconds);
        entry.LastPollAt = now;
        if (isTooFast)
        {
            entry.IntervalSeconds += SlowDownStepSeconds;
        }

        return Without(isTooFast ? OAuth2DevicePollOutcome.SlowDown : OAuth2DevicePollOutcome.Pending);
    }

    private static OAuth2DeviceCodeState StateOf(DeviceEntry entry, DateTimeOffset now) =>
        entry.State is OAuth2DeviceCodeState.Pending or OAuth2DeviceCodeState.Approved && now >= entry.ExpiresAt
            ? OAuth2DeviceCodeState.Expired
            : entry.State;

    private string DrawUserCode()
    {
        var bytes = random.NextBytes(ProviderRandomKind.UserCode, UserCodeLength);

        return new string([.. bytes.Select(drawn => UserCodeAlphabet[drawn % UserCodeAlphabet.Length])]);
    }

    private static string Show(string userCode) => userCode[..4] + "-" + userCode[4..];

    private static string NameOf(string shownUserCode) => "device/" + shownUserCode;

    private static string Normalize(string userCode) =>
        new([.. userCode.Where(character => character is not ('-' or ' ')).Select(char.ToUpperInvariant)]);

    private static string HashValue(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private sealed class DeviceEntry(long sequence, string userCode, string clientId, string? scope, DateTimeOffset expiresAt)
    {
        public long Sequence { get; } = sequence;

        public string UserCode { get; } = userCode;

        public string ClientId { get; } = clientId;

        public string? Scope { get; } = scope;

        public DateTimeOffset ExpiresAt { get; } = expiresAt;

        public OAuth2DeviceCodeState State { get; set; } = OAuth2DeviceCodeState.Pending;

        public string? Subject { get; set; }

        public DateTimeOffset? DecidedAt { get; set; }

        public DateTimeOffset? LastPollAt { get; set; }

        public int IntervalSeconds { get; set; } = InitialIntervalSeconds;
    }
}
