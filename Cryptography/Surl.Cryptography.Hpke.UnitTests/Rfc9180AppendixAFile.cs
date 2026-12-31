using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;

namespace Surl.Cryptography.Hpke;

/// <summary>Reads the RFC 9180 Appendix A sections copied into <c>Fixtures/rfc9180-appendix-a-nist.txt</c>.</summary>
internal static partial class Rfc9180AppendixAFile
{
    /// <summary>The base-mode vector of section A.<paramref name="number" />.1.</summary>
    public static Rfc9180Vector BaseVector(int number)
    {
        List<(string Name, string Value)> fields = Fields(number);
        string First(string name) => fields.First(field => field.Name == name).Value;
        byte[] Hex(string name) => Convert.FromHexString(First(name));
        List<string> All(string name) => [.. fields.Where(field => field.Name == name).Select(field => field.Value)];

        List<string> sequences = All("sequence number");
        List<string> aads = All("aad");
        List<string> ciphertexts = All("ct");
        List<string> contexts = All("exporter_context");
        List<string> values = All("exported_value");

        return new Rfc9180Vector(
            (HpkeAead)ushort.Parse(First("aead_id"), CultureInfo.InvariantCulture),
            Hex("info"),
            Hex("pkEm"),
            Hex("skEm"),
            Hex("pkRm"),
            Hex("skRm"),
            Hex("key"),
            Hex("base_nonce"),
            Hex("exporter_secret"),
            [.. sequences.Select((sequence, index) => (int.Parse(sequence, CultureInfo.InvariantCulture), Convert.FromHexString(aads[index]), Convert.FromHexString(ciphertexts[index])))],
            [.. contexts.Select((context, index) => (Convert.FromHexString(context), Convert.FromHexString(values[index])))])
        {
            Kem = (HpkeKem)ushort.Parse(First("kem_id"), CultureInfo.InvariantCulture),
            Kdf = (HpkeKdf)ushort.Parse(First("kdf_id"), CultureInfo.InvariantCulture),
        };
    }

    private static List<(string Name, string Value)> Fields(int number)
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("rfc9180-appendix-a-nist.txt")!;
        using StreamReader reader = new(stream);
        List<(string Name, string Value)> fields = [];
        bool inSection = false;
        while (reader.ReadLine() is { } line)
        {
            if (line.EndsWith("Base Setup Information", StringComparison.Ordinal))
            {
                inSection = line.StartsWith($"A.{number}.1.", StringComparison.Ordinal);
            }
            else if (inSection && FieldLine().Match(line) is { Success: true } field)
            {
                fields.Add((field.Groups[1].Value, field.Groups[2].Value.Trim()));
            }
            else if (inSection && ContinuationLine().Match(line) is { Success: true } more)
            {
                (string name, string value) = fields[^1];
                fields[^1] = (name, value + more.Groups[1].Value);
            }
        }

        return fields;
    }

    [GeneratedRegex(@"^\s+([A-Za-z_][A-Za-z_ ]*):(.*)$")]
    private static partial Regex FieldLine();

    [GeneratedRegex(@"^\s+([0-9a-f]+)\s*$")]
    private static partial Regex ContinuationLine();
}
