using System.Text;

namespace KillGames;

/// <summary>极简文件日志，写入失败时静默忽略，绝不因日志影响主流程。</summary>
internal static class Logger
{
    private static readonly object Gate = new();
    private static string? _path;

    public static void Init(string path)
    {
        _path = path;
        try
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
        }
        catch
        {
            // ignore
        }
    }

    public static void Info(string message) => Write("INFO", message);

    public static void Error(string message, Exception? ex = null)
    {
        if (ex == null)
        {
            Write("ERROR", message);
        }
        else
        {
            Write("ERROR", $"{message}: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static void Write(string level, string message)
    {
        string? path = _path;
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        lock (Gate)
        {
            try
            {
                var info = new FileInfo(path);
                if (info.Exists && info.Length > 1_500_000)
                {
                    File.Move(path, path + ".old", overwrite: true);
                }

                File.AppendAllText(
                    path,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}{Environment.NewLine}",
                    Encoding.UTF8);
            }
            catch
            {
                // 日志失败不影响运行
            }
        }
    }
}
