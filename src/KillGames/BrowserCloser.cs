using System.Diagnostics;

namespace KillGames;

/// <summary>关闭（终止）指定进程名的全部浏览器进程及子进程。</summary>
internal static class BrowserCloser
{
    public static bool CloseBrowser(string processName)
    {
        Process[] initial = SafeGetProcesses(processName);
        if (initial.Length == 0)
        {
            return true;
        }

        Logger.Info($"开始关闭浏览器 {processName}.exe，进程数 {initial.Length}");

        // 先温和地请求各主窗口关闭，让浏览器有机会正常退出。
        foreach (Process process in initial)
        {
            try
            {
                if (process.MainWindowHandle != IntPtr.Zero)
                {
                    process.CloseMainWindow();
                }
            }
            catch
            {
                // ignore
            }
            finally
            {
                process.Dispose();
            }
        }

        if (WaitUntilGone(processName, 1200))
        {
            Logger.Info($"浏览器 {processName}.exe 已正常退出");
            return true;
        }

        // 用户可能阻止关闭或有“离开此网站？”弹窗：强制结束整个进程树，最多两轮。
        for (int round = 0; round < 2; round++)
        {
            foreach (Process process in SafeGetProcesses(processName))
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);
                    }
                }
                catch
                {
                    // 进程可能恰好退出，忽略
                }
                finally
                {
                    process.Dispose();
                }
            }

            if (WaitUntilGone(processName, 1500))
            {
                Logger.Info($"浏览器 {processName}.exe 已强制关闭");
                return true;
            }
        }

        Logger.Info($"浏览器 {processName}.exe 未能完全关闭");
        return false;
    }

    private static Process[] SafeGetProcesses(string processName)
    {
        try
        {
            return Process.GetProcessesByName(processName);
        }
        catch
        {
            return Array.Empty<Process>();
        }
    }

    private static bool WaitUntilGone(string processName, int timeoutMs)
    {
        long deadline = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < deadline)
        {
            Process[] processes = SafeGetProcesses(processName);
            bool anyAlive = false;
            foreach (Process process in processes)
            {
                try
                {
                    if (!process.HasExited)
                    {
                        anyAlive = true;
                    }
                }
                catch
                {
                    // ignore
                }
                finally
                {
                    process.Dispose();
                }
            }

            if (!anyAlive)
            {
                return true;
            }

            Thread.Sleep(120);
        }

        return false;
    }
}
