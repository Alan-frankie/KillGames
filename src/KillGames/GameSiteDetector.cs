using System.Text.RegularExpressions;

namespace KillGames;

internal sealed record SiteMatch(string Target, string Reason);

/// <summary>
/// 游戏站点判定：
/// 1) URL 模式（优先）：已知游戏域名 + 域名特征词；
/// 2) 标题模式（仅当拿不到 URL 时兜底）：站点品牌词 + 强特征短语。
/// 能拿到 URL 时不再看标题，避免“在视频网站看游戏视频/在搜索引擎搜 poki”被误伤。
/// </summary>
internal static class GameSiteDetector
{
    private static readonly string[] KnownDomains =
    {
        // 国际网页游戏平台
        "poki.com", "poki.cn", "crazygames.com", "crazygames.cn", "y8.com", "friv.com",
        "friv4school.com", "miniclip.com", "kongregate.com", "armorgames.com", "newgrounds.com",
        "coolmathgames.com", "agame.com", "girlsgogames.com", "gamesgames.com", "silvergames.com",
        "lagged.com", "gamepix.com", "plays.org", "cargames.com", "pacogames.com",
        "gamedistribution.com", "addictinggames.com", "itch.io", "kbhgames.com", "andkon.com",

        // 国内网页游戏平台
        "4399.com", "4399.cn", "7k7k.com", "2144.cn", "3366.com", "17yy.com", "07073.com",
        "3733.com", "289.com", "5068.com", "5577.com", "9k9k.com", "87g.com", "37.com",
        "9377.com", "602.com", "49you.com", "wan.qq.com",

        // 在线多人 / IO / 云游戏
        "roblox.com", "chess.com", "lichess.org", "boardgamearena.com", "skribbl.io",
        "garticphone.com", "gartic.io", "jklm.fun", "slither.io", "agar.io", "diep.io",
        "krunker.io", "shellshock.io", "1v1.lol", "paper-io.com", "zombsroyale.io", "surviv.io",
        "starve.io", "moomoo.io", "mope.io", "wings.io", "hole.io", "powerline.io", "splix.io",
        "vanis.io", "florr.io", "arras.io", "generals.io", "bloxd.io", "voxiom.io", "kirka.io",
        "ev.io", "venge.io", "bonk.io", "doblons.io", "hordes.io", "tanx.io", "lordz.io",
        "gats.io", "minecraft.net", "classic.minecraft.net", "now.gg", "geforcenow.com",
        "boosteroid.com",
    };

    // 仅匹配域名 label 中按 - _ 分隔出的片段，避免把 game 当成普通单词的一部分误判。
    private static readonly string[] HostTokens =
    {
        "game", "gaming", "arcade", "poki", "miniclip", "kongregate", "friv",
        "4399", "7k7k", "2144", "17yy", "07073", "3733", "youxi",
    };

    private static readonly Regex BrandRegex = new(
        @"(?<![a-z0-9])(?:poki|crazy\s*games|miniclip|kongregate|armor\s*games|newgrounds|cool\s*math\s*games|girlsgogames|silvergames|gamepix|addicting\s*games|y8|friv|agame|4399|7k7k|2144|17yy|3733|07073|roblox|chess\.com|lichess|skribbl|garticphone|gartic\.io|jklm|itch\.io|now\.gg)(?![a-z0-9])",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly string[] TitleKeywords =
    {
        "free online games", "play online games", "online games -", "online games |", "online games —",
        "unblocked games", "html5 games", "browser games", "flash games", "free games online",
        "play free online", "小游戏", "网页游戏", "h5游戏", "h5 游戏", "双人小游戏", "在线小游戏",
        "小游戏大全", "网页版游戏", "免费在线游戏", "在线游戏平台", "双人游戏", "网页小游戏",
    };

    private static readonly string[] SearchPageHints =
    {
        "google search", "google 搜索", "google搜索", " - search", " - 搜索", "百度搜索", "搜狗搜索",
        "360搜索", "必应搜索", "bing.com", "google.com", "百度一下", "search results", "搜索结果",
    };

    /// <summary>用 URL 判定；不是 http/https 或无法解析时返回 null。</summary>
    public static SiteMatch? MatchUrl(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            return null;
        }

        string text = rawUrl.Trim();
        if (!text.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            text = "https://" + text;
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out Uri? uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return null;
        }

        string host = uri.IdnHost.TrimEnd('.').ToLowerInvariant();
        if (string.IsNullOrEmpty(host) || host.Contains(':'))
        {
            return null;
        }

        foreach (string domain in KnownDomains)
        {
            if (host == domain || host.EndsWith("." + domain, StringComparison.Ordinal))
            {
                return new SiteMatch(host, "已知游戏站点");
            }
        }

        string[] labels = host.Split('.', StringSplitOptions.RemoveEmptyEntries);
        foreach (string label in labels)
        {
            string[] parts = label.Split(new[] { '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string part in parts)
            {
                if (part == "y8")
                {
                    return new SiteMatch(host, "游戏域名特征");
                }

                foreach (string token in HostTokens)
                {
                    if (part.Contains(token, StringComparison.Ordinal))
                    {
                        return new SiteMatch(host, "游戏域名特征");
                    }
                }
            }
        }

        return null;
    }

    /// <summary>拿不到 URL 时用窗口标题兜底。</summary>
    public static SiteMatch? MatchTitle(string? rawTitle)
    {
        if (string.IsNullOrWhiteSpace(rawTitle))
        {
            return null;
        }

        string title = rawTitle.Trim();
        string lower = title.ToLowerInvariant();

        foreach (string hint in SearchPageHints)
        {
            if (lower.Contains(hint, StringComparison.Ordinal))
            {
                return null;
            }
        }

        if (BrandRegex.IsMatch(title))
        {
            return new SiteMatch(Shorten(title, 72), "标题命中游戏站点");
        }

        foreach (string keyword in TitleKeywords)
        {
            if (lower.Contains(keyword, StringComparison.Ordinal))
            {
                return new SiteMatch(Shorten(title, 72), "标题命中游戏关键词");
            }
        }

        return null;
    }

    private static string Shorten(string text, int max)
    {
        return text.Length <= max ? text : text[..(max - 1)] + "…";
    }
}
