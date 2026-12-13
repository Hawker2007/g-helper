using GKeyboard;
using GKeyboard.Protocol;
using Xunit;

namespace GKeyboard.Core.Tests;

public class EnergyProtocolTests
{
    [Fact]
    public void LowBatteryPacket()
    {
        byte[] packet = EnergyProtocol.BuildLowBatteryWarning(KeyboardModels.StrixScopeII96Wireless, 20);
        Assert.Equal(new byte[] { 0x00, 0x51, 0x37, 0x00, 0x00, 20 }, packet);
    }

    [Fact]
    public void PowerOffPacket()
    {
        byte[] packet = EnergyProtocol.BuildPowerOff(KeyboardModels.StrixScopeII96WirelessOmni, PowerOffSetting.Minutes5);
        Assert.Equal(new byte[] { 0x02, 0x51, 0x38, 0x00, 0x00, 0x03 }, packet);
        Assert.Equal(0xFF, (byte)PowerOffSetting.Never);
    }

    [Fact]
    public void LowBatteryIsClamped()
    {
        Assert.Equal(100, EnergyProtocol.BuildLowBatteryWarning(KeyboardModels.StrixScopeII96Wireless, 200)[5]);
        Assert.Equal(0, EnergyProtocol.BuildLowBatteryWarning(KeyboardModels.StrixScopeII96Wireless, -1)[5]);
    }

    [Fact]
    public void QueryPackets()
    {
        var model = KeyboardModels.StrixScopeII96WirelessOmni;
        Assert.Equal(new byte[] { 0x02, 0x12, 0x00 }, QueryProtocol.BuildProbe(model));
        Assert.Equal(new byte[] { 0x02, 0x12, 0x00 }, QueryProtocol.BuildReadProfile(model));
        Assert.Equal(new byte[] { 0x02, 0x12, 0x01 }, QueryProtocol.BuildReadBattery(model));
        Assert.Equal(new byte[] { 0x02, 0x12, 0x12 }, QueryProtocol.BuildReadMultiLayout(model));
        Assert.Equal(new byte[] { 0x02, 0x50, 0x55 }, QueryProtocol.BuildSaveLighting(model));
        Assert.Equal(new byte[] { 0x02, 0x51, 0x00, 0x00, 0x00, 0x03 }, QueryProtocol.BuildSetProfile(model, 3));
    }
}

public class ReplyParserTests
{
    private static byte[] Reply(byte sub, byte[] payload)
    {
        var response = new byte[65];
        response[1] = QueryProtocol.QueryCommand;
        response[2] = sub;
        payload.CopyTo(response, 3);
        return response;
    }

    [Fact]
    public void StandbyIsDetected()
    {
        Assert.True(ReplyParser.IsStandby(new byte[] { 0x00, 0xFF, 0xAA }));
        Assert.False(ReplyParser.IsStandby(new byte[] { 0x00, 0x12, 0x01 }));
        Assert.False(ReplyParser.IsStandby(null));
        Assert.False(ReplyParser.IsStandby(new byte[] { 0x00, 0xFF }));
    }

    [Fact]
    public void ProbeRejectsDecoyInterfaces()
    {
        var silent = new byte[65];
        Assert.False(ReplyParser.IsValidProbeResponse(silent));

        var nacked = Reply(QueryProtocol.ProfileQuerySubCommand, Array.Empty<byte>());
        nacked[5] = 0xFA;
        Assert.False(ReplyParser.IsValidProbeResponse(nacked));

        var good = Reply(QueryProtocol.ProfileQuerySubCommand, Array.Empty<byte>());
        good[5] = 0x00;
        Assert.True(ReplyParser.IsValidProbeResponse(good));
    }

    [Fact]
    public void BatteryReplyParses()
    {
        var response = Reply(QueryProtocol.PowerQuerySubCommand, Array.Empty<byte>());
        response[6] = 87;
        response[7] = (byte)PowerOffSetting.Minutes3;
        response[9] = 1;

        var reading = ReplyParser.ParseBattery(response);
        Assert.NotNull(reading);
        Assert.Equal(87, reading!.Percent);
        Assert.True(reading.Charging);
        Assert.Equal(PowerOffSetting.Minutes3, reading.PowerOff);
    }

    [Fact]
    public void BatteryReplyRejectsInvalidPowerOffValue()
    {
        var response = Reply(QueryProtocol.PowerQuerySubCommand, Array.Empty<byte>());
        response[7] = 9;
        Assert.Null(ReplyParser.ParseBattery(response)!.PowerOff);
    }

    [Fact]
    public void BatteryParsingRequiresTheRightSubCommand()
    {
        var response = Reply(QueryProtocol.ProfileQuerySubCommand, Array.Empty<byte>());
        Assert.Null(ReplyParser.ParseBattery(response));
        Assert.Null(ReplyParser.ParseBattery(null));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(5, 5)]
    [InlineData(6, 0)]
    public void ProfileReplyMapsDeviceProfiles(byte reported, int expected)
    {
        var response = Reply(QueryProtocol.ProfileQuerySubCommand, Array.Empty<byte>());
        response[11] = reported;
        var reading = ReplyParser.ParseProfile(response, KeyboardModels.StrixScopeII);
        Assert.NotNull(reading);
        Assert.Equal(expected, reading!.Profile);
    }

    [Fact]
    public void ProfileReplyRejectsOutOfRange()
    {
        var response = Reply(QueryProtocol.ProfileQuerySubCommand, Array.Empty<byte>());
        response[11] = 0;
        Assert.Null(ReplyParser.ParseProfile(response, KeyboardModels.StrixScopeII));

        response[11] = 7;
        Assert.Null(ReplyParser.ParseProfile(response, KeyboardModels.StrixScopeII));
    }

    [Fact]
    public void HostDrivenEffectIsReportedAsDirect()
    {
        var response = Reply(QueryProtocol.ProfileQuerySubCommand, Array.Empty<byte>());
        response[10] = 0xF1;
        response[11] = 1;
        Assert.Equal(LightingMode.Direct, ReplyParser.ParseProfile(response, KeyboardModels.StrixScopeII)!.Mode);
    }

    [Theory]
    [InlineData(0, LightingMode.Static)]
    [InlineData(4, LightingMode.Wave)]
    [InlineData(15, LightingMode.Direct)]
    public void DeviceEffectIsReported(byte effect, LightingMode expected)
    {
        var response = Reply(QueryProtocol.ProfileQuerySubCommand, Array.Empty<byte>());
        response[10] = effect;
        response[11] = 1;
        Assert.Equal(expected, ReplyParser.ParseProfile(response, KeyboardModels.StrixScopeII)!.Mode);
    }

    [Fact]
    public void UnknownEffectYieldsNoMode()
    {
        var response = Reply(QueryProtocol.ProfileQuerySubCommand, Array.Empty<byte>());
        response[10] = 42;
        response[11] = 1;
        Assert.Null(ReplyParser.ParseProfile(response, KeyboardModels.StrixScopeII)!.Mode);
    }

    [Fact]
    public void MultiLayoutReplyParses()
    {
        var response = Reply(QueryProtocol.MultiLayoutQuerySubCommand, Array.Empty<byte>());
        response[6] = 5;
        Assert.Equal(5, ReplyParser.ParseMultiLayout(response));

        response[2] = 0x01;
        Assert.Null(ReplyParser.ParseMultiLayout(response));
        Assert.Null(ReplyParser.ParseMultiLayout(null));
    }
}
