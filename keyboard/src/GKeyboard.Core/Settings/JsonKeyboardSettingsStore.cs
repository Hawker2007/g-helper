using System.Text.Json;
using GKeyboard.Logging;

namespace GKeyboard.Settings;

/// <summary>
/// JSON settings under %LOCALAPPDATA%\GKeyboard. Writes are debounced and atomic
/// (temp file -> replace -> .bak) so a crash cannot truncate the config.
/// </summary>
public sealed class JsonKeyboardSettingsStore : IKeyboardSettingsStore, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true,
    };

    private readonly ILog _log;
    private readonly object _sync = new();
    private readonly System.Timers.Timer _saveTimer;
    private string _path;

    public KeyboardSettingsDocument Document { get; private set; } = new();

    public JsonKeyboardSettingsStore(string? path = null, ILog? log = null)
    {
        _log = log ?? NullLog.Instance;
        _path = path ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GKeyboard", "settings.json");

        Load();

        _saveTimer = new System.Timers.Timer(700) { AutoReset = false };
        _saveTimer.Elapsed += (_, _) => SaveNow();
    }

    public string FilePath => _path;

    private void Load()
    {
        Document = TryLoad(_path) ?? TryLoad(_path + ".bak") ?? new KeyboardSettingsDocument();
    }

    private KeyboardSettingsDocument? TryLoad(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var document = JsonSerializer.Deserialize<KeyboardSettingsDocument>(File.ReadAllText(path), JsonOptions);
            if (document is null) return null;
            document.Models ??= new Dictionary<string, ModelSettings>(StringComparer.Ordinal);
            document.LaunchCommands ??= new Dictionary<string, string>(StringComparer.Ordinal);
            return document;
        }
        catch (Exception e)
        {
            _log.Write($"Settings load failed ({path}): {e.Message}");
            return null;
        }
    }

    public void Save()
    {
        lock (_sync)
        {
            _saveTimer.Stop();
            _saveTimer.Start();
        }
    }

    /// <summary>Writes immediately; used on shutdown and by tests.</summary>
    public void SaveNow()
    {
        string json;
        lock (_sync)
        {
            _saveTimer.Stop();
            json = JsonSerializer.Serialize(Document, JsonOptions);
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            string tmp = _path + ".tmp";
            File.WriteAllText(tmp, json);
            if (File.Exists(_path)) File.Replace(tmp, _path, _path + ".bak");
            else File.Move(tmp, _path);
        }
        catch (Exception e)
        {
            _log.Write("Settings save failed: " + e.Message);
        }
    }

    public void Dispose()
    {
        _saveTimer.Stop();
        SaveNow();
        _saveTimer.Dispose();
    }
}

/// <summary>In-memory store for tests and previews.</summary>
public sealed class MemoryKeyboardSettingsStore : IKeyboardSettingsStore
{
    public KeyboardSettingsDocument Document { get; } = new();
    public int SaveCount { get; private set; }
    public void Save() => SaveCount++;
}
