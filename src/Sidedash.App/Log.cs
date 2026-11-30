namespace Sidedash.App;

/// <summary>
/// Append-only text log at <c>%LOCALAPPDATA%\Sidedash\sidedash.log</c>, rolled to <c>sidedash.log.1</c> at 256 KB.
/// Callers must never pass secrets or URLs that contain them.
/// </summary>
internal static class Log
{
    private const long MaxBytes = 256 * 1024;
    private static readonly Lock Gate = new();
    private static string? _path;

    public static void Init(string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        _path = Path.Combine(dataDir, "sidedash.log");
    }

    public static void Info(string message) => Write("info", message);

    public static void Error(string message, Exception? ex = null) =>
        Write("error", ex is null ? message : $"{message}: {ex.GetType().Name}: {ex.Message}");

    private static void Write(string level, string message)
    {
        if (_path is null) return;
        var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz} [{level}] {message}{Environment.NewLine}";
        lock (Gate)
        {
            try
            {
                var info = new FileInfo(_path);
                if (info.Exists && info.Length > MaxBytes)
                    File.Move(_path, _path + ".1", overwrite: true);
                File.AppendAllText(_path, line);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
