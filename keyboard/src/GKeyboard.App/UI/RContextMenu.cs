using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace GKeyboard.App.UI;

/// <summary>
/// Dark tray/context menu: same palette as the window, rounded by DWM on Windows 11, no native
/// light chrome (background, margin, separators, check mark and hover are all painted here).
/// </summary>
public sealed class RContextMenu : ContextMenuStrip
{
    public RContextMenu()
    {
        _ = Handle; // real DPI before the scaled font and padding below

        Renderer = new RMenuRenderer();
        BackColor = Theme.Panel;
        ForeColor = Theme.Fore;
        Font = Theme.UiFont(this, 12f);
        ShowImageMargin = true;
        ShowCheckMargin = true;
        DropShadowEnabled = true;
        Padding = new Padding(Theme.S(this, 4), Theme.S(this, 6), Theme.S(this, 4), Theme.S(this, 6));
    }

    /// <summary>Keep the menu above the main window (and above a running game).</summary>
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x00000008; // WS_EX_TOPMOST
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int rounded = 3; // DWMWCP_ROUNDSMALL
            DwmSetWindowAttribute(Handle, 33, ref rounded, sizeof(int));
        }
        catch { }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}

/// <summary>Flat monochrome renderer for <see cref="RContextMenu"/>.</summary>
public sealed class RMenuRenderer : ToolStripRenderer
{
    private const string DangerTag = "danger";

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        using var brush = new SolidBrush(Theme.Panel);
        e.Graphics.FillRectangle(brush, e.AffectedBounds);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using var pen = new Pen(Theme.Border);
        e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
    }

    protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
    {
        // the native renderer paints a white/light stripe here
        using var brush = new SolidBrush(Theme.Panel);
        e.Graphics.FillRectangle(brush, e.AffectedBounds);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        int pad = Theme.S(e.ToolStrip!, 4);
        var bounds = new Rectangle(pad, 0, Math.Max(1, e.Item.Width - pad * 2), e.Item.Height);

        if (e.Item.Selected && e.Item.Enabled)
        {
            Theme.FillRounded(g, bounds, Theme.S(e.ToolStrip!, 4), Theme.AccentSoft);
            return;
        }

        using var brush = new SolidBrush(Theme.Panel);
        g.FillRectangle(brush, new Rectangle(0, 0, e.Item.Width, e.Item.Height));
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        if (!e.Item.Enabled) e.TextColor = Theme.Muted;
        else if (e.Item.Tag as string == DangerTag) e.TextColor = Theme.Danger;
        else e.TextColor = Theme.Fore;

        base.OnRenderItemText(e);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        int y = e.Item.Height / 2;
        int left = Theme.S(e.ToolStrip!, 12);
        int right = e.Item.Width - Theme.S(e.ToolStrip!, 12);
        if (right <= left) return;

        using var pen = new Pen(Theme.Border);
        e.Graphics.DrawLine(pen, left, y, right, y);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        if (e.Item is not ToolStripMenuItem { Checked: true }) return;

        var r = e.ImageRectangle;
        int insetX = Math.Max(2, r.Width / 4);
        int insetY = Math.Max(2, r.Height / 4);
        var check = Rectangle.Inflate(r, -insetX, -insetY);

        using var pen = new Pen(Theme.Accent, Math.Max(1.4f, Theme.S(e.ToolStrip!, 2)))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.DrawLines(pen, new[]
        {
            new Point(check.X, check.Y + check.Height / 2),
            new Point(check.X + check.Width / 2, check.Bottom),
            new Point(check.Right, check.Y),
        });
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = e.Item is { Enabled: true } ? Theme.Muted : Theme.Border;
        base.OnRenderArrow(e);
    }

    protected override void OnRenderGrip(ToolStripGripRenderEventArgs e)
    {
        var g = e.Graphics;
        int cx = e.GripBounds.X + e.GripBounds.Width / 2;
        int half = Theme.S(e.ToolStrip!, 3);
        using var pen = new Pen(Theme.Muted);
        for (int i = 0; i < 3; i++)
        {
            int y = e.GripBounds.Y + Theme.S(e.ToolStrip!, 4) + i * Theme.S(e.ToolStrip!, 3);
            g.DrawLine(pen, cx - half, y, cx + half, y);
        }
    }
}

