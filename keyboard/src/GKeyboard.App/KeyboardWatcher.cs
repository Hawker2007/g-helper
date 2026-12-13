using GKeyboard.App.UI;
using GKeyboard.Detection;
using GKeyboard.Logging;

namespace GKeyboard.App;

/// <summary>
/// Keeps one controller bound to the first supported keyboard the HID list exposes.
/// Runs on a background task; the UI is only touched through MainWindow's marshalling.
/// </summary>
public sealed class KeyboardWatcher : IDisposable
{
    // Every poll costs an RF round-trip to a wireless keyboard, so the cadence adapts: fast only
    // while there is no usable session, slow while a keyboard is connected and awake.
    private const int SearchPollMs = 3000;        // no session: hot-plug detection
    private const int RetryPollMs = 3000;         // session present but asleep / not answering
    private const int HealthyPollMs = 20000;      // connected and awake: matches G-Helper's battery cadence
    private const int DetectionRefreshMs = 60000; // re-enumerate to catch a different device

    private readonly AppServices _services;
    private readonly MainWindow _window;
    private readonly System.Threading.Timer _timer;
    private readonly object _sync = new();

    private KeyboardController? _controller;
    private DetectedKeyboard? _detected;
    private bool _polling;
    private int _forcePoll;
    private long _nextDetection;
    private volatile bool _disposed;

    public KeyboardWatcher(AppServices services, MainWindow window)
    {
        _services = services;
        _window = window;

        // one-shot timer: the poll schedules its own next interval, so the cadence can adapt
        _timer = new System.Threading.Timer(_ => Poll(), null, Timeout.Infinite, Timeout.Infinite);
        _nextDetection = Environment.TickCount64 + DetectionRefreshMs;
    }

    public void Start()
    {
        // detect right away; the initial window otherwise sits on "No keyboard connected" for a poll interval
        Schedule(0);
    }

    /// <summary>Drops the current session so the next poll reconnects immediately.</summary>
    public void Reconnect()
    {
        KeyboardController? old;
        lock (_sync)
        {
            old = _controller;
            _controller = null;
        }

        _detected = null;
        old?.Dispose();
        _window.AttachController(null);
        _nextDetection = 0;
        Interlocked.Exchange(ref _forcePoll, 1);
        Schedule(0);
    }

    private void Schedule(int milliseconds)
    {
        if (_disposed) return;
        try { _timer.Change(milliseconds, Timeout.Infinite); }
        catch (ObjectDisposedException) { }
    }

    private void Poll()
    {
        if (_disposed) return;

        lock (_sync)
        {
            if (_polling) return;
            _polling = true;
            Interlocked.Exchange(ref _forcePoll, 0);
        }

        int next = SearchPollMs;
        try { next = PollOnce(); }
        catch (Exception e) { _services.Log.Write("Watcher poll failed: " + e.Message); }
        finally
        {
            lock (_sync) _polling = false;

            // a reconnect request that arrived mid-poll must not wait for the long interval
            if (Interlocked.Exchange(ref _forcePoll, 0) == 1) Schedule(0);
            else Schedule(next);
        }
    }

    private int PollOnce()
    {
        KeyboardController? current;
        lock (_sync) current = _controller;

        // The HID list only has to be re-read to find a device, to notice a different keyboard
        // being plugged in, or when the session's device is gone. A cheap presence check covers
        // the last case without reopening the OMNI discovery collection every poll.
        bool rediscover = current is null || Environment.TickCount64 >= _nextDetection;
        if (!rediscover && _detected is not null && !_services.Detector.IsPresent(_detected))
            rediscover = true;

        if (rediscover)
        {
            _nextDetection = Environment.TickCount64 + DetectionRefreshMs;
            var found = _services.Detector.FindFirst();

            if (found is null)
            {
                _detected = null;
                if (current is null)
                {
                    // no supported device at all: leave the initial "Connecting…" state
                    _window.SetWaitingOffline();
                    return SearchPollMs;
                }

                lock (_sync) _controller = null;
                _services.Log.Write("Keyboard disconnected");
                current.Dispose();
                _window.AttachController(null);
                _window.SetWaitingOffline();
                return SearchPollMs;
            }

            if (current is null || current.Model.Id != found.Model.Id || current.DevicePath != found.DevicePath)
            {
                current?.Dispose();
                return Attach(found);
            }
        }

        return PollSession(current!);
    }

    private int PollSession(KeyboardController current)
    {
        if (current.NeedsReopen)
        {
            // the handle can go stale when the device re-enumerates with the same path
            _services.Log.Write($"{current.Model.DisplayName}: channel stopped answering, reopening");
            current.Disconnect();
        }

        if (!current.GetStatus().Connected)
        {
            // keep the same controller so the UI is not torn down on every wake attempt
            _services.Log.Write($"{current.Model.DisplayName}: reconnecting");
            if (!current.Connect())
            {
                _services.Log.Write($"{current.Model.DisplayName}: reconnect failed");
                return RetryPollMs;
            }
        }
        else
        {
            // periodic battery/presence check: this is also the edge that detects a standby
            // wake and replays the stored lighting, so it must run while hidden as well
            current.Refresh();
        }

        var status = current.GetStatus();
        return !status.Ready || current.IsAsleep ? RetryPollMs : HealthyPollMs;
    }

    private int Attach(DetectedKeyboard found)
    {
        var controller = new KeyboardController(
            found.Model, found.DevicePath, _services.Hid, _services.Settings, _services.Log,
            catalog: _services.Hid);

        _services.Log.Write($"Detected {found.Model.DisplayName} at {found.DevicePath}");
        bool connected = controller.Connect();

        if (!connected && found.Model.IsOmniReceiver)
        {
            // dongle is up but the keyboard is asleep: keep the session, retry on the next poll
            _services.Log.Write($"{found.Model.DisplayName}: receiver present, keyboard asleep");
        }

        _detected = found;
        lock (_sync) _controller = controller;
        _window.AttachController(controller);

        return connected ? HealthyPollMs : RetryPollMs;
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Dispose();

        KeyboardController? controller;
        lock (_sync) controller = _controller;
        controller?.Dispose();
    }
}
