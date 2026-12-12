using System.Security.Cryptography;

namespace Surl.Dpop.UnitTests;

/// <summary>A checker on a manual clock with its own replay set, and the request every test defaults to: POST https://example.com/token.</summary>
internal sealed class DpopTestHarness
{
    public static readonly DateTimeOffset Start = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    public DpopTestHarness(DpopProofPolicy? policy = null, int capacity = DpopReplaySet.DefaultCapacity)
    {
        Clock = new ManualTimeProvider(Start);
        Replay = new DpopReplaySet(capacity);
        Checker = new DpopProofChecker(Clock, policy ?? new DpopProofPolicy(), Replay);
        Key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    }

    public ManualTimeProvider Clock { get; }

    public DpopReplaySet Replay { get; }

    public DpopProofChecker Checker { get; }

    public ECDsa Key { get; }

    public long Now => Clock.GetUtcNow().ToUnixTimeSeconds();

    public string Payload(string jti = "jti-1", string htm = "POST", string htu = "https://example.com/token", long? iat = null, string? ath = null, string? nonce = null)
    {
        var extra = (ath is null ? string.Empty : ",\"ath\":\"" + ath + "\"") + (nonce is null ? string.Empty : ",\"nonce\":\"" + nonce + "\"");

        return "{\"jti\":\"" + jti + "\",\"htm\":\"" + htm + "\",\"htu\":\"" + htu + "\",\"iat\":" + (iat ?? Now) + extra + "}";
    }

    public string Proof(string? payload = null)
    {
        return ProofForge.Ec(Key, payload ?? Payload());
    }

    public DpopProofResult Check(string proof, string method = "POST", string target = "/token", string? token = null, string? nonce = null)
    {
        return Checker.Check(new DpopProofRequest([proof], method, "https", "example.com", target, token, nonce));
    }

    public DpopProofResult CheckFields(IReadOnlyList<string> fields)
    {
        return Checker.Check(new DpopProofRequest(fields, "POST", "https", "example.com", "/token", null, null));
    }
}
