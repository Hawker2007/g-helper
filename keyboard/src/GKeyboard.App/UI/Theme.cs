using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace GKeyboard.App.UI;

public static class Theme
{
    private static readonly Dictionary<(int dpi, int size, FontStyle style), Font> FontCache = new();
    private static readonly Dictionary<(int dpi, int size), Font> IconFontCache = new();
    private static readonly object FontLock = new();
    private static readonly string IconFamilyName = ResolveIconFamily();
    public static readonly Color Background = Color.FromArgb(24, 24, 24);
    public static readonly Color Panel = Color.FromArgb(32, 32, 32);
    public static readonly Color Input = Color.FromArgb(44, 44, 44);
    public static readonly Color Button = Color.FromArgb(46, 46, 46);
    public static readonly Color ButtonHover = Color.FromArgb(58, 58, 58);
    public static readonly Color Fore = Color.FromArgb(238, 238, 238);
    public static readonly Color Muted = Color.FromArgb(150, 150, 150);
    public static readonly Color Border = Color.FromArgb(58, 58, 58);
    public static readonly Color KeyIdle = Color.FromArgb(38, 38, 38);
    public static readonly Color Accent = Color.FromArgb(58, 174, 239);
    public static readonly Color AccentDark = Color.FromArgb(28, 96, 138);
    public static readonly Color AccentSoft = Color.FromArgb(44, 58, 174, 239);
    public static readonly Color Success = Color.FromArgb(92, 200, 124);
    public static readonly Color Warning = Color.FromArgb(226, 178, 84);
    public static readonly Color Danger = Color.FromArgb(226, 96, 96);

    public static readonly string[] PaletteHex =
    {
        "#000000", "#FFFFFF", "#FF0000", "#FF8000", "#FFFF00", "#80FF00", "#00FF00",
        "#00FFFF", "#0080FF", "#0000FF", "#8000FF", "#FF00FF", "#FF0080", "#808080",
    };

    public static float Scale(Control control) => control.DeviceDpi / 96f;

    public static int S(Control control, int px) => (int)Math.Round(px * Scale(control));

    public static Font UiFont(Control control, float pixelSize, FontStyle style = FontStyle.Regular)
    {
        // cached: the animated key preview asks for this on every frame
        var key = (control.DeviceDpi, (int)Math.Round(pixelSize * 100), style);
        lock (FontLock)
        {
            if (FontCache.TryGetValue(key, out var cached)) return cached;
            var font = new Font("Segoe UI", pixelSize * Scale(control), style, GraphicsUnit.Pixel);
            FontCache[key] = font;
            return font;
        }
    }

    /// <summary>
    /// Symbol font used for the card icons: Segoe Fluent Icons on Windows 11, MDL2 on older builds.
    /// </summary>
    public static Font IconFont(Control control, float pixelSize)
    {
        var key = (control.DeviceDpi, (int)Math.Round(pixelSize * 100));
        lock (FontLock)
        {
            if (IconFontCache.TryGetValue(key, out var cached)) return cached;
            var font = new Font(IconFamilyName, pixelSize * Scale(control), FontStyle.Regular, GraphicsUnit.Pixel);
            IconFontCache[key] = font;
            return font;
        }
    }

    private static string ResolveIconFamily()
    {
        try
        {
            using var fonts = new InstalledFontCollection();
            if (fonts.Families.Any(f => f.Name == "Segoe Fluent Icons")) return "Segoe Fluent Icons";
        }
        catch { }
        return "Segoe MDL2 Assets";
    }

    public static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        int d = radius * 2;
        if (d <= 0)
        {
            path.AddRectangle(bounds);
            return path;
        }
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void FillRounded(Graphics g, Rectangle bounds, int radius, Color color)
    {
        using var path = RoundedRect(bounds, radius);
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
    }

    public static void StrokeRounded(Graphics g, Rectangle bounds, int radius, Color color)
    {
        using var path = RoundedRect(bounds, radius);
        using var pen = new Pen(color);
        g.DrawPath(pen, path);
    }
}
