namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] S3OptionsSectionLines =>
    [
        "S3 OPTIONS",
        "",
        "    The extended S3 server answers s3 listen URLs over TLS: each top-level",
        "    directory of the served root is a bucket. Every request needs an AWS",
        "    Signature Version 4 signature from an account, or --allow-anonymous for",
        "    reads. PutObject and DeleteObject need --allow-uploads, and ListObjectsV2",
        "    and ListBuckets --list-directories; HeadBucket needs neither. s3 needs",
        "    --cert, --self-signed or TLS-SRP, or --s3-plaintext to serve it as plain",
        "    HTTP. surl --aihelp s3 says how each request is answered.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheS3OptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(S3OptionsSectionLines.Select(line => line + NewLine)));
}
