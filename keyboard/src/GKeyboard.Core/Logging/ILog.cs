namespace GKeyboard.Logging;

public interface ILog
{
    void Write(string message);
}

/// <summary>Appends to a size-capped log under %LOCALAPPDATA%\GKeyboard. Never throws.</summary>
public sealed class FileLog : ILog
{
    private const int MaxBytes = 512 * 1024;
    private readonly object _lock = new();
    private readonly string _path;

    public FileLog(string? directory = null)
    {
        _path = Path.Combine(
            directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GKeyboard"),
            "log.txt");
    }

    public string FilePath => _path;

    public void Write(string message)
    {
        lock (_lock)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                if (new FileInfo(_path) is { Exists: true } info && info.Length > MaxBytes)
                {
                    var lines = File.ReadAllLines(_path);
                    File.WriteAllLines(_path, lines.Skip(Math.Max(0, lines.Length - 1500)));
                }
                File.AppendAllText(_path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}: {message}{Environment.NewLine}");
            }
            catch
            {
                // logging must never break device I/O
            }
        }
    }
}

public sealed class NullLog : ILog
{
    public static readonly NullLog Instance = new();
    public void Write(string message) { }
}
