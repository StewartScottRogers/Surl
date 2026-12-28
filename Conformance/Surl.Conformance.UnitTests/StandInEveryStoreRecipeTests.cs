using System.Buffers.Text;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Surl.Api;
using Surl.Protocol.Abstractions;

namespace Surl.Conformance;

/// <summary>
/// Recipe: a test suite fills every store one instance can hold, snapshots, changes, restores and resets them
/// (BL-3067, FR-061). One <see cref="SurlServer"/> is started so that it holds them all, and each store has one row
/// saying how to add something to it and how to see what it holds. The stores are read from the code: every
/// <see cref="StoreKind"/> member and every <see cref="StoreName"/> a Surl assembly declares in a static member, so a
/// new store without a row, or one this instance does not hold, fails. It runs no upstream curl: most of these
/// stores have no client in curl, so the recipe is proven through <c>Surl.Api</c> (ADR-0236).
/// </summary>
[TestClass]
public sealed class StandInEveryStoreRecipeTests
{
    private const string Bob = "bob@example.test";
    private const string BearerToken = "t0ken";
    private const string ProtectedFile = "token.txt";
    private const string OpenFile = "open.txt";

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    public async Task EveryStore_FilledSnapshottedChangedRestoredAndReset_HoldsWhatEachStepSays()
    {
        using var proofKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var clock = new StandInFrozenClockTimeProvider();
        await using var server = await StartAsync(clock);
        var stores = StoresOf(server, proofKey, clock);
        CollectionAssert.AreEquivalent(StoresTheCodeDeclares(), stores.Keys.ToArray(), "each store the code declares needs a row");
        CollectionAssert.AreEquivalent(
            stores.Keys.ToArray(), server.GetHeldStoreNames().Select(name => name.Text).ToArray(), "the instance holds each store");

        var configured = await ReadAllAsync(stores);
        await AddToAllAsync(stores, "one");
        var filled = await ReadAllAsync(stores);
        var snapshot = await server.SnapshotAsync(Token);
        await AddToAllAsync(stores, "two");
        var changed = await ReadAllAsync(stores);
        await server.RestoreAsync(snapshot, Token);
        var restored = await ReadAllAsync(stores);
        await AddToAllAsync(stores, "two");
        var changedAgain = await ReadAllAsync(stores);
        await server.ResetAsync(Token);
        var reset = await ReadAllAsync(stores);

        foreach (var name in stores.Keys)
        {
            Assert.AreNotEqual(configured[name], filled[name], $"{name}: filling it changes what it holds");
            Assert.AreNotEqual(filled[name], changed[name], $"{name}: the change after the snapshot shows");
            Assert.AreEqual(filled[name], restored[name], $"{name}: restore");
            Assert.AreNotEqual(configured[name], changedAgain[name], $"{name}: there is something for the reset to remove");
            Assert.AreEqual(configured[name], reset[name], $"{name}: reset");
        }
    }

    // Every name a store can have in this code: the built-in kinds, and each static StoreName of a Surl assembly. The
    // content the protocol servers are given is registered as `served_content` beside the `content` store and is no
    // store of its own.
    private static string[] StoresTheCodeDeclares()
    {
        var declared = Directory.GetFiles(AppContext.BaseDirectory, "Surl.*.dll")
            .Select(path => Assembly.LoadFrom(path))
            .Where(assembly => !assembly.GetName().Name!.EndsWith("Tests", StringComparison.Ordinal))
            .SelectMany(assembly => assembly.GetTypes())
            .SelectMany(StaticStoreNamesOf);
        return Enum.GetValues<StoreKind>()
            .Select(kind => ((StoreName)kind).Text)
            .Concat(declared)
            .Where(text => text.Length > 0 && text != "served_content")
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    private static IEnumerable<string> StaticStoreNamesOf(Type type)
    {
        const BindingFlags Statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        if (type.ContainsGenericParameters)
        {
            return [];
        }

        var fields = type.GetFields(Statics).Where(field => field.FieldType == typeof(StoreName)).Select(field => field.GetValue(null));
        var properties = type.GetProperties(Statics)
            .Where(property => property.PropertyType == typeof(StoreName) && property.GetIndexParameters().Length == 0)
            .Select(property => property.GetValue(null));
        return fields.Concat(properties).Select(value => ((StoreName)value!).Text);
    }

    private static async Task AddToAllAsync(Dictionary<string, StoreRow> stores, string tag)
    {
        foreach (var row in stores.Values)
        {
            await row.AddAsync(tag);
        }
    }

    private static async Task<Dictionary<string, string>> ReadAllAsync(Dictionary<string, StoreRow> stores)
    {
        var held = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, row) in stores)
        {
            held[name] = await row.ReadAsync();
        }

        return held;
    }

    private Task<SurlServer> StartAsync(TimeProvider clock)
    {
        var options = new SurlServerOptions
        {
            TimeProvider = clock,
            RandomSeed = 1,
            AreExtensionsTurnedOn = true,
            AllowAnonymous = true,
            AllowPlaintextAuthentication = true,
            AllowUploads = true,
            ResumableUploads = true,
            WebDav = true,
            OtlpReceiver = true,
            PrivacyPassIssuer = true,
            PrivacyPassIssuerName = "issuer.example",
            OAuth2AllowPlainHttp = true,
        };
        foreach (var scheme in new[] { "http", "https", "redis", "memcached", "ldap", "dns", "xmpp", "grpc", "telnet", "amqp", "kafka", "mqtt5", "smtp" })
        {
            options.ListenUrls.Add($"{scheme}://127.0.0.1:0");
        }

        options.RequirePrivateTokenPaths.Add("/" + ProtectedFile);
        options.Files[ProtectedFile] = "token\n"u8.ToArray();
        options.Files[OpenFile] = "open\n"u8.ToArray();
        options.Files["dictionary-one"] = "dictionary one"u8.ToArray();
        options.Files["dictionary-two"] = "dictionary two"u8.ToArray();
        options.OAuth2Clients.Add(new SurlOAuth2Client("configured", "configured-secret"));
        options.Accounts.Add(new SurlAccount(string.Empty, BearerToken));
        options.MailDomains.Add("example.test");
        options.Mailboxes.Add($"{Bob}:secret");

        // --dpop-required holds the dpop store, a proxy with an account the proxy_accounts store, and the TLS-SRP
        // account the tls_srp_accounts store.
        foreach (var argument in new[] { "--dpop-required", "-x", "http://127.0.0.1:0/", "-U", "alice:secret", "--tlsuser", "jsmith", "--tlspassword", "abc" })
        {
            options.AdditionalArguments.Add(argument);
        }

        return SurlServer.StartAsync(options, Token);
    }

    private Dictionary<string, StoreRow> StoresOf(SurlServer server, ECDsa proofKey, TimeProvider clock)
    {
        var rows = new Dictionary<string, StoreRow>(StringComparer.Ordinal);
        AddFileMailAndMessageRows(rows, server);
        AddAccountAndKeyedRows(rows, server);
        AddWebRows(rows, server, proofKey, clock);
        AddBrokerRows(rows, server);
        return rows;
    }

    private void AddFileMailAndMessageRows(Dictionary<string, StoreRow> rows, SurlServer server)
    {
        rows["content"] = new(
            tag => server.Files.PutAsync($"/{tag}.txt", Encoding.UTF8.GetBytes(tag), Token),
            () => OperationAsync(server, "content", "list_folder", ("request_path", Text("/")), ("limit", Number(100))));
        rows["mail"] = new(
            tag => server.Mail.DeliverAsync(Bob, Encoding.UTF8.GetBytes($"Subject: {tag}\r\n\r\n{tag}\r\n"), Token),
            async () => string.Join(
                ",", (await server.Mail.ListMessagesAsync(Bob, "INBOX", cancellationToken: Token)).Messages.Select(message => message.Uid)));
        rows["bus"] = new(
            tag => server.Messages.PublishAsync($"recipe/{tag}", Encoding.UTF8.GetBytes(tag), retain: true, Token),
            async () => $"{await server.Messages.ReadRetainedAsync("recipe/one", Token) is not null},"
                + $"{await server.Messages.ReadRetainedAsync("recipe/two", Token) is not null}");
    }

    private void AddAccountAndKeyedRows(Dictionary<string, StoreRow> rows, SurlServer server)
    {
        foreach (var store in new[] { "accounts", "proxy_accounts", "tls_srp_accounts" })
        {
            rows[store] = SeededRow(server, store, "add_account", "list_accounts", tag => [("user_name", Text(tag)), ("password", Text(tag + "-secret"))]);
        }

        rows["keyspace"] = new(
            tag => server.Keys.SetAsync(tag, tag, cancellationToken: Token),
            () => OperationAsync(server, "keyspace", "list_keys", ("database", Number(0)), ("pattern", Text("*"))));
        rows["memcached"] = new(
            tag => server.MemcachedItems.SetAsync(tag, tag, cancellationToken: Token),
            () => OperationAsync(server, "memcached", "list_items", ("pattern", Text("*"))));
        rows["directory"] = new(
            tag => server.Directory.AddEntriesAsync($"dn: dc={tag}\nobjectClass: domain\ndc: {tag}\n", Token),
            () => server.Directory.ExportLdifAsync(Token));
        rows["zones"] = new(
            tag => server.Zones.AddZoneAsync(
                tag + ".test", $"$TTL 60\n@ IN SOA ns hostmaster 1 60 60 60 60\n@ IN NS ns\nns IN A 127.0.0.1\n", Token),
            async () => string.Join(",", await server.Zones.ListAsync(Token)));
        rows["xmpp"] = SeededRow(
            server, "xmpp", "add_roster_item", "list_roster_items", tag => [("account", Text("ann@example.test")), ("contact", Text(tag + "@example.test"))]);
        rows["telnet"] = SeededRow(server, "telnet", "add_reply", "list_script", tag => [("line", Text(tag)), ("reply", Text(tag))]);
        rows["grpc"] = SeededRow(server, "grpc", "add_method", "list_methods", tag => [("service", Text("recipe.Greeter")), ("method", Text(tag))]);
    }

    private void AddWebRows(Dictionary<string, StoreRow> rows, SurlServer server, ECDsa proofKey, TimeProvider clock)
    {
        rows["routes"] = SeededRow(server, "routes", "add_route", "list_routes", tag => [("method", Text("GET")), ("path", Text("/" + tag))]);
        rows["sse"] = SeededRow(server, "sse", "add_stream", "list_streams", tag => [("path", Text("/events-" + tag))]);
        rows["compression_dictionaries"] = SeededRow(
            server, "compression_dictionaries", "add_dictionary", "list_dictionaries", tag => [("path", Text("/dictionary-" + tag))]);
        rows["oauth2"] = SeededRow(server, "oauth2", "add_client", "list_clients", tag => [("id", Text(tag)), ("secret", Text(tag + "-secret"))]);
        rows["webdav"] = new(
            tag => OperationAsync(server, "webdav", "set_property", ("path", Text("/" + OpenFile)), ("namespace", Text("urn:recipe")), ("name", Text(tag))),
            () => OperationAsync(server, "webdav", "list_properties", ("path", Text("/" + OpenFile))));
        rows["otlp"] = SeededRow(
            server, "otlp", "add_export", "list_exports", _ => [("signal", Text("traces")), ("body", Bytes("""{"resourceSpans":[]}"""))]);
        rows["uploads"] = SeededRow(server, "uploads", "seed_upload", "list_uploads", tag => [("path", Text("/upload-" + tag)), ("length", Number(10))]);
        rows["dpop"] = new(
            tag => SendProofAsync(server, proofKey, clock, tag),
            () => OperationAsync(server, "dpop", "list_proofs"));
        rows["privacy_pass"] = new(
            tag => SpendTokenAsync(server, tag),
            () => OperationAsync(server, "privacy_pass", "list_spent"));
    }

    // The stores only a client's own traffic fills, so each row speaks its protocol.
    private void AddBrokerRows(Dictionary<string, StoreRow> rows, SurlServer server)
    {
        var mqtt = UrlOf(server, "mqtt5");
        var amqp = UrlOf(server, "amqp");
        var kafka = UrlOf(server, "kafka");
        rows["sessions"] = new(
            tag => StandInBrokerClientBytes.KeepMqtt5SessionAsync(mqtt, tag, Token),
            async () => $"{await StandInBrokerClientBytes.HasMqtt5SessionAsync(mqtt, "one", Token)},"
                + $"{await StandInBrokerClientBytes.HasMqtt5SessionAsync(mqtt, "two", Token)}");
        rows["exchanges"] = new(
            tag => StandInBrokerClientBytes.DeclareAmqpExchangeAsync(amqp, tag, Token),
            async () => $"{await StandInBrokerClientBytes.HasAmqpExchangeAsync(amqp, "one", Token)},"
                + $"{await StandInBrokerClientBytes.HasAmqpExchangeAsync(amqp, "two", Token)}");
        rows["producers"] = new(
            tag => StandInBrokerClientBytes.ProduceAsync(kafka, (short)(tag == "one" ? 0 : 1), Token),
            async () => $"{await StandInBrokerClientBytes.ReadProducerWindowAsync(kafka, Token)}");
    }

    private StoreRow SeededRow(
        SurlServer server, string store, string seed, string list, Func<string, (string, StoreArgumentValue)[]> argumentsFor) =>
        new(tag => OperationAsync(server, store, seed, argumentsFor(tag)), () => OperationAsync(server, store, list));

    private async Task<string> OperationAsync(
        SurlServer server, string store, string operation, params (string Name, StoreArgumentValue Value)[] arguments)
    {
        var result = await server.RunStoreOperationAsync(
            new StoreName(store), operation, arguments.ToDictionary(argument => argument.Name, argument => argument.Value), Token);
        return result.Json.GetRawText();
    }

    // A request with an RFC 9449 proof, which the dpop store then remembers.
    private async Task SendProofAsync(SurlServer server, ECDsa key, TimeProvider clock, string tag)
    {
        var url = UrlOf(server, "http");
        var target = $"http://{url.Host}:{url.Port}/{OpenFile}";
        var point = key.ExportParameters(false).Q;
        var header = $$$"""{"typ":"dpop+jwt","alg":"ES256","jwk":{"kty":"EC","crv":"P-256","x":"{{{Base64Url.EncodeToString(point.X!)}}}","y":"{{{Base64Url.EncodeToString(point.Y!)}}}"}}""";
        var claims = $$"""{"jti":"{{tag}}-{{Guid.NewGuid():N}}","htm":"GET","htu":"{{target}}","iat":{{clock.GetUtcNow().ToUnixTimeSeconds()}},"ath":"{{Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(BearerToken)))}}"}""";
        var input = Base64Url.EncodeToString(Encoding.UTF8.GetBytes(header)) + "." + Base64Url.EncodeToString(Encoding.UTF8.GetBytes(claims));
        var signature = key.SignData(Encoding.ASCII.GetBytes(input), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

        await GetOkAsync(url, OpenFile, $"Authorization: DPoP {BearerToken}\r\nDPoP: {input}.{Base64Url.EncodeToString(signature)}\r\n");
    }

    // A token the privacy_pass store mints, spent on the protected file.
    private async Task SpendTokenAsync(SurlServer server, string tag)
    {
        var url = UrlOf(server, "http");
        var minted = await server.RunStoreOperationAsync(
            new StoreName("privacy_pass"),
            "mint_token",
            new Dictionary<string, StoreArgumentValue>
            {
                ["path"] = Text("/" + ProtectedFile),
                ["host"] = Text($"{url.Host}:{url.Port}"),
                ["nonce"] = Text(Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(tag + Guid.NewGuid())))),
            },
            Token);

        await GetOkAsync(url, ProtectedFile, $"Authorization: {minted.Json.GetProperty("authorization").GetString()}\r\n");
    }

    private async Task GetOkAsync(Uri url, string file, string headerLines)
    {
        var request = $"GET /{file} HTTP/1.1\r\nHost: {url.Host}:{url.Port}\r\n{headerLines}Connection: close\r\n\r\n";
        var answer = await StandInLoopbackClient.ExchangeAsync(url, Encoding.ASCII.GetBytes(request), Token);
        StringAssert.StartsWith(Encoding.Latin1.GetString(answer), "HTTP/1.1 200 ");
    }

    private static Uri UrlOf(SurlServer server, string scheme) => server.BoundUrls.First(bound => bound.Scheme == scheme);

    private static StoreArgumentValue Text(string value) => StoreArgumentValue.Text(value);

    private static StoreArgumentValue Bytes(string value) => StoreArgumentValue.Bytes(Encoding.UTF8.GetBytes(value));

    private static StoreArgumentValue Number(long value) => StoreArgumentValue.Integer(value);

    // How one store is filled with something named by a tag, and what it holds now, as text to compare.
    private sealed record StoreRow(Func<string, Task> AddAsync, Func<Task<string>> ReadAsync);
}
