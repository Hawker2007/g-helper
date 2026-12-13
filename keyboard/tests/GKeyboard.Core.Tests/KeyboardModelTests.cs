using GKeyboard;
using Xunit;

namespace GKeyboard.Core.Tests;

public class KeyboardModelTests
{
    [Fact]
    public void RegistryMatchesKnownUsbIds()
    {
        Assert.Equal((0x0B05, 0x1AB3, "mi_01", (byte)0x00), Tuple(KeyboardModels.StrixScopeII));
        Assert.Equal((0x0B05, 0x1AB5, "mi_01", (byte)0x00), Tuple(KeyboardModels.StrixScopeIIRx));
        Assert.Equal((0x0B05, 0x1AAE, "mi_01", (byte)0x00), Tuple(KeyboardModels.StrixScopeII96Wireless));
        Assert.Equal((0x0B05, 0x1B78, "mi_01", (byte)0x00), Tuple(KeyboardModels.StrixScopeII96RxWireless));
        Assert.Equal((0x0B05, 0x1ACE, "mi_02&col02", (byte)0x02), Tuple(KeyboardModels.StrixScopeII96WirelessOmni));
        Assert.Equal((0x0B05, 0x1ACE, "mi_02&col02", (byte)0x02), Tuple(KeyboardModels.StrixScopeII96RxWirelessOmni));
    }

    private static (int, int, string?, byte) Tuple(KeyboardModel m) =>
        (m.VendorId, m.ProductId, m.PathFragment, m.ReportId);

    [Fact]
    public void WirelessModelsHaveBatteryAndEnergySettings()
    {
        Assert.False(KeyboardModels.StrixScopeII.HasBattery);
        Assert.False(KeyboardModels.StrixScopeII.HasAutoPowerOff);
        Assert.False(KeyboardModels.StrixScopeII.HasLowBatteryWarning);

        Assert.True(KeyboardModels.StrixScopeII96Wireless.HasBattery);
        Assert.True(KeyboardModels.StrixScopeII96Wireless.HasAutoPowerOff);
        Assert.True(KeyboardModels.StrixScopeII96Wireless.HasLowBatteryWarning);
        Assert.True(KeyboardModels.StrixScopeII96RxWirelessOmni.HasBattery);
    }

    [Fact]
    public void AllModelsExposePerKeyRgbBindingsAndProfiles()
    {
        Assert.All(KeyboardModels.All, m =>
        {
            Assert.True(m.HasPerKeyRgb);
            Assert.True(m.HasKeyBindings);
            Assert.True(m.HasProfiles);
            Assert.Equal(6, m.ProfileCount);
            Assert.Equal(100, m.MaxBrightness);
            Assert.Equal(50, m.LowBatteryWarningMax);
            Assert.Equal(10, m.LowBatteryWarningStep);
        });
    }

    [Fact]
    public void OmniModelsUseSixtyFourByteReports()
    {
        Assert.Equal(65, KeyboardModels.StrixScopeII.PacketSize);
        Assert.Equal(65, KeyboardModels.StrixScopeII96Wireless.PacketSize);
        Assert.Equal(64, KeyboardModels.StrixScopeII96WirelessOmni.PacketSize);
        Assert.Equal(64, KeyboardModels.StrixScopeII96RxWirelessOmni.PacketSize);
        Assert.True(KeyboardModels.StrixScopeII96WirelessOmni.IsOmniReceiver);
        Assert.False(KeyboardModels.StrixScopeII.IsOmniReceiver);
    }

    [Fact]
    public void OmniPairingProductIdsResolveToModels()
    {
        Assert.Equal(0x1AB0, KeyboardModels.StrixScopeII96WirelessOmni.OmniPairProductId);
        Assert.Equal(0x1B7A, KeyboardModels.StrixScopeII96RxWirelessOmni.OmniPairProductId);

        Assert.Same(KeyboardModels.StrixScopeII96WirelessOmni, KeyboardModels.FromOmniPairProductId(0x1AB0));
        Assert.Same(KeyboardModels.StrixScopeII96RxWirelessOmni, KeyboardModels.FromOmniPairProductId(0x1B7A));
        Assert.Null(KeyboardModels.FromOmniPairProductId(0x1AAE));
        Assert.Null(KeyboardModels.FromOmniPairProductId(0x1A85));
    }

    [Fact]
    public void ModelsResolveById()
    {
        Assert.All(KeyboardModels.All, m => Assert.Same(m, KeyboardModels.ById(m.Id)));
        Assert.Null(KeyboardModels.ById("Unknown"));
    }

    [Fact]
    public void LayoutNamesFollowIsoFlag()
    {
        Assert.Equal("StrixScopeII", KeyboardModels.StrixScopeII.LayoutName(false));
        Assert.Equal("StrixScopeIIISO", KeyboardModels.StrixScopeII.LayoutName(true));
        Assert.Equal("StrixScopeII96Rx", KeyboardModels.StrixScopeII96RxWireless.LayoutName(false));
        Assert.Equal("StrixScopeII96RxISO", KeyboardModels.StrixScopeII96RxWirelessOmni.LayoutName(true));
    }

    [Fact]
    public void ChunkedWaveEffectsAreEnabledForTheFamily()
    {
        Assert.All(KeyboardModels.All, m => Assert.True(m.UsesChunkedWaveEffects));
    }
}

public class RgbTests
{
    [Theory]
    [InlineData(255, 0, 0, 100, 255, 0, 0)]
    [InlineData(200, 100, 50, 50, 100, 50, 25)]
    [InlineData(255, 255, 255, 0, 0, 0, 0)]
    public void DimUsesIntegerScaling(byte r, byte g, byte b, int percent, byte er, byte eg, byte eb)
    {
        var dimmed = new Rgb(r, g, b).Dim(percent);
        Assert.Equal(new Rgb(er, eg, eb), dimmed);
    }

    [Fact]
    public void DimClampsBrightness()
    {
        Assert.Equal(new Rgb(255, 128, 64), new Rgb(255, 128, 64).Dim(150));
        Assert.Equal(Rgb.Black, new Rgb(255, 128, 64).Dim(-20));
    }

    [Fact]
    public void ArgbRoundTrip()
    {
        var color = new Rgb(0x12, 0x34, 0x56);
        Assert.Equal(color, Rgb.FromArgb(color.ToArgb()));
        Assert.Equal("#123456", color.ToString());
        Assert.Equal("123456", color.ToHex());
    }

    [Theory]
    [InlineData("FF0000", 255, 0, 0)]
    [InlineData("#00FF80", 0, 255, 128)]
    [InlineData("000000", 0, 0, 0)]
    public void HexParsing(string text, byte r, byte g, byte b)
    {
        Assert.True(Rgb.TryParse(text, out var color));
        Assert.Equal(new Rgb(r, g, b), color);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#FFF")]
    [InlineData("GGGGGG")]
    public void HexParsingRejectsInvalid(string? text) => Assert.False(Rgb.TryParse(text, out _));

    [Fact]
    public void ParseThrowsOnInvalid() => Assert.Throws<FormatException>(() => Rgb.Parse("zzz"));

    [Fact]
    public void IsBlackOnlyForZeroes()
    {
        Assert.True(Rgb.Black.IsBlack);
        Assert.False(Rgb.Red.IsBlack);
        Assert.False(new Rgb(0, 0, 1).IsBlack);
    }
}
