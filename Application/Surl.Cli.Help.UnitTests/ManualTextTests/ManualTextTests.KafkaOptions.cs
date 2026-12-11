namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] KafkaOptionsSectionLines =>
    [
        "KAFKA OPTIONS",
        "",
        "    --kafka-fetch-compression <codec> (none, gzip, snappy, lz4, zstd; default",
        "    none) compresses the record batches the Kafka broker serves to a fetch for",
        "    kafka and kafkas listen URLs. surl --aihelp kafka says more.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheKafkaOptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(KafkaOptionsSectionLines.Select(line => line + NewLine)));
}
