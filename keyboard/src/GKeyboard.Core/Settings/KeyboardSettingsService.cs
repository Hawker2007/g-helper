using System.Globalization;

namespace GKeyboard.Settings;

/// <summary>Typed access to <see cref="KeyboardSettingsDocument"/>. All values are per model and,
/// for lighting and bindings, per device profile — the same layout G-Helper used.</summary>
public sealed class KeyboardSettingsService
{
    private readonly IKeyboardSettingsStore _store;

    public KeyboardSettingsService(IKeyboardSettingsStore store)
    {
        _store = store;
    }

    public ModelSettings Model(string modelId)
    {
        if (!_store.Document.Models.TryGetValue(modelId, out var model))
        {
            model = new ModelSettings();
            _store.Document.Models[modelId] = model;
        }
        return model;
    }

    public ProfileSettings Profile(string modelId, int profile)
    {
        var model = Model(modelId);
        string key = profile.ToString(CultureInfo.InvariantCulture);
        if (!model.Profiles.TryGetValue(key, out var settings))
        {
            settings = new ProfileSettings();
            model.Profiles[key] = settings;
        }
        return settings;
    }

    public int GetActiveProfile(string modelId) => Model(modelId).ActiveProfile;

    public void SetActiveProfile(string modelId, int profile)
    {
        Model(modelId).ActiveProfile = profile;
        _store.Save();
    }

    public LightingState? LoadLighting(string modelId, int profile, int ledCount)
    {
        var stored = Profile(modelId, profile);
        if (stored.Mode < 0) return null;

        var state = new LightingState(
            (LightingMode)stored.Mode,
            Rgb.FromArgb(stored.Color1),
            Rgb.FromArgb(stored.Color2),
            Rgb.FromArgb(stored.Color3),
            (AnimationSpeed)stored.Speed,
            stored.Brightness,
            ParseKeyColors(stored.KeyColors, ledCount));

        return state.Normalize(ledCount);
    }

    public void StoreLighting(string modelId, int profile, LightingState state)
    {
        var stored = Profile(modelId, profile);
        stored.Mode = (int)state.Mode;
        stored.Color1 = state.Color1.ToArgb();
        stored.Color2 = state.Color2.ToArgb();
        stored.Color3 = state.Color3.ToArgb();
        stored.Speed = (int)state.Speed;
        stored.Brightness = Math.Clamp(state.Brightness, 0, 100);
        stored.KeyColors = SerializeKeyColors(state.KeyColors);
        _store.Save();
    }

    public void StoreKeyColors(string modelId, int profile, IReadOnlyList<Rgb> colors)
    {
        Profile(modelId, profile).KeyColors = SerializeKeyColors(colors);
        _store.Save();
    }

    /// <summary>Stored per-key colours padded to the full layout with <paramref name="fill"/>.</summary>
    public IReadOnlyList<Rgb> LoadKeyColors(string modelId, int profile, int ledCount, Rgb fill)
    {
        var parsed = ParseKeyColors(Profile(modelId, profile).KeyColors, ledCount);
        var colors = new List<Rgb>(ledCount);
        for (int i = 0; i < ledCount; i++)
            colors.Add(i < parsed.Count ? parsed[i] : fill);
        return colors;
    }

    public Dictionary<ushort, ushort> LoadBindings(string modelId, int profile)
    {
        var result = new Dictionary<ushort, ushort>();
        foreach (var (key, value) in Profile(modelId, profile).Bindings)
        {
            if (ushort.TryParse(key, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort source))
                result[source] = value;
        }
        return result;
    }

    public ushort GetBinding(string modelId, int profile, ushort sourceCode) =>
        LoadBindings(modelId, profile).TryGetValue(sourceCode, out ushort target) ? target : (ushort)0;

    public void StoreBinding(string modelId, int profile, ushort sourceCode, ushort targetCode)
    {
        var bindings = Profile(modelId, profile).Bindings;
        string key = sourceCode.ToString("X4");

        if (targetCode == 0 || targetCode == sourceCode) bindings.Remove(key);
        else bindings[key] = targetCode;

        _store.Save();
    }

    public void ClearBindings(string modelId, int profile)
    {
        Profile(modelId, profile).Bindings.Clear();
        _store.Save();
    }

    public EnergySettings GetEnergy(string modelId) => Model(modelId).Energy;

    public void StoreEnergy(string modelId, int lowBatteryWarning, PowerOffSetting powerOff)
    {
        var energy = Model(modelId).Energy;
        energy.LowBatteryWarning = Math.Clamp(lowBatteryWarning, 0, 100);
        energy.PowerOff = (int)powerOff;
        _store.Save();
    }

    public string GetLaunchCommand(int slot) =>
        _store.Document.LaunchCommands.TryGetValue(slot.ToString(CultureInfo.InvariantCulture), out var command)
            ? command : "";

    public void SetLaunchCommand(int slot, string command)
    {
        string key = slot.ToString(CultureInfo.InvariantCulture);
        if (string.IsNullOrWhiteSpace(command)) _store.Document.LaunchCommands.Remove(key);
        else _store.Document.LaunchCommands[key] = command;
        _store.Save();
    }

    private static string SerializeKeyColors(IReadOnlyList<Rgb> colors) =>
        string.Join(",", colors.Select(c => c.ToArgb().ToString("x8")));

    private static IReadOnlyList<Rgb> ParseKeyColors(string? stored, int ledCount)
    {
        var colors = new List<Rgb>(ledCount);
        if (!string.IsNullOrEmpty(stored))
        {
            foreach (var part in stored.Split(','))
            {
                if (colors.Count >= ledCount) break;
                if (int.TryParse(part, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int argb))
                    colors.Add(Rgb.FromArgb(argb));
            }
        }

        if (colors.Count == 0) return Array.Empty<Rgb>();
        return colors;
    }
}
