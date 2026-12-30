using System.Diagnostics;

namespace KillGames;

/// <summary>首次运行时的静默安装：复制到本机固定目录、写入自启动、拉起后台实例。</summary>
internal static class Installer
{
    /// <summary>复制程序文件并注册自启动。失败时返回 false。</summary>
    public static bool InstallFiles(AppPaths paths)
    {
        try
        {
            Directory.CreateDirectory(paths.InstallDir);

            // 用户主动双击运行即视为重新启用，清掉之前的停用标记。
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

            if (!paths.IsRunningFromInstallPath)
            {
                string? source = Environment.ProcessPath;
                if (string.IsNullOrEmpty(source) || !File.Exists(source))
                {
                    Logger.Error("无法获取当前可执行文件路径");
                    return false;
                }

                string tempFile = paths.InstallExe + ".new";
                File.Copy(source, tempFile, overwrite: true);
                File.Move(tempFile, paths.InstallExe, overwrite: true);
                Logger.Info($"程序已复制到 {paths.InstallExe}");
            }

            AutostartStatus status = AutostartManager.EnsureRegistered(paths);
            Logger.Info($"自启动注册结果: Run={status.RunKeyOk}, ScheduledTask={status.TaskOk}");

            // 仅当本次安装是以管理员身份运行时才会实际执行；普通权限下静默跳过，不影响安装。
            DefenderExclusionManager.TryAddSilently(paths, Environment.ProcessPath);

            return status.Any;
        }
        catch (Exception ex)
        {
            Logger.Error("安装到本机目录失败", ex);
            return false;
        }
    }

    /// <summary>无窗口拉起安装目录中的后台实例。</summary>
    public static void LaunchInstalled(AppPaths paths)
    {
        try
        {
            var psi = new ProcessStartInfo(paths.InstallExe, "--silent")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = paths.InstallDir,
            };

            Process.Start(psi);
            Logger.Info("已启动后台实例");
        }
        catch (Exception ex)
        {
            Logger.Error("启动后台实例失败", ex);
        }
    }
}
