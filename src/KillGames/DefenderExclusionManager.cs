using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using System.Text;

namespace KillGames;

internal sealed record ExclusionResult(bool Ok, string Message);

/// <summary>
/// Windows Defender 排除项管理：
/// - 程序以管理员身份运行时（安装/启动），静默添加安装目录与进程排除项，不弹任何窗口；
/// - 普通权限运行时不主动弹 UAC，保持后台完全静默；
/// - 用户在控制窗口点击按钮时，才请求一次管理员授权（UAC）并添加排除项；
/// - 成功后写入 defender_exclusion.ok 标记，供界面显示状态。
/// </summary>
internal static class DefenderExclusionManager
{
    private const string MarkerFileName = "defender_exclusion.ok";
    private const int SilentTimeoutMs = 30000;
    private const int ElevatedTimeoutMs = 60000;

    public static string MarkerPath(AppPaths paths) => Path.Combine(paths.InstallDir, MarkerFileName);

    public static bool IsRecorded(AppPaths paths)
    {
        try
        {
            return File.Exists(MarkerPath(paths));
        }
        catch
        {
            return false;
        }
    }

    public static bool IsAdministrator()
    {
        try
        {
            using WindowsIdentity identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 仅当当前进程已是管理员且标记不存在时，静默尝试添加；普通权限直接跳过，不触发 UAC。
    /// </summary>
    public static void TryAddSilently(AppPaths paths, string? extraExePath = null)
    {
        if (IsRecorded(paths) || !IsAdministrator())
        {
            return;
        }

        try
        {
            string script = BuildScript(paths, extraExePath);
            bool ok = RunHidden(script, SilentTimeoutMs, out string output) && IsRecorded(paths);
            if (ok)
            {
                Logger.Info("已静默添加 Windows Defender 排除项: " + paths.InstallDir);
            }
            else
            {
                Logger.Info("静默添加 Windows Defender 排除项未成功（可在控制窗口手动添加）: " + Flatten(output));
            }
        }
        catch (Exception ex)
        {
            Logger.Error("静默添加 Windows Defender 排除项异常", ex);
        }
    }

    /// <summary>用户主动点击“添加 Defender 排除项”时调用：弹出一次 UAC，成功后写标记。</summary>
    public static ExclusionResult AddWithElevation(AppPaths paths)
    {
        try
        {
            string script = BuildScript(paths, Environment.ProcessPath);
            string encoded = Encode(script);

            var psi = new ProcessStartInfo(
                "powershell.exe",
                $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand {encoded}")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
                CreateNoWindow = true,
            };

            using Process? process = Process.Start(psi);
            if (process == null)
            {
                return new ExclusionResult(false, "无法启动管理员授权进程。");
            }

            if (!process.WaitForExit(ElevatedTimeoutMs))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                    // ignore
                }

                return new ExclusionResult(false, "等待管理员操作超时，未确认排除项是否添加。");
            }

            int exitCode;
            try
            {
                exitCode = process.ExitCode;
            }
            catch
            {
                exitCode = -1;
            }

            bool marker = IsRecorded(paths);
            Logger.Info($"管理员添加 Defender 排除项结果: exit={exitCode}, marker={marker}");

            if (exitCode == 0 && marker)
            {
                return new ExclusionResult(
                    true,
                    "已添加 Windows Defender 排除项：\n\n" +
                    paths.InstallDir + "\n" +
                    paths.InstallExe + "\n\n" +
                    "若之后仍被拦截，请检查“篡改防护”、第三方杀毒软件，或按 README 手动添加。");
            }

            return new ExclusionResult(
                false,
                "未能添加排除项。可能原因：\n" +
                "· “篡改防护”或系统策略拦截；\n" +
                "· Microsoft Defender 服务不可用（例如已安装第三方杀软）；\n" +
                "· PowerShell 或 Defender 模块缺失。\n\n" +
                "可按 README 在 Windows 安全中心手动添加排除项。");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return new ExclusionResult(false, "已取消管理员授权，未修改排除项。");
        }
        catch (Exception ex)
        {
            Logger.Error("请求管理员权限添加 Defender 排除项失败", ex);
            return new ExclusionResult(false, "添加失败：" + ex.Message);
        }
    }

    private static string BuildScript(AppPaths paths, string? extraExePath)
    {
        var sb = new StringBuilder();
        sb.AppendLine("$ErrorActionPreference = 'Stop'");
        sb.AppendLine("try {");
        sb.AppendLine($"  Add-MpPreference -ExclusionPath '{PowerShellQuote(paths.InstallDir)}' -ErrorAction Stop");
        sb.AppendLine($"  Add-MpPreference -ExclusionProcess '{PowerShellQuote(paths.InstallExe)}' -ErrorAction SilentlyContinue");
        sb.AppendLine($"  Add-MpPreference -ExclusionPath '{PowerShellQuote(paths.InstallExe)}' -ErrorAction SilentlyContinue");

        if (!string.IsNullOrWhiteSpace(extraExePath)
            && !string.Equals(extraExePath, paths.InstallExe, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(extraExePath, paths.InstallDir, StringComparison.OrdinalIgnoreCase))
        {
            sb.AppendLine($"  Add-MpPreference -ExclusionPath '{PowerShellQuote(extraExePath)}' -ErrorAction SilentlyContinue");
            sb.AppendLine($"  Add-MpPreference -ExclusionProcess '{PowerShellQuote(extraExePath)}' -ErrorAction SilentlyContinue");
        }

        sb.AppendLine($"  $marker = '{PowerShellQuote(MarkerPath(paths))}'");
        sb.AppendLine("  $dir = Split-Path -Parent $marker");
        sb.AppendLine("  if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }");
        sb.AppendLine("  Set-Content -LiteralPath $marker -Value ('ok ' + (Get-Date -Format o)) -Encoding ASCII");
        sb.AppendLine("  exit 0");
        sb.AppendLine("} catch {");
        sb.AppendLine("  exit 1");
        sb.AppendLine("}");
        return sb.ToString();
    }

    private static string Encode(string script)
    {
        return Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
    }

    private static string PowerShellQuote(string value)
    {
        return value.Replace("'", "''");
    }

    private static bool RunHidden(string script, int timeoutMs, out string output)
    {
        output = string.Empty;
        var psi = new ProcessStartInfo(
            "powershell.exe",
            $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand {Encode(script)}")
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

        string flat = text.Replace("\r", " ").Replace("\n", " ").Trim();
        return flat.Length <= 240 ? flat : flat[..240] + "…";
    }
}
