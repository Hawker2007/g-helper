using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace GKeyboard.App.UI;

public enum CardIcon
{
    None,
    Lighting,
    Keyboard,
    Bindings,
    Power,
}

/// <summary>Flat monochrome button. Primary is the accent action, secondary is a quiet outline.</summary>
public sealed class RButton : Button
{
    public enum ButtonKind
    {
        Secondary,
        Primary,
    }

    private bool _hover;
    private bool _pressed;

    public RButton()
    {
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        BackColor = Theme.Background;
        ForeColor = Theme.Fore;
        Cursor = Cursors.Hand;
        TextAlign = ContentAlignment.MiddleCenter;
    }

    public ButtonKind Kind { get; set; } = ButtonKind.Secondary;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        int radius = Theme.S(this, 6);
        Color fill, border, fore;

        if (!Enabled)
        {
            fill = Theme.Background;
            border = Theme.Border;
            fore = Theme.Muted;
        }
        else if (Kind == ButtonKind.Primary)
        {
            fill = _pressed ? Theme.AccentDark : _hover ? Blend(Theme.Accent, Color.White, 0.16f) : Theme.Accent;
            border = fill;
            fore = Color.FromArgb(14, 20, 24);
        }
        else
        {
            fill = _hover || _pressed ? Theme.ButtonHover : Theme.Button;
            border = _hover ? Theme.Accent : Theme.Border;
            fore = Theme.Fore;
        }

        Theme.FillRounded(g, rect, radius, fill);
        Theme.StrokeRounded(g, rect, radius, border);

        var textRect = new Rectangle(Theme.S(this, 4), 0, Math.Max(1, Width - Theme.S(this, 8)), Height);
        TextRenderer.DrawText(g, Text, Font, textRect, fore,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        _pressed = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        _pressed = true;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        _pressed = false;
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }

    private static Color Blend(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * t),
        (int)(a.G + (b.G - a.G) * t),
        (int)(a.B + (b.B - a.B) * t));
}

/// <summary>
/// Fully owner-drawn drop-down: the closed field and the popup list are painted here because the
/// native ComboBox list cannot be fully themed (its border, scrollbar and arrow stay light).
/// </summary>
public sealed class RComboBox : Control
{
    private const int MaxPopupRows = 9;

    private readonly List<object> _items = new();
    private int _selectedIndex = -1;
    private bool _hover;
    private bool _focused;
    private ToolStripDropDown? _popup;
    private DropDownList? _list;
    private long _lastCloseTicks;

    public RComboBox()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.Selectable, true);
        BackColor = Theme.Panel;
        ForeColor = Theme.Fore;
        Cursor = Cursors.Hand;
        TabStop = true;
    }

    /// <summary>Items are drawn through <see cref="DropDownItemText"/>; bindings hold BindingItem records.</summary>
    public List<object> Items => _items;

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int next = value < 0 || _items.Count == 0 ? -1 : Math.Clamp(value, 0, _items.Count - 1);
            if (next == _selectedIndex) return;
            _selectedIndex = next;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public object? SelectedItem => _selectedIndex >= 0 && _selectedIndex < _items.Count ? _items[_selectedIndex] : null;

    public event EventHandler? SelectedIndexChanged;

    private string ClosedText => _selectedIndex >= 0 && _selectedIndex < _items.Count ? ItemText(_items[_selectedIndex]) : "";

    internal static string ItemText(object? item) => item as string ?? item?.ToString() ?? "";

    private int S(float px) => (int)Math.Round(px * DeviceDpi / 96f);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var box = new Rectangle(0, 0, Width - 1, Height - 1);
        int radius = S(6);
        bool active = Enabled && (_hover || _focused || _popup is not null);

        Theme.FillRounded(g, box, radius, Enabled ? Theme.Input : Theme.Panel);
        Theme.StrokeRounded(g, box, radius, active ? Theme.Accent : Theme.Border);

        string text = ClosedText;
        var textRect = new Rectangle(S(10), 0, Math.Max(1, Width - S(38)), Height);
        TextRenderer.DrawText(g, text, Font, textRect, !Enabled || text.Length == 0 ? Theme.Muted : Theme.Fore,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

        int cx = Width - S(18);
        int cy = Height / 2;
        int halfW = S(4);
        int halfH = S(2);
        using var chevron = new Pen(Enabled ? Theme.Muted : Theme.Border, Math.Max(1.4f, S(1.6f)))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        g.DrawLines(chevron, new[]
        {
            new Point(cx - halfW, cy - halfH),
            new Point(cx, cy + halfH),
            new Point(cx + halfW, cy - halfH),
        });
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        _focused = true;
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        _focused = false;
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        if (!Enabled) ClosePopup();
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left || !Enabled) return;

        if (_popup is null)
        {
            // the click that dismissed a popup must not immediately reopen it
            if (Environment.TickCount64 - _lastCloseTicks < 200) return;
            OpenPopup();
        }
        else
        {
            ClosePopup();
        }
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Down or Keys.Up or Keys.Space or Keys.Enter or Keys.Escape || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Enabled) return;

        // the drop-down does not take focus away from the field, so keys are forwarded to the list
        if (_list is not null)
        {
            switch (e.KeyCode)
            {
                case Keys.Down: _list.MoveHighlight(1); e.Handled = true; break;
                case Keys.Up: _list.MoveHighlight(-1); e.Handled = true; break;
                case Keys.Home: _list.SetHighlight(0); e.Handled = true; break;
                case Keys.End: _list.SetHighlight(_items.Count - 1); e.Handled = true; break;
                case Keys.Enter: _list.CommitHighlight(); e.Handled = true; break;
                case Keys.Escape: ClosePopup(); e.Handled = true; break;
            }
            return;
        }

        switch (e.KeyCode)
        {
            case Keys.Down:
            case Keys.Up:
                if (_items.Count == 0) return;
                int next = _selectedIndex < 0 ? 0 : _selectedIndex + (e.KeyCode == Keys.Down ? 1 : -1);
                SelectedIndex = Math.Clamp(next, 0, _items.Count - 1);
                e.Handled = true;
                break;
            case Keys.Space:
            case Keys.Enter:
                OpenPopup();
                e.Handled = true;
                break;
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!Enabled || _items.Count == 0) return;
        if (_list is not null) _list.ScrollBy(-Math.Sign(e.Delta));
        else SelectedIndex = Math.Clamp(_selectedIndex + (e.Delta > 0 ? -1 : 1), 0, _items.Count - 1);
    }

    private void OpenPopup()
    {
        if (!Enabled || _items.Count == 0 || _popup is not null) return;

        int itemHeight = Math.Max(S(26), Height);
        int rows = Math.Min(_items.Count, MaxPopupRows);
        int pad = S(6);
        int width = Math.Max(Width, S(190));
        int height = rows * itemHeight + pad * 2 + 2;

        // the current selection is listed first (checked), everything else follows in normal order
        var order = new int[_items.Count];
        int next = 0;
        if (_selectedIndex >= 0) order[next++] = _selectedIndex;
        for (int i = 0; i < _items.Count; i++)
            if (i != _selectedIndex) order[next++] = i;

        var list = new DropDownList(this, _items, order, itemHeight, rows)
        {
            Location = new Point(1, 1),
            Size = new Size(width - 2, height - 2),
        };
        var host = new ToolStripControlHost(list)
        {
            AutoSize = false,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            Size = list.Size,
        };

        var popup = new ToolStripDropDown
        {
            AutoSize = false,
            AutoClose = true,
            DropShadowEnabled = true,
            Padding = new Padding(1),
            BackColor = Theme.Border,
            Size = new Size(width, height),
        };
        popup.Items.Add(host);
        popup.Closed += (_, _) =>
        {
            if (!ReferenceEquals(_popup, popup)) return;
            _popup = null;
            _list = null;
            _lastCloseTicks = Environment.TickCount64;
            Invalidate();
        };

        _popup = popup;
        _list = list;
        popup.Show(this, new Point(0, Height + S(2)));
        Invalidate();
    }

    private void ClosePopup()
    {
        var popup = _popup;
        _popup = null;
        _list = null;
        popup?.Close();
        _lastCloseTicks = Environment.TickCount64;
        Invalidate();
    }

    private void Commit(int index)
    {
        SelectedIndex = index;
        ClosePopup();
        Focus();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ClosePopup();
        base.Dispose(disposing);
    }

    /// <summary>Owner-drawn popup list: flat rows, accent highlight, thin monochrome scrollbar.</summary>
    private sealed class DropDownList : Control
    {
        private readonly RComboBox _owner;
        private readonly IReadOnlyList<object> _items;
        private readonly int[] _order;
        private readonly int _itemHeight;
        private int _highlight;
        private int _offset;
        private int _hover = -1;

        public DropDownList(RComboBox owner, IReadOnlyList<object> items, int[] order, int itemHeight, int rows)
        {
            _owner = owner;
            _items = items;
            _order = order;
            _itemHeight = Math.Max(1, itemHeight);
            _highlight = Array.IndexOf(order, owner._selectedIndex);
            DoubleBuffered = true;
            BackColor = Theme.Panel;
            Font = owner.Font;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            if (_highlight >= 0) _offset = Math.Max(0, Math.Min(_highlight, Math.Max(0, items.Count - Math.Max(1, rows))));
        }

        private int Rows => Math.Max(1, Height / _itemHeight);

        private int ViewRows => Math.Min(_items.Count, MaxPopupRows);

        private int Pad => Theme.S(this, 6);

        private int S(float px) => (int)Math.Round(px * DeviceDpi / 96f);

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Panel);

            int rows = Rows;
            for (int row = 0; row < rows; row++)
            {
                int index = _offset + row;
                if (index >= _items.Count) break;

                var rowRect = new Rectangle(Pad, Pad + row * _itemHeight, Width - Pad * 2, _itemHeight - S(2));
                if (index == _highlight)
                    Theme.FillRounded(g, rowRect, S(4), Theme.AccentSoft);
                else if (index == _hover)
                    Theme.FillRounded(g, rowRect, S(4), Theme.ButtonHover);

                var textRect = new Rectangle(rowRect.X + S(10), rowRect.Y,
                    Math.Max(1, rowRect.Width - S(26)), rowRect.Height);
                TextRenderer.DrawText(g, ItemText(_items[_order[index]]), Font, textRect, Theme.Fore,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

                if (index != _highlight) continue;

                var check = new Rectangle(rowRect.Right - S(16), rowRect.Y + rowRect.Height / 2 - S(5), S(10), S(10));
                using var pen = new Pen(Theme.Accent, Math.Max(1.4f, S(1.4f)))
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                };
                g.DrawLines(pen, new[]
                {
                    new Point(check.X, check.Y + check.Height / 2),
                    new Point(check.X + check.Width / 2, check.Bottom),
                    new Point(check.Right, check.Y),
                });
            }

            DrawScrollBar(g, rows);
        }

        private void DrawScrollBar(Graphics g, int rows)
        {
            if (_items.Count <= rows) return;

            int trackX = Width - S(8);
            int trackTop = S(4);
            int trackH = Math.Max(1, Height - S(8));
            Theme.FillRounded(g, new Rectangle(trackX, trackTop, S(4), trackH), S(2), Theme.Border);

            int thumbH = Math.Max(S(12), (int)(trackH * (double)rows / _items.Count));
            int maxThumbY = Math.Max(0, trackH - thumbH);
            int thumbY = trackTop + (int)(maxThumbY * (double)_offset / Math.Max(1, _items.Count - rows));
            Theme.FillRounded(g, new Rectangle(trackX, thumbY, S(4), thumbH), S(2), Theme.Muted);
        }

        private int IndexAt(int y)
        {
            if (y < Pad) return -1;
            int index = _offset + (y - Pad) / _itemHeight;
            return index >= 0 && index < _items.Count ? index : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int index = IndexAt(e.Y);
            if (index == _hover) return;
            _hover = index;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover < 0) return;
            _hover = -1;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int index = IndexAt(e.Y);
            if (index >= 0) _owner.Commit(_order[index]);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ScrollBy(-Math.Sign(e.Delta));
        }

        internal void ScrollBy(int step) =>
            ScrollTo(_offset + step * Math.Max(1, ViewRows - 1));

        private void ScrollTo(int offset)
        {
            int max = Math.Max(0, _items.Count - ViewRows);
            int next = Math.Clamp(offset, 0, max);
            if (next == _offset) return;
            _offset = next;
            Invalidate();
        }

        protected override bool IsInputKey(Keys keyData) =>
            keyData is Keys.Down or Keys.Up or Keys.Home or Keys.End or Keys.Enter or Keys.Escape ||
            base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            switch (e.KeyCode)
            {
                case Keys.Down: MoveHighlight(1); e.Handled = true; break;
                case Keys.Up: MoveHighlight(-1); e.Handled = true; break;
                case Keys.Home: SetHighlight(0); e.Handled = true; break;
                case Keys.End: SetHighlight(_items.Count - 1); e.Handled = true; break;
                case Keys.Enter: CommitHighlight(); e.Handled = true; break;
                case Keys.Escape: _owner.ClosePopup(); e.Handled = true; break;
            }
        }

        internal void MoveHighlight(int delta) => SetHighlight(_highlight + delta);

        internal void SetHighlight(int index)
        {
            if (_items.Count == 0) return;
            _highlight = Math.Clamp(index, 0, _items.Count - 1);
            if (_highlight < _offset) _offset = _highlight;
            else if (_highlight >= _offset + ViewRows) _offset = _highlight - ViewRows + 1;
            Invalidate();
        }

        internal void CommitHighlight()
        {
            if (_highlight >= 0 && _highlight < _order.Length) _owner.Commit(_order[_highlight]);
        }
    }
}

/// <summary>Thin themed slider. Commits only on mouse up / key release to avoid flooding HID.</summary>
public sealed class RSlider : Control
{
    private int _value;
    private bool _dragging;
    private bool _hover;

    public RSlider()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        Height = 22;
        Minimum = 0;
        Maximum = 100;
        BackColor = Theme.Panel;
        Cursor = Cursors.Hand;
        TabStop = true;
    }

    public int Minimum { get; set; }
    public int Maximum { get; set; }
    public int Step { get; set; } = 5;
    public int Value
    {
        get => _value;
        set
        {
            int clamped = Math.Clamp(value, Minimum, Maximum);
            if (_value == clamped) return;
            _value = clamped;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? ValueChanged;
    public event EventHandler? ValueCommitted;

    private int KnobSize => Math.Max(12, Theme.S(this, 14));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        int knob = KnobSize;
        int trackH = Math.Max(2, Theme.S(this, 4));
        int cy = Height / 2;
        var track = new Rectangle(knob / 2, cy - trackH / 2, Math.Max(1, Width - knob), trackH);
        Theme.FillRounded(g, track, trackH / 2, Theme.Border);

        float ratio = Maximum > Minimum ? (float)(_value - Minimum) / (Maximum - Minimum) : 0;
        int x = (int)Math.Round(track.X + ratio * track.Width);
        if (x > track.X)
            Theme.FillRounded(g, new Rectangle(track.X, track.Y, x - track.X, trackH), trackH / 2, Theme.Accent);

        var knobRect = new Rectangle(x - knob / 2, cy - knob / 2, knob, knob);
        Theme.FillRounded(g, knobRect, knob / 2, _hover || _dragging ? Blend(Theme.Accent, Color.White, 0.2f) : Theme.Accent);
        Theme.StrokeRounded(g, knobRect, knob / 2, Theme.Background);
    }

    private void SetFromMouse(int x)
    {
        int knob = KnobSize;
        float ratio = Math.Clamp((x - knob / 2f) / Math.Max(1, Width - knob), 0f, 1f);
        Value = Minimum + (int)Math.Round(ratio * (Maximum - Minimum));
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        _dragging = true;
        SetFromMouse(e.X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging) SetFromMouse(e.X);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_dragging) return;
        _dragging = false;
        ValueCommitted?.Invoke(this, EventArgs.Empty);
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Left or Keys.Right or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.KeyCode)
        {
            case Keys.Left: Value -= Step; break;
            case Keys.Right: Value += Step; break;
            case Keys.Home: Value = Minimum; break;
            case Keys.End: Value = Maximum; break;
            default: return;
        }
        ValueCommitted?.Invoke(this, EventArgs.Empty);
    }

    private static Color Blend(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * t),
        (int)(a.G + (b.G - a.G) * t),
        (int)(a.B + (b.B - a.B) * t));
}

/// <summary>Colour swatch used for the palette and the effect colour buttons.</summary>
public sealed class RSwatch : Control
{
    private Color _color = Theme.Input;
    private bool _hover;

    public RSwatch()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Theme.Panel;
        Cursor = Cursors.Hand;
    }

    public Color SwatchColor
    {
        get => _color;
        set { if (_color != value) { _color = value; Invalidate(); } }
    }

    public bool Selected { get; set; }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(1, 1, Width - 3, Height - 3);
        int radius = Math.Max(2, Theme.S(this, 3));
        Theme.FillRounded(e.Graphics, rect, radius, _color);
        Theme.StrokeRounded(e.Graphics, rect, radius, Selected ? Theme.Accent : _hover ? Theme.Muted : Theme.Border);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        Invalidate();
    }
}

/// <summary>Flat battery readout: outlined glyph plus percentage, no coloured assets.</summary>
public sealed class RBadge : Control
{
    private int _level = -1;
    private bool _charging;

    public RBadge()
    {
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        BackColor = Theme.Background;
        Font = Theme.UiFont(this, 12f);
    }

    /// <summary>When false the pill frame is skipped, so the readout blends into the card surface.</summary>
    public bool Framed { get; set; } = true;

    public int Level
    {
        get => _level;
        set { _level = Math.Clamp(value, -1, 100); Invalidate(); }
    }

    public bool Charging
    {
        get => _charging;
        set { _charging = value; Invalidate(); }
    }

    private int S(float px) => (int)Math.Round(px * DeviceDpi / 96f);

    /// <summary>Width that fits the glyph, the current text and the charging bolt without trailing space.</summary>
    public int PreferredWidth()
    {
        int textWidth = TextRenderer.MeasureText(Text, Font,
            new Size(int.MaxValue, Math.Max(1, Height)), TextFormatFlags.SingleLine).Width;
        int pad = Framed ? S(12) : 0;
        int textX = pad + S(24) + S(10);
        return textX + textWidth + pad + (_charging ? S(16) : 0) + S(2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        if (Framed)
        {
            var pill = new Rectangle(0, 0, Width - 1, Height - 1);
            int pillRadius = Math.Max(2, S(8));
            Theme.FillRounded(g, pill, pillRadius, Theme.Panel);
            Theme.StrokeRounded(g, pill, pillRadius, Theme.Border);
        }

        int pad = Framed ? S(12) : 0;
        int glyphW = S(24);
        int glyphH = S(12);
        var glyph = new Rectangle(pad, (Height - glyphH) / 2, glyphW, glyphH);
        int radius = Math.Max(1, S(2));

        Theme.StrokeRounded(g, glyph, radius, Theme.Muted);
        using (var terminal = new SolidBrush(Theme.Muted))
            g.FillRectangle(terminal, glyph.Right + 1, glyph.Y + glyphH / 3, Math.Max(1, S(2)), Math.Max(1, glyphH / 3));

        if (_level > 0)
        {
            int innerW = Math.Max(1, (int)Math.Round((glyph.Width - S(4)) * _level / 100.0));
            var fill = new Rectangle(glyph.X + S(2), glyph.Y + S(2), innerW, Math.Max(1, glyph.Height - S(4)));
            Theme.FillRounded(g, fill, Math.Max(1, radius - 1), Theme.Fore);
        }

        int textX = glyph.Right + S(10);
        var textRect = new Rectangle(textX, 0, Math.Max(1, Width - textX - pad - (_charging ? S(16) : 0)), Height);
        TextRenderer.DrawText(g, Text, Font, textRect, _level < 0 ? Theme.Muted : Theme.Fore,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

        if (_charging) DrawBolt(g, new Rectangle(Width - pad - S(11), (Height - S(14)) / 2, S(11), S(14)));
    }

    private static void DrawBolt(Graphics g, Rectangle r)
    {
        var points = new[]
        {
            new PointF(r.Left + r.Width * 0.55f, r.Top),
            new PointF(r.Left + r.Width * 0.2f, r.Top + r.Height * 0.55f),
            new PointF(r.Left + r.Width * 0.5f, r.Top + r.Height * 0.55f),
            new PointF(r.Left + r.Width * 0.45f, r.Bottom),
            new PointF(r.Left + r.Width * 0.8f, r.Top + r.Height * 0.45f),
            new PointF(r.Left + r.Width * 0.5f, r.Top + r.Height * 0.45f),
        };
        using var brush = new SolidBrush(Theme.Accent);
        g.FillPolygon(brush, points);
    }
}

public enum ChromeGlyph
{
    Minimize,
}

/// <summary>
/// Borderless caption button for the custom window header. The app hides to the tray instead of
/// closing, so the header only offers minimize.
/// </summary>
public sealed class RChromeButton : Control
{
    private bool _hover;

    public RChromeButton(ChromeGlyph glyph)
    {
        Glyph = glyph;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        BackColor = Theme.Background;
        Cursor = Cursors.Hand;
        TabStop = false;
    }

    public ChromeGlyph Glyph { get; }

    private int S(float px) => (int)Math.Round(px * DeviceDpi / 96f);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using (var background = new SolidBrush(Theme.Background))
            g.FillRectangle(background, ClientRectangle);

        if (_hover) Theme.FillRounded(g, new Rectangle(0, 0, Width - 1, Height - 1), Math.Max(2, S(4)), Theme.ButtonHover);

        using var pen = new Pen(_hover ? Theme.Fore : Theme.Muted, Math.Max(1f, S(1.3f)))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };

        int cx = Width / 2;
        int cy = Height / 2;
        int half = Math.Max(3, S(5));
        g.DrawLine(pen, cx - half, cy, cx + half, cy);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        Invalidate();
    }
}

public enum ConnectionState
{
    Offline,
    Connecting,
    Standby,
    Connected,
}

/// <summary>Connection state pill shown next to the device name: coloured dot plus a short label.</summary>
public sealed class RStatusPill : Control
{
    private ConnectionState _state = ConnectionState.Offline;

    public RStatusPill()
    {
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        BackColor = Theme.Background;
        Font = Theme.UiFont(this, 11.5f);
    }

    private Color StateColor => _state switch
    {
        ConnectionState.Connected => Theme.Success,
        ConnectionState.Standby => Theme.Warning,
        ConnectionState.Connecting => Theme.Muted,
        _ => Theme.Danger,
    };

    public void SetState(ConnectionState state, string text)
    {
        string value = text ?? "";
        if (_state == state && Text == value) return;
        _state = state;
        Text = value;
        Invalidate();
    }

    private int S(float px) => (int)Math.Round(px * DeviceDpi / 96f);

    /// <summary>Width that fits the dot and the current label without trailing space.</summary>
    public int PreferredWidth()
    {
        int pad = S(11);
        int textWidth = TextRenderer.MeasureText(Text, Font,
            new Size(int.MaxValue, Math.Max(1, Height)), TextFormatFlags.SingleLine).Width;
        return pad + S(8) + S(8) + textWidth + pad + S(2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var pill = new Rectangle(0, 0, Width - 1, Height - 1);
        int radius = Math.Max(2, S(8));
        Theme.FillRounded(g, pill, radius, Theme.Panel);
        Theme.StrokeRounded(g, pill, radius, Theme.Border);

        int pad = S(11);
        int dot = S(8);
        using (var brush = new SolidBrush(StateColor))
            g.FillEllipse(brush, pad, (Height - dot) / 2, dot, dot);

        int textX = pad + dot + S(8);
        var textRect = new Rectangle(textX, 0, Math.Max(1, Width - textX - pad), Height);
        TextRenderer.DrawText(g, Text, Font, textRect, Theme.Fore,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    // display-only: pass hit tests to the window so the header stays draggable
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == 0x84) m.Result = -1; // HTTRANSPARENT
    }
}

/// <summary>
/// Rounded settings card with a flat monochrome section glyph. Children are positioned by the
/// caller; the card paints only its own surface.
/// </summary>
public sealed class RCard : Panel
{
    public RCard(string title, CardIcon icon = CardIcon.None)
    {
        Title = title;
        Icon = icon;
        DoubleBuffered = true;
        BackColor = Theme.Background;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
    }

    public string Title { get; }
    public CardIcon Icon { get; }

    private int S(float px) => (int)Math.Round(px * DeviceDpi / 96f);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var card = new Rectangle(0, 0, Width - 1, Height - 1);
        Theme.FillRounded(g, card, S(10), Theme.Panel);
        Theme.StrokeRounded(g, card, S(10), Theme.Border);

        int pad = S(16);
        int iconSize = S(16);
        DrawIcon(g, new Rectangle(pad, S(13), iconSize, iconSize));

        var titleRect = new Rectangle(pad + iconSize + S(10), S(8),
            Math.Max(1, Width - pad * 2 - iconSize - S(10)), S(26));
        TextRenderer.DrawText(g, Title, Theme.UiFont(this, 13f, FontStyle.Bold), titleRect,
            Theme.Fore, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    private void DrawIcon(Graphics g, Rectangle r)
    {
        if (Icon == CardIcon.None) return;

        // Segoe Fluent/MDL2 glyphs match the icon language of the Windows shell
        var font = Theme.IconFont(this, 17f);
        using var brush = new SolidBrush(Theme.Accent);
        using var format = new StringFormat(StringFormatFlags.NoWrap | StringFormatFlags.NoClip)
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
        };

        var box = new RectangleF(r.X - S(2), r.Y - S(2), r.Width + S(4), r.Height + S(4));
        var hint = g.TextRenderingHint;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.DrawString(((char)IconGlyph(Icon)).ToString(), font, brush, box, format);
        g.TextRenderingHint = hint;
    }

    private static char IconGlyph(CardIcon icon) => icon switch
    {
        CardIcon.Lighting => '\uE706', // Brightness
        CardIcon.Keyboard => '\uE765', // KeyboardClassic
        CardIcon.Bindings => '\uE8AB', // Switch / remap
        CardIcon.Power => '\uE7E8',    // PowerButton
        _ => ' ',
    };
}

