using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Interop.UIAutomationClient;

namespace KillGames;

internal sealed record BrowserWindow(IntPtr Handle, int ProcessId, string ProcessName, string BrowserName, string Title);

internal sealed record GameHit(BrowserWindow Window, SiteMatch Match);

/// <summary>带地址栏 URL 读取能力的浏览器窗口巡检器（UI Automation，MTA 线程使用）。</summary>
internal sealed class BrowserInspector : IDisposable
{
    private static readonly Dictionary<string, string> BrowserProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chrome"] = "Google Chrome",
        ["msedge"] = "Microsoft Edge",
        ["firefox"] = "Mozilla Firefox",
        ["brave"] = "Brave",
        ["opera"] = "Opera",
        ["opera_gx"] = "Opera GX",
        ["vivaldi"] = "Vivaldi",
        ["chromium"] = "Chromium",
        ["360se"] = "360 安全浏览器",
        ["360chrome"] = "360 极速浏览器",
        ["360chromex"] = "360 极速浏览器 X",
        ["qqbrowser"] = "QQ 浏览器",
        ["qqbrowserx"] = "QQ 浏览器",
        ["sogouexplorer"] = "搜狗浏览器",
        ["2345explorer"] = "2345 浏览器",
        ["2345chrome"] = "2345 浏览器",
        ["ucbrowser"] = "UC 浏览器",
        ["liebao"] = "猎豹浏览器",
        ["maxthon"] = "傲游浏览器",
        ["theworld"] = "世界之窗浏览器",
        ["iexplore"] = "Internet Explorer",
        ["avastbrowser"] = "Avast Secure Browser",
        ["avgbrowser"] = "AVG Secure Browser",
        ["waterfox"] = "Waterfox",
        ["librewolf"] = "LibreWolf",
        ["floorp"] = "Floorp",
        ["zen"] = "Zen Browser",
        ["arc"] = "Arc",
        ["quark"] = "夸克浏览器",
        ["twinklebrowser"] = "Twinkle Browser",
        ["centbrowser"] = "Cent Browser",
    };

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

    private static readonly HashSet<string> IgnoredClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "#32770", "tooltips_class32", "SysShadow", "MSCTFIME UI", "IME", "ConsoleWindowClass",
        "GDI+ Hook Window Class", "Chrome_SystemTrayHost",
    };

    private AddressBarReader? _addressBarReader;
    private bool _uiaInitFailed;

    public GameHit? FindGameSession()
    {
        foreach (BrowserWindow window in EnumerateBrowserWindows())
        {
            string? url = null;
            if (!_uiaInitFailed)
            {
                try
                {
                    _addressBarReader ??= new AddressBarReader();
                    url = _addressBarReader.TryGetUrl(window.Handle);
                }
                catch (Exception ex)
                {
                    _uiaInitFailed = true;
                    Logger.Error("初始化 UI Automation 失败，后续仅按标题检测", ex);
                }
            }

            if (!string.IsNullOrWhiteSpace(url))
            {
                SiteMatch? urlMatch = GameSiteDetector.MatchUrl(url);
                if (urlMatch != null)
                {
                    return new GameHit(window, urlMatch);
                }

                // 已经拿到真实 URL 时以 URL 为准，不再用标题猜测，避免误伤视频/搜索页。
                continue;
            }

            SiteMatch? titleMatch = GameSiteDetector.MatchTitle(window.Title);
            if (titleMatch != null)
            {
                return new GameHit(window, titleMatch);
            }
        }

        return null;
    }

    private static List<BrowserWindow> EnumerateBrowserWindows()
    {
        var result = new List<BrowserWindow>();

        EnumWindows((hWnd, _) =>
        {
            try
            {
                if (!IsWindowVisible(hWnd))
                {
                    return true;
                }

                if (DwmGetWindowAttribute(hWnd, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
                {
                    return true;
                }

                var classBuffer = new StringBuilder(256);
                GetClassName(hWnd, classBuffer, classBuffer.Capacity);
                string className = classBuffer.ToString();
                if (IgnoredClasses.Contains(className))
                {
                    return true;
                }

                int titleLength = GetWindowTextLength(hWnd);
                if (titleLength <= 0)
                {
                    return true;
                }

                var titleBuffer = new StringBuilder(Math.Min(titleLength + 2, 1024));
                GetWindowText(hWnd, titleBuffer, titleBuffer.Capacity);
                string title = titleBuffer.ToString().Trim();
                if (title.Length == 0)
                {
                    return true;
                }

                GetWindowThreadProcessId(hWnd, out uint pid);
                if (pid == 0)
                {
                    return true;
                }

                string processName;
                try
                {
                    using Process process = Process.GetProcessById((int)pid);
                    processName = process.ProcessName;
                }
                catch
                {
                    return true;
                }

                if (!BrowserProcesses.TryGetValue(processName, out string? browserName))
                {
                    return true;
                }

                result.Add(new BrowserWindow(hWnd, (int)pid, processName.ToLowerInvariant(), browserName, title));
            }
            catch
            {
                // 单个窗口异常不影响其余窗口
            }

            return true;
        }, IntPtr.Zero);

        return result;
    }

    public void Dispose()
    {
        // IUIAutomation 由 RCW 管理，随线程结束释放。
    }

    /// <summary>
    /// 在浏览器窗口的 UI Automation 树中定位地址栏并读出当前 URL。
    /// Chromium 系（Chrome / Edge / Brave / Opera / Vivaldi / 国产 Chromium 壳）的地址栏 AutomationId 为 omnibox；
    /// Firefox 为 urlbar-input；其他浏览器退化到扫描所有 Edit 控件。
    /// </summary>
    private sealed class AddressBarReader
    {
        private static readonly string[] PreferredAutomationIds =
        {
            "omnibox", "urlbar-input", "address-bar", "addressbar", "addressEditBox", "urlBar",
        };

        private static readonly Regex DomainLikeRegex = new(
            @"^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?)*\.[a-z]{2,24}(?::\d{1,5})?(?:[/?#]\S*)?$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private readonly IUIAutomation _automation;
        private readonly IUIAutomationCondition _editCondition;

        public AddressBarReader()
        {
            _automation = new CUIAutomation();
            _editCondition = _automation.CreatePropertyCondition(
                UIA_PropertyIds.UIA_ControlTypePropertyId,
                UIA_ControlTypeIds.UIA_EditControlTypeId);
        }

        public string? TryGetUrl(IntPtr hwnd)
        {
            try
            {
                IUIAutomationElement? root = _automation.ElementFromHandle(hwnd);
                if (root == null)
                {
                    return null;
                }

                foreach (string automationId in PreferredAutomationIds)
                {
                    try
                    {
                        IUIAutomationCondition condition = _automation.CreateAndCondition(
                            _editCondition,
                            _automation.CreatePropertyCondition(
                                UIA_PropertyIds.UIA_AutomationIdPropertyId,
                                automationId));

                        IUIAutomationElement? element = root.FindFirst(TreeScope.TreeScope_Descendants, condition);
                        if (element == null)
                        {
                            continue;
                        }

                        string? normalized = NormalizeUrl(ReadValue(element));
                        if (normalized != null)
                        {
                            return normalized;
                        }
                    }
                    catch
                    {
                        // 单个候选控件读取失败时继续尝试
                    }
                }

                IUIAutomationElementArray? edits = root.FindAll(TreeScope.TreeScope_Descendants, _editCondition);
                if (edits == null)
                {
                    return null;
                }

                string? fallback = null;
                int count = edits.Length;
                for (int i = 0; i < count; i++)
                {
                    try
                    {
                        IUIAutomationElement? element = edits.GetElement(i);
                        if (element == null)
                        {
                            continue;
                        }

                        string? normalized = NormalizeUrl(ReadValue(element));
                        if (normalized == null)
                        {
                            continue;
                        }

                        string? automationId = TryGetString(element, UIA_PropertyIds.UIA_AutomationIdPropertyId);
                        string? name = TryGetString(element, UIA_PropertyIds.UIA_NamePropertyId);
                        if (LooksLikeAddressField(automationId, name))
                        {
                            return normalized;
                        }

                        fallback ??= normalized;
                    }
                    catch
                    {
                        // 页面控件可能在读取过程中被销毁，忽略
                    }
                }

                return fallback;
            }
            catch
            {
                // 窗口关闭、浏览器无响应、权限不足等：返回 null，由标题规则兜底
                return null;
            }
        }

        private static string? ReadValue(IUIAutomationElement element)
        {
            try
            {
                object pattern = element.GetCurrentPattern(UIA_PatternIds.UIA_ValuePatternId);
                if (pattern is IUIAutomationValuePattern valuePattern)
                {
                    return valuePattern.CurrentValue;
                }
            }
            catch
            {
                // 继续尝试属性方式
            }

            try
            {
                return element.GetCurrentPropertyValue(UIA_PropertyIds.UIA_ValueValuePropertyId) as string;
            }
            catch
            {
                return null;
            }
        }

        private static string? TryGetString(IUIAutomationElement element, int propertyId)
        {
            try
            {
                return element.GetCurrentPropertyValue(propertyId) as string;
            }
            catch
            {
                return null;
            }
        }

        private static bool LooksLikeAddressField(string? automationId, string? name)
        {
            string combined = (automationId ?? string.Empty) + " " + (name ?? string.Empty);
            return combined.Contains("omni", StringComparison.OrdinalIgnoreCase)
                || combined.Contains("address", StringComparison.OrdinalIgnoreCase)
                || combined.Contains("url", StringComparison.OrdinalIgnoreCase)
                || combined.Contains("地址", StringComparison.Ordinal);
        }

        private static string? NormalizeUrl(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            string text = value.Trim();
            if (text.Length > 2048)
            {
                text = text[..2048];
            }

            if (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return text;
            }

            if (text.StartsWith("chrome://", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("edge://", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("about:", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (text.Any(char.IsWhiteSpace))
            {
                return null;
            }

            // 地址栏未聚焦时 Chromium 可能不显示 https:// 前缀，这里补全后再解析。
            return DomainLikeRegex.IsMatch(text) ? "https://" + text : null;
        }
    }
}
