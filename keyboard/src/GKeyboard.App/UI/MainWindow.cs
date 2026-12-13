using GKeyboard;
using GKeyboard.Layouts;
using GKeyboard.Logging;

namespace GKeyboard.App.UI;

/// <summary>
/// The whole application UI: keyboard settings only. No laptop/GPU/system sections by design.
/// All device I/O runs on background tasks; the UI thread only reads/writes controller state.
/// </summary>
public sealed class MainWindow : Form
{
    private readonly AppServices _services;
    private KeyboardController? _controller;

    private readonly Panel _content = new() { Dock = DockStyle.Fill, AutoScroll = true };
    private readonly System.Windows.Forms.Timer _profileTimer = new() { Interval = 3000 };

    private KeyboardProfileUi? _ui;
    private bool _loading = true;
    private bool _allowClose;
    private bool _windowPlaced;
    private Size _builtContent;
    private RCard? _bindingsCard;
    private int _bindingsCompactHeight;
    private int _bindingsExpandedHeight;
    private RStatusPill? _statusPill;
    private int _statusPillRight;
    private RChromeButton? _chromeMinimize;
    private int _dragBottom;

    public MainWindow(AppServices services)
    {
        _services = services;

        Text = "GKeyboard";
        BackColor = Theme.Background;
        ForeColor = Theme.Fore;
        // borderless: the window is never closed, it hides to the tray via the custom header
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = false;
        MinimizeBox = false;
        // the real size is only known after the restored settings built the UI, so place it by hand
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = true;
        KeyPreview = true;
        DoubleBuffered = true;
        Padding = new Padding(1);

        try
        {
            // icon.ico ships next to the exe for portable builds; fall back to the embedded exe icon
            string iconPath = Path.Combine(AppContext.BaseDirectory, "icon.ico");
            Icon = File.Exists(iconPath)
                ? new Icon(iconPath)
                : Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
        }
        catch { Icon = SystemIcons.Application; }

        Controls.Add(_content);
        _content.MouseDown += OnHeaderMouseDown;
        _ = Handle; // hidden form still needs a handle so background threads can marshal into the UI
        Load += (_, _) => OnWindowLoad();
        FormClosing += OnFormClosing;
        Resize += (_, _) => { if (WindowState == FormWindowState.Minimized) HideToTray(); };

        _profileTimer.Tick += (_, _) => PollProfile();
    }

    public event Action? QuitRequested;
    public event Action<string>? StatusChanged;

    public KeyboardController? Controller => _controller;

    private void OnWindowLoad()
    {
        ApplyWindowChrome();
        if (_controller is null) ShowWaiting();
        else { BuildUi(); LoadFromController(); }
    }

    private void ApplyWindowChrome()
    {
        try
        {
            int dark = 1;
            DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
            int round = 2; // DWMWCP_ROUND on Windows 11
            DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));
        }
        catch { }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Theme.Border);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    /// <summary>
    /// Borderless window: dragging starts from the custom header. Mouse messages arrive on the
    /// content panel (labels and the status pill are display-only), so the header area is checked
    /// there; the minimize button handles its own clicks.
    /// </summary>
    private void OnHeaderMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || _dragBottom <= 0) return;
        if (sender == _content && e.Y >= _dragBottom) return;
        StartWindowMove();
    }

    private void StartWindowMove()
    {
        ReleaseCapture();
        _ = SendMessage(Handle, 0xA1 /* WM_NCLBUTTONDOWN */, 2 /* HTCAPTION */, 0);
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint SendMessage(nint hwnd, int msg, nint wParam, nint lParam);

    /// <summary>
    /// The form is created small and only grows to its real size once the restored settings built
    /// the UI, so a CenterScreen start would leave the lower half below the monitor. Keep the whole
    /// window inside the working area of its screen (also after a resolution or monitor change).
    /// </summary>
    private void FitWindowToScreen()
    {
        var screen = Screen.FromRectangle(Bounds);
        var work = screen.WorkingArea;

        // non-client (title bar + borders) does not scale with the client area
        var chrome = new Size(Size.Width - ClientSize.Width, Size.Height - ClientSize.Height);
        int maxClientWidth = Math.Max(1, work.Width - chrome.Width);
        int maxClientHeight = Math.Max(1, work.Height - chrome.Height);

        if (ClientSize.Width > maxClientWidth || ClientSize.Height > maxClientHeight)
        {
            ClientSize = new Size(
                Math.Min(ClientSize.Width, maxClientWidth),
                Math.Min(ClientSize.Height, maxClientHeight));
        }

        var bounds = new Rectangle(Location, Size);
        if (!_windowPlaced || !work.Contains(bounds))
        {
            Location = new Point(
                work.Left + Math.Max(0, (work.Width - Size.Width) / 2),
                work.Top + Math.Max(0, (work.Height - Size.Height) / 2));
        }

        _windowPlaced = true;
        _services.Log.Write($"Window fitted: work={work.Width}x{work.Height} bounds={Bounds}");
    }

    public void ShowKeyboardWindow()
    {
        _services.Log.Write("ShowKeyboardWindow");
        if (!Visible) Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        BringToFront();

        // the window may have been cleared while hidden after a disconnect
        if (_controller is not null && _ui is null)
        {
            BuildUi();
            LoadFromController();
        }
        else if (_controller is null && _ui is null)
        {
            ShowWaiting();
        }

        // a resolution or monitor change while hidden can leave the old position off-screen
        FitWindowToScreen();

        _services.Log.Write($"Shown: visible={Visible} state={WindowState}");

        if (_controller is not null)
        {
            _profileTimer.Start();
            PollProfile();
        }
    }

    public void HideToTray()
    {
        _profileTimer.Stop();
        Hide();
    }

    public void AttachController(KeyboardController? controller)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => AttachController(controller));
            return;
        }

        if (_controller is not null)
        {
            _controller.BatteryUpdated -= OnKeyboardBatteryUpdated;
            _controller.ProfileChanged -= OnKeyboardProfileChanged;
            _controller.ReadyChanged -= OnKeyboardReadyChanged;
        }

        _controller = controller;

        if (controller is null)
        {
            if (Visible || _ui is not null) ShowWaiting();
            return;
        }

        controller.BatteryUpdated += OnKeyboardBatteryUpdated;
        controller.ProfileChanged += OnKeyboardProfileChanged;
        controller.ReadyChanged += OnKeyboardReadyChanged;

        UpdateTitle();
        _services.Hotkeys.Refresh(controller);
        StatusChanged?.Invoke(BuildTrayText());

        // build at first show so DeviceDpi (and therefore every scaled coordinate) is real
        if (!Visible && _ui is null) return;

        BuildUi();
        LoadFromController();
        if (Visible) _profileTimer.Start();
    }

    private void ClearContent()
    {
        _bindingsCard = null;
        _statusPill = null;
        _chromeMinimize = null;
        foreach (Control control in _content.Controls.Cast<Control>().ToArray())
        {
            _content.Controls.Remove(control);
            control.Dispose();
        }
    }

    /// <summary>
    /// Custom title strip of the borderless window: app name on the left, the single minimize
    /// button on the right (the window hides to the tray instead of closing).
    /// </summary>
    private int BuildChrome(int width, int leftPad)
    {
        int chromeHeight = Theme.S(this, 34);

        var appLabel = new Label
        {
            Text = "GKeyboard",
            ForeColor = Theme.Muted,
            BackColor = Theme.Background,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = Theme.UiFont(this, 11.5f, FontStyle.Bold),
        };
        appLabel.SetBounds(leftPad, Theme.S(this, 2), Theme.S(this, 220), chromeHeight - Theme.S(this, 2));
        appLabel.MouseDown += OnHeaderMouseDown;
        _content.Controls.Add(appLabel);

        int buttonWidth = Theme.S(this, 34);
        int buttonHeight = Theme.S(this, 26);
        _chromeMinimize = new RChromeButton(ChromeGlyph.Minimize);
        _chromeMinimize.SetBounds(width - Theme.S(this, 6) - buttonWidth, Theme.S(this, 4), buttonWidth, buttonHeight);
        _chromeMinimize.Click += (_, _) => HideToTray();
        _content.Controls.Add(_chromeMinimize);

        return chromeHeight;
    }

    /// <summary>Width that fits the longest connection label without truncation.</summary>
    private int StatusPillWidth()
    {
        var font = Theme.UiFont(this, 11.5f);
        int text = new[] { "Connected", "Connecting…", "Not connected", "Standby" }
            .Max(label => TextRenderer.MeasureText(label, font, new Size(int.MaxValue, Theme.S(this, 26)),
                TextFormatFlags.SingleLine).Width);
        return Theme.S(this, 11) + Theme.S(this, 8) + Theme.S(this, 8) + text + Theme.S(this, 11) + Theme.S(this, 4);
    }

    private RStatusPill AddStatusPill(Control parent, int right, int y)
    {
        var pill = new RStatusPill { Font = Theme.UiFont(this, 11.5f), Height = Theme.S(this, 26) };
        pill.SetState(ConnectionState.Connecting, "Connecting…");
        int width = pill.PreferredWidth();
        pill.SetBounds(Math.Max(0, right - width), y, width, Theme.S(this, 26));
        parent.Controls.Add(pill);
        _statusPillRight = right;
        return pill;
    }

    /// <summary>Right-anchored status pill: the right edge stays on the column edge while the width follows the label.</summary>
    private void SetHeaderStatus(ConnectionState state, string text)
    {
        if (_statusPill is null) return;
        _statusPill.SetState(state, text);
        int width = _statusPill.PreferredWidth();
        _statusPill.SetBounds(Math.Max(0, _statusPillRight - width), _statusPill.Top, width, _statusPill.Height);
    }

    /// <summary>
    /// Called by the watcher when a poll found no supported keyboard at all: nothing to connect to,
    /// as opposed to the initial scan shown as "Connecting…".
    /// </summary>
    public void SetWaitingOffline()
    {
        if (InvokeRequired)
        {
            PostToUi(SetWaitingOffline);
            return;
        }

        if (_ui is not null) return;
        SetHeaderStatus(ConnectionState.Offline, "Not connected");
    }

    private void ShowWaiting()
    {
        _loading = true;
        _content.SuspendLayout();
        ClearContent();
        _ui = null;
        _content.ResumeLayout();

        int w = Theme.S(this, 560);
        int h = Theme.S(this, 168);
        int pad = Theme.S(this, 24);

        int chromeHeight = BuildChrome(w, pad);
        int top = chromeHeight + Theme.S(this, 10);
        _dragBottom = top;

        int cardWidth = w - pad * 2;
        var card = new RCard("No keyboard connected", CardIcon.Keyboard);
        card.SetBounds(pad, top, cardWidth, h);

        _statusPill = AddStatusPill(card, cardWidth - Theme.S(this, 16), Theme.S(this, 8));

        var hint = new Label
        {
            Text = "Connect a supported keyboard to continue.",
            ForeColor = Theme.Fore,
            BackColor = Theme.Panel,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = Theme.UiFont(this, 13f),
        };
        hint.SetBounds(pad, Theme.S(this, 52), cardWidth - pad * 2, Theme.S(this, 26));

        var models = new Label
        {
            Text = "ROG Strix Scope II / Scope II RX / Scope II 96",
            ForeColor = Theme.Muted,
            BackColor = Theme.Panel,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = Theme.UiFont(this, 11.5f),
        };
        models.SetBounds(pad, Theme.S(this, 82), cardWidth - pad * 2, Theme.S(this, 22));

        var transport = new Label
        {
            Text = "USB or the OMNI receiver",
            ForeColor = Theme.Muted,
            BackColor = Theme.Panel,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = Theme.UiFont(this, 11.5f),
        };
        transport.SetBounds(pad, Theme.S(this, 104), cardWidth - pad * 2, Theme.S(this, 22));

        card.Controls.Add(hint);
        card.Controls.Add(models);
        card.Controls.Add(transport);
        _content.Controls.Add(card);

        int height = top + h + pad;
        _builtContent = new Size(w, height);
        ClientSize = new Size(w + Padding.Horizontal, height + Padding.Vertical);
        _content.AutoScrollMinSize = _builtContent;
        FitWindowToScreen();

        Text = "GKeyboard";
        StatusChanged?.Invoke("Keyboard not connected");
        _loading = false;
    }

    // ---------- UI construction ----------

    private sealed record BindingItem(string Display, ushort Code, ushort[]? ComboKeys, int LaunchSlot)
    {
        public override string ToString() => Display;
    }

    private sealed class KeyboardProfileUi
    {
        public RComboBox Profile = null!;
        public RBadge Battery = null!;
        public RCard? Energy;
        public Label BrightnessValue = null!;
        public RSlider Brightness = null!;
        public RComboBox Mode = null!;
        public RComboBox Speed = null!;
        public RSwatch Color1 = null!, Color2 = null!, Color3 = null!;
        public Label LabelColor1 = null!, LabelColor2 = null!, LabelColor3 = null!;
        public Label ColorHint = null!;
        public Panel Palette = null!;
        public RSwatch Paint = null!;
        public RButton FillAll = null!;
        public RButton ResetKeyBindings = null!;
        public RComboBox Bindings = null!;
        public Label BindingLabel = null!;
        public Label LaunchLabel = null!;
        public TextBox LaunchPath = null!;
        public RButton LaunchBrowse = null!;
        public RComboBox PowerOff = null!;
        public RSlider LowBattery = null!;
        public Label LowBatteryValue = null!;
        public KeyGridPanel Grid = null!;
        public List<RSwatch> PaletteSwatches = new();
    }

    private void BuildUi()
    {
        var model = _controller!.Model;
        var ui = new KeyboardProfileUi();
        _ui = ui;

        _content.SuspendLayout();
        ClearContent();

        int pad = Theme.S(this, 16);
        int cardGap = Theme.S(this, 16);
        int cardPad = Theme.S(this, 16);
        int cardHeader = Theme.S(this, 42);
        int labelWidth = Theme.S(this, 118);
        int fieldX = cardPad + labelWidth + Theme.S(this, 10);
        int rowHeight = Theme.S(this, 32);
        int rowStep = rowHeight + Theme.S(this, 8);
        int leftWidth = Theme.S(this, 380);
        int comboWidth = Theme.S(this, 200);

        // the key grid decides the width of the keys card and of the window
        ui.Grid = new KeyGridPanel { Font = Theme.UiFont(this, 12f) };
        ui.Grid.SetLayout(_controller.Layout, _controller.GetStatus().MultiLayout);
        Size gridSize = ui.Grid.Measure();
        int keysWidth = gridSize.Width + cardPad * 2;
        int rightX = pad + leftWidth + cardGap;
        int width = rightX + keysWidth + pad;

        int chromeHeight = BuildChrome(width, pad);
        int headerTop = chromeHeight + Theme.S(this, 8);
        int headerHeight = Theme.S(this, 30);
        int top = headerTop + headerHeight + Theme.S(this, 16);
        _dragBottom = top;

        // header: device name on the left, connection pill right-aligned to the left column edge
        int pillWidth = StatusPillWidth();
        int pillX = pad + leftWidth - pillWidth;
        int nameBudget = Math.Max(Theme.S(this, 40), pillX - pad - Theme.S(this, 4));

        // downscale the name only when a long model name would run into the pill
        float nameFontSize = 17f;
        var nameFont = Theme.UiFont(this, nameFontSize, FontStyle.Bold);
        int nameText = TextRenderer.MeasureText(model.DisplayName, nameFont,
            new Size(int.MaxValue, headerHeight), TextFormatFlags.SingleLine).Width;
        while (nameText > nameBudget && nameFontSize > 12.5f)
        {
            nameFontSize -= 0.5f;
            nameFont = Theme.UiFont(this, nameFontSize, FontStyle.Bold);
            nameText = TextRenderer.MeasureText(model.DisplayName, nameFont,
                new Size(int.MaxValue, headerHeight), TextFormatFlags.SingleLine).Width;
        }

        var deviceName = new Label
        {
            Text = model.DisplayName,
            ForeColor = Theme.Fore,
            BackColor = Theme.Background,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = nameFont,
        };
        deviceName.SetBounds(pad, headerTop, Math.Min(nameText + Theme.S(this, 2), nameBudget), headerHeight);
        deviceName.MouseDown += OnHeaderMouseDown;
        _content.Controls.Add(deviceName);

        _statusPill = AddStatusPill(_content, pillX + pillWidth, headerTop + Theme.S(this, 2));

        // ---------- lighting ----------
        int lightingHeight = cardHeader + rowStep * 5 + Theme.S(this, 12);
        var lighting = AddCard("Lighting", CardIcon.Lighting, pad, top, leftWidth, lightingHeight);

        int y = cardHeader;

        CardLabel(lighting, "Profile", cardPad, y, labelWidth);
        ui.Profile = new RComboBox { Font = Theme.UiFont(this, 12f), BackColor = Theme.Panel };
        CardAdd(lighting, ui.Profile, fieldX, y, comboWidth, rowHeight);
        ui.Profile.Items.Add("Default");
        for (int i = 1; i < model.ProfileCount; i++) ui.Profile.Items.Add("Profile " + i);
        ui.Profile.SelectedIndex = 0;
        ui.Profile.SelectedIndexChanged += Profile_Changed;
        y += rowStep;

        CardLabel(lighting, "Brightness", cardPad, y, labelWidth);
        ui.Brightness = new RSlider { Maximum = model.MaxBrightness, BackColor = Theme.Panel };
        CardAdd(lighting, ui.Brightness, fieldX, y + Theme.S(this, 4), Theme.S(this, 150), Theme.S(this, 24));
        ui.BrightnessValue = CardLabel(lighting, "100%", fieldX + Theme.S(this, 158), y, Theme.S(this, 52));
        ui.BrightnessValue.ForeColor = Theme.Accent;
        ui.BrightnessValue.TextAlign = ContentAlignment.MiddleRight;
        ui.BrightnessValue.Font = Theme.UiFont(this, 12.5f, FontStyle.Bold);
        ui.Brightness.ValueChanged += (_, _) => ui.BrightnessValue.Text = ui.Brightness.Value + "%";
        ui.Brightness.ValueCommitted += (_, _) => ApplyCurrentState(save: true);
        y += rowStep;

        CardLabel(lighting, "Lighting mode", cardPad, y, labelWidth);
        ui.Mode = new RComboBox { Font = Theme.UiFont(this, 12f), BackColor = Theme.Panel };
        foreach (var mode in LightingCapabilities.AllModes)
            ui.Mode.Items.Add(LightingCapabilities.ModeName(mode));
        CardAdd(lighting, ui.Mode, fieldX, y, comboWidth, rowHeight);
        ui.Mode.SelectedIndexChanged += Mode_Changed;
        y += rowStep;

        CardLabel(lighting, "Animation speed", cardPad, y, labelWidth);
        ui.Speed = new RComboBox { Font = Theme.UiFont(this, 12f), BackColor = Theme.Panel };
        ui.Speed.Items.AddRange(Enum.GetValues<AnimationSpeed>().Select(s => (object)LightingCapabilities.SpeedName(s)).ToArray());
        CardAdd(lighting, ui.Speed, fieldX, y, comboWidth, rowHeight);
        ui.Speed.SelectedIndexChanged += Speed_Changed;
        y += rowStep;

        int groupWidth = (leftWidth - cardPad * 2) / 3;
        int swatchWidth = Theme.S(this, 30);
        int swatchHeight = Theme.S(this, 22);

        ui.LabelColor1 = CardLabel(lighting, "Color 1", cardPad, y, groupWidth - Theme.S(this, 38), 11.5f);
        ui.Color1 = new RSwatch { SwatchColor = Color.Red, BackColor = Theme.Panel };
        CardAdd(lighting, ui.Color1, cardPad + groupWidth - swatchWidth - Theme.S(this, 4), y + Theme.S(this, 4), swatchWidth, swatchHeight);
        ui.Color1.Click += (_, _) => PickColor(ui, 1);

        ui.LabelColor2 = CardLabel(lighting, "Color 2", cardPad + groupWidth, y, groupWidth - Theme.S(this, 38), 11.5f);
        ui.Color2 = new RSwatch { SwatchColor = Color.Black, BackColor = Theme.Panel };
        CardAdd(lighting, ui.Color2, cardPad + groupWidth * 2 - swatchWidth - Theme.S(this, 4), y + Theme.S(this, 4), swatchWidth, swatchHeight);
        ui.Color2.Click += (_, _) => PickColor(ui, 2);

        ui.LabelColor3 = CardLabel(lighting, "Background", cardPad + groupWidth * 2, y, groupWidth - Theme.S(this, 38), 11.5f);
        ui.Color3 = new RSwatch { SwatchColor = Color.Black, BackColor = Theme.Panel };
        CardAdd(lighting, ui.Color3, cardPad + groupWidth * 3 - swatchWidth - Theme.S(this, 4), y + Theme.S(this, 4), swatchWidth, swatchHeight);
        ui.Color3.Click += (_, _) => PickColor(ui, 3);

        // shown for modes without colour pickers so the row never stays blank
        ui.ColorHint = CardLabel(lighting, "Colors are generated by the selected mode", cardPad, y, leftWidth - cardPad * 2);
        ui.ColorHint.ForeColor = Theme.Muted;
        ui.ColorHint.Visible = false;

        // ---------- energy ----------
        RCard? energy = null;
        if (model.HasBattery)
        {
            int energyHeight = cardHeader + rowStep * 2 + Theme.S(this, 12);
            energy = AddCard("Energy", CardIcon.Power, pad, top + lightingHeight + cardGap, leftWidth, energyHeight);

            // battery level lives in the energy block header, right-aligned and sized to its content
            ui.Energy = energy;
            ui.Battery = new RBadge { Text = "--%", Font = Theme.UiFont(this, 12f), BackColor = Theme.Panel, Framed = false };
            ui.Battery.SetBounds(0, Theme.S(this, 8), Theme.S(this, 80), Theme.S(this, 26));
            energy.Controls.Add(ui.Battery);
            UpdateBatteryBadge(-1, charging: false);

            int ey = cardHeader;
            CardLabel(energy, "Auto power off", cardPad, ey, labelWidth);
            ui.PowerOff = new RComboBox { Font = Theme.UiFont(this, 12f), BackColor = Theme.Panel };
            ui.PowerOff.Items.AddRange(new object[]
            {
                "1 minute", "2 minutes", "3 minutes", "5 minutes", "10 minutes", "Never",
            });
            CardAdd(energy, ui.PowerOff, fieldX, ey, comboWidth, rowHeight);
            ui.PowerOff.SelectedIndexChanged += PowerOff_Changed;
            ey += rowStep;

            CardLabel(energy, "Low battery alert", cardPad, ey, labelWidth);
            ui.LowBattery = new RSlider { Maximum = model.LowBatteryWarningMax, Step = model.LowBatteryWarningStep, BackColor = Theme.Panel };
            CardAdd(energy, ui.LowBattery, fieldX, ey + Theme.S(this, 4), Theme.S(this, 150), Theme.S(this, 24));
            ui.LowBatteryValue = CardLabel(energy, "0%", fieldX + Theme.S(this, 158), ey, Theme.S(this, 52));
            ui.LowBatteryValue.ForeColor = Theme.Accent;
            ui.LowBatteryValue.TextAlign = ContentAlignment.MiddleRight;
            ui.LowBatteryValue.Font = Theme.UiFont(this, 12.5f, FontStyle.Bold);
            ui.LowBattery.ValueChanged += (_, _) =>
                ui.LowBatteryValue.Text = ui.LowBattery.Value == 0 ? "Never" : ui.LowBattery.Value + "%";
            ui.LowBattery.ValueCommitted += (_, _) => ApplyLowBattery();
        }

        // ---------- keys ----------
        int swatchSize = Theme.S(this, 24);
        int paletteWidth = Theme.PaletteHex.Length * (swatchSize + Theme.S(this, 5)) - Theme.S(this, 5);
        int brushLabel = Theme.S(this, 48);
        int fillAllWidth = Theme.S(this, 96);
        int paletteRowWidth = brushLabel + Theme.S(this, 40) + paletteWidth + Theme.S(this, 16) + fillAllWidth;
        int paletteStartX = cardPad + Math.Max(0, (keysWidth - cardPad * 2 - paletteRowWidth) / 2);

        int keysHeight = cardHeader + Theme.S(this, 36) + gridSize.Height + Theme.S(this, 12);
        var keys = AddCard("Keys", CardIcon.Keyboard, rightX, top, keysWidth, keysHeight);

        int ky = cardHeader;
        CardLabel(keys, "Brush", paletteStartX, ky + Theme.S(this, 2), brushLabel);
        ui.Paint = new RSwatch { SwatchColor = Color.Red, BackColor = Theme.Panel };
        CardAdd(keys, ui.Paint, paletteStartX + brushLabel, ky + Theme.S(this, 2), Theme.S(this, 32), Theme.S(this, 28));
        ui.Paint.Click += (_, _) => PickPaintColor(ui);

        ui.Palette = new Panel { BackColor = Theme.Panel };
        CardAdd(keys, ui.Palette, paletteStartX + brushLabel + Theme.S(this, 40), ky + Theme.S(this, 2), paletteWidth, Theme.S(this, 28));
        for (int i = 0; i < Theme.PaletteHex.Length; i++)
        {
            var color = Rgb.Parse(Theme.PaletteHex[i]);
            var swatch = new RSwatch { SwatchColor = Color.FromArgb(color.ToArgb()) };
            swatch.SetBounds(i * (swatchSize + Theme.S(this, 5)), Theme.S(this, 2), swatchSize, swatchSize);
            swatch.Click += (_, _) =>
            {
                foreach (var s in ui.PaletteSwatches) s.Selected = false;
                swatch.Selected = true;
                ui.Paint.SwatchColor = swatch.SwatchColor;
                ui.Grid.SetPaintColor(Rgb.FromArgb(swatch.SwatchColor.ToArgb()));
            };
            ui.Palette.Controls.Add(swatch);
            ui.PaletteSwatches.Add(swatch);
        }

        ui.FillAll = new RButton
        {
            Text = "Fill all",
            Kind = RButton.ButtonKind.Primary,
            Font = Theme.UiFont(this, 12f),
            BackColor = Theme.Panel,
        };
        CardAdd(keys, ui.FillAll,
            paletteStartX + brushLabel + Theme.S(this, 40) + paletteWidth + Theme.S(this, 16),
            ky + Theme.S(this, 2), fillAllWidth, Theme.S(this, 28));
        ui.FillAll.Click += (_, _) => FillAll();

        CardAdd(keys, ui.Grid, cardPad, cardHeader + Theme.S(this, 36), gridSize.Width, gridSize.Height);
        ui.Grid.KeySelected += Key_Selected;
        ui.Grid.KeyPainted += Key_Painted;

        // ---------- key bindings ----------
        _bindingsExpandedHeight = cardHeader + Theme.S(this, 28) + rowStep * 2 + Theme.S(this, 12);
        _bindingsCompactHeight = _bindingsExpandedHeight - rowStep;
        var bindings = AddCard("Key bindings", CardIcon.Bindings, rightX, top + keysHeight + cardGap, keysWidth, _bindingsCompactHeight);
        _bindingsCard = bindings;

        int by = cardHeader;
        ui.BindingLabel = CardLabel(bindings, "Select a key on the layout", cardPad, by, keysWidth - cardPad * 2, 11.5f);
        ui.BindingLabel.Height = Theme.S(this, 24);
        ui.BindingLabel.ForeColor = Theme.Muted;
        by += Theme.S(this, 28);

        CardLabel(bindings, "Action", cardPad, by, labelWidth);
        ui.Bindings = new RComboBox { Font = Theme.UiFont(this, 12f), BackColor = Theme.Panel };
        CardAdd(bindings, ui.Bindings, fieldX, by, Theme.S(this, 300), rowHeight);
        ui.Bindings.SelectedIndexChanged += Binding_Changed;
        ui.Bindings.Enabled = false; // until a bindable key is selected

        ui.ResetKeyBindings = new RButton
        {
            Text = "Reset",
            Font = Theme.UiFont(this, 12f),
            BackColor = Theme.Panel,
        };
        CardAdd(bindings, ui.ResetKeyBindings, fieldX + Theme.S(this, 310), by, Theme.S(this, 84), rowHeight);
        ui.ResetKeyBindings.Click += (_, _) => ResetKeyBindings();
        by += rowStep;

        ui.LaunchLabel = CardLabel(bindings, "Launch app", cardPad, by, labelWidth);
        ui.LaunchLabel.Visible = false;
        ui.LaunchPath = new TextBox
        {
            Visible = false,
            BackColor = Theme.Input,
            ForeColor = Theme.Fore,
            BorderStyle = BorderStyle.FixedSingle,
            Font = Theme.UiFont(this, 12f),
        };
        CardAdd(bindings, ui.LaunchPath, fieldX, by, Theme.S(this, 300), rowHeight);
        ui.LaunchPath.Leave += (_, _) => StoreLaunchPath();

        ui.LaunchBrowse = new RButton
        {
            Text = "Browse",
            Visible = false,
            Font = Theme.UiFont(this, 12f),
            BackColor = Theme.Panel,
        };
        CardAdd(bindings, ui.LaunchBrowse, fieldX + Theme.S(this, 310), by, Theme.S(this, 84), rowHeight);
        ui.LaunchBrowse.Click += (_, _) => BrowseLaunchPath();

        int leftHeight = lightingHeight + (energy is null ? 0 : cardGap + energy.Height);
        int rightHeight = keysHeight + cardGap + _bindingsExpandedHeight;
        int height = top + Math.Max(leftHeight, rightHeight) + pad;

        _builtContent = new Size(width, height);
        _content.ResumeLayout();

        ClientSize = new Size(width + Padding.Horizontal, height + Padding.Vertical);
        _content.AutoScrollMinSize = _builtContent;
        FitWindowToScreen();

        _services.Log.Write(
            $"UI built: dpi={DeviceDpi} grid={ui.Grid.Width}x{ui.Grid.Height} content={width}x{height} client={ClientSize.Width}x{ClientSize.Height}");

        ui.Grid.BringToFront();
        UpdateModeVisibility();
    }

    private RCard AddCard(string title, CardIcon icon, int x, int y, int width, int height)
    {
        var card = new RCard(title, icon);
        card.SetBounds(x, y, width, height);
        _content.Controls.Add(card);
        return card;
    }

    private Label CardLabel(RCard card, string text, int x, int y, int width, float px = 12f)
    {
        var label = new Label
        {
            Text = text,
            ForeColor = Theme.Muted,
            BackColor = Theme.Panel,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = Theme.UiFont(this, px),
        };
        label.SetBounds(x, y, Math.Max(1, width), Theme.S(this, 32));
        card.Controls.Add(label);
        return label;
    }

    private static void CardAdd(RCard card, Control control, int x, int y, int width, int height)
    {
        control.SetBounds(x, y, width, height);
        card.Controls.Add(control);
    }

    // ---------- Loading ----------

    private void LoadFromController()
    {
        if (_controller is null || _ui is null) return;

        _loading = true;
        try
        {
            var status = _controller.GetStatus();
            var lighting = _controller.GetLighting();
            var ui = _ui;

            ui.Profile.SelectedIndex = Math.Clamp(status.Profile, 0, ui.Profile.Items.Count - 1);

            ui.Mode.SelectedIndex = Math.Clamp(Array.IndexOf(LightingCapabilities.AllModes, lighting.Mode), 0,
                ui.Mode.Items.Count - 1);
            ui.Speed.SelectedIndex = Math.Clamp((int)lighting.Speed, 0, ui.Speed.Items.Count - 1);
            ui.Brightness.Value = Math.Clamp(lighting.Brightness, ui.Brightness.Minimum, ui.Brightness.Maximum);
            ui.BrightnessValue.Text = ui.Brightness.Value + "%";
            ui.Color1.SwatchColor = Color.FromArgb(lighting.Color1.ToArgb());
            ui.Color2.SwatchColor = Color.FromArgb(lighting.Color2.ToArgb());
            ui.Color3.SwatchColor = Color.FromArgb(lighting.Color3.ToArgb());
            ui.Paint.SwatchColor = Color.FromArgb(lighting.Color1.ToArgb());
            ui.Grid.SetPaintColor(lighting.Color1);

            var colors = _controller.GetKeyColors().ToArray();
            _keyColors = colors;
            ui.Grid.SetLayout(_controller.Layout, status.MultiLayout);
            ui.Grid.SetColors(colors);
            ui.Grid.SetPreview(lighting.Mode, lighting.Color1, lighting.Color2, lighting.Color3, lighting.Speed);
            ui.Grid.SetDirectMode(lighting.Mode == LightingMode.Direct, lighting.Mode == LightingMode.Direct);

            _content.AutoScrollMinSize = _builtContent;

            if (_controller.Model.HasBattery)
            {
                var energy = _controller.Settings.GetEnergy(_controller.Model.Id);
                // while the keyboard is still asleep the device value is unknown: show the stored one
                var powerOff = _controller.PowerOffKnown ? status.PowerOff : (PowerOffSetting)energy.PowerOff;
                ui.PowerOff.SelectedIndex = PowerOffIndex(powerOff);
                ui.LowBattery.Value = Math.Clamp(energy.LowBatteryWarning, 0, ui.LowBattery.Maximum);
                ui.LowBatteryValue.Text = ui.LowBattery.Value == 0 ? "Never" : ui.LowBattery.Value + "%";
                UpdateBatteryBadge(status.BatteryPercent, status.Charging);
            }

            BuildBindings();
            ShowLaunchRow(false);
            RefreshGridBindings();
            UpdateModeVisibility();
            UpdateStatusLine();
        }
        finally
        {
            _loading = false;
        }
    }

    private static int PowerOffIndex(PowerOffSetting setting) => setting switch
    {
        PowerOffSetting.Minutes1 => 0,
        PowerOffSetting.Minutes2 => 1,
        PowerOffSetting.Minutes3 => 2,
        PowerOffSetting.Minutes5 => 3,
        PowerOffSetting.Minutes10 => 4,
        _ => 5,
    };

    private static PowerOffSetting PowerOffFromIndex(int index) => index switch
    {
        0 => PowerOffSetting.Minutes1,
        1 => PowerOffSetting.Minutes2,
        2 => PowerOffSetting.Minutes3,
        3 => PowerOffSetting.Minutes5,
        4 => PowerOffSetting.Minutes10,
        _ => PowerOffSetting.Never,
    };

    // ---------- UI state -> device ----------

    private LightingMode SelectedMode()
    {
        if (_ui is null) return LightingMode.Static;
        int index = _ui.Mode.SelectedIndex;
        return index >= 0 && index < LightingCapabilities.AllModes.Length
            ? LightingCapabilities.AllModes[index]
            : LightingMode.Static;
    }

    private LightingState CurrentState()
    {
        var ui = _ui!;
        var colors = ui.Grid.VisualKeys
            .SelectMany(k => k.LedIndices)
            .Select(i => i < _keyColors.Length ? _keyColors[i] : Rgb.Black)
            .ToArray();

        return new LightingState(
            SelectedMode(),
            Rgb.FromArgb(ui.Color1.SwatchColor.ToArgb()),
            Rgb.FromArgb(ui.Color2.SwatchColor.ToArgb()),
            Rgb.FromArgb(ui.Color3.SwatchColor.ToArgb()),
            (AnimationSpeed)Math.Max(0, ui.Speed.SelectedIndex),
            ui.Brightness.Value,
            colors);
    }

    private Rgb[] _keyColors = Array.Empty<Rgb>();

    private void ApplyCurrentState(bool save)
    {
        if (_controller is null || _ui is null || _loading) return;

        var controller = _controller;
        var state = CurrentState();
        _keyColors = state.KeyColors.ToArray();
        controller.StoreLighting(state);

        RunDevice(() => state.Mode == LightingMode.Direct
            ? controller.SetLedColors(state.KeyColors) && controller.SaveLighting()
            : controller.ApplyLighting(state, save));
    }

    private void FillAll()
    {
        if (_controller is null || _ui is null) return;

        var controller = _controller;
        var paint = Rgb.FromArgb(_ui.Paint.SwatchColor.ToArgb());
        _keyColors = _keyColors.Select(_ => paint).ToArray();
        _ui.Grid.SetColors(_keyColors);
        controller.Settings.StoreKeyColors(controller.Model.Id, controller.GetStatus().Profile, _keyColors);

        RunDevice(() => controller.SetLedColors(_keyColors));
    }

    private void Key_Painted(VisualKey key, Rgb color)
    {
        if (_controller is null || _ui is null) return;

        var controller = _controller;
        foreach (int led in key.LedIndices)
            if (led < _keyColors.Length) _keyColors[led] = color;

        _ui.Grid.SetColors(_keyColors);
        var profile = controller.GetStatus().Profile;
        controller.Settings.StoreKeyColors(controller.Model.Id, profile, _keyColors);

        RunDevice(() => controller.SetLedColors(_keyColors));
    }

    private void PickColor(KeyboardProfileUi ui, int index)
    {
        var current = index switch
        {
            1 => Rgb.FromArgb(ui.Color1.SwatchColor.ToArgb()),
            2 => Rgb.FromArgb(ui.Color2.SwatchColor.ToArgb()),
            _ => Rgb.FromArgb(ui.Color3.SwatchColor.ToArgb()),
        };

        using var dialog = new ColorPickerForm(current);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        var color = dialog.SelectedColor;
        if (index == 1) ui.Color1.SwatchColor = Color.FromArgb(color.ToArgb());
        else if (index == 2) ui.Color2.SwatchColor = Color.FromArgb(color.ToArgb());
        else ui.Color3.SwatchColor = Color.FromArgb(color.ToArgb());

        ApplyCurrentState(save: true);
    }

    private void PickPaintColor(KeyboardProfileUi ui)
    {
        using var dialog = new ColorPickerForm(Rgb.FromArgb(ui.Paint.SwatchColor.ToArgb()));
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        ui.Paint.SwatchColor = Color.FromArgb(dialog.SelectedColor.ToArgb());
        ui.Grid.SetPaintColor(dialog.SelectedColor);
    }

    /// <summary>Applies the alert alone, so a stale power-off value can never overwrite the device timer.</summary>
    private void ApplyLowBattery()
    {
        if (_controller is null || _ui is null || _loading) return;

        var controller = _controller;
        int low = _ui.LowBattery.Value;
        RunDevice(() => controller.SetLowBatteryWarning(low));
    }

    private void ApplyPowerOff()
    {
        if (_controller is null || _ui is null || _loading) return;

        var controller = _controller;
        var powerOff = PowerOffFromIndex(_ui.PowerOff.SelectedIndex);
        RunDevice(() => controller.SetPowerOff(powerOff));
    }

    private void UpdateModeVisibility()
    {
        if (_ui is null) return;

        var mode = SelectedMode();
        _ui.LabelColor1.Visible = _ui.Color1.Visible = LightingCapabilities.SupportsColorSetting(mode);
        _ui.LabelColor2.Visible = _ui.Color2.Visible = LightingCapabilities.SupportsColor2Setting(mode);
        _ui.LabelColor3.Visible = _ui.Color3.Visible = LightingCapabilities.SupportsColor3Setting(mode);
        _ui.ColorHint.Visible = !_ui.Color1.Visible && !_ui.Color2.Visible && !_ui.Color3.Visible;
        _ui.ColorHint.Text = mode == LightingMode.Direct
            ? "Per-key colors: paint keys on the layout below"
            : "Colors are generated by the selected lighting mode";
        _ui.Speed.Enabled = LightingCapabilities.SupportsAnimationSpeed(mode);

        // the custom palette row stays in place to keep the layout stable, but only does
        // something for the per-key Direct mode
        bool direct = mode == LightingMode.Direct;
        _ui.Paint.Enabled = direct;
        _ui.Palette.Enabled = direct;
        _ui.FillAll.Enabled = direct;
        _ui.Grid.SetDirectMode(direct, direct);
        _ui.Grid.SetPaintColor(Rgb.FromArgb(_ui.Paint.SwatchColor.ToArgb()));
        _ui.Grid.SetPreview(mode,
            Rgb.FromArgb(_ui.Color1.SwatchColor.ToArgb()),
            Rgb.FromArgb(_ui.Color2.SwatchColor.ToArgb()),
            Rgb.FromArgb(_ui.Color3.SwatchColor.ToArgb()),
            (AnimationSpeed)Math.Max(0, _ui.Speed.SelectedIndex));
    }

    // ---------- event handlers ----------

    private void Mode_Changed(object? sender, EventArgs e)
    {
        if (_loading) return;
        UpdateModeVisibility();
        ApplyCurrentState(save: true);
    }

    private void Speed_Changed(object? sender, EventArgs e)
    {
        if (_loading) return;
        UpdateModeVisibility();
        ApplyCurrentState(save: true);
    }

    private void Profile_Changed(object? sender, EventArgs e)
    {
        if (_loading || _controller is null || _ui is null) return;
        if (_ui.Profile.SelectedIndex < 0) return;
        if (_ui.Profile.SelectedIndex == _controller.GetStatus().Profile) return;

        var controller = _controller;
        int target = _ui.Profile.SelectedIndex;
        controller.StoreLighting(CurrentState());

        Task.Run(() =>
        {
            try
            {
                // persist pending edits while the old profile is still active on the device
                controller.SetProfile(target);
                if (controller.GetLighting().IsDirect) controller.ApplyStoredLighting();
                controller.ReadBattery();
            }
            catch (Exception ex) { _services.Log.Write("Profile switch failed: " + ex.Message); }

            PostToUi(() =>
            {
                _loading = true;
                LoadFromController();
                _loading = false;
                _services.Hotkeys.Refresh(controller);
            });
        });
    }

    private void PowerOff_Changed(object? sender, EventArgs e)
    {
        if (_loading) return;
        ApplyPowerOff();
    }

    // ---------- bindings ----------

    private void BuildBindings()
    {
        if (_ui is null) return;

        var ui = _ui;
        ui.Bindings.Items.Clear();
        ui.Bindings.SelectedIndex = -1;

        foreach (var (name, code) in KeyCatalog.Keys)
            ui.Bindings.Items.Add(new BindingItem("Keyboard · " + KeyCatalog.ShortLabel(name), code, null, -1));
        foreach (var (name, code) in KeyCatalog.MultimediaTargets)
            ui.Bindings.Items.Add(new BindingItem("Multimedia · " + name, code, null, -1));
        foreach (var (name, code) in KeyCatalog.MouseTargets)
            ui.Bindings.Items.Add(new BindingItem("Mouse · " + name, code, null, -1));
        foreach (var combo in KeyCatalog.Combos)
            ui.Bindings.Items.Add(new BindingItem("Combo · " + combo.Name, combo.Code, combo.Keys, -1));
        for (int slot = 0; slot < KeyCatalog.LaunchSlots; slot++)
            ui.Bindings.Items.Add(new BindingItem("Launch · App " + (slot + 1), (ushort)(KeyCatalog.LaunchCode + slot), null, slot));
    }

    private void RefreshGridBindings()
    {
        if (_ui is null || _controller is null) return;
        var bindings = _controller.GetBindings();
        _ui.Grid.SetRemapped(bindings.Keys.Where(c => bindings[c] != c));
    }

    private void Key_Selected(VisualKey key)
    {
        if (_ui is null || _controller is null) return;

        _ui.BindingLabel.Text = "Binding: " + key.Legend;
        _ui.BindingLabel.ForeColor = Theme.Fore;
        _ui.Bindings.Enabled = key.IsBindable;
        _ui.Bindings.SelectedIndex = -1;
        ShowLaunchRow(false);

        if (!key.IsBindable) return;

        ushort current = _controller.GetKeyBinding(key.WireCode);
        if (current == 0) current = key.WireCode;

        _loading = true;
        for (int i = 0; i < _ui.Bindings.Items.Count; i++)
            if (_ui.Bindings.Items[i] is BindingItem item && item.Code == current)
            {
                _ui.Bindings.SelectedIndex = i;
                break;
            }
        _loading = false;

        UpdateLaunchRow(current);
    }

    private void UpdateLaunchRow(ushort code)
    {
        if (_ui is null || _controller is null) return;

        int slot = code - KeyCatalog.LaunchCode;
        bool launch = slot >= 0 && slot < KeyCatalog.LaunchSlots;
        ShowLaunchRow(launch);
        if (!launch) return;

        _ui.LaunchPath.Tag = slot;
        _ui.LaunchPath.Text = _controller.GetLaunchCommand(slot);
    }

    private void ShowLaunchRow(bool launch)
    {
        if (_ui is null) return;

        _ui.LaunchLabel.Visible = _ui.LaunchPath.Visible = _ui.LaunchBrowse.Visible = launch;
        if (_bindingsCard is not null)
            _bindingsCard.Height = launch ? _bindingsExpandedHeight : _bindingsCompactHeight;
    }

    private void Binding_Changed(object? sender, EventArgs e)
    {
        if (_loading || _ui is null || _controller is null) return;
        if (_ui.Bindings.SelectedItem is not BindingItem item) return;
        if (_ui.Grid.SelectedKey is not { } key || !key.IsBindable) return;

        var controller = _controller;
        UpdateLaunchRow(item.Code);
        ushort source = key.WireCode;

        RunDevice(() =>
        {
            bool ok = item.ComboKeys is not null
                ? controller.SetKeyCombo(source, item.Code, item.ComboKeys)
                : controller.SetKeyBinding(source, item.Code);
            if (ok) controller.SaveLighting();
            return ok;
        });

        BeginInvoke(RefreshGridBindings);
    }

    private void StoreLaunchPath()
    {
        if (_ui is null || _controller is null) return;
        if (_ui.LaunchPath.Tag is not int slot) return;

        _controller.SetLaunchCommand(slot, _ui.LaunchPath.Text);
        _services.Hotkeys.Refresh(_controller);
    }

    private void BrowseLaunchPath()
    {
        if (_ui is null) return;
        using var dialog = new OpenFileDialog { Filter = "Programs|*.exe|All files|*.*", CheckFileExists = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        _ui.LaunchPath.Text = dialog.FileName;
        StoreLaunchPath();
    }

    private void ResetKeyBindings()
    {
        if (_controller is null) return;
        var controller = _controller;

        RunDevice(() => controller.ResetAllBindings());
        BeginInvoke(() =>
        {
            RefreshGridBindings();
            if (_ui is not null) _ui.Bindings.SelectedIndex = -1;
        });
    }

    // ---------- polling / events ----------

    private void PollProfile()
    {
        if (_controller is null) return;
        var controller = _controller;

        // battery/standby polling belongs to the watcher (it runs hidden too); here only the
        // hardware profile switch is interesting
        RunDevice(() => controller.ReadProfile());
    }

    private void OnKeyboardBatteryUpdated(object? sender, EventArgs e)
    {
        PostToUi(() =>
        {
            UpdateStatusLine();

            // the keyboard reports its own sleep timer, keep the field in sync after a wake
            if (_loading || _ui is null || _controller is null || !_controller.Model.HasBattery) return;

            _loading = true;
            _ui.PowerOff.SelectedIndex = PowerOffIndex(_controller.GetStatus().PowerOff);
            _loading = false;
        });
    }

    private void OnKeyboardProfileChanged(object? sender, EventArgs e)
    {
        PostToUi(() =>
        {
            if (_loading || _ui is null || _controller is null) return;
            _ui.Profile.SelectedIndex = Math.Clamp(_controller.GetStatus().Profile, 0, _ui.Profile.Items.Count - 1);
        });
    }

    private void OnKeyboardReadyChanged(object? sender, EventArgs e) => PostToUi(UpdateStatusLine);

    private void PostToUi(Action action)
    {
        if (IsDisposed || Disposing) return;
        try { BeginInvoke(action); } catch { }
    }

    private void UpdateStatusLine()
    {
        UpdateHeaderStatus();
        StatusChanged?.Invoke(BuildTrayText());
        UpdateTitle();
    }

    /// <summary>Drives the header connection pill and the battery badge inside the energy card.</summary>
    private void UpdateHeaderStatus()
    {
        if (_controller is null)
        {
            SetHeaderStatus(ConnectionState.Offline, "Not connected");
            return;
        }

        var status = _controller.GetStatus();
        if (status.Ready) SetHeaderStatus(ConnectionState.Connected, "Connected");
        else if (status.Standby) SetHeaderStatus(ConnectionState.Standby, "Standby");
        else SetHeaderStatus(ConnectionState.Connecting, "Connecting…");

        UpdateBatteryBadge(status.BatteryPercent, status.Charging);
    }

    /// <summary>Right-aligns the battery readout inside the Energy header and sizes it to its content.</summary>
    private void UpdateBatteryBadge(int percent, bool charging)
    {
        if (_ui?.Battery is null || _ui.Energy is null) return;

        var badge = _ui.Battery;
        badge.Text = percent >= 0 ? percent + "%" : "--%";
        badge.Level = percent;
        badge.Charging = charging;

        int width = Math.Max(Theme.S(this, 56), badge.PreferredWidth());
        badge.SetBounds(
            Math.Max(Theme.S(this, 4), _ui.Energy.Width - Theme.S(this, 16) - width),
            Theme.S(this, 8), width, Theme.S(this, 26));
    }

    private string BuildTrayText()
    {
        if (_controller is null) return "GKeyboard — no keyboard";
        var status = _controller.GetStatus();
        string battery = _controller.Model.HasBattery && status.BatteryPercent >= 0 ? $" {status.BatteryPercent}%" : "";
        return $"GKeyboard — {_controller.Model.DisplayName}{battery}";
    }

    private void UpdateTitle()
    {
        Text = _controller is null ? "GKeyboard" : "GKeyboard — " + _controller.Model.DisplayName;
    }

    private void RunDevice(Func<bool> action)
    {
        Task.Run(() =>
        {
            try { action(); }
            catch (Exception e) { _services.Log.Write("Device action failed: " + e.Message); }
            PostToUi(UpdateStatusLine);
        });
    }
    // ---------- window lifetime ----------

    public void Quit()
    {
        _allowClose = true;
        _profileTimer.Stop();
        Close();
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_allowClose)
        {
            _profileTimer.Dispose();
            QuitRequested?.Invoke();
            return;
        }

        e.Cancel = true;
        HideToTray();
    }
}
