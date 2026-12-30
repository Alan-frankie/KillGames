using System.Runtime.InteropServices;

namespace KillGames;

/// <summary>
/// 隐藏控制窗口：平时不显示，只有长按 Alt+Shift+K 约 1.2 秒才出现。
/// 点右上角关闭或按 Esc 只会隐藏；只有“关闭并退出”才会解除自启动并结束进程。
/// </summary>
internal sealed class ControlForm : Form
{
    private const int HotkeyHoldMs = 1200;
    private const int VkMenu = 0x12;
    private const int VkShift = 0x10;
    private const int VkK = 0x4B;

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private static readonly Color BgColor = Color.FromArgb(22, 24, 31);
    private static readonly Color CardColor = Color.FromArgb(31, 34, 44);
    private static readonly Color LineColor = Color.FromArgb(48, 52, 64);
    private static readonly Color FgColor = Color.FromArgb(238, 240, 246);
    private static readonly Color SoftColor = Color.FromArgb(196, 201, 214);
    private static readonly Color MutedColor = Color.FromArgb(146, 153, 171);
    private static readonly Color GreenColor = Color.FromArgb(126, 211, 133);
    private static readonly Color GoldColor = Color.FromArgb(242, 193, 78);
    private static readonly Color OrangeColor = Color.FromArgb(240, 138, 75);
    private static readonly Color RedColor = Color.FromArgb(242, 95, 92);

    private readonly MonitorService _monitor;
    private readonly MonitorContext _context;
    private readonly Label _strikeLabel;
    private readonly Label _lastSiteLabel;
    private readonly Label _lastActionLabel;
    private readonly Label _defenderLabel;
    private readonly System.Windows.Forms.Timer _refreshTimer;

    private long _holdStart;
    private bool _holdTriggered;
    private bool _allowClose;

    public ControlForm(MonitorService monitor, MonitorContext context)
    {
        _monitor = monitor;
        _context = context;

        Text = "Runtime Broker Monitor";
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;
        BackColor = BgColor;
        ForeColor = FgColor;
        ClientSize = new Size(560, 482);
        Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
        KeyPreview = true;
        DoubleBuffered = true;

        var title = new Label
        {
            Text = "KillGames",
            Font = new Font("Microsoft YaHei UI", 20f, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = FgColor,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(22, 12),
        };

        var subtitle = new Label
        {
            Text = "自律守护 · 后台静默运行 · 长按 Alt + Shift + K 唤出",
            Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular, GraphicsUnit.Point),
            ForeColor = MutedColor,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(25, 57),
        };

        var line = new Panel
        {
            BackColor = LineColor,
            Location = new Point(24, 86),
            Size = new Size(512, 1),
        };

        var rulesTitle = new Label
        {
            Text = "处置规则（本次开机内累计）",
            Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = MutedColor,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(24, 96),
        };

        var rulesPanel = new Panel
        {
            BackColor = CardColor,
            Location = new Point(24, 122),
            Size = new Size(512, 102),
        };

        rulesPanel.Controls.Add(CreateRuleLabel("第 1 次   音量调至最大，10 秒后关闭浏览器", GoldColor, 12));
        rulesPanel.Controls.Add(CreateRuleLabel("第 2 次   立即关闭浏览器", OrangeColor, 42));
        rulesPanel.Controls.Add(CreateRuleLabel("第 3 次   立即重启电脑", RedColor, 72));

        var statusTitle = new Label
        {
            Text = "当前状态",
            Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = MutedColor,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(24, 238),
        };

        _strikeLabel = new Label
        {
            Text = "本次开机触发：0 / 3（尚未触发）",
            Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = GreenColor,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(24, 264),
        };

        _lastSiteLabel = CreateStatusLabel(new Point(24, 294));
        _lastActionLabel = CreateStatusLabel(new Point(24, 319));
        _defenderLabel = CreateStatusLabel(new Point(24, 344));

        var hideButton = CreateButton("隐藏窗口 (Esc)", new Point(24, 380), new Size(118, 34), Color.FromArgb(47, 52, 67), Color.FromArgb(63, 70, 90), FgColor);
        hideButton.Click += (_, _) => Hide();

        var resetButton = CreateButton("重置计数", new Point(152, 380), new Size(104, 34), Color.FromArgb(47, 52, 67), Color.FromArgb(63, 70, 90), FgColor);
        resetButton.Click += OnResetClick;

        var excludeButton = CreateButton("添加 Defender 排除项（需管理员）", new Point(266, 380), new Size(270, 34), Color.FromArgb(43, 74, 126), Color.FromArgb(55, 94, 158), Color.White);
        excludeButton.Click += OnExcludeClick;

        var exitButton = CreateButton("关闭并退出（解除自启动）", new Point(24, 424), new Size(512, 36), Color.FromArgb(176, 52, 40), Color.FromArgb(205, 65, 51), Color.White);
        exitButton.Click += OnExitClick;

        Controls.Add(title);
        Controls.Add(subtitle);
        Controls.Add(line);
        Controls.Add(rulesTitle);
        Controls.Add(rulesPanel);
        Controls.Add(statusTitle);
        Controls.Add(_strikeLabel);
        Controls.Add(_lastSiteLabel);
        Controls.Add(_lastActionLabel);
        Controls.Add(_defenderLabel);
        Controls.Add(hideButton);
        Controls.Add(resetButton);
        Controls.Add(excludeButton);
        Controls.Add(exitButton);

        AcceptButton = null;
        CancelButton = null;

        _refreshTimer = new System.Windows.Forms.Timer { Interval = 400 };
        _refreshTimer.Tick += (_, _) =>
        {
            if (Visible)
            {
                RefreshStatus();
            }
        };
        _refreshTimer.Start();
    }

    /// <summary>由主消息循环的定时器调用：检查组合键是否持续按住。</summary>
    public void PollHotkey()
    {
        bool down = IsKeyDown(VkMenu) && IsKeyDown(VkShift) && IsKeyDown(VkK);
        if (!down)
        {
            _holdStart = 0;
            _holdTriggered = false;
            return;
        }

        long now = Environment.TickCount64;
        if (_holdStart == 0)
        {
            _holdStart = now;
        }

        if (!_holdTriggered && now - _holdStart >= HotkeyHoldMs)
        {
            _holdTriggered = true;
            ShowPanel();
        }
    }

    public void ShowPanel()
    {
        RefreshStatus();

        if (!Visible)
        {
            Show();
        }

        if (WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }

        TopMost = true;
        BringToFront();
        Activate();

        try
        {
            SetForegroundWindow(Handle);
        }
        catch
        {
            // ignore
        }
    }

    public void ForceClose()
    {
        _allowClose = true;
        _refreshTimer.Stop();
        Close();
    }

    private void RefreshStatus()
    {
        MonitorSnapshot snapshot = _monitor.GetSnapshot();

        _strikeLabel.Text = snapshot.Strikes == 0
            ? "本次开机触发：0 / 3（尚未触发）"
            : $"本次开机触发：{snapshot.Strikes} / 3";

        _strikeLabel.ForeColor = snapshot.Strikes switch
        {
            0 => GreenColor,
            1 => GoldColor,
            2 => OrangeColor,
            _ => RedColor,
        };

        _lastSiteLabel.Text = "最近检测：" + snapshot.LastSite;
        _lastActionLabel.Text = "最近处置：" + snapshot.LastAction;

        bool exclusionRecorded = _context.IsDefenderExclusionRecorded();
        _defenderLabel.Text = exclusionRecorded
            ? "Defender 排除项：已添加（安装目录与程序进程）"
            : "Defender 排除项：未添加（点击下方按钮，需管理员授权）";
        _defenderLabel.ForeColor = exclusionRecorded ? GreenColor : SoftColor;
    }

    private void OnResetClick(object? sender, EventArgs e)
    {
        _monitor.ResetStrikes();
        RefreshStatus();
    }

    private void OnExcludeClick(object? sender, EventArgs e)
    {
        ExclusionResult result;
        Cursor = Cursors.WaitCursor;
        try
        {
            result = _context.AddDefenderExclusion();
        }
        finally
        {
            Cursor = Cursors.Default;
        }

        RefreshStatus();
        MessageBox.Show(
            this,
            result.Message,
            "Runtime Broker Monitor",
            MessageBoxButtons.OK,
            result.Ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }

    private void OnExitClick(object? sender, EventArgs e)
    {
        DialogResult result = MessageBox.Show(
            this,
            "确定要关闭并退出吗？\n\n退出后会解除开机自启动，之后不再监控浏览器。",
            "Runtime Broker Monitor",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);

        if (result != DialogResult.Yes)
        {
            return;
        }

        _context.RequestExit();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        RefreshStatus();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        try
        {
            int dark = 1;
            if (DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(Handle, 19, ref dark, sizeof(int));
            }
        }
        catch
        {
            // 老系统不支持深色标题栏时忽略
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            Hide();
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_allowClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _refreshTimer.Stop();
        _refreshTimer.Dispose();
        base.OnFormClosed(e);
    }

    private static Label CreateRuleLabel(string text, Color accent, int top)
    {
        return new Label
        {
            Text = text,
            Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Regular, GraphicsUnit.Point),
            ForeColor = accent,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(18, top),
        };
    }

    private static Label CreateStatusLabel(Point location)
    {
        return new Label
        {
            Text = "—",
            Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point),
            ForeColor = SoftColor,
            BackColor = Color.Transparent,
            AutoSize = false,
            AutoEllipsis = true,
            UseMnemonic = false,
            Location = location,
            Size = new Size(512, 22),
        };
    }

    private static Button CreateButton(string text, Point location, Size size, Color backColor, Color hoverColor, Color foreColor)
    {
        var button = new Button
        {
            Text = text,
            Location = location,
            Size = size,
            FlatStyle = FlatStyle.Flat,
            BackColor = backColor,
            ForeColor = foreColor,
            Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point),
            Cursor = Cursors.Hand,
            TabStop = false,
            UseVisualStyleBackColor = false,
        };

        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = hoverColor;
        button.FlatAppearance.MouseDownBackColor = hoverColor;
        return button;
    }

    private static bool IsKeyDown(int vk)
    {
        return (GetAsyncKeyState(vk) & 0x8000) != 0;
    }
}
