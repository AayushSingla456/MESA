// MESA POS — crash diagnostics
// Writes every unhandled exception to crash.log next to the executable so the
// app never dies silently. Read this file after any crash to see the exact cause.
using System.IO;

namespace MesaPos;

public static class CrashLog
{
    private static readonly object Gate = new();
    private static readonly string LogPath =
        System.IO.Path.Combine(AppContext.BaseDirectory, "crash.log");

    /// <summary>Appends a timestamped stack trace to the crash log. Never throws.</summary>
    public static void Write(string source, Exception ex)
    {
        try
        {
            lock (Gate)
            {
                string line =
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {source}\n" +
                    $"{ex}\n" +
                    $"---\n";
                File.AppendAllText(LogPath, line);
            }
        }
        catch
        {
            // Logging must never take the app down.
        }
    }
}
