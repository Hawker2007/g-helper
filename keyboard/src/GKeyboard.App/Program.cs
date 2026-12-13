using System.Threading;
using GKeyboard.App.UI;
using GKeyboard.Detection;
using GKeyboard.Hid;
using GKeyboard.Logging;
using GKeyboard.Settings;

namespace GKeyboard.App;

public sealed class AppServices : IDisposable
{
    public FileLog Log { get; }
    public JsonKeyboardSettingsStore Settings { get; }
    public HidSharpLinkFactory Hid { get; }
    public KeyboardDetector Detector { get; }
    public LaunchHotkeys Hotkeys { get; }

    public AppServices()
    {
        Log = new FileLog();
        Settings = new JsonKeyboardSettingsStore(log: Log);
        Hid = new HidSharpLinkFactory(Log);
        Detector = new KeyboardDetector(Hid, Log);
        Hotkeys = new LaunchHotkeys(Log);
    }

    public void Dispose()
    {
        Hotkeys.Dispose();
        Settings.Dispose();
    }
}

internal sealed class TrayAppContext : ApplicationContext
{
    private readonly AppServices _services;
    private readonly MainWindow _window;
    private readonly KeyboardWatcher _watcher;
    private readonly TrayController _tray;
    private readonly EventWaitHandle? _showEvent;
    private readonly CancellationTokenSource _stop = new();
    private bool _exiting;

    public TrayAppContext(AppServices services, bool showWindow)
    {
        _services = services;
        _window = new MainWindow(services);
        _window.QuitRequested += ExitApp;

        _watcher = new KeyboardWatcher(services, _window);
        _tray = new TrayController(_window, () => _watcher.Reconnect());
        _watcher.Start();

        // the handle is already created, so this runs once the message loop starts
        if (showWindow) _window.BeginInvoke(_window.ShowKeyboardWindow);

        try
        {
            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\GKeyboard.Show");
            Task.Run(() => ShowLoop(_stop.Token));
        }
        catch
        {
            _showEvent = null;
        }
    }

    private void ShowLoop(CancellationToken token)
    {
        while (!token.IsCancellationRequested && !_exiting)
        {
            if (_showEvent is null) return;
            if (!_showEvent.WaitOne(500)) continue;

            _services.Log.Write("Show event received");
            try { _window.BeginInvoke(_window.ShowKeyboardWindow); }
            catch (Exception e) { _services.Log.Write("Show invoke failed: " + e.Message); }
        }
    }

    private void ExitApp()
    {
        if (_exiting) return;
        _exiting = true;
        _stop.Cancel();
        _watcher.Dispose();
        _tray.Dispose();
        _showEvent?.Set();
        _showEvent?.Dispose();
        _services.Dispose();
        ExitThread();
    }
}

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args.Contains("--diag"))
        {
            RunDiagnostics();
            return;
        }

        using var mutex = new Mutex(true, @"Local\GKeyboard.SingleInstance", out bool firstInstance);
        if (!firstInstance)
        {
            try { EventWaitHandle.OpenExisting(@"Local\GKeyboard.Show").Set(); }
            catch { }
            return;
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

        using var services = new AppServices();

        Application.ThreadException += (_, e) => services.Log.Write("UI exception: " + e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => services.Log.Write("Fatal exception: " + e.ExceptionObject);

        using var context = new TrayAppContext(services, showWindow: !args.Contains("--minimized"));
        Application.Run(context);
    }

    /// <summary>Headless device check: connect, apply a static effect and a per-key sweep, then exit.</summary>
    private static void RunDiagnostics()
    {
        using var services = new AppServices();
        var log = services.Log;
        log.Write("Diagnostics start");

        var found = services.Detector.FindFirst();
        if (found is null)
        {
            log.Write("Diagnostics: no supported keyboard found");
            return;
        }

        using var controller = new KeyboardController(
            found.Model, found.DevicePath, services.Hid, services.Settings, log, catalog: services.Hid);

        log.Write($"Diagnostics: {found.Model.DisplayName} at {found.DevicePath}");

        bool connected = false;
        for (int attempt = 0; attempt < 10 && !connected; attempt++)
        {
            if (attempt > 0) Thread.Sleep(500);
            connected = controller.Connect();
            log.Write($"Diagnostics: connect attempt {attempt + 1} -> {connected}");
        }

        if (!connected)
        {
            log.Write("Diagnostics: connect failed (keyboard may be asleep)");
            return;
        }

        var status = controller.GetStatus();
        log.Write($"Diagnostics: ready={status.Ready} battery={status.BatteryPercent} profile={status.Profile} iso={status.IsoLayout}");

        var layout = controller.Layout;
        var staticState = new LightingState(LightingMode.Static, Rgb.White, Rgb.Black, Rgb.Black,
            AnimationSpeed.Normal, 70, controller.GetKeyColors());

        log.Write($"Diagnostics: static apply -> {controller.ApplyLighting(staticState, save: true)}");
        log.Write($"Diagnostics: save -> {controller.SaveLighting()}");

        var colors = new Rgb[layout.LedCount];
        for (int i = 0; i < colors.Length; i++)
        {
            double hue = (double)i / Math.Max(1, colors.Length);
            colors[i] = Hsv(hue);
        }

        controller.StoreLighting(new LightingState(LightingMode.Direct, Rgb.White, Rgb.Black, Rgb.Black,
            AnimationSpeed.Normal, 70, colors));
        log.Write($"Diagnostics: direct per-key apply -> {controller.SetLedColors(colors)}");
        log.Write($"Diagnostics: save -> {controller.SaveLighting()}");
        log.Write("Diagnostics done");
    }

    private static Rgb Hsv(double hue)
    {
        double h = (hue % 1 + 1) % 1 * 6;
        int i = (int)h;
        double f = h - i;
        double q = 255 * (1 - f), t = 255 * f;
        return i switch
        {
            0 => new Rgb(255, (byte)t, 0),
            1 => new Rgb((byte)q, 255, 0),
            2 => new Rgb(0, 255, (byte)t),
            3 => new Rgb(0, (byte)q, 255),
            4 => new Rgb((byte)t, 0, 255),
            _ => new Rgb(255, 0, (byte)q),
        };
    }
}
