namespace Surl.Conformance;

[TestClass]
public sealed class SshClientPacketsTests
{
    private static readonly byte[] Identification = "SSH-2.0-libssh2_1.11.1\r\n"u8.ToArray();

    // packet_length 2, padding_length 0, then the message number.
    private static readonly byte[] KexInit = [0, 0, 0, 2, 0, 20];
    private static readonly byte[] NewKeys = [0, 0, 0, 2, 0, 21];

    [TestMethod]
    public void SentNewKeys_APacketWithMessageNumber21_IsTrue() =>
        Assert.IsTrue(SshClientPackets.SentNewKeys([.. Identification, .. KexInit, .. NewKeys]));

    [TestMethod]
    public void SentNewKeys_AClientThatStopsBeforeIt_IsFalse() =>
        Assert.IsFalse(SshClientPackets.SentNewKeys([.. Identification, .. KexInit]));

    [TestMethod]
    public void SentNewKeys_NoIdentificationLine_IsFalse() =>
        Assert.IsFalse(SshClientPackets.SentNewKeys(NewKeys));

    [TestMethod]
    public void SentNewKeys_ATruncatedPacket_IsFalse() =>
        Assert.IsFalse(SshClientPackets.SentNewKeys([.. Identification, 0, 0, 0, 9, 0, 21]));
}
