namespace Surl.Tls13;

/// <summary>An ECHConfigList (RFC 9849 section 4): ECHConfig structures in decreasing order of preference.</summary>
public static class EchConfigList
{
    private const int MinimumListLength = 4;

    /// <summary>Reads a list, its two-byte length included.</summary>
    /// <param name="list">The whole ECHConfigList.</param>
    /// <returns>Every configuration, those of unknown versions among them, in the list's order.</returns>
    /// <exception cref="TlsAlertException">
    /// A length overruns, a vector is out of its range or bytes are left over
    /// (<see cref="TlsAlert.DecodeError"/>), or a configuration repeats an extension
    /// (<see cref="TlsAlert.IllegalParameter"/>).
    /// </exception>
    public static IReadOnlyList<EchConfig> Read(ReadOnlySpan<byte> list)
    {
        var reader = new TlsReader(list);
        var entries = new TlsReader(reader.ReadVector16(MinimumListLength));
        reader.ExpectEnd("the ECHConfigList");
        var configs = new List<EchConfig>();
        while (!entries.IsAtEnd)
        {
            configs.Add(EchConfig.Read(ref entries));
        }

        return configs;
    }

    /// <summary>Writes <paramref name="configs"/> as a list, its two-byte length included.</summary>
    /// <param name="configs">The configurations, most preferred first.</param>
    /// <returns>The ECHConfigList.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The configurations are longer than 65535 bytes together.</exception>
    public static byte[] Write(IEnumerable<EchConfig> configs)
    {
        ArgumentNullException.ThrowIfNull(configs);
        return TlsWriter.Body(writer => writer.WriteVector(2, list =>
        {
            foreach (var config in configs)
            {
                list.WriteBytes(config.Encoded.Span);
            }
        }));
    }
}
