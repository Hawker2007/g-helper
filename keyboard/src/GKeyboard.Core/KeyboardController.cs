using GKeyboard.Detection;
using GKeyboard.Hid;
using GKeyboard.Layouts;
using GKeyboard.Logging;
using GKeyboard.Protocol;
using GKeyboard.Settings;

namespace GKeyboard;

public sealed record KeyboardStatus(
    bool Connected,
    bool Ready,
    bool Standby,
    int BatteryPercent,
    bool Charging,
    PowerOffSetting PowerOff,
    int Profile,
    LightingMode? DeviceMode,
    int MultiLayout)
{
    public bool IsoLayout => KeyCatalog.IsIsoLayout(MultiLayout);
}

public interface ISleeper
{
    void Sleep(int milliseconds);
}

public sealed class ThreadSleeper : ISleeper
{
    public void Sleep(int milliseconds) => Thread.Sleep(milliseconds);
}

/// <summary>
/// Device session: transaction building, stored settings, wake replay. Every call into the device is
/// serialized. The class never touches UI and has no background threads — callers decide when to poll.
/// </summary>
public sealed class KeyboardController : IDisposable
{
    private readonly ISleeper _sleeper;
    private readonly ILog _log;
    private readonly IHidDeviceCatalog? _catalog;
    private readonly IHidLinkFactory _linkFactory;
    private readonly KeyboardSettingsService _settings;
    private readonly object _io = new();

    private HidKeyboardConnection? _connection;
    private bool _ready;
    private bool _standby;
    private int _battery = -1;
    private bool _charging;
    private PowerOffSetting _powerOff = PowerOffSetting.Never;
    private bool _powerOffKnown;
    private int _profile;
    private LightingMode? _deviceMode;
    private int _multiLayout = -1;
    private bool _asleep;
    private bool? _lastCharge;
    private int _unanswered;
    private bool _disposed;

    public KeyboardController(
        KeyboardModel model,
        string devicePath,
        IHidLinkFactory linkFactory,
        IKeyboardSettingsStore settingsStore,
        ILog? log = null,
        ISleeper? sleeper = null,
        IHidDeviceCatalog? catalog = null)
    {
        Model = model;
        DevicePath = devicePath;
        _linkFactory = linkFactory;
        _settings = new KeyboardSettingsService(settingsStore);
        _log = log ?? NullLog.Instance;
        _sleeper = sleeper ?? new ThreadSleeper();
        _catalog = catalog;
    }

    public KeyboardModel Model { get; }
    public string DevicePath { get; }
    public KeyboardSettingsService Settings => _settings;

    public event EventHandler? ReadyChanged;
    public event EventHandler? BatteryUpdated;
    public event EventHandler? ProfileChanged;

    public int MaxBrightness => Model.MaxBrightness;
    public int ProfileCount => Model.ProfileCount;
    public int LedCount => Layout.LedCount;
    public bool IsIso => KeyCatalog.IsIsoLayout(_multiLayout);

    public KeyboardLayout Layout => KeyboardLayouts.Resolve(Model, _multiLayout);

    public KeyboardStatus GetStatus() => new(
        _connection?.IsOpen == true,
        _ready,
        _standby,
        _battery,
        _charging,
        _powerOff,
        _profile,
        _deviceMode,
        _multiLayout);

    public bool HasStoredLighting => TryGetStoredLighting(out _);

    /// <summary>True while the device is in standby / not answering; the next good reply is a wake.</summary>
    public bool IsAsleep => _asleep;

    /// <summary>False until a battery reply carried the device's own idle timeout.</summary>
    public bool PowerOffKnown => _powerOffKnown;

    /// <summary>
    /// True when the open handle stopped answering (a sleep/re-enumeration leaves a stale stream
    /// behind while the path stays the same). Callers should disconnect and open it again.
    /// </summary>
    public bool NeedsReopen => _connection is not null && _unanswered >= 3;

    public bool TryGetStoredLighting(out LightingState? lighting)
    {
        lighting = _settings.LoadLighting(Model.Id, _profile, Layout.LedCount);
        return lighting is not null;
    }

    /// <summary>Stored lighting for the active profile, or the defaults the UI should show.</summary>
    public LightingState GetLighting()
    {
        if (TryGetStoredLighting(out var stored)) return stored!;

        var defaults = LightingState.CreateDefault(Layout.LedCount);
        return defaults with { KeyColors = GetKeyColors() };
    }

    /// <summary>Per-key colours for the active profile, padded to the layout.</summary>
    public IReadOnlyList<Rgb> GetKeyColors()
    {
        TryGetStoredLighting(out var stored);
        Rgb fill = stored?.Color1 ?? LightingState.CreateDefault(Layout.LedCount).Color1;
        return _settings.LoadKeyColors(Model.Id, _profile, Layout.LedCount, fill);
    }

    /// <summary>Persists the current UI state without touching the device.</summary>
    public void StoreLighting(LightingState state) =>
        _settings.StoreLighting(Model.Id, _profile, state.Normalize(Layout.LedCount));

    public IReadOnlyDictionary<ushort, ushort> GetBindings() =>
        _settings.LoadBindings(Model.Id, _profile);

    /// <summary>Opens the vendor channel, probes it, reads layout/profile and restores transient lighting.</summary>
    public bool Connect()
    {
        lock (_io)
        {
            if (_disposed) return false;

            _connection?.Dispose();
            _connection = null;

            try
            {
                var connection = new HidKeyboardConnection(Model, DevicePath, _linkFactory, _log);
                connection.Open();
                _connection = connection;
                _unanswered = 0;
            }
            catch (Exception e)
            {
                _log.Write($"{Model.DisplayName}: open failed: {e.Message}");
                return false;
            }

            bool probed = _connection.Probe();
            int maxTries = Model.IsOmniReceiver ? 12 : 3;
            for (int tries = 0; !probed && tries < maxTries; tries++)
            {
                _sleeper.Sleep(250);
                _log.Write($"{Model.DisplayName}: probing interface, try {tries + 1}");
                probed = _connection.Probe();
            }

            if (!probed)
            {
                _log.Write($"{Model.DisplayName}: control interface did not answer");

                // the OMNI receiver answers on its own while the keyboard behind it is still waking;
                // readiness is decided by the battery query below, not by the probe alone
            }

            ReadMultiLayout();
            ReadProfile();

            bool ok;
            if (Model.HasBattery)
            {
                ok = ReadBattery();

                // a sleeping keyboard behind the receiver answers FF-AA for a while after the
                // dongle itself is already up; keep probing before declaring it a phantom entry
                int wakeTries = Model.IsOmniReceiver ? 4 : 2;
                for (int tries = 0; !ok && tries < wakeTries; tries++)
                {
                    _sleeper.Sleep(250);
                    _log.Write($"{Model.DisplayName}: waiting for keyboard, try {tries + 1}");
                    ok = ReadBattery();
                }
            }
            else
            {
                ok = SetReady(probed || IsPresent());
            }
            if (Model.IsOmniReceiver && !_ready)
            {
                _log.Write($"{Model.DisplayName}: not responding over the receiver, skipping");
                _connection.Dispose();
                _connection = null;
                _unanswered = 0;
                return false;
            }

            // per-key effects are software driven and are wiped by the keyboard's own power cycles
            if (ok) ReplayStoredLighting();

            // a freshly opened handle gets a few polls to answer before it is considered stale
            _unanswered = 0;
            return _ready;
        }
    }

    private bool IsPresent()
    {
        if (_catalog is null) return _connection?.IsOpen == true;
        return _catalog.Interfaces(Model.VendorId).Any(i =>
            i.ProductId == Model.ProductId &&
            (Model.PathFragment is null || i.DevicePath.Contains(Model.PathFragment, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Polls battery (wireless) / presence and replays per-key lighting after standby wakes.</summary>
    public void Refresh()
    {
        lock (_io)
        {
            if (_disposed || _connection is null) return;

            if (Model.HasBattery || Model.HasAutoPowerOff) ReadBattery();
            else SetReady(IsPresent());
        }
    }

    public bool ReadMultiLayout()
    {
        lock (_io)
        {
            var result = _connection?.Exchange(QueryProtocol.BuildReadMultiLayout(Model));
            int? layout = ReplyParser.ParseMultiLayout(result?.Response);
            if (layout is null) return false;

            _multiLayout = layout.Value;
            _log.Write($"{Model.DisplayName}: multi layout {_multiLayout}");
            return true;
        }
    }

    public bool ReadProfile()
    {
        lock (_io)
        {
            if (!Model.HasProfiles || _connection is null) return false;

            var result = _connection.Exchange(QueryProtocol.BuildReadProfile(Model));
            var reading = ReplyParser.ParseProfile(result.Response, Model);
            if (reading is null) return false;

            bool changed = reading.Profile != _profile;
            _profile = reading.Profile;
            _deviceMode = reading.Mode;
            _settings.SetActiveProfile(Model.Id, _profile);
            _log.Write($"{Model.DisplayName}: active profile {_profile + 1}, lighting {_deviceMode}");

            if (changed) ProfileChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }
    }

    public bool ReadBattery()
    {
        lock (_io)
        {
            if ((!Model.HasBattery && !Model.HasAutoPowerOff) || _connection is null) return false;

            var result = _connection.Exchange(QueryProtocol.BuildReadBattery(Model));

            if (result.Standby || !result.Ok)
            {
                _standby = result.Standby;

                // the receiver answers FF-AA for a sleeping keyboard; no answer at all means the
                // open handle may be stale after the device re-enumerated
                _unanswered = result.Standby ? 0 : _unanswered + 1;

                if (!_asleep)
                {
                    _asleep = true;
                    _log.Write($"{Model.DisplayName}: keyboard standby");
                }
                return false;
            }

            _standby = false;
            _unanswered = 0;
            var reading = ReplyParser.ParseBattery(result.Response);
            if (reading is null)
            {
                SetReady(false);
                return false;
            }

            bool wake = _asleep;
            _asleep = false;

            if (reading.PowerOff is not null)
            {
                _powerOff = reading.PowerOff.Value;
                _powerOffKnown = true;
            }

            if (Model.HasBattery)
            {
                _battery = reading.Percent;
                _charging = reading.Charging;
                bool wasReady = _ready;
                SetReady(true);

                if (!_ready)
                {
                    if (wasReady) _log.Write($"{Model.DisplayName}: device gone");
                    return false;
                }

                _log.Write($"{Model.DisplayName}: battery {_battery}% charging {_charging}");
                BatteryUpdated?.Invoke(this, EventArgs.Empty);
            }

            bool chargeEdge = _lastCharge is not null && _charging != _lastCharge;
            _lastCharge = _charging;

            // IsDeviceReady never drops during standby or a charger switch: these are the only
            // edges telling us the lighting may have been re-initialised by the keyboard itself
            if (wake || chargeEdge)
            {
                _log.Write($"{Model.DisplayName}: keyboard awake after {(wake ? "standby" : "charger switch")}");
                ReadyChanged?.Invoke(this, EventArgs.Empty);

                ReplayStoredLighting();
            }

            return true;
        }
    }

    private bool SetReady(bool ready)
    {
        bool notify = _ready != ready;
        _ready = ready;
        if (notify)
        {
            _log.Write($"{Model.DisplayName}: ready -> {ready}");
            ReadyChanged?.Invoke(this, EventArgs.Empty);
        }
        return ready;
    }

    public bool ApplyLighting(LightingState state, bool save)
    {
        lock (_io)
        {
            var normalized = state.Normalize(Layout.LedCount);
            if (!ApplyLightingInternal(normalized)) return false;

            _settings.StoreLighting(Model.Id, _profile, normalized);
            _deviceMode = normalized.Mode;

            return !save || SaveLighting();
        }
    }

    private bool ApplyLightingInternal(LightingState state)
    {
        if (_connection is null) return false;

        var packets = AuraProtocol.BuildLightingPackets(
            Model, state.Mode, state.Color1, state.Color2, state.Color3, state.Speed, state.Brightness);

        bool ok = _connection.SendAll(packets);
        _log.Write($"{Model.DisplayName}: lighting {state.Mode} -> {(ok ? "ok" : "failed")}");
        return ok;
    }

    public bool ApplyStoredLighting()
    {
        lock (_io)
        {
            if (!TryGetStoredLighting(out var stored)) return false;

            bool ok = stored!.IsDirect
                ? SetLedColorsInternal(stored.KeyColors)
                : ApplyLightingInternal(stored);

            _log.Write($"{Model.DisplayName}: restore lighting {stored.Mode} -> {(ok ? "ok" : "failed")}");
            return ok;
        }
    }

    /// <summary>
    /// Replays the stored per-key scheme after a wake / power cycle. Right after wake the vendor
    /// channel is often still coming up and the first write times out, so one short retry covers it.
    /// </summary>
    private bool ReplayStoredLighting()
    {
        if (!TryGetStoredLighting(out var stored) || stored is null || !stored.IsDirect) return false;
        if (ApplyStoredLighting()) return true;

        _log.Write($"{Model.DisplayName}: lighting replay failed, retrying");
        _sleeper.Sleep(1000);
        return ApplyStoredLighting();
    }

    public bool SetLedColors(IReadOnlyList<Rgb> colors)
    {
        lock (_io)
        {
            bool ok = SetLedColorsInternal(colors);
            if (ok) _settings.StoreKeyColors(Model.Id, _profile, colors);
            return ok;
        }
    }

    private bool SetLedColorsInternal(IReadOnlyList<Rgb> colors)
    {
        if (_connection is null || colors.Count == 0) return false;

        // one colour everywhere is cheaper as a static effect and avoids per-key traffic
        if (DirectLedProtocol.AreAllSame(colors))
        {
            TryGetStoredLighting(out var stored);
            var state = stored ?? LightingState.CreateDefault(Layout.LedCount);
            return ApplyLightingInternal(state with { Mode = LightingMode.Static, Color1 = colors[0], Color2 = Rgb.Black });
        }

        var packets = DirectLedProtocol.BuildPackets(Model, Layout, colors, StoredBrightness());
        return _connection.SendAll(packets);
    }

    private int StoredBrightness()
    {
        TryGetStoredLighting(out var stored);
        return stored?.Brightness ?? 100;
    }

    public bool SaveLighting()
    {
        lock (_io)
        {
            if (_connection is null) return false;
            bool ok = _connection.Send(QueryProtocol.BuildSaveLighting(Model));
            _log.Write($"{Model.DisplayName}: lighting saved -> {ok}");
            return ok;
        }
    }

    public bool SetProfile(int profile)
    {
        lock (_io)
        {
            if (!Model.HasProfiles || profile < 0 || profile >= Model.ProfileCount || _connection is null) return false;

            bool ok = _connection.Send(QueryProtocol.BuildSetProfile(Model, profile));
            if (!ok) return false;

            _profile = profile;
            _settings.SetActiveProfile(Model.Id, profile);
            _log.Write($"{Model.DisplayName}: profile set to {profile + 1}");
            ProfileChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }
    }

    public bool SetKeyBinding(ushort sourceCode, ushort actionCode)
    {
        lock (_io)
        {
            if (_connection is null || sourceCode == 0 || actionCode == 0) return false;

            bool ok = _connection.Send(KeyBindingProtocol.BuildSetBinding(Model, sourceCode, actionCode));
            if (!ok) return false;

            _settings.StoreBinding(Model.Id, _profile, sourceCode, actionCode);
            _log.Write($"{Model.DisplayName}: key binding 0x{sourceCode:X4} -> 0x{actionCode:X4}");
            return true;
        }
    }

    public bool SetKeyCombo(ushort sourceCode, ushort comboId, IReadOnlyList<ushort> keys)
    {
        lock (_io)
        {
            if (_connection is null || keys.Count == 0) return false;
            if (!_connection.Send(KeyBindingProtocol.BuildComboStart(Model, sourceCode))) return false;
            if (!_connection.SendAll(KeyBindingProtocol.BuildComboPackets(Model, sourceCode, keys))) return false;

            _settings.StoreBinding(Model.Id, _profile, sourceCode, comboId);
            _log.Write($"{Model.DisplayName}: key combo 0x{sourceCode:X4} -> {keys.Count} keys");
            return true;
        }
    }

    public ushort GetKeyBinding(ushort sourceCode) =>
        _settings.GetBinding(Model.Id, _profile, sourceCode);

    /// <summary>No reset-all command exists: remap every remapped key back to itself.</summary>
    public bool ResetAllBindings()
    {
        lock (_io)
        {
            if (_connection is null) return false;

            var bindings = _settings.LoadBindings(Model.Id, _profile);
            var sources = Layout.BuildVisualKeys(_multiLayout)
                .Where(k => k.IsBindable)
                .Select(k => k.WireCode)
                .Distinct()
                .Where(code => bindings.ContainsKey(code) && bindings[code] != code)
                .ToArray();

            foreach (ushort code in sources)
                _connection.Send(KeyBindingProtocol.BuildSetBinding(Model, code, code));

            _settings.ClearBindings(Model.Id, _profile);
            _log.Write($"{Model.DisplayName}: bindings reset ({sources.Length} keys)");
            return SaveLighting();
        }
    }

    public bool SetEnergySettings(int lowBatteryWarning, PowerOffSetting powerOff)
    {
        bool alert = SetLowBatteryWarning(lowBatteryWarning);
        bool sleep = SetPowerOff(powerOff);
        return alert && sleep;
    }

    public bool SetLowBatteryWarning(int lowBatteryWarning)
    {
        lock (_io)
        {
            // 51 37 is usually not acknowledged by the firmware and the level cannot be queried
            // back; keep the requested value locally regardless of the ACK, otherwise the alert
            // resets to "Never" on the next app start.
            bool acked = _connection?.Send(EnergyProtocol.BuildLowBatteryWarning(Model, lowBatteryWarning)) ?? false;

            var energy = _settings.GetEnergy(Model.Id);
            _settings.StoreEnergy(Model.Id, lowBatteryWarning, (PowerOffSetting)energy.PowerOff);
            _log.Write($"{Model.DisplayName}: low battery alert={lowBatteryWarning}% acked={acked}");
            return acked;
        }
    }

    public bool SetPowerOff(PowerOffSetting powerOff)
    {
        lock (_io)
        {
            bool acked = _connection?.Send(EnergyProtocol.BuildPowerOff(Model, powerOff)) ?? false;

            var energy = _settings.GetEnergy(Model.Id);
            _settings.StoreEnergy(Model.Id, energy.LowBatteryWarning, powerOff);
            _powerOff = powerOff;
            _powerOffKnown = true;
            _log.Write($"{Model.DisplayName}: auto power off={powerOff} acked={acked}");
            return acked;
        }
    }

    public string GetLaunchCommand(int slot) => _settings.GetLaunchCommand(slot);

    public void SetLaunchCommand(int slot, string command) => _settings.SetLaunchCommand(slot, command);

    public bool Reconnect()
    {
        lock (_io)
        {
            _connection?.Dispose();
            _connection = null;
            return Connect();
        }
    }

    public void Disconnect()
    {
        lock (_io)
        {
            _connection?.Dispose();
            _connection = null;
            _ready = false;
            _unanswered = 0;
        }
    }

    public void Dispose()
    {
        lock (_io)
        {
            _disposed = true;
            Disconnect();
        }
    }
}
