namespace GKeyboard.Settings;

/// <summary>Persisted settings. IDs are model ids from <see cref="KeyboardModels"/>.</summary>
public sealed class KeyboardSettingsDocument
{
    public int Version { get; set; } = 1;
    public Dictionary<string, ModelSettings> Models { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> LaunchCommands { get; set; } = new(StringComparer.Ordinal);
}

public sealed class ModelSettings
{
    public int ActiveProfile { get; set; }
    public Dictionary<string, ProfileSettings> Profiles { get; set; } = new(StringComparer.Ordinal);
    public EnergySettings Energy { get; set; } = new();
}

public sealed class ProfileSettings
{
    /// <summary>-1 means nothing has been stored for this profile yet.</summary>
    public int Mode { get; set; } = -1;
    public int Color1 { get; set; } = Rgb.Red.ToArgb();
    public int Color2 { get; set; }
    public int Color3 { get; set; }
    public int Speed { get; set; } = (int)AnimationSpeed.Normal;
    public int Brightness { get; set; } = 100;

    /// <summary>ARGB hex values, comma separated, same compact format G-Helper uses.</summary>
    public string? KeyColors { get; set; }

    /// <summary>Key wire code (hex) -> binding target code.</summary>
    public Dictionary<string, ushort> Bindings { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class EnergySettings
{
    public int LowBatteryWarning { get; set; }
    public int PowerOff { get; set; } = (int)PowerOffSetting.Never;
}

public interface IKeyboardSettingsStore
{
    KeyboardSettingsDocument Document { get; }
    void Save();
}
