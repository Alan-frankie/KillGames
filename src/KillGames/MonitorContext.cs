namespace KillGames;

/// <summary>应用上下文：持有隐藏窗口、热键轮询定时器和监控服务。</summary>
internal sealed class MonitorContext : ApplicationContext
{
    private readonly AppPaths _paths;
    private readonly MonitorService _monitor;
    private readonly ControlForm _form;
    private readonly System.Windows.Forms.Timer _hotkeyTimer;
    private bool _exiting;

    public MonitorContext(AppPaths paths)
    {
        _paths = paths;
        _monitor = new MonitorService(paths);
        _form = new ControlForm(_monitor, this);

        _hotkeyTimer = new System.Windows.Forms.Timer { Interval = 40 };
        _hotkeyTimer.Tick += (_, _) => _form.PollHotkey();
        _hotkeyTimer.Start();

        _monitor.Start();
        Logger.Info("守护已启动，后台静默运行");
    }

    public bool IsDefenderExclusionRecorded()
    {
        return DefenderExclusionManager.IsRecorded(_paths);
    }

    /// <summary>用户在控制窗口点击“添加 Defender 排除项”后调用（会触发一次 UAC）。</summary>
    public ExclusionResult AddDefenderExclusion()
    {
        ExclusionResult result = DefenderExclusionManager.AddWithElevation(_paths);
        Logger.Info($"控制窗口添加 Defender 排除项: ok={result.Ok}");
        return result;
    }

    /// <summary>用户在控制窗口点击“关闭并退出”后调用。</summary>
    public void RequestExit()
    {
        if (_exiting)
        {
            return;
        }

        _exiting = true;
        Logger.Info("用户通过控制窗口请求关闭并退出");

        // 先写停用标记：即使计划任务因权限原因没删掉，下次静默启动也会直接退出且不会重新注册自启动。
        try
        {
            File.WriteAllText(_paths.DisabledMarker, DateTime.Now.ToString("O"));
        }
        catch (Exception ex)
        {
            Logger.Error("写入停用标记失败", ex);
        }

        _hotkeyTimer.Stop();
        _form.Hide();

        _monitor.Stop();
        bool removed = AutostartManager.RemoveAll();
        Logger.Info($"已解除自启动: removed={removed}");

        _hotkeyTimer.Dispose();
        _form.ForceClose();
        ExitThread();
    }
}
