using System.Text;
using Terminal3270Rpa.Config;

namespace Terminal3270Rpa.Infrastructure;

public enum AppLogLevel
{
    Debug,
    Info,
    Warning,
    Error
}

public sealed record LogEntry(DateTime Timestamp, AppLogLevel Level, string Message)
{
    public string FormattedLine =>
        $"{Timestamp:yyyy-MM-dd HH:mm:ss,fff} - {Level.ToString().ToUpperInvariant()} - {Message}";
}

public static class AppLogger
{
    private static readonly object LockObj = new();
    private static string? _logFilePath;
    private static bool _initialized;

    public static event Action<LogEntry>? LogReceived;

    public static void Configure(string? logFile = null)
    {
        lock (LockObj)
        {
            if (_initialized)
            {
                return;
            }

            _logFilePath = logFile ?? new AppConfig().LogFile;
            var dir = Path.GetDirectoryName(_logFilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            _initialized = true;
        }

        Info($"Sistema de logging configurado em: {_logFilePath}");
    }

    public static void Info(string message) => Write(AppLogLevel.Info, message);
    public static void Warning(string message) => Write(AppLogLevel.Warning, message);
    public static void Error(string message) => Write(AppLogLevel.Error, message);
    public static void Debug(string message)
    {
#if DEBUG
        Write(AppLogLevel.Debug, message);
#endif
    }

    private static void Write(AppLogLevel level, string message)
    {
        var entry = new LogEntry(DateTime.Now, level, message);
        var line = entry.FormattedLine;

        lock (LockObj)
        {
            if (!string.IsNullOrEmpty(_logFilePath))
            {
                try
                {
                    File.AppendAllText(_logFilePath, line + Environment.NewLine, Encoding.UTF8);
                }
                catch
                {
                    // Evita falhas de I/O derrubarem a automação
                }
            }
        }

        try
        {
            LogReceived?.Invoke(entry);
        }
        catch
        {
            // Ignora falhas de listeners de UI
        }
    }
}
