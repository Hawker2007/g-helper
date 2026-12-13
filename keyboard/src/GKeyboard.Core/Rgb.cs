namespace GKeyboard;

/// <summary>RGB color used by all lighting code. Deliberately not System.Drawing.Color so the
/// protocol/layout layers stay testable without WinForms.</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static readonly Rgb Black = new(0, 0, 0);
    public static readonly Rgb White = new(255, 255, 255);
    public static readonly Rgb Red = new(255, 0, 0);

    public bool IsBlack => R == 0 && G == 0 && B == 0;

    public int ToArgb() => (255 << 24) | (R << 16) | (G << 8) | B;

    public static Rgb FromArgb(int argb) =>
        new((byte)((argb >> 16) & 0xFF), (byte)((argb >> 8) & 0xFF), (byte)(argb & 0xFF));

    /// <summary>Same integer scaling G-Helper uses for per-key brightness.</summary>
    public Rgb Dim(int brightnessPercent)
    {
        int b = Math.Clamp(brightnessPercent, 0, 100);
        return new Rgb((byte)(R * b / 100), (byte)(G * b / 100), (byte)(B * b / 100));
    }

    public string ToHex() => $"{R:X2}{G:X2}{B:X2}";

    public static bool TryParse(string? text, out Rgb color)
    {
        color = Black;
        if (string.IsNullOrWhiteSpace(text)) return false;

        string value = text.Trim().TrimStart('#');
        if (value.Length != 6) return false;
        if (!int.TryParse(value, System.Globalization.NumberStyles.HexNumber, null, out int argb)) return false;

        color = FromArgb(argb);
        return true;
    }

    public static Rgb Parse(string text) =>
        TryParse(text, out Rgb color) ? color : throw new FormatException($"Invalid RGB hex value '{text}'.");

    public override string ToString() => "#" + ToHex();
}
