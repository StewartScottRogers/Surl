using Surl.ObliviousHttp;

namespace Surl.Protocol.Http;

/// <summary>
/// The Oblivious HTTP gateway the HTTP server hosts (ADR-0215 decision 3; RFC 9458 section 5): one gateway key, the path an
/// encapsulated request is posted to and, with the well-known path of RFC 9540 section 5, where the key configuration is read.
/// It holds the private key only through its <see cref="OhttpGatewayKey"/> and never writes it anywhere.
/// </summary>
public sealed class ObliviousGatewayEndpoint
{
    /// <summary>RFC 9540 section 5's well-known gateway location, which is a gateway resource as the configured path is.</summary>
    public const string WellKnownPath = "/.well-known/ohttp-gateway";

    /// <summary>The media type of an encapsulated request (RFC 9458 section 4.5).</summary>
    public const string RequestMediaType = "message/ohttp-req";

    /// <summary>The media type of an encapsulated response (RFC 9458 section 4.5).</summary>
    public const string ResponseMediaType = "message/ohttp-res";

    /// <summary>The media type of the key configuration (RFC 9458 section 3.2).</summary>
    public const string KeysMediaType = "application/ohttp-keys";

    /// <summary>The most bytes of encapsulated request read: 1 MiB (ADR-0215 decision 3).</summary>
    public const int MaxEncapsulatedBytes = OhttpGatewayKey.DefaultMaxEncapsulatedBytes;

    /// <summary>Makes an endpoint.</summary>
    /// <param name="key">The gateway key.</param>
    /// <param name="random">Where each response nonce comes from; a seeded source repeats a test.</param>
    /// <param name="gatewayPath">The absolute path, without a query or fragment and without a <c>..</c> segment, that is a gateway resource beside the well-known one.</param>
    /// <exception cref="ArgumentNullException">The key, the random source or the path is null.</exception>
    /// <exception cref="ArgumentException">The path is not an absolute path.</exception>
    public ObliviousGatewayEndpoint(OhttpGatewayKey key, IOhttpRandom random, string gatewayPath)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(random);
        ArgumentNullException.ThrowIfNull(gatewayPath);
        if (!IsPlainAbsolutePath(gatewayPath))
        {
            throw new ArgumentException("The gateway path must be an absolute path with no query, fragment or '..' segment.", nameof(gatewayPath));
        }

        Key = key;
        Random = random;
        GatewayPath = gatewayPath;
        KeyCollectionBytes = key.WriteKeyCollection();
    }

    /// <summary>The gateway key.</summary>
    public OhttpGatewayKey Key { get; }

    /// <summary>The configured gateway path.</summary>
    public string GatewayPath { get; }

    internal IOhttpRandom Random { get; }

    internal byte[] KeyCollectionBytes { get; }

    internal bool ClaimsPath(string path) => path == GatewayPath || path == WellKnownPath;

    internal static bool IsPlainAbsolutePath(string path) =>
        path.StartsWith('/')
        && path.IndexOfAny(['?', '#', ' ', '\\']) < 0
        && !path.Split('/').Contains("..", StringComparer.Ordinal);
}
