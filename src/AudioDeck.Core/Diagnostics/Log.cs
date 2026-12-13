using System.Globalization;
using System.Text;

namespace AudioDeck.Core.Diagnostics;

/// <summary>
/// Minimal, dependency-free file logger. One file per day, last 7 days kept.
/// Never throws: logging must not be able to crash an audio utility.
/// Logs contain no personal data beyond executable names of apps that play audio.
/// </summary>
public static class Log
{
    private const int KeepDays = 7;
    private static readonly Lock Gate = new();
    private static string? _directory;

    public static string? Directory => _directory;

    public static void Initialize(string directory)
    {
        lock (Gate)
        {
            try
            {
                System.IO.Directory.CreateDirectory(directory);
                _directory = directory;
                PruneOldFiles(directory);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _directory = null;
            }
        }
    }

    public static void Info(string message) => Write("INFO ", message, null);

    public static void Warn(string message) => Write("WARN ", message, null);

    public static void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

    private static void Write(string level, string message, Exception? ex)
    {
        var line = new StringBuilder()
            .Append(DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture))
            .Append(' ').Append(level)
            .Append(" [").Append(Environment.CurrentManagedThreadId.ToString(CultureInfo.InvariantCulture)).Append("] ")
            .Append(message);
        if (ex is not null)
        {
            line.AppendLine().Append(ex);
        }

        System.Diagnostics.Debug.WriteLine(line);

        lock (Gate)
        {
            if (_directory is null)
            {
                return;
            }

            try
            {
                var file = Path.Combine(_directory, $"audiodeck-{DateTime.Now:yyyyMMdd}.log");
                File.AppendAllText(file, line.AppendLine().ToString());
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Swallow: disk full or file locked must never take the app down.
            }
        }
    }

    private static void PruneOldFiles(string directory)
    {
        var cutoff = DateTime.Now.AddDays(-KeepDays);
        foreach (var file in System.IO.Directory.EnumerateFiles(directory, "audiodeck-*.log"))
        {
            try
            {
                if (File.GetLastWriteTime(file) < cutoff)
                {
                    File.Delete(file);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Ignore.
            }
        }
    }
}
