namespace Surl.Cli.Help;

public static partial class ManualText
{
    /// <summary>The manual's <c>KAFKA OPTIONS</c> section, one line per element.</summary>
    private static IReadOnlyList<string> KafkaOptionsSection =>
    [
        "KAFKA OPTIONS",
        "",
        "    --kafka-fetch-compression <codec> (none, gzip, snappy, lz4, zstd; default",
        "    none) compresses the record batches the Kafka broker serves to a fetch for",
        "    kafka and kafkas listen URLs. surl --aihelp kafka says more.",
        "",
    ];
}
