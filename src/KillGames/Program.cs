using System.Windows.Forms;

namespace KillGames;

internal static class Program
{
    private const string MutexName = @"Local\RuntimeBrokerMonitor.Singleton";

    [STAThread]
    private static void Main(string[] args)
    {
        bool silent = args.Any(a => string.Equals(a, "--silent", StringComparison.OrdinalIgnoreCase));

        using var mutex = new Mutex(initiallyOwned: false, MutexName);
        bool held = false;
        try
        {
            held = mutex.WaitOne(0, exitContext: false);
        }
        catch (AbandonedMutexException)
        {
            held = true;
        }

        if (!held)
        {
            // 已有实例在运行（包括用户重复双击）时直接静默退出。
            return;
        }

        AppPaths paths = AppPaths.Create();
        Logger.Init(paths.LogPath);

        try
        {
            // 自启动传入 --silent；若存在停用标记（用户已选择关闭并退出），直接退出。
            if (silent && File.Exists(paths.DisabledMarker))
            {
                return;
            }

            if (!paths.IsRunningFromInstallPath)
            {
                // 用户从下载目录双击：复制到本机目录并注册自启动，然后释放互斥量并拉起安装目录中的后台实例。
                if (!Installer.InstallFiles(paths))
                {
                    Logger.Error("安装失败，退出");
                    return;
                }

                mutex.ReleaseMutex();
                held = false;
                Installer.LaunchInstalled(paths);
                return;
            }

            // 用户手动运行安装目录中的 exe（非 --silent）视为重新启用，清掉停用标记。
            if (!silent)
            {
                try
                {
                    if (File.Exists(paths.DisabledMarker))
                    {
                        File.Delete(paths.DisabledMarker);
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error("清除停用标记失败", ex);
                }
            }

            AutostartManager.EnsureRegistered(paths);

            // 若程序以管理员身份运行且尚无排除项标记，静默尝试添加 Defender 排除项；普通权限不弹 UAC。
            DefenderExclusionManager.TryAddSilently(paths);

            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            using var context = new MonitorContext(paths);
            Application.Run(context);
        }
        catch (Exception ex)
        {
            Logger.Error("程序运行异常", ex);
        }
        finally
        {
            if (held)
            {
                try
                {
                    mutex.ReleaseMutex();
                }
                catch
                {
                    // ignore
                }
            }
        }
    }
}
