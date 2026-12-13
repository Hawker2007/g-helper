namespace GKeyboard;

/// <summary>Which settings each effect exposes. Mirrors G-Helper's per-keyboard capability rules.</summary>
public static class LightingCapabilities
{
    public static readonly LightingMode[] AllModes =
    {
        LightingMode.Static,
        LightingMode.Breathing,
        LightingMode.ColorCycle,
        LightingMode.Reactive,
        LightingMode.Wave,
        LightingMode.Ripple,
        LightingMode.StarryNight,
        LightingMode.Quicksand,
        LightingMode.Current,
        LightingMode.RainDrop,
        LightingMode.Direct,
    };

    public static bool SupportsColorSetting(LightingMode mode) => mode is
        LightingMode.Static or LightingMode.Breathing or LightingMode.Reactive or
        LightingMode.StarryNight or LightingMode.Current or LightingMode.RainDrop;

    public static bool SupportsColor2Setting(LightingMode mode) => mode is
        LightingMode.Breathing or LightingMode.Reactive or LightingMode.StarryNight or
        LightingMode.Current or LightingMode.RainDrop;

    /// <summary>Background colour behind animated particles.</summary>
    public static bool SupportsColor3Setting(LightingMode mode) => mode is
        LightingMode.StarryNight or LightingMode.Current or LightingMode.RainDrop;

    public static bool SupportsAnimationSpeed(LightingMode mode) =>
        mode is not LightingMode.Static and not LightingMode.Direct;

    /// <summary>Wave/ripple take a 4-byte-per-colour list on some models, split over a chunk sequence.</summary>
    public static bool NeedsChunkedEffect(KeyboardModel model, LightingMode mode) =>
        model.UsesChunkedWaveEffects && mode is LightingMode.Wave or LightingMode.Ripple or LightingMode.Quicksand;

    /// <summary>Chunk tags count down to 0. Wave/ripple start at 02, quicksand at 01.</summary>
    public static byte ChunkStartTag(LightingMode mode) => mode == LightingMode.Quicksand ? (byte)0x01 : (byte)0x02;

    public static byte SpeedByte(AnimationSpeed speed) => speed switch
    {
        AnimationSpeed.Slow => 255,
        AnimationSpeed.Fast => 10,
        _ => 30,
    };

    public static string ModeName(LightingMode mode) => mode switch
    {
        LightingMode.Static => "Static",
        LightingMode.Breathing => "Breathing",
        LightingMode.ColorCycle => "Color Cycle",
        LightingMode.Reactive => "Reactive",
        LightingMode.Wave => "Wave",
        LightingMode.Ripple => "Ripple",
        LightingMode.StarryNight => "Starry Night",
        LightingMode.Quicksand => "Quicksand",
        LightingMode.Current => "Current",
        LightingMode.RainDrop => "Rain Drop",
        LightingMode.Direct => "Custom",
        _ => mode.ToString(),
    };

    public static string SpeedName(AnimationSpeed speed) => speed switch
    {
        AnimationSpeed.Slow => "Slow",
        AnimationSpeed.Fast => "Fast",
        _ => "Normal",
    };
}
