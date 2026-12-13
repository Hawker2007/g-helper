using GKeyboard;
using GKeyboard.Layouts;
using GKeyboard.Protocol;
using Xunit;

namespace GKeyboard.Core.Tests;

public class KeyBindingProtocolTests
{
    private static readonly KeyboardModel Model = KeyboardModels.StrixScopeII;

    [Fact]
    public void SetBindingPacketLayout()
    {
        byte[] packet = KeyBindingProtocol.BuildSetBinding(Model, 0x1F, 0x01F0);

        Assert.Equal(new byte[] { 0x00, 0x51, 0x20, 0x1F, 0x00, 0xF0, 0x01 }, packet);
    }

    [Fact]
    public void SetBindingUsesOmniReportId()
    {
        byte[] packet = KeyBindingProtocol.BuildSetBinding(KeyboardModels.StrixScopeII96WirelessOmni, 0x02, 0xB7);
        Assert.Equal(0x02, packet[0]);
    }

    [Fact]
    public void ComboStartPacketLayout()
    {
        byte[] packet = KeyBindingProtocol.BuildComboStart(Model, 0x1F);
        Assert.Equal(new byte[] { 0x00, 0x51, 0x18, 0x02, 0x00, 0x1F }, packet);
    }

    [Fact]
    public void ComboRecordsPressThenReleaseThenTerminator()
    {
        ushort ctrl = KeyCatalog.Keys["Ctrl"];
        ushort c = KeyCatalog.Keys["C"];
        var packets = KeyBindingProtocol.BuildComboPackets(Model, 0x1F, new[] { ctrl, c });

        Assert.Equal(2, packets.Count);

        var first = packets[0];
        Assert.Equal(0x53, first[1]);
        Assert.Equal(0x1F, first[2]);
        Assert.Equal(4, first[3]);
        Assert.Equal(0, first[4]);

        Assert.Equal((byte)ctrl, first[5]);
        Assert.Equal(2, first[6]);
        Assert.Equal((byte)c, first[9]);
        Assert.Equal(2, first[10]);
        Assert.Equal((byte)c, first[13]);
        Assert.Equal(1, first[14]);

        var last = packets[1];
        Assert.Equal(1, last[3]);
        Assert.Equal(1, last[4]);
        Assert.Equal(0xFF, last[5]);
        Assert.Equal(0, last[6]);
    }

    [Fact]
    public void LargeComboSplitsPerPacketAndTerminates()
    {
        var keys = new[] { KeyCatalog.Keys["Ctrl"], KeyCatalog.Keys["Shift"], KeyCatalog.Keys["Alt"], KeyCatalog.Keys["F1"], KeyCatalog.Keys["F2"] };
        var packets = KeyBindingProtocol.BuildComboPackets(Model, 0x70, keys);

        Assert.Equal(3, packets.Count);
        Assert.All(packets, p => Assert.True(p[3] <= 4));
        Assert.Equal(0, packets[0][4]);
        Assert.Equal(1, packets[1][4]);
        Assert.Equal(1, packets[2][4]);

        var allRecords = packets.SelectMany(p => Enumerable.Range(0, p[3])
            .Select(i => (p[5 + i * 4], p[6 + i * 4], p[7 + i * 4], p[8 + i * 4]))).ToArray();

        Assert.Equal(5 + 5 + 1, allRecords.Length);
        Assert.Equal((0xFF, (byte)0, (byte)0, (byte)0), allRecords[^1]);
    }

    [Fact]
    public void EmptyComboSendsNothing() =>
        Assert.Empty(KeyBindingProtocol.BuildComboPackets(Model, 0x1F, Array.Empty<ushort>()));
}
