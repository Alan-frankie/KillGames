using System.Diagnostics;
using Microsoft.Win32;

namespace KillGames;

internal sealed record AutostartStatus(bool RunKeyOk, bool TaskOk)
{
    public bool Any => RunKeyOk || TaskOk;
}

/// <summary>
/// 双通道开机自启动：
/// 1) 当前用户 Run 注册表项（无需管理员权限，始终可用）；
/// 2) 当前用户登录触发的计划任务（权限不足时自动降级，仅保留 Run 项）。
/// </summary>
internal static class AutostartManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "RuntimeBrokerMonitor";
    private const string TaskName = "RuntimeBrokerMonitor";

    public static AutostartStatus EnsureRegistered(AppPaths paths)
    {
        bool runOk = RegisterRunKey(paths.InstallExe);
        bool taskOk = RegisterScheduledTask(paths.InstallExe);
        return new AutostartStatus(runOk, taskOk);
    }

    private static bool RegisterRunKey(string installExe)
    {
        try
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            key.SetValue(RunValueName, $"\"{installExe}\" --silent", RegistryValueKind.String);
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error("写入开机启动注册表失败", ex);
            return false;
        }
    }

    private static bool RegisterScheduledTask(string installExe)
    {
        try
        {
            string args =
                $"/Create /TN \"{TaskName}\" /TR \"\\\"{installExe}\\\" --silent\" /SC ONLOGON /RL LIMITED /F";

            if (RunHidden("schtasks.exe", args, 8000, out string output))
            {
                return true;
            }

            Logger.Info("计划任务注册未成功（已降级为仅 Run 注册表自启动）: " + Flatten(output));
            return false;
        }
        catch (Exception ex)
        {
            Logger.Info("计划任务注册异常（已降级为仅 Run 注册表自启动）: " + ex.Message);
            return false;
        }
    }

    /// <summary>解除全部自启动并返回是否至少清理掉一项。</summary>
    public static bool RemoveAll()
    {
        bool runRemoved = false;
        bool taskRemoved = false;

        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key != null)
            {
                object? existing = key.GetValue(RunValueName);
                if (existing != null)
                {
                    key.DeleteValue(RunValueName, throwOnMissingValue: false);
                }
                runRemoved = true;
            }
            else
            {
                runRemoved = true;
            }
        }
        catch (Exception ex)
        {
            Logger.Error("移除开机启动注册表失败", ex);
        }

        try
        {
            string args = $"/Delete /TN \"{TaskName}\" /F";
            if (RunHidden("schtasks.exe", args, 8000, out string output))
            {
                taskRemoved = true;
            }
            else
            {
                Logger.Info("删除计划任务未成功（若存在则由停用标记兜底）: " + Flatten(output));
            }
        }
        catch (Exception ex)
        {
            Logger.Error("删除计划任务异常", ex);
        }

        return runRemoved || taskRemoved;
    }

    /// <summary>检查注册表 Run 项是否仍然指向安装路径（用于界面显示）。</summary>
    public static bool IsRunKeyRegistered(string installExe)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            string? value = key?.GetValue(RunValueName) as string;
            return !string.IsNullOrEmpty(value)
                && value.Contains(installExe, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static bool RunHidden(string fileName, string arguments, int timeoutMs, out string output)
    {
        output = string.Empty;
        var psi = new ProcessStartInfo(fileName, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        using Process? process = Process.Start(psi);
        if (process == null)
        {
            return false;
        }

        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();

        if (!process.WaitForExit(timeoutMs))
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch
            {
                // ignore
            }

            output = "timeout";
            return false;
        }

        try
        {
            output = (stdout.GetAwaiter().GetResult() + " " + stderr.GetAwaiter().GetResult()).Trim();
        }
        catch
        {
            output = string.Empty;
        }

        return process.ExitCode == 0;
    }

    private static string Flatten(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "(无输出)";
        }

        return text.Replace("\r", " ").Replace("\n", " ").Trim();
    }
}
