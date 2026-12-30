namespace KillGames;

/// <summary>
/// 程序安装、日志与停用标记的固定位置。
/// 目录故意使用系统风格命名，使进程在任务管理器中不显眼。
/// </summary>
internal sealed class AppPaths
{
    public string InstallDir { get; }
    public string InstallExe { get; }
    public string LogPath { get; }
    public string DisabledMarker { get; }
    public bool IsRunningFromInstallPath { get; }

    private AppPaths()
    {
        InstallDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft", "Windows", "SystemHealth");
        InstallExe = Path.Combine(InstallDir, "RuntimeBrokerMonitor.exe");
        LogPath = Path.Combine(InstallDir, "monitor.log");
        DisabledMarker = Path.Combine(InstallDir, "monitor.disabled");

        string current = Environment.ProcessPath
            ?? Path.Combine(AppContext.BaseDirectory, "RuntimeBrokerMonitor.exe");

        try
        {
            IsRunningFromInstallPath = string.Equals(
                Path.GetFullPath(current),
                Path.GetFullPath(InstallExe),
                StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            IsRunningFromInstallPath = false;
        }
    }

    public static AppPaths Create() => new();
}
