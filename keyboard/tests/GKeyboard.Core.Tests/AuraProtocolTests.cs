using GKeyboard;
using GKeyboard.Protocol;
using Xunit;

namespace GKeyboard.Core.Tests;

public class AuraProtocolTests
{
    private static readonly KeyboardModel Wired = KeyboardModels.StrixScopeII;
    private static readonly KeyboardModel Omni = KeyboardModels.StrixScopeII96WirelessOmni;

    [Fact]
    public void StaticPacketMatchesVendorLayout()
    {
        byte[] packet = AuraProtocol.BuildAuraPacket(
            Wired, LightingMode.Static, new Rgb(255, 0, 0), Rgb.Black, Rgb.Black, AnimationSpeed.Normal, 100);

        Assert.Equal(19, packet.Length);
        Assert.Equal(0x00, packet[0]);
        Assert.Equal(0x51, packet[1]);
        Assert.Equal(0x2C, packet[2]);
        Assert.Equal((byte)LightingMode.Static, packet[3]);
        Assert.Equal(0x00, packet[4]);
        Assert.Equal(30, packet[5]);
        Assert.Equal(100, packet[6]);
        Assert.Equal(0x00, packet[7]);
        Assert.Equal(0x02, packet[9]);
        Assert.Equal(new byte[] { 255, 0, 0 }, packet[10..13]);
        Assert.Equal(new byte[] { 0, 0, 0 }, packet[13..16]);
    }

    [Fact]
    public void OmniUsesReportIdTwo()
    {
        byte[] packet = AuraProtocol.BuildAuraPacket(
            Omni, LightingMode.Static, Rgb.White, Rgb.Black, Rgb.Black, AnimationSpeed.Normal, 50);
        Assert.Equal(0x02, packet[0]);
        Assert.Equal(50, packet[6]);
    }

    [Fact]
    public void BreathingWithSecondColorAsksDualColorMode()
    {
        byte[] packet = AuraProtocol.BuildAuraPacket(
            Wired, LightingMode.Breathing, new Rgb(10, 20, 30), new Rgb(40, 50, 60), Rgb.Black, AnimationSpeed.Fast, 75);

        Assert.Equal(16, packet[7]);
        Assert.Equal(new byte[] { 10, 20, 30 }, packet[10..13]);
        Assert.Equal(new byte[] { 40, 50, 60 }, packet[13..16]);
        Assert.Equal(10, packet[5]);
    }

    [Fact]
    public void BlackPrimaryColorAsksRandomMode()
    {
        byte[] packet = AuraProtocol.BuildAuraPacket(
            Wired, LightingMode.Static, Rgb.Black, new Rgb(1, 2, 3), Rgb.Black, AnimationSpeed.Slow, 100);

        Assert.Equal(1, packet[7]);
        Assert.Equal(255, packet[5]);
    }

    [Fact]
    public void ParticleEffectsCarryBackgroundColor()
    {
        byte[] packet = AuraProtocol.BuildAuraPacket(
            Wired, LightingMode.StarryNight, Rgb.Red, new Rgb(0, 0, 5), new Rgb(7, 8, 9), AnimationSpeed.Normal, 100);

        Assert.Equal(new byte[] { 7, 8, 9 }, packet[16..19]);
    }

    [Fact]
    public void NonParticleEffectsLeaveBackgroundZero()
    {
        byte[] packet = AuraProtocol.BuildAuraPacket(
            Wired, LightingMode.Static, Rgb.Red, Rgb.Black, new Rgb(7, 8, 9), AnimationSpeed.Normal, 100);
        Assert.Equal(new byte[] { 0, 0, 0 }, packet[16..19]);
    }

    [Theory]
    [InlineData(LightingMode.Wave)]
    [InlineData(LightingMode.Ripple)]
    public void WaveAndRippleUseRandomColorList(LightingMode mode)
    {
        byte[] packet = AuraProtocol.BuildAuraPacket(
            Wired, mode, Rgb.Red, Rgb.White, Rgb.Black, AnimationSpeed.Normal, 100);

        Assert.Equal(1, packet[7]);
        Assert.Equal(new byte[] { 0, 0, 0 }, packet[10..13]);
        Assert.Equal(new byte[] { 0, 0, 0 }, packet[13..16]);
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(0, 0)]
    [InlineData(55, 55)]
    [InlineData(150, 100)]
    public void BrightnessIsClamped(int input, int expected)
    {
        byte[] packet = AuraProtocol.BuildAuraPacket(
            Wired, LightingMode.Static, Rgb.Red, Rgb.Black, Rgb.Black, AnimationSpeed.Normal, input);
        Assert.Equal(expected, packet[6]);
    }

    [Theory]
    [InlineData(AnimationSpeed.Slow, 255)]
    [InlineData(AnimationSpeed.Normal, 30)]
    [InlineData(AnimationSpeed.Fast, 10)]
    public void SpeedMappingIsStable(AnimationSpeed speed, byte expected) =>
        Assert.Equal(expected, LightingCapabilities.SpeedByte(speed));

    [Theory]
    [InlineData(LightingMode.Wave, 2)]
    [InlineData(LightingMode.Ripple, 2)]
    [InlineData(LightingMode.Quicksand, 1)]
    public void ChunkSequenceTagsCountDown(LightingMode mode, int start)
    {
        var packets = AuraProtocol.BuildChunkedPackets(Wired, mode, AnimationSpeed.Normal, 60);

        Assert.Equal(start + 1, packets.Count);
        for (int i = 0; i <= start; i++)
        {
            var packet = packets[i];
            Assert.Equal(16, packet.Length);
            Assert.Equal((byte)mode, packet[3]);
            Assert.Equal((byte)(start - i), packet[4]);
        }

        Assert.Equal(30, packets[0][5]);
        Assert.Equal(60, packets[0][6]);
        Assert.Equal(1, packets[0][7]);
        Assert.Equal(0x02, packets[0][9]);
        Assert.All(packets.Skip(1), p => Assert.Equal(0, p[6]));
    }

    [Fact]
    public void ChunkedModelsUseChunkSequenceForWave()
    {
        var packets = AuraProtocol.BuildLightingPackets(
            Wired, LightingMode.Wave, Rgb.Red, Rgb.Black, Rgb.Black, AnimationSpeed.Normal, 100);

        Assert.Equal(3, packets.Count);
        Assert.All(packets, p => Assert.Equal(0x51, p[1]));
    }

    [Fact]
    public void NonChunkedModelsSendSinglePacketForWave()
    {
        var plain = Wired with { UsesChunkedWaveEffects = false };
        var packets = AuraProtocol.BuildLightingPackets(
            plain, LightingMode.Wave, Rgb.Red, Rgb.Black, Rgb.Black, AnimationSpeed.Normal, 100);

        var packet = Assert.Single(packets);
        Assert.Equal(19, packet.Length);
        Assert.Equal(1, packet[7]);
    }

    [Fact]
    public void StaticUsesSinglePacket()
    {
        var packets = AuraProtocol.BuildLightingPackets(
            Wired, LightingMode.Static, Rgb.Red, Rgb.Black, Rgb.Black, AnimationSpeed.Normal, 100);
        Assert.Single(packets);
        Assert.Equal(19, packets[0].Length);
    }

    [Theory]
    [InlineData(LightingMode.Static, true, false, false)]
    [InlineData(LightingMode.Breathing, true, true, false)]
    [InlineData(LightingMode.StarryNight, true, true, true)]
    [InlineData(LightingMode.Wave, false, false, false)]
    [InlineData(LightingMode.Direct, false, false, false)]
    public void CapabilityMatrixMatchesDevice(LightingMode mode, bool color, bool color2, bool color3)
    {
        Assert.Equal(color, LightingCapabilities.SupportsColorSetting(mode));
        Assert.Equal(color2, LightingCapabilities.SupportsColor2Setting(mode));
        Assert.Equal(color3, LightingCapabilities.SupportsColor3Setting(mode));
    }

    [Fact]
    public void AllModesAreExposed()
    {
        Assert.Equal(11, LightingCapabilities.AllModes.Length);
        Assert.Contains(LightingMode.Direct, LightingCapabilities.AllModes);
        Assert.Equal("Custom", LightingCapabilities.ModeName(LightingMode.Direct));
        Assert.Equal("Rain Drop", LightingCapabilities.ModeName(LightingMode.RainDrop));
        Assert.False(LightingCapabilities.SupportsAnimationSpeed(LightingMode.Static));
        Assert.False(LightingCapabilities.SupportsAnimationSpeed(LightingMode.Direct));
        Assert.True(LightingCapabilities.SupportsAnimationSpeed(LightingMode.Wave));
    }
}
