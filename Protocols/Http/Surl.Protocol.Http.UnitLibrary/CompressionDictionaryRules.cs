using System.Security.Cryptography;
using Surl.Content;
using Surl.HttpServing;

namespace Surl.Protocol.Http;

/// <summary>
/// The compression dictionaries one HTTP server serves (RFC 9842; ADR-0214 decisions 3 and 6): which content-store paths are
/// dictionaries, and, for a request, which dictionary its <c>Available-Dictionary</c> names. The dictionary's hash is that of the
/// file as the store holds it at the moment of the request, so replacing the file changes it at once.
/// </summary>
public sealed class CompressionDictionaryRules
{
    /// <summary>The most dictionaries one server holds (ADR-0214 decision 10).</summary>
    public const int MaxRules = 16;

    /// <summary>The largest dictionary file that is hashed and used: 1 MiB (ADR-0214 decision 10).</summary>
    public const long MaxDictionaryBytes = 1024 * 1024;

    private const int HashLength = 32;

    /// <summary>The most answers <see cref="Uses"/> keeps; the oldest are dropped past it.</summary>
    public const int MaxUses = 1000;

    private readonly object gate = new();
    private readonly ContentStore contentStore;
    private readonly List<(CompressionDictionaryRule Rule, bool KeepOnReset)> held = [];
    private readonly List<CompressionDictionaryUse> uses = [];

    /// <summary>Creates the rules over the store the dictionaries are files of; the rules given are configuration, kept by a reset.</summary>
    /// <param name="contentStore">The content store a dictionary's path is looked up in.</param>
    /// <param name="rules">The dictionaries, at most <see cref="MaxRules"/>.</param>
    public CompressionDictionaryRules(ContentStore contentStore, IReadOnlyList<CompressionDictionaryRule> rules)
    {
        ArgumentNullException.ThrowIfNull(contentStore);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rules.Count, MaxRules);
        this.contentStore = contentStore;
        held.AddRange(rules.Select(rule => (rule, true)));
    }

    /// <summary>Raised, outside the lock, for each answer recorded by <see cref="RecordUse"/>.</summary>
    public event Action<CompressionDictionaryUse>? UseRecorded;

    /// <summary>The answers made with a dictionary or that missed one, oldest first, the newest <see cref="MaxUses"/>.</summary>
    public IReadOnlyList<CompressionDictionaryUse> Uses
    {
        get
        {
            lock (gate)
            {
                return [.. uses];
            }
        }
    }

    /// <summary>The rules held now, in the order added.</summary>
    public IReadOnlyList<CompressionDictionaryRule> Rules => CurrentRules();

    /// <summary>Adds a rule while the server runs.</summary>
    /// <param name="rule">The rule.</param>
    /// <param name="keepOnReset">Whether a reset keeps it.</param>
    /// <exception cref="InvalidOperationException">The path is already a rule's, or <see cref="MaxRules"/> rules are held.</exception>
    public void Add(CompressionDictionaryRule rule, bool keepOnReset)
    {
        ArgumentNullException.ThrowIfNull(rule);
        lock (gate)
        {
            if (held.Any(entry => entry.Rule.Path == rule.Path))
            {
                throw new InvalidOperationException("path: a dictionary is already held at that path.");
            }

            if (held.Count >= MaxRules)
            {
                throw new InvalidOperationException($"At most {MaxRules} dictionaries are held.");
            }

            held.Add((rule, keepOnReset));
        }
    }

    /// <summary>Removes the rule at a dictionary path; the file stays in the content store.</summary>
    /// <param name="path">The dictionary's path.</param>
    /// <returns>Whether a rule was removed.</returns>
    public bool Remove(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        lock (gate)
        {
            return held.RemoveAll(entry => entry.Rule.Path == path) > 0;
        }
    }

    /// <summary>Records an answer and tells <see cref="UseRecorded"/>'s subscribers.</summary>
    /// <param name="use">The answer.</param>
    public void RecordUse(CompressionDictionaryUse use)
    {
        ArgumentNullException.ThrowIfNull(use);
        lock (gate)
        {
            uses.Add(use);
            if (uses.Count > MaxUses)
            {
                uses.RemoveAt(0);
            }
        }

        UseRecorded?.Invoke(use);
    }

    /// <summary>Removes every rule added without keep-on-reset and forgets the recorded answers; configured rules stay.</summary>
    public void Reset()
    {
        lock (gate)
        {
            held.RemoveAll(entry => !entry.KeepOnReset);
            uses.Clear();
        }
    }

    /// <summary>Takes every rule as it is now.</summary>
    /// <returns>What puts the rules back and forgets the recorded answers, and the characters of the rules' text held.</returns>
    public (Action Restore, long ByteCount) TakeSnapshot()
    {
        List<(CompressionDictionaryRule Rule, bool KeepOnReset)> taken;
        lock (gate)
        {
            taken = [.. held];
        }

        return (
            () =>
            {
                lock (gate)
                {
                    held.Clear();
                    held.AddRange(taken);
                    uses.Clear();
                }
            },
            taken.Sum(entry => (long)(entry.Rule.Path.Length + entry.Rule.Pattern.Text.Length + entry.Rule.Id.Length)));
    }

    /// <summary>Lists each rule with the hash and size its file has in the content store now.</summary>
    /// <param name="cancellationToken">Cancels reading the files.</param>
    /// <returns>The rules in the order added.</returns>
    public async Task<IReadOnlyList<CompressionDictionaryListing>> ListAsync(CancellationToken cancellationToken)
    {
        (CompressionDictionaryRule Rule, bool KeepOnReset)[] snapshot;
        lock (gate)
        {
            snapshot = [.. held];
        }

        var listings = new List<CompressionDictionaryListing>();
        foreach (var (rule, keepOnReset) in snapshot)
        {
            var loaded = await LoadAsync(rule, cancellationToken);
            listings.Add(new CompressionDictionaryListing(
                rule,
                loaded.Hash is null ? null : Convert.ToHexStringLower(loaded.Hash),
                loaded.State == DictionaryState.Missing ? null : loaded.Size,
                keepOnReset));
        }

        return listings;
    }

    private CompressionDictionaryRule[] CurrentRules()
    {
        lock (gate)
        {
            return [.. held.Select(entry => entry.Rule)];
        }
    }

    /// <summary>The rule whose dictionary file is at <paramref name="requestPath"/>, or <see langword="null"/>.</summary>
    /// <param name="requestPath">The request path, with no query or fragment.</param>
    /// <returns>The rule, or <see langword="null"/> for a path that is no dictionary's.</returns>
    public CompressionDictionaryRule? RuleForDictionaryAt(string requestPath) =>
        CurrentRules().FirstOrDefault(rule => rule.Path == requestPath);

    /// <summary>Whether <paramref name="requestPath"/> fits the <c>match</c> of any dictionary (ADR-0214 decision 5: such a path varies).</summary>
    /// <param name="requestPath">The request path, with no query or fragment.</param>
    /// <returns><see langword="true"/> when some rule's <c>match</c> matches it.</returns>
    public bool AnyMatches(string requestPath) =>
        CurrentRules().Any(rule => rule.Pattern.Matches(requestPath));

    /// <summary>
    /// Finds the dictionary a request's <c>Available-Dictionary</c> names. A missing, malformed or repeated field names none and
    /// is no error (ADR-0214 decision 3); a well-formed hash that names no dictionary the request fits says why in
    /// <see cref="CompressionDictionaryLookup.MissReason"/>.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="responseFields">The fields the answer will carry, which RFC 9842 section 9.3.3's cross-origin check reads.</param>
    /// <param name="cancellationToken">Cancels reading the dictionary files.</param>
    /// <returns>The lookup.</returns>
    public async Task<CompressionDictionaryLookup> FindAsync(HttpRequest request, IReadOnlyList<KeyValuePair<string, string>> responseFields, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(responseFields);
        if (AvailableDictionaryHash(request.Fields) is not { } hash)
        {
            return CompressionDictionaryLookup.NotAsked;
        }

        var dictionaryId = DictionaryIdOf(request.Fields);
        var requestPath = CookieHandler.PathOf(request.Target);
        var destination = FieldValue(request.Fields, "Sec-Fetch-Dest");
        var loaded = new List<LoadedDictionary>();
        foreach (var rule in CurrentRules())
        {
            loaded.Add(await LoadAsync(rule, cancellationToken));
        }

        var named = loaded.Where(candidate => candidate.Hash is not null && candidate.Hash.AsSpan().SequenceEqual(hash)).ToArray();
        var found = named.FirstOrDefault(candidate => candidate.Rule.Fits(requestPath, destination));
        if (found is null)
        {
            return Missed(MissReasonOf(named.Length > 0, loaded.Where(candidate => candidate.Rule.Fits(requestPath, destination)).ToArray()), dictionaryId);
        }

        return AllowsDictionaryCompression(request, responseFields)
            ? new CompressionDictionaryLookup(found.Rule, found.Bytes, found.Hash, null, dictionaryId)
            : Missed("cors", dictionaryId);
    }

    /// <summary>
    /// RFC 9842 section 9.3.3's algorithm: <see langword="false"/> for a cross-origin request whose answer does not pass the
    /// CORS check, so dictionary compression must not be used for it. A request with no <c>Sec-Fetch-Site</c> or
    /// <c>Sec-Fetch-Mode</c> (any non-browser client) is not cross-origin.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="responseFields">The fields the answer will carry.</param>
    /// <returns><see langword="true"/> when dictionary compression may be used.</returns>
    public static bool AllowsDictionaryCompression(HttpRequest request, IReadOnlyList<KeyValuePair<string, string>> responseFields)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(responseFields);
        var site = FieldValue(request.Fields, "Sec-Fetch-Site");
        var mode = FieldValue(request.Fields, "Sec-Fetch-Mode");
        if (site is null || site.Equals("same-origin", StringComparison.OrdinalIgnoreCase)
            || mode is null || mode.Equals("navigate", StringComparison.OrdinalIgnoreCase) || mode.Equals("same-origin", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var allowedOrigin = FieldValue(responseFields, "Access-Control-Allow-Origin");
        var origin = FieldValue(request.Fields, "Origin");

        return mode.Equals("cors", StringComparison.OrdinalIgnoreCase)
            && allowedOrigin is not null
            && origin is not null
            && (allowedOrigin == "*" || allowedOrigin == origin);
    }

    private static CompressionDictionaryLookup Missed(string reason, string? dictionaryId) =>
        new(null, null, null, reason, dictionaryId);

    // A hash that is some dictionary's but no fitting one's is "not-matching"; otherwise the fitting dictionaries say why
    // none could be named: a file gone, a file too large, or simply a different hash.
    private static string MissReasonOf(bool hashNamesADictionary, LoadedDictionary[] fitting)
    {
        if (hashNamesADictionary)
        {
            return "not-matching";
        }

        if (fitting.Any(candidate => candidate.State == DictionaryState.Missing))
        {
            return "dictionary-missing";
        }

        return fitting.Any(candidate => candidate.State == DictionaryState.TooLarge) ? "too-large" : "hash-mismatch";
    }

    private async Task<LoadedDictionary> LoadAsync(CompressionDictionaryRule rule, CancellationToken cancellationToken)
    {
        var mapping = contentStore.MapRequestPath(rule.Path);
        if (!mapping.IsMapped || contentStore.GetFileStatus(mapping) is not { } status)
        {
            return new LoadedDictionary(rule, DictionaryState.Missing, null, null, 0);
        }

        if (status.Length > MaxDictionaryBytes)
        {
            return new LoadedDictionary(rule, DictionaryState.TooLarge, null, null, status.Length);
        }

        using var bytes = new MemoryStream();
        await contentStore.CopyFileBytesAsync(mapping, ContentByteRange.WholeFile(status.Length), bytes, cancellationToken);
        var content = bytes.ToArray();

        return new LoadedDictionary(rule, DictionaryState.Present, content, SHA256.HashData(content), content.Length);
    }

    // One Available-Dictionary field holding one Byte Sequence of 32 bytes (RFC 9842 section 2.2, RFC 8941 section 3.3.5).
    private static byte[]? AvailableDictionaryHash(IReadOnlyList<KeyValuePair<string, string>> fields)
    {
        var values = fields.Where(field => field.Key.Equals("Available-Dictionary", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (values.Length != 1)
        {
            return null;
        }

        var value = values[0].Value.Trim();
        if (value.Length < 2 || value[0] != ':' || value[^1] != ':')
        {
            return null;
        }

        var hash = new byte[HashLength];

        return Convert.TryFromBase64String(value[1..^1], hash, out var written) && written == HashLength ? hash : null;
    }

    private static string? DictionaryIdOf(IReadOnlyList<KeyValuePair<string, string>> fields) =>
        FieldValue(fields, "Dictionary-ID") is { } value && StructuredFieldString.TryRead(value.Trim(), out var text) ? text : null;

    private static string? FieldValue(IReadOnlyList<KeyValuePair<string, string>> fields, string name) =>
        fields.FirstOrDefault(field => field.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;

    private enum DictionaryState
    {
        Present,
        Missing,
        TooLarge,
    }

    private sealed record LoadedDictionary(CompressionDictionaryRule Rule, DictionaryState State, byte[]? Bytes, byte[]? Hash, long Size);
}
