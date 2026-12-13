using System.Drawing.Drawing2D;
using GKeyboard;
using GKeyboard.Layouts;

namespace GKeyboard.App.UI;

/// <summary>Software preview of the animated effects for the key grid. Mirrors the device effects
/// closely enough to pick colours; it never talks to the keyboard.</summary>
public sealed class LightingPreview
{
    private float _phase;
    private float _rippleX, _rippleY, _rippleR;
    private float[] _glow = Array.Empty<float>();
    private Color[] _glowColor = Array.Empty<Color>();
    private readonly Random _random = new();

    public static bool IsAnimated(LightingMode mode) => mode is not
        (LightingMode.Static or LightingMode.Direct);

    public void Reset(int keyCount)
    {
        _glow = new float[keyCount];
        _glowColor = new Color[keyCount];
        _phase = 0;
        _rippleR = 0;
    }

    public void Step(LightingMode mode, AnimationSpeed speed, Color c1, Color c2, Color background)
    {
        _phase = (_phase + StepSize(speed) + 1f) % 1f;

        if (mode is LightingMode.Reactive or LightingMode.StarryNight or LightingMode.Current or LightingMode.RainDrop)
        {
            for (int i = 0; i < _glow.Length; i++) _glow[i] = Math.Max(0, _glow[i] - 0.09f);
            int ignite = mode == LightingMode.StarryNight ? 3 : 1;
            for (int i = 0; i < ignite; i++)
                if (_glow.Length > 0 && _random.NextDouble() < 0.7)
                {
                    int index = _random.Next(_glow.Length);
                    _glow[index] = 1f;
                    _glowColor[index] = _random.Next(2) == 0 ? c1 : c2;
                }
        }

        if (mode == LightingMode.Ripple)
        {
            _rippleR += 0.06f;
            if (_rippleR > 1.3f)
            {
                _rippleR = 0;
                _rippleX = (float)_random.NextDouble();
                _rippleY = (float)_random.NextDouble();
            }
        }
    }

    public Color ColorFor(LightingMode mode, int index, float nx, float ny, Color c1, Color c2, Color background)
    {
        Color c2eff = c2.R != 0 || c2.G != 0 || c2.B != 0 ? c2 : c1;

        switch (mode)
        {
            case LightingMode.Breathing:
                return Lerp(c2eff, c1, Tri(_phase));
            case LightingMode.ColorCycle:
                return Hsv(_phase);
            case LightingMode.Wave:
                return Hsv(_phase + nx);
            case LightingMode.Quicksand:
                return Hsv(ny - _phase);
            case LightingMode.Ripple:
            {
                float dist = (float)Math.Sqrt((nx - _rippleX) * (nx - _rippleX) + (ny - _rippleY) * (ny - _rippleY));
                float band = Math.Abs(dist - _rippleR);
                return Dim(c1, band < 0.12f ? 0.15f + 0.85f * (1 - band / 0.12f) : 0.15f);
            }
            case LightingMode.Reactive:
            case LightingMode.StarryNight:
            case LightingMode.Current:
            case LightingMode.RainDrop:
                return index < _glow.Length ? Lerp(background, _glowColor[index], _glow[index]) : background;
            default:
                return c1;
        }
    }

    private static float StepSize(AnimationSpeed speed) => speed switch
    {
        AnimationSpeed.Slow => 0.02f,
        AnimationSpeed.Fast => 0.09f,
        _ => 0.045f,
    };

    private static float Tri(float t) => t < 0.5f ? t * 2 : 2 - t * 2;

    private static Color Dim(Color c, float f) =>
        Color.FromArgb((int)(c.R * f), (int)(c.G * f), (int)(c.B * f));

    private static Color Lerp(Color a, Color b, float t) =>
        Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    private static Color Hsv(float hue)
    {
        float h = (hue % 1f + 1f) % 1f * 6f;
        int i = (int)h;
        float f = h - i;
        int q = (int)(255 * (1 - f)), t = (int)(255 * f);
        return i switch
        {
            0 => Color.FromArgb(255, t, 0),
            1 => Color.FromArgb(q, 255, 0),
            2 => Color.FromArgb(0, 255, t),
            3 => Color.FromArgb(0, q, 255),
            4 => Color.FromArgb(t, 0, 255),
            _ => Color.FromArgb(255, 0, q),
        };
    }
}

/// <summary>
/// Single custom-drawn key matrix. Deliberately one control instead of ~104 Button children:
/// far less GDI handle/message overhead and cheap repaints while previewing an animation.
/// </summary>
public sealed class KeyGridPanel : Control
{
    private KeyboardLayout? _layout;
    private int _multiLayout;
    private Rgb[] _colors = Array.Empty<Rgb>();
    private bool _directMode;
    private VisualKey? _selected;
    private VisualKey? _hover;
    private int _paintColor;
    private bool _paintEnabled;

    private LightingMode _mode = LightingMode.Static;
    private Color _c1 = Color.Red, _c2 = Color.Black, _c3 = Color.Black;
    private AnimationSpeed _speed = AnimationSpeed.Normal;

    private readonly LightingPreview _preview = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 110 };
    private readonly HashSet<ushort> _remapped = new();

    public KeyGridPanel()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        BackColor = Theme.Background;
        _timer.Tick += (_, _) =>
        {
            var keys = VisualKeys;
            _preview.Step(_mode, _speed, _c1, _c2, _c3);
            Invalidate();
        };
    }

    public event Action<VisualKey>? KeySelected;
    public event Action<VisualKey, Rgb>? KeyPainted;

    public IReadOnlyList<VisualKey> VisualKeys =>
        _layout?.BuildVisualKeys(_multiLayout) ?? Array.Empty<VisualKey>();

    public VisualKey? SelectedKey => _selected;

    private int Unit => Theme.S(this, 38);
    private int KeyGap => Theme.S(this, 3);
    private int GridMargin => Theme.S(this, 6);

    public void SetLayout(KeyboardLayout layout, int multiLayout)
    {
        _layout = layout;
        _multiLayout = multiLayout;
        _preview.Reset(layout.LedCount);
        Size = Measure();
        Invalidate();
    }

    public Size Measure()
    {
        if (_layout is null) return new Size(Theme.S(this, 640), Theme.S(this, 240));

        float rows = _layout.Rows.Count;
        float width = _layout.Rows.Max(r => r.Sum(d => d.Gap + d.Width));
        return new Size((int)Math.Round(width * Unit) + GridMargin * 2, (int)Math.Round(rows * Unit) + GridMargin * 2);
    }

    public void SetColors(Rgb[] colors)
    {
        _colors = colors;
        Invalidate();
    }

    public void SetPaintColor(Rgb color) => _paintColor = color.ToArgb();

    public void SetDirectMode(bool direct, bool paintEnabled)
    {
        _directMode = direct;
        _paintEnabled = paintEnabled;
        if (!direct) SetSelected(null);
        Invalidate();
    }

    public void SetPreview(LightingMode mode, Rgb c1, Rgb c2, Rgb c3, AnimationSpeed speed)
    {
        _mode = mode;
        _c1 = Color.FromArgb(c1.ToArgb());
        _c2 = Color.FromArgb(c2.ToArgb());
        _c3 = Color.FromArgb(c3.ToArgb());
        _speed = speed;

        bool animate = LightingPreview.IsAnimated(mode) && Visible;
        if (animate) _timer.Start();
        else _timer.Stop();
        Invalidate();
    }

    public void SetRemapped(IEnumerable<ushort> codes)
    {
        _remapped.Clear();
        foreach (ushort code in codes) _remapped.Add(code);
        Invalidate();
    }

    public void SetSelected(VisualKey? key)
    {
        _selected = key;
        Invalidate();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) _timer.Stop();
        else if (LightingPreview.IsAnimated(_mode)) _timer.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        if (_layout is null)
        {
            using var brush = new SolidBrush(Theme.Muted);
            e.Graphics.DrawString("Waiting for a supported keyboard…", Font, brush, GridMargin, GridMargin);
            return;
        }

        var legendFont = Theme.UiFont(this, 10.5f);
        using var remapPen = new Pen(Theme.Accent);

        foreach (var key in VisualKeys)
        {
            Rectangle rect = KeyRect(key);
            Color fill = KeyColor(key);
            int radius = Theme.S(this, 3);

            if (IsSelected(key))
                Theme.FillRounded(e.Graphics, rect, radius, Lighten(fill, 0.25f));
            else if (_hover is not null && SameKey(_hover, key))
                Theme.FillRounded(e.Graphics, rect, radius, Lighten(fill, 0.15f));
            else
                Theme.FillRounded(e.Graphics, rect, radius, fill);

            Color border = IsSelected(key) ? Theme.Accent : Theme.Border;
            Theme.StrokeRounded(e.Graphics, rect, radius, border);

            string legend = key.Legend;
            var textSize = TextRenderer.MeasureText(legend, legendFont);
            int tx = rect.X + (rect.Width - textSize.Width) / 2;
            int ty = rect.Y + (rect.Height - textSize.Height) / 2;

            TextRenderer.DrawText(e.Graphics, legend, legendFont,
                new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2),
                IsDarkFill(fill) ? Theme.Fore : Color.Black,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            if (key.IsBindable && _remapped.Contains(key.WireCode))
            {
                int underlineY = Math.Min(rect.Bottom - Theme.S(this, 5), ty + textSize.Height + 1);
                e.Graphics.DrawLine(remapPen, tx, underlineY, tx + Math.Min(textSize.Width, rect.Width - Theme.S(this, 6)), underlineY);
            }
        }
    }

    private bool IsSelected(VisualKey key) =>
        _selected is not null && _selected.Name == key.Name && _selected.Left == key.Left && _selected.Top == key.Top;

    private Rectangle KeyRect(VisualKey key)
    {
        int x = GridMargin + (int)Math.Round(key.Left * Unit);
        int y = GridMargin + (int)Math.Round(key.Top * Unit);
        return new Rectangle(x, y,
            Math.Max(Theme.S(this, 8), (int)Math.Round(key.Width * Unit) - KeyGap),
            Math.Max(Theme.S(this, 8), (int)Math.Round(key.Height * Unit) - KeyGap));
    }

    private Color KeyColor(VisualKey key)
    {
        if (_directMode)
            return key.LedIndices.Count > 0 && key.LedIndices[0] < _colors.Length
                ? Color.FromArgb(_colors[key.LedIndices[0]].ToArgb())
                : Theme.KeyIdle;

        if (LightingPreview.IsAnimated(_mode))
        {
            float width = Math.Max(1, _layout!.Rows.Max(r => r.Sum(d => d.Gap + d.Width)));
            float nx = (key.Left + key.Width / 2f) / width;
            float ny = (key.Top + 0.5f) / Math.Max(1, _layout.Rows.Count);
            return _preview.ColorFor(_mode, key.LedIndices.FirstOrDefault(), nx, ny, _c1, _c2, _c3);
        }

        if (GKeyboard.LightingCapabilities.SupportsColorSetting(_mode)) return _c1;
        return Theme.KeyIdle;
    }

    private static bool IsDarkFill(Color c) => (c.R * 299 + c.G * 587 + c.B * 114) / 1000 < 128;

    private static Color Lighten(Color c, float amount) => Color.FromArgb(
        Math.Min(255, (int)(c.R + (255 - c.R) * amount)),
        Math.Min(255, (int)(c.G + (255 - c.G) * amount)),
        Math.Min(255, (int)(c.B + (255 - c.B) * amount)));

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hit = HitTest(e.Location);
        bool changed = !SameKey(hit, _hover);
        _hover = hit;
        Cursor = hit is null ? Cursors.Default : _paintEnabled && _directMode ? Cursors.Hand : Cursors.Default;
        if (changed) Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hover is not null) { _hover = null; Invalidate(); }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left) return;

        var hit = HitTest(e.Location);
        if (hit is null) return;

        SetSelected(hit);
        KeySelected?.Invoke(hit);

        if (_directMode && _paintEnabled)
            KeyPainted?.Invoke(hit, Rgb.FromArgb(_paintColor));
    }

    private VisualKey? HitTest(Point point)
    {
        foreach (var key in VisualKeys)
            if (KeyRect(key).Contains(point)) return key;
        return null;
    }

    private static bool SameKey(VisualKey? a, VisualKey? b) =>
        a is null ? b is null : b is not null && a.Name == b.Name && a.Left == b.Left && a.Top == b.Top;
    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }
}
