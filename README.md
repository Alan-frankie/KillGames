# KillGames

给同学用的 Windows 浏览器游戏自律工具：开机静默自启动，检测到任意浏览器打开 POKI、CrazyGames、4399、7K7K 等在线游戏网站时，按次数升级处置；平时完全隐藏，只有长按 **Alt + Shift + K** 才会唤出控制窗口。

> 仅用于自己或已获得明确同意的设备。程序会拉满系统音量、强制关闭浏览器，并在第 3 次触发时立即重启电脑。

## 功能特性

- **静默自启动**：写入当前用户 Run 注册表项，并尝试注册登录触发的计划任务；启动无窗口、无托盘图标。
- **浏览器游戏检测**：监控所有可见的浏览器顶层窗口，优先用 Windows UI Automation 读取当前标签页地址栏 URL；读取失败时退回窗口标题匹配。
- **三档累计处置**：音量拉满 10 秒后关浏览器 → 立即关浏览器 → 立即重启。
- **完全隐匿**：主窗口默认不创建可见界面；安装目录和进程名伪装成系统组件 `Runtime Broker Monitor`。
- **长按唤出**：按住 `Alt + Shift + K` 约 1.2 秒弹出控制窗口；`Esc` 或关闭按钮仅隐藏。
- **干净退出**：控制窗口里的“关闭并退出”会解除自启动并退出，之后开机不再运行。
- **Defender 排除项**：控制窗口内置“添加 Defender 排除项（需管理员）”按钮，另附 `tools/Add-DefenderExclusion.cmd` 一键脚本；以管理员身份启动时还会静默自动添加，降低被杀软误报的概率。
- **单文件发布**：win-x64 自包含单文件 exe，无需安装 .NET 运行时。

## 处置规则

| 本次开机第几次触发 | 行为 |
| --- | --- |
| 第 1 次 | 默认播放设备音量拉到 100%（同时取消静音）并保持 10 秒，期间被调低会再次拉满；10 秒后关闭触发游戏所在的浏览器，随后恢复原音量与静音状态 |
| 第 2 次 | 立即关闭触发游戏所在的浏览器（进程树） |
| 第 3 次 | 立即重启电脑（`shutdown.exe /r /t 0 /f`） |

补充说明：

- 计数**只保存在内存里**：电脑重启、或控制窗口里点“重置计数”后归零；同一次开机内持续累计。
- 每次只关闭**触发游戏的那个浏览器**（例如 Chrome 触发则关闭全部 `chrome.exe`，不动 Edge）；如果同时有两个不同浏览器都开着游戏，会按扫描顺序各记一次。
- 第 1 次处置结束后会恢复原来的音量/静音状态；没有音频输出设备时只执行 10 秒后关闭浏览器。
- 第 3 次重启后计数自然归零，重新从第 1 次开始。

## 如何唤出与关闭

1. 同时按住 **Alt + Shift + K**，保持约 **1.2 秒**，弹出控制窗口。
2. 窗口操作：
   - **隐藏窗口 (Esc)** / 右上角 X：只隐藏，继续后台监控。
   - **重置计数**：本次开机计数归零。
   - **添加 Defender 排除项（需管理员）**：弹出一次 UAC 授权，自动把安装目录与程序进程加入 Microsoft Defender 排除项；状态行随后变为“Defender 排除项：已添加”。
   - **关闭并退出（解除自启动）**：确认后写入停用标记、删除 Run 项和计划任务，并结束后台进程。之后开机不会再启动。
3. 想重新启用：再次双击 `KillGames.exe`（或安装目录里的 `RuntimeBrokerMonitor.exe`）。

关闭窗口不会退出程序；只有“关闭并退出”才会真正停用。

## 检测方式

- 巡检所有可见的顶层窗口，识别常见浏览器进程：Chrome、Edge、Firefox、Brave、Opera / Opera GX、Vivaldi、Chromium、360 安全/极速浏览器、QQ 浏览器、搜狗浏览器、2345 浏览器、UC、夸克、猎豹、傲游、IE 等。
- 对每个浏览器窗口，用 UI Automation 优先定位地址栏（`omnibox` / `urlbar-input` 等），读取当前 URL。
- **能读到 URL 时只看 URL**：
  - 内置已知游戏域名表：POKI、CrazyGames、Y8、Friv、Miniclip、Kongregate、Armor Games、Coolmath Games、4399、7K7K、2144、3366、17YY、07073、3733、Roblox、Chess.com、Lichess、Krunker、Slither、Agar、Skribbl、Gartic Phone、JKLM、Minecraft 在线版、GeForce NOW、now.gg 等 80+ 域名；
  - 通用域名特征：域名片段包含 `game` / `gaming` / `arcade` / `poki` / `miniclip` / `kongregate` / `friv` / `4399` / `7k7k` / `2144` / `17yy` / `07073` / `3733` / `youxi`，或片段等于 `y8`。
- **读不到 URL 时退回标题匹配**：匹配站点品牌词及 “free online games”“unblocked games”“小游戏”“网页游戏”“h5游戏”“在线小游戏”“双人小游戏”等强特征；命中搜索页标题（如 `poki - Google 搜索`）会主动跳过。
- 每次触发前会间隔 350ms 做**二次确认**，过滤地址栏输入过程、页面跳转瞬间的误判。

> 说明：这不是语义级内容识别，无法保证覆盖“任意在线游戏网站”。已知平台 + 域名特征 + 标题兜底可以覆盖绝大多数网页游戏入口；小众或域名毫无特征的站点可能漏检，标题里带强关键词的普通页面也可能误伤。

## 安装位置与自启动

首次双击 `KillGames.exe` 后，程序会静默复制自身并启动后台实例，**不会出现任何窗口**：

| 项目 | 位置 / 值 |
| --- | --- |
| 安装目录 | `%LocalAppData%\Microsoft\Windows\SystemHealth\` |
| 可执行文件 | `%LocalAppData%\Microsoft\Windows\SystemHealth\RuntimeBrokerMonitor.exe` |
| 进程显示名 | Runtime Broker Monitor |
| 注册表自启动 | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 下的 `RuntimeBrokerMonitor` = `"<安装路径>" --silent` |
| 计划任务 | 任务计划程序根目录 `RuntimeBrokerMonitor`（当前用户登录触发；权限不足时自动降级，仅保留注册表自启动） |
| 运行日志 | `%LocalAppData%\Microsoft\Windows\SystemHealth\monitor.log`（超过约 1.5 MB 自动轮转） |
| 停用标记 | `%LocalAppData%\Microsoft\Windows\SystemHealth\monitor.disabled`（“关闭并退出”时写入，静默启动检测到即退出） |
| Defender 排除标记 | `%LocalAppData%\Microsoft\Windows\SystemHealth\defender_exclusion.ok`（排除项添加成功后写入，仅用于界面状态显示） |

- 以当前用户权限运行（`asInvoker`）；后台启动不弹 UAC，只有主动点击“添加 Defender 排除项”或运行排除脚本时才会弹出一次 UAC。
- 单实例互斥：已有实例运行时，再次双击不会启动第二个进程。
- 每次启动都会重新确认注册表自启动项，尽量保证开机自启不被遗漏。
- 更新版本前，请先在旧版控制窗口里“关闭并退出”，再双击新版 exe。

## 使用步骤

1. 从 [Releases](../../releases/latest) 下载 `KillGames.exe`（或 `KillGames-win-x64.zip` 解压）。
2. 双击运行：没有任何窗口和提示，程序自动复制到本机目录、写入自启动并转入后台。
3. 验证：在任务管理器里可看到 `Runtime Broker Monitor`；或长按 `Alt + Shift + K` 约 1.2 秒打开控制窗口；日志见 `%LocalAppData%\Microsoft\Windows\SystemHealth\monitor.log`。
4. 卸载/停用：长按 `Alt + Shift + K` → “关闭并退出（解除自启动）”。

> 开发完成后未在本机运行测试（按要求“先不要测试”），首次使用请自行按上面步骤验证。

## 防止杀毒软件误报（Defender 排除项）

隐藏自启动、进程伪装、关闭浏览器等行为组合容易触发杀毒软件误报。v1.0.1 起内置 Microsoft Defender 排除项支持：

- **控制窗口按钮**：长按 `Alt + Shift + K` 唤出窗口 → 点击“添加 Defender 排除项（需管理员）”→ 在 UAC 提示中点“是”。程序会静默执行 `Add-MpPreference`，把以下内容加入 Defender 排除项：
  - 目录：`%LocalAppData%\Microsoft\Windows\SystemHealth`
  - 进程：`%LocalAppData%\Microsoft\Windows\SystemHealth\RuntimeBrokerMonitor.exe`
  - 当前运行的 exe（若不在安装目录）
  成功后状态行变为“Defender 排除项：已添加”，并写入 `%LocalAppData%\Microsoft\Windows\SystemHealth\defender_exclusion.ok`。
- **一键脚本**：`tools\Add-DefenderExclusion.cmd`（内部调用 `Add-DefenderExclusion.ps1`），双击后同样通过 UAC 提权添加；可附带要排除的下载文件：
  ```powershell
  tools\Add-DefenderExclusion.cmd -ExtraExePath "C:\Users\你\Downloads\KillGames.exe"
  ```
- **管理员身份启动时自动添加**：若右键“以管理员身份运行” `KillGames.exe`（或安装目录里的 exe），程序会静默添加排除项，不弹额外窗口。
- **手动添加**：Windows 安全中心 → 病毒和威胁防护 → 管理设置 → 排除项 → 添加排除项 → 文件夹，选择 `%LocalAppData%\Microsoft\Windows\SystemHealth`；如仍拦截下载的 `KillGames.exe`，再添加该文件。

注意事项：

- **为什么默认不自动弹 UAC**：修改 Defender 设置必须管理员权限。为保持平时“零窗口”，普通权限启动时不会自动弹 UAC；只有点击按钮、运行脚本或以管理员身份启动时才会添加。
- 仅支持 **Microsoft Defender**。360、火绒、电脑管家、卡巴斯基等第三方杀软有各自的信任区/白名单机制，脚本无法自动修改，请手动把安装目录和 `KillGames.exe` 加入信任区。
- 若 Windows 安全中心的“篡改防护”或组策略拦截，脚本会报告失败，请按“手动添加”操作。
- 如果下载的 `KillGames.exe` 已被隔离，请先从“保护历史记录”中还原/允许，再添加排除项。

## 从源码构建

环境：Windows 10/11 x64、.NET SDK 10。

```powershell
dotnet publish src/KillGames/KillGames.csproj -c Release -o publish
```

产物：`publish/RuntimeBrokerMonitor.exe`（自包含、单文件、约 48 MB）。

依赖：

- `Interop.UIAutomationClient` 10.19041.0（读取浏览器地址栏）
- `NAudio.Wasapi` 2.2.1（Core Audio 音量控制）

## 自动构建与发布

`.github/workflows/build.yml` 在推送到 `main` 或手动触发时：

1. 使用 `windows-latest` + .NET 10 发布单文件 exe；
2. 复制为 `KillGames.exe` 并打包 `KillGames-win-x64.zip`；
3. 按 `KillGames.csproj` 中的 `Version` 创建/更新 Release `v<Version>`，附带 `KillGames.exe`、`KillGames-win-x64.zip` 和 `SHA256SUMS.txt`。

发新版时把 `KillGames.csproj` 里的 `Version`、`FileVersion`、`InformationalVersion` 一起递增即可。

## 已知限制与注意事项

- **杀毒软件误报**：隐藏自启动、进程伪装、关闭浏览器、拉满音量、强制重启等行为组合容易被 Defender 或国产杀软标记为可疑程序。确认信任后可点击控制窗口的“添加 Defender 排除项”或运行 `tools\Add-DefenderExclusion.cmd`；第三方杀软需手动加信任。不要用于非本人设备或未获同意的场景。
- **需要浏览器标签页有声音**：第 1 次只把系统默认播放设备拉到最大；若游戏页静音或浏览器本身被静音，听不到警告声，但 10 秒后仍会关闭浏览器。
- **计划任务权限**：部分非管理员环境下 `schtasks /Create /SC ONLOGON` 会失败，此时自动降级为仅 Run 注册表自启动，不影响开机启动。
- **强制重启权限**：标准交互式用户默认可以执行 `shutdown /r`；若被组策略限制导致重启失败，会记录在日志中。
- **地址栏读取失效的回退**：浏览器大版本更新可能改变 UI Automation 结构，读取不到 URL 时会自动退回标题匹配，漏检率会上升。
- **仅监控浏览器窗口**：不拦截桌面客户端游戏，不修改 hosts/DNS，不阻断网络。
- **不是安全对抗软件**：计数保存在内存中，通过任务管理器结束进程可以绕过当次计数（下次开机仍会自启动）。它的目标是提高自律成本，而不是防止被刻意绕过。

## License

[MIT](LICENSE)
