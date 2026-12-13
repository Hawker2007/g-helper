using GKeyboard;
using GKeyboard.Settings;
using Xunit;

namespace GKeyboard.Core.Tests;

public class SettingsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "GKeyboardTests", Guid.NewGuid().ToString("N"));

    private string PathFor(string name) => Path.Combine(_directory, name);

    public void Dispose()
    {
        try { Directory.Delete(_directory, true); } catch { }
    }

    [Fact]
    public void LightingRoundTripsThroughDisk()
    {
        var path = PathFor("settings.json");
        using (var store = new JsonKeyboardSettingsStore(path))
        {
            var service = new KeyboardSettingsService(store);
            var colors = Enumerable.Repeat(new Rgb(1, 2, 3), 106).ToArray();
            var state = new LightingState(LightingMode.Direct, new Rgb(1, 2, 3), Rgb.Black, Rgb.Black,
                AnimationSpeed.Fast, 55, colors);
            service.StoreLighting(KeyboardModels.StrixScopeII.Id, 2, state);
            store.SaveNow();
        }

        using var reloaded = new JsonKeyboardSettingsStore(path);
        var loaded = new KeyboardSettingsService(reloaded)
            .LoadLighting(KeyboardModels.StrixScopeII.Id, 2, 106);

        Assert.NotNull(loaded);
        Assert.Equal(LightingMode.Direct, loaded!.Mode);
        Assert.Equal(new Rgb(1, 2, 3), loaded.Color1);
        Assert.Equal(AnimationSpeed.Fast, loaded.Speed);
        Assert.Equal(55, loaded.Brightness);
        Assert.Equal(106, loaded.KeyColors.Count);
        Assert.All(loaded.KeyColors, c => Assert.Equal(new Rgb(1, 2, 3), c));
    }

    [Fact]
    public void ProfilesAndModelsAreIsolated()
    {
        var store = new MemoryKeyboardSettingsStore();
        var service = new KeyboardSettingsService(store);

        service.StoreLighting(KeyboardModels.StrixScopeII.Id, 0, Default(LightingMode.Static, Rgb.Red));
        service.StoreLighting(KeyboardModels.StrixScopeII.Id, 1, Default(LightingMode.Wave, Rgb.White));
        service.StoreLighting(KeyboardModels.StrixScopeII96Wireless.Id, 0, Default(LightingMode.Breathing, Rgb.Black));

        Assert.Equal(LightingMode.Static, service.LoadLighting(KeyboardModels.StrixScopeII.Id, 0, 106)!.Mode);
        Assert.Equal(LightingMode.Wave, service.LoadLighting(KeyboardModels.StrixScopeII.Id, 1, 106)!.Mode);
        Assert.Equal(LightingMode.Breathing, service.LoadLighting(KeyboardModels.StrixScopeII96Wireless.Id, 0, 100)!.Mode);
        Assert.Null(service.LoadLighting(KeyboardModels.StrixScopeII96RxWireless.Id, 0, 102));
    }

    [Fact]
    public void UnknownProfileHasNoStoredLighting()
    {
        var service = new KeyboardSettingsService(new MemoryKeyboardSettingsStore());
        Assert.Null(service.LoadLighting(KeyboardModels.StrixScopeII.Id, 0, 106));
    }

    [Fact]
    public void LightingIsNormalizedWhenStored()
    {
        var service = new KeyboardSettingsService(new MemoryKeyboardSettingsStore());
        var state = Default(LightingMode.Static, Rgb.Red) with { Brightness = 250, Speed = (AnimationSpeed)9, KeyColors = new[] { Rgb.White } };

        service.StoreLighting(KeyboardModels.StrixScopeII.Id, 0, state);
        var loaded = service.LoadLighting(KeyboardModels.StrixScopeII.Id, 0, 3);

        Assert.Equal(100, loaded!.Brightness);
        Assert.Equal(AnimationSpeed.Fast, loaded.Speed);
        Assert.Equal(3, loaded.KeyColors.Count);
        Assert.Equal(Rgb.White, loaded.KeyColors[0]);
        Assert.Equal(Rgb.Red, loaded.KeyColors[1]);
    }

    [Fact]
    public void KeyColorsArePaddedWithCurrentColor()
    {
        var service = new KeyboardSettingsService(new MemoryKeyboardSettingsStore());
        service.StoreKeyColors(KeyboardModels.StrixScopeII.Id, 0, new[] { new Rgb(9, 9, 9) });

        var colors = service.LoadKeyColors(KeyboardModels.StrixScopeII.Id, 0, 4, new Rgb(7, 7, 7));
        Assert.Equal(new Rgb(9, 9, 9), colors[0]);
        Assert.Equal(new Rgb(7, 7, 7), colors[3]);
        Assert.Equal(4, colors.Count);
    }

    [Fact]
    public void BindingsAreStoredPerProfileAndSelfBindingClears()
    {
        var service = new KeyboardSettingsService(new MemoryKeyboardSettingsStore());
        service.StoreBinding(KeyboardModels.StrixScopeII.Id, 1, 0x1F, 0xB7);
        service.StoreBinding(KeyboardModels.StrixScopeII.Id, 1, 0x20, 0xC101);

        Assert.Equal((ushort)0xB7, service.GetBinding(KeyboardModels.StrixScopeII.Id, 1, 0x1F));
        Assert.Equal((ushort)0xC101, service.GetBinding(KeyboardModels.StrixScopeII.Id, 1, 0x20));
        Assert.Equal((ushort)0, service.GetBinding(KeyboardModels.StrixScopeII.Id, 0, 0x1F));

        service.StoreBinding(KeyboardModels.StrixScopeII.Id, 1, 0x1F, 0x1F);
        Assert.Equal((ushort)0, service.GetBinding(KeyboardModels.StrixScopeII.Id, 1, 0x1F));

        service.StoreBinding(KeyboardModels.StrixScopeII.Id, 1, 0x20, 0);
        Assert.Empty(service.LoadBindings(KeyboardModels.StrixScopeII.Id, 1));
    }

    [Fact]
    public void EnergyAndLaunchSettingsRoundTrip()
    {
        var service = new KeyboardSettingsService(new MemoryKeyboardSettingsStore());
        service.StoreEnergy(KeyboardModels.StrixScopeII96Wireless.Id, 20, PowerOffSetting.Minutes5);
        var energy = service.GetEnergy(KeyboardModels.StrixScopeII96Wireless.Id);
        Assert.Equal(20, energy.LowBatteryWarning);
        Assert.Equal((int)PowerOffSetting.Minutes5, energy.PowerOff);

        service.SetLaunchCommand(2, @"C:\Tools\OBS.exe --start");
        Assert.Equal(@"C:\Tools\OBS.exe --start", service.GetLaunchCommand(2));
        service.SetLaunchCommand(2, "   ");
        Assert.Equal("", service.GetLaunchCommand(2));

        service.StoreEnergy(KeyboardModels.StrixScopeII96Wireless.Id, -5, PowerOffSetting.Never);
        Assert.Equal(0, service.GetEnergy(KeyboardModels.StrixScopeII96Wireless.Id).LowBatteryWarning);
    }

    [Fact]
    public void ActiveProfilePersists()
    {
        var path = PathFor("profile.json");
        using (var store = new JsonKeyboardSettingsStore(path))
        {
            new KeyboardSettingsService(store).SetActiveProfile(KeyboardModels.StrixScopeII.Id, 3);
            store.SaveNow();
        }

        using var reloaded = new JsonKeyboardSettingsStore(path);
        Assert.Equal(3, new KeyboardSettingsService(reloaded).GetActiveProfile(KeyboardModels.StrixScopeII.Id));
    }

    [Fact]
    public void CorruptSettingsFallBackToDefaults()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(PathFor("broken.json"), "{ this is not json ");

        using var store = new JsonKeyboardSettingsStore(PathFor("broken.json"));
        Assert.Empty(store.Document.Models);
        Assert.Empty(store.Document.LaunchCommands);
    }

    [Fact]
    public void CorruptPrimaryRecoversFromBackup()
    {
        var path = PathFor("settings.json");
        using (var store = new JsonKeyboardSettingsStore(path))
        {
            new KeyboardSettingsService(store).SetActiveProfile(KeyboardModels.StrixScopeII.Id, 4);
            store.SaveNow();
        }

        // create a backup, then corrupt the primary
        File.Copy(path, path + ".bak", true);
        File.WriteAllText(path, "not json");

        using var recovered = new JsonKeyboardSettingsStore(path);
        Assert.Equal(4, new KeyboardSettingsService(recovered).GetActiveProfile(KeyboardModels.StrixScopeII.Id));
    }

    [Fact]
    public void MemoryStoreTracksSaves()
    {
        var store = new MemoryKeyboardSettingsStore();
        var service = new KeyboardSettingsService(store);
        service.SetActiveProfile(KeyboardModels.StrixScopeII.Id, 1);
        Assert.Equal(1, store.SaveCount);
    }

    private static LightingState Default(LightingMode mode, Rgb color) =>
        new(mode, color, Rgb.Black, Rgb.Black, AnimationSpeed.Normal, 100, Array.Empty<Rgb>());
}
