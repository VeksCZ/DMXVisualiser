using System.Collections.Generic;
using System.Linq;
using Xunit;

public class ChannelMonitorTests
{
    static byte[] Data(params int[] liveAddresses)
    {
        var d = new byte[512];
        foreach (int a in liveAddresses) d[a - 1] = 200;
        return d;
    }

    static string Unassigned(ChannelMonitor m, params (int address, int channels)[] fixtures)
    {
        var covered = new bool[512];
        foreach (var f in fixtures) ChannelMonitor.Cover(covered, f.address, f.channels);
        var l = new List<ChannelRange>();
        m.Unassigned(covered, l);
        return string.Join(", ", l.Select(r => r.ToString()));
    }

    [Fact]
    public void SilentUniverseIsNoData()
    {
        var m = new ChannelMonitor();
        Assert.Equal(ChannelSignal.NoData, m.Signal(1, 10));
        m.Update(Data(1), false, 0);
        Assert.Equal(ChannelSignal.NoData, m.Signal(1, 10));
        Assert.Equal("", Unassigned(m));
        Assert.False(m.AllZeros);
    }

    [Fact]
    public void DistinguishesZerosFromLive()
    {
        var m = new ChannelMonitor();
        m.Update(Data(), true, 0);
        Assert.True(m.AllZeros);
        m.Update(Data(119), true, 100);
        Assert.False(m.AllZeros);
        Assert.Equal(ChannelSignal.Live, m.Signal(110, 10));    // poslední kanál světla
        Assert.Equal(ChannelSignal.Zeros, m.Signal(120, 10));   // hned vedle
        Assert.Equal(ChannelSignal.Zeros, m.Signal(109, 10));
    }

    [Fact]
    public void ShortBlackoutStaysLive()
    {
        var m = new ChannelMonitor();
        m.Update(Data(5), true, 0);
        m.Update(Data(), true, ChannelMonitor.HoldMs);
        Assert.Equal(ChannelSignal.Live, m.Signal(1, 10));
        m.Update(Data(), true, ChannelMonitor.HoldMs + 1);
        Assert.Equal(ChannelSignal.Zeros, m.Signal(1, 10));
    }

    [Fact]
    public void LostDataForgetsHistory()
    {
        var m = new ChannelMonitor();
        m.Update(Data(5), true, 0);
        m.Update(Data(5), false, 10);
        m.Update(Data(), true, 20);
        Assert.Equal(ChannelSignal.Zeros, m.Signal(1, 10));
        Assert.Equal(0, m.Values[4]);
    }

    [Fact]
    public void FindsUnassignedChannels()
    {
        var m = new ChannelMonitor();
        m.Update(Data(33, 59, 61, 67, 110, 512), true, 0);
        Assert.Equal("59–67, 512", Unassigned(m, (33, 13), (110, 10)));   // mezera uvnitř světla se spojí
        Assert.Equal("", Unassigned(m, (1, 512)));
    }

    [Fact]
    public void FixtureSplitsUnassignedRanges()
    {
        var m = new ChannelMonitor();
        m.Update(Data(10, 14, 40), true, 0);
        Assert.Equal("10, 14, 40", Unassigned(m, (12, 1)));
    }

    [Fact]
    public void FixtureOverTheEndOfUniverseIsSafe()
    {
        var m = new ChannelMonitor();
        m.Update(Data(512), true, 0);
        Assert.Equal(ChannelSignal.Live, m.Signal(508, 20));
        Assert.Equal(ChannelSignal.Zeros, m.Signal(600, 10));
        Assert.Equal("", Unassigned(m, (508, 20), (600, 10), (0, 1)));
    }

    [Fact]
    public void StoreListsActiveUniverses()
    {
        var s = new UniverseStore();
        s.Submit(1, new byte[512], 0, 512, 0, 100, 0);
        s.Submit(0, new byte[512], 0, 512, 0, 100, 5000);
        var l = new List<int>();
        s.ActiveList(5000, l);
        Assert.Equal(new[] { 0 }, l);
    }
}
