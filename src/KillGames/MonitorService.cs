using System.Diagnostics;

namespace KillGames;

internal sealed record MonitorSnapshot(int Strikes, string LastSite, string LastAction, DateTime? LastDetection);

/// <summary>
/// 巡检与三档处置引擎。运行在独立 MTA 后台线程，不阻塞界面消息循环。
/// 计数只保存在内存中：电脑重启或控制窗口手动重置后归零。
/// </summary>
internal sealed class MonitorService
{
    private const int FirstStrikeDelaySeconds = 10;

    private readonly AppPaths _paths;
    private readonly CancellationTokenSource _cts = new();
    private readonly object _gate = new();

    private Thread? _thread;
    private int _strikes;
    private string _lastSite = "—";
    private string _lastAction = "尚未触发";
    private DateTime? _lastDetection;
    private DateTime _cooldownUntilUtc = DateTime.MinValue;

    public MonitorService(AppPaths paths)
    {
        _paths = paths;
    }

    public void Start()
    {
        _thread = new Thread(MonitorLoop)
        {
            IsBackground = true,
            Name = "RuntimeHealthMonitor",
        };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    public void Stop()
    {
        try
        {
            _cts.Cancel();
        }
        catch
        {
            // ignore
        }

        Thread? thread = _thread;
        if (thread != null && thread.IsAlive)
        {
            // 留足时间让第 1 次处置在退出前完成“关闭浏览器 + 恢复原音量”。
            thread.Join(8000);
        }
    }

    public void ResetStrikes()
    {
        lock (_gate)
        {
            _strikes = 0;
            _lastAction = "本次计数已手动重置";
        }

        Logger.Info("用户手动重置了本次开机触发计数");
    }

    public MonitorSnapshot GetSnapshot()
    {
        lock (_gate)
        {
            return new MonitorSnapshot(_strikes, _lastSite, _lastAction, _lastDetection);
        }
    }

    private void MonitorLoop()
    {
        CancellationToken ct = _cts.Token;
        BrowserInspector? inspector = null;

        try
        {
            inspector = new BrowserInspector();
            Logger.Info("监控线程已启动");

            while (!ct.IsCancellationRequested)
            {
                if (DateTime.UtcNow < _cooldownUntilUtc)
                {
                    Wait(ct, 200);
                    continue;
                }

                GameHit? hit = null;
                try
                {
                    hit = inspector.FindGameSession();
                }
                catch (Exception ex)
                {
                    Logger.Error("扫描浏览器窗口异常", ex);
                }

                if (hit == null)
                {
                    Wait(ct, 550);
                    continue;
                }

                // 二次确认：过滤地址栏输入过程中的瞬时文本或页面切换抖动。
                if (Wait(ct, 350))
                {
                    break;
                }

                if (DateTime.UtcNow < _cooldownUntilUtc)
                {
                    continue;
                }

                GameHit? confirmed = null;
                try
                {
                    confirmed = inspector.FindGameSession();
                }
                catch (Exception ex)
                {
                    Logger.Error("二次确认扫描异常", ex);
                }

                if (confirmed == null)
                {
                    Wait(ct, 200);
                    continue;
                }

                HandleDetection(confirmed, ct);
            }
        }
        catch (Exception ex)
        {
            Logger.Error("监控线程异常退出", ex);
        }
        finally
        {
            inspector?.Dispose();
            Logger.Info("监控线程已停止");
        }
    }

    private void HandleDetection(GameHit hit, CancellationToken ct)
    {
        int strike;
        lock (_gate)
        {
            _strikes = Math.Min(3, _strikes + 1);
            strike = _strikes;
            _lastDetection = DateTime.Now;
            _lastSite = $"{hit.Window.BrowserName} · {hit.Match.Target}";
            _lastAction = strike switch
            {
                1 => "第 1 次：音量调至最大，10 秒后关闭浏览器",
                2 => "第 2 次：立即关闭浏览器",
                _ => "第 3 次：立即重启电脑",
            };
        }

        Logger.Info(
            $"检测到游戏站点: strike={strike}, browser={hit.Window.BrowserName}, proc={hit.Window.ProcessName}.exe, " +
            $"target={hit.Match.Target}, reason={hit.Match.Reason}, title=\"{Trim(hit.Window.Title, 120)}\"");

        switch (strike)
        {
            case 1:
                ExecuteFirstStrike(hit, ct);
                break;
            case 2:
                ExecuteSecondStrike(hit);
                break;
            default:
                ExecuteThirdStrike();
                break;
        }

        _cooldownUntilUtc = DateTime.UtcNow.AddSeconds(2.5);
    }

    /// <summary>第 1 次：系统音量拉到最大并保持 10 秒，然后关闭浏览器，最后恢复原音量。</summary>
    private void ExecuteFirstStrike(GameHit hit, CancellationToken ct)
    {
        VolumeBooster? booster = null;
        try
        {
            booster = new VolumeBooster();
            booster.Maximize();
            Logger.Info("第 1 次处置：系统音量已调至最大");
        }
        catch (Exception ex)
        {
            Logger.Error("第 1 次处置：无法调节系统音量，仍将按时关闭浏览器", ex);
        }

        try
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(FirstStrikeDelaySeconds);
            while (!ct.IsCancellationRequested)
            {
                int remaining = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
                if (remaining <= 0)
                {
                    break;
                }

                try
                {
                    booster?.ForceMax();
                }
                catch
                {
                    // 保持阶段忽略瞬时错误
                }

                Wait(ct, Math.Min(200, remaining));
            }
        }
        finally
        {
            bool closed = BrowserCloser.CloseBrowser(hit.Window.ProcessName);
            Logger.Info($"第 1 次处置：等待结束，关闭浏览器结果 closed={closed}");

            try
            {
                booster?.Restore();
            }
            catch (Exception ex)
            {
                Logger.Error("第 1 次处置：恢复系统音量失败", ex);
            }

            booster?.Dispose();
        }
    }

    /// <summary>第 2 次：立即关闭浏览器。</summary>
    private void ExecuteSecondStrike(GameHit hit)
    {
        bool closed = BrowserCloser.CloseBrowser(hit.Window.ProcessName);
        Logger.Info($"第 2 次处置：立即关闭浏览器结果 closed={closed}");
    }

    /// <summary>第 3 次：立即强制重启电脑。</summary>
    private void ExecuteThirdStrike()
    {
        try
        {
            var psi = new ProcessStartInfo("shutdown.exe", "/r /t 0 /f")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = _paths.InstallDir,
            };

            using Process? process = Process.Start(psi);
            Logger.Info("第 3 次处置：已发出立即重启命令 (shutdown.exe /r /t 0 /f)");
        }
        catch (Exception ex)
        {
            Logger.Error("第 3 次处置：发出重启命令失败", ex);
        }
    }

    /// <summary>等待指定毫秒；返回 true 表示已被取消。</summary>
    private static bool Wait(CancellationToken ct, int milliseconds)
    {
        if (milliseconds <= 0)
        {
            return ct.IsCancellationRequested;
        }

        try
        {
            return ct.WaitHandle.WaitOne(milliseconds);
        }
        catch
        {
            return true;
        }
    }

    private static string Trim(string text, int max)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        string oneLine = text.Replace("\r", " ").Replace("\n", " ");
        return oneLine.Length <= max ? oneLine : oneLine[..(max - 1)] + "…";
    }
}
