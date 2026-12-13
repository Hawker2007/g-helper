namespace GKeyboard;

/// <summary>Complete lighting configuration for one keyboard profile.</summary>
public sealed record LightingState(
    LightingMode Mode,
    Rgb Color1,
    Rgb Color2,
    Rgb Color3,
    AnimationSpeed Speed,
    int Brightness,
    IReadOnlyList<Rgb> KeyColors)
{
    public static LightingState CreateDefault(int ledCount) =>
        new(LightingMode.Static, Rgb.Red, Rgb.Black, Rgb.Black, AnimationSpeed.Normal, 100,
            Enumerable.Repeat(Rgb.Red, ledCount).ToArray());

    /// <summary>Clamps brightness/speed and makes the key-colour list match the layout exactly.</summary>
    public LightingState Normalize(int ledCount)
    {
        var colors = new List<Rgb>(ledCount);
        for (int i = 0; i < ledCount; i++)
            colors.Add(i < KeyColors.Count ? KeyColors[i] : Color1);

        return this with
        {
            Brightness = Math.Clamp(Brightness, 0, 100),
            Speed = (AnimationSpeed)Math.Clamp((int)Speed, 0, 2),
            KeyColors = colors,
        };
    }

    public bool IsDirect => Mode == LightingMode.Direct;
}
