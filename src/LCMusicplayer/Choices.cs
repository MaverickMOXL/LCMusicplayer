using System;
using System.ComponentModel;

namespace LCMusicplayer;

/// <summary>
/// 主题色配置的取值。写成枚举而不是字符串，是为了让 LethalConfig 直接渲染成下拉菜单：
/// 每一项的显示文本取自 <see cref="DescriptionAttribute"/>，中文名在前、英文原名在后。
/// </summary>
public enum ThemeChoice
{
    [Description("极光蓝 / Aurora")]
    Aurora = 0,

    [Description("经典金 / Classic")]
    Classic = 1,

    [Description("樱花红 / Sakura")]
    Sakura = 2,

    [Description("薄荷青 / Mint")]
    Mint = 3,

    [Description("黑曜石 / Obsidian")]
    Obsidian = 4,

    [Description("深空黑 / Deep Dark")]
    DeepDark = 5,

    [Description("达尔库拉 / Darcula")]
    Darcula = 6,

    [Description("虚幻蓝 / Unreal")]
    Unreal = 7,
}

/// <summary>一首放完之后怎么接下一首。同样交给 LethalConfig 下拉选择，游戏里也能用热键循环切换。</summary>
public enum PlayMode
{
    [Description("单曲播放 / Play once")]
    PlayOnce = 0,

    [Description("单曲循环 / Repeat one")]
    RepeatOne = 1,

    [Description("随机播放 / Shuffle")]
    Shuffle = 2,

    [Description("顺序播放 / Sequential")]
    Sequential = 3,
}

/// <summary>枚举与内部数据结构之间的换算。</summary>
internal static class Choices
{
    /// <summary>配置里的主题枚举换成真正的调色板。</summary>
    internal static UiTheme ToTheme(this ThemeChoice choice)
    {
        return choice switch
        {
            ThemeChoice.Classic => UiTheme.Classic,
            ThemeChoice.Sakura => UiTheme.Sakura,
            ThemeChoice.Mint => UiTheme.Mint,
            ThemeChoice.Obsidian => UiTheme.Obsidian,
            ThemeChoice.DeepDark => UiTheme.DeepDark,
            ThemeChoice.Darcula => UiTheme.Darcula,
            ThemeChoice.Unreal => UiTheme.Unreal,
            _ => UiTheme.Aurora
        };
    }

    /// <summary>主题在配置里的枚举值反查。</summary>
    internal static ThemeChoice ToChoice(this UiTheme theme)
    {
        if (string.Equals(theme.Id, "classic", StringComparison.Ordinal))
        {
            return ThemeChoice.Classic;
        }

        if (string.Equals(theme.Id, "sakura", StringComparison.Ordinal))
        {
            return ThemeChoice.Sakura;
        }

        if (string.Equals(theme.Id, "mint", StringComparison.Ordinal))
        {
            return ThemeChoice.Mint;
        }

        if (string.Equals(theme.Id, "obsidian", StringComparison.Ordinal))
        {
            return ThemeChoice.Obsidian;
        }

        if (string.Equals(theme.Id, "deepdark", StringComparison.Ordinal))
        {
            return ThemeChoice.DeepDark;
        }

        if (string.Equals(theme.Id, "darcula", StringComparison.Ordinal))
        {
            return ThemeChoice.Darcula;
        }

        if (string.Equals(theme.Id, "unreal", StringComparison.Ordinal))
        {
            return ThemeChoice.Unreal;
        }

        return ThemeChoice.Aurora;
    }

    /// <summary>切歌模式的中文名，用在 Dock 底栏提示里。</summary>
    internal static string Label(this PlayMode mode)
    {
        return mode switch
        {
            PlayMode.PlayOnce => Loc.T("单曲播放", "Play once"),
            PlayMode.RepeatOne => Loc.T("单曲循环", "Repeat one"),
            PlayMode.Shuffle => Loc.T("随机播放", "Shuffle"),
            _ => Loc.T("顺序播放", "Sequential")
        };
    }

    /// <summary>卡片副标题：一句话说清这个模式的脾气，写在模式名下面当补充说明。</summary>
    internal static string Hint(this PlayMode mode)
    {
        return mode switch
        {
            PlayMode.PlayOnce => Loc.T("放完这首就停", "Stops after this one"),
            PlayMode.RepeatOne => Loc.T("这首听完再来一遍", "Repeats this one forever"),
            PlayMode.Shuffle => Loc.T("下一首随机挑", "Picks a random next song"),
            _ => Loc.T("按列表往下放", "Walks down the list")
        };
    }

    /// <summary>
    /// 卡片左边的符号：切换模式时没有封面可用，就在封面格子里放一个字符。
    /// 这里刻意只用常见符号，emoji 在游戏自带的字体里容易变成方块。
    /// </summary>
    internal static string Icon(this PlayMode mode)
    {
        return mode switch
        {
            PlayMode.PlayOnce => "1",
            PlayMode.RepeatOne => "↻",
            PlayMode.Shuffle => "⇄",
            _ => "≡"
        };
    }

    /// <summary>按热键循环切换切歌模式：单曲播放 → 单曲循环 → 随机播放 → 顺序播放 → 回到单曲播放。</summary>
    internal static PlayMode Next(this PlayMode mode)
    {
        return mode switch
        {
            PlayMode.PlayOnce => PlayMode.RepeatOne,
            PlayMode.RepeatOne => PlayMode.Shuffle,
            PlayMode.Shuffle => PlayMode.Sequential,
            _ => PlayMode.PlayOnce
        };
    }
}
