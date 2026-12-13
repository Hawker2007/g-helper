using GKeyboard;
using GKeyboard.Layouts;
using GKeyboard.Protocol;
using Xunit;

namespace GKeyboard.Core.Tests;

public class DirectLedProtocolTests
{
    private static readonly KeyboardLayout Layout = KeyboardLayouts.All["StrixScopeII"];

    [Fact]
    public void SplitsIntoFourteenKeyPackets()
    {
        var colors = Enumerable.Range(0, 106).Select(i => new Rgb((byte)i, 0, 0)).ToArray();
        var packets = DirectLedProtocol.BuildPackets(KeyboardModels.StrixScopeII, Layout, colors, 100);

        Assert.Equal(8, packets.Count);
        Assert.All(packets.Take(7), p =>
        {
            Assert.Equal(14, p[3]);
            Assert.Equal(61, p.Length);
        });

        Assert.Equal(8, packets[^1][3]);
        Assert.Equal(5 + 8 * 4, packets[^1].Length);
        Assert.Single(packets, p => p[3] == 14 && p[5] == Layout.LedIds[0]);
    }

    [Fact]
    public void PacketHeaderIsVendorDirectCommand()
    {
        var packet = DirectLedProtocol.BuildPackets(
            KeyboardModels.StrixScopeII96WirelessOmni, Layout, new[] { Rgb.Red }, 100)[0];

        Assert.Equal(0x02, packet[0]);
        Assert.Equal(0xC0, packet[1]);
        Assert.Equal(0x81, packet[2]);
        Assert.Equal(1, packet[3]);
        Assert.Equal(0, packet[4]);
    }

    [Fact]
    public void LedIdsComeFromLayoutMap()
    {
        var colors = new[] { Rgb.White, Rgb.White, Rgb.White };
        var packet = DirectLedProtocol.BuildPackets(KeyboardModels.StrixScopeII, Layout, colors, 100)[0];

        Assert.Equal(Layout.LedIds[0], packet[5]);
        Assert.Equal(Layout.LedIds[1], packet[9]);
        Assert.Equal(Layout.LedIds[2], packet[13]);
    }

    [Theory]
    [InlineData(100, new byte[] { 200, 100, 50 })]
    [InlineData(50, new byte[] { 100, 50, 25 })]
    [InlineData(0, new byte[] { 0, 0, 0 })]
    public void BrightnessDimsChannels(int brightness, byte[] expected)
    {
        var packet = DirectLedProtocol.BuildPackets(
            KeyboardModels.StrixScopeII, Layout, new[] { new Rgb(200, 100, 50) }, brightness)[0];

        Assert.Equal(expected, packet[6..9]);
    }

    [Fact]
    public void AllSameDetection()
    {
        Assert.True(DirectLedProtocol.AreAllSame(new[] { Rgb.Red, Rgb.Red, Rgb.Red }));
        Assert.False(DirectLedProtocol.AreAllSame(new[] { Rgb.Red, Rgb.Red, Rgb.White }));
        Assert.False(DirectLedProtocol.AreAllSame(Array.Empty<Rgb>()));
    }

    [Fact]
    public void GridSlotsPastTheMapFallBackToGridIndex()
    {
        var layout = new KeyboardLayout("test", new[] { new[] { new KeyDef("A"), new KeyDef("B") } }, new byte[] { 0x40 });

        Assert.Equal(0x40, DirectLedProtocol.LedId(layout, 0));
        Assert.Equal(1, DirectLedProtocol.LedId(layout, 1));
        Assert.Equal(7, DirectLedProtocol.LedId(layout, 7));
    }

    [Fact]
    public void OmniPacketsFitInSixtyFourByteReport()
    {
        var colors = Enumerable.Repeat(Rgb.White, 106).ToArray();
        var packets = DirectLedProtocol.BuildPackets(KeyboardModels.StrixScopeII96WirelessOmni, Layout, colors, 100);
        Assert.All(packets, p => Assert.True(p.Length <= 64));
    }
}
