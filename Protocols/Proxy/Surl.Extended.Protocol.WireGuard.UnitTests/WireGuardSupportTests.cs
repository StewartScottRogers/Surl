namespace Surl.Extended.Protocol.WireGuard;

[TestClass]
public sealed class WireGuardSupportTests
{
    [TestMethod]
    public void ReplayWindow_Counters_AcceptTheNewAndTheUnseenInWindowOnly()
    {
        var window = new WireGuardReplayWindow();

        Assert.IsTrue(window.TryTake(0));
        Assert.IsFalse(window.TryTake(0));
        Assert.IsTrue(window.TryTake(20000));
        Assert.IsTrue(window.TryTake(19999)); // out of order, inside the window
        Assert.IsFalse(window.TryTake(19999)); // taken
        Assert.IsFalse(window.TryTake(20000 - 8192)); // exactly one window behind
        Assert.IsTrue(window.TryTake(20000 - 8191));
        Assert.IsFalse(window.TryTake(1)); // fell out of the window
    }

    [TestMethod]
    public void ReplayWindow_SmallAdvance_ForgetsOnlyTheCountersItPasses()
    {
        var window = new WireGuardReplayWindow();
        Assert.IsTrue(window.TryTake(5));
        Assert.IsTrue(window.TryTake(8192 + 5 + 3)); // 5's slot is reused by 8197 only after a big enough advance

        Assert.IsTrue(window.TryTake(8192 + 5 - 1));
        Assert.IsTrue(window.TryTake(8192 + 5 + 3 + 1));
        Assert.IsFalse(window.TryTake(5));
    }

    [TestMethod]
    public void ReplayWindow_CounterAtTheMessageLimit_IsRefusedEvenWhenNew()
    {
        var window = new WireGuardReplayWindow();

        Assert.IsTrue(window.TryTake(WireGuardLimits.RejectAfterMessages - 1));
        Assert.IsFalse(window.TryTake(WireGuardLimits.RejectAfterMessages));
        Assert.IsFalse(window.TryTake(ulong.MaxValue));
    }

    [TestMethod]
    public void LoadMeter_MoreThanSixteenInASecond_IsUnderLoadUntilTheyAgeOut()
    {
        var meter = new WireGuardLoadMeter();
        DateTimeOffset start = WireGuardTestKit.Epoch;
        for (int taken = 0; taken < 16; taken++)
        {
            meter.Take(start);
        }

        Assert.IsFalse(meter.IsUnderLoad(start));
        meter.Take(start.AddMilliseconds(500));
        Assert.IsTrue(meter.IsUnderLoad(start.AddMilliseconds(999)));
        Assert.IsFalse(meter.IsUnderLoad(start.AddSeconds(1)));
    }

    [TestMethod]
    public void Pad_AnyLength_RoundsUpToAMultipleOf16AndKeepsAKeepaliveEmpty()
    {
        Assert.IsEmpty(WireGuardPacketPadding.Pad([]));
        Assert.HasCount(16, WireGuardPacketPadding.Pad(new byte[1]));
        Assert.HasCount(16, WireGuardPacketPadding.Pad(new byte[16]));
        Assert.HasCount(32, WireGuardPacketPadding.Pad(new byte[17]));
        CollectionAssert.AreEqual(new byte[] { 7, 0, 0 }, WireGuardPacketPadding.Pad([7])[..3]);
    }

    [TestMethod]
    public void Trim_Ipv4AndIpv6_CutsToTheLengthTheHeaderSays()
    {
        byte[] ipv4 = new byte[48];
        ipv4[0] = 0x45;
        ipv4[3] = 40;
        byte[] ipv6 = new byte[64];
        ipv6[0] = 0x60;
        ipv6[5] = 20;

        Assert.HasCount(40, WireGuardPacketPadding.Trim(ipv4));
        Assert.HasCount(60, WireGuardPacketPadding.Trim(ipv6));
    }

    [TestMethod]
    public void Trim_NotIpOrALyingHeader_IsLeftAsItIs()
    {
        byte[] exact = new byte[40];
        exact[0] = 0x45;
        exact[3] = 40;
        byte[] tooLong = new byte[32];
        tooLong[0] = 0x45;
        tooLong[3] = 99;
        byte[] tooShortHeader = new byte[32];
        tooShortHeader[0] = 0x45;
        tooShortHeader[3] = 4;
        byte[] shortV4 = [0x45, 0, 0, 20];
        byte[] shortV6 = [0x60, 0, 0, 0, 0, 1];
        byte[] other = [0x10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

        Assert.AreSame(exact, WireGuardPacketPadding.Trim(exact));
        Assert.AreSame(tooLong, WireGuardPacketPadding.Trim(tooLong));
        Assert.AreSame(tooShortHeader, WireGuardPacketPadding.Trim(tooShortHeader));
        Assert.AreSame(shortV4, WireGuardPacketPadding.Trim(shortV4));
        Assert.AreSame(shortV6, WireGuardPacketPadding.Trim(shortV6));
        Assert.AreSame(other, WireGuardPacketPadding.Trim(other));
        Assert.IsEmpty(WireGuardPacketPadding.Trim([]));
    }

    [TestMethod]
    public async Task DiscardingSink_AnyPacket_CompletesAtOnce()
    {
        await DiscardingWireGuardPacketSink.Instance.ReceivePacketAsync([1], new byte[] { 1 }, CancellationToken.None);
    }
}
