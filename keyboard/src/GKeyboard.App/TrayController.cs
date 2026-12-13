using GKeyboard.App.UI;

namespace GKeyboard.App;

/// <summary>Tray entry point. The main window is hidden until requested from this menu.</summary>
public sealed class TrayController : IDisposable
{
    private readonly NotifyIcon _tray = new();
    private readonly RContextMenu _menu = new();
    private readonly ToolStripMenuItem _startup;

    public TrayController(MainWindow window, Action reconnect)
    {
        _tray.Icon = window.Icon ?? SystemIcons.Application;
        _tray.Text = "GKeyboard";
        _tray.Visible = true;
        _tray.DoubleClick += (_, _) => window.ShowKeyboardWindow();

        var open = new ToolStripMenuItem("Open keyboard settings", null, (_, _) => window.ShowKeyboardWindow());
        open.Font = Theme.UiFont(_menu, 12f, FontStyle.Bold);
        var reconnectItem = new ToolStripMenuItem("Reload keyboard", null, (_, _) => reconnect());

        _startup = new ToolStripMenuItem("Run on startup", null, (_, _) =>
        {
            StartupRegistration.SetEnabled(!StartupRegistration.IsEnabled());
            _startup!.Checked = StartupRegistration.IsEnabled();
        })
        { CheckOnClick = false, Checked = StartupRegistration.IsEnabled() };

        var quit = new ToolStripMenuItem("Quit", null, (_, _) => window.Quit());
        quit.Tag = "danger";

        _menu.Items.Add(open);
        _menu.Items.Add(reconnectItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(_startup);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(quit);

        // the startup task can also be changed outside the app
        _menu.Opening += (_, _) => _startup.Checked = StartupRegistration.IsEnabled();
        _tray.ContextMenuStrip = _menu;

        window.StatusChanged += text => UpdateText(text);
    }

    public void UpdateText(string text)
    {
        // NotifyIcon.Text is limited to 63 characters
        _tray.Text = text.Length <= 63 ? text : text[..63];
    }

    public void Dispose()
    {
        _tray.Visible = false;
        _tray.Dispose();
        _menu.Dispose();
    }
}
