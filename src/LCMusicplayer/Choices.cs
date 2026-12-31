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

    [Description("夜曲紫 / Nocturne")]
    Nocturne = 8,

    [Description("余烬橙 / Ember")]
    Ember = 9,

    [Description("电极绿 / Volt")]
    Volt = 10,

    [Description("深海青 / Abyss")]
    Abyss = 11,

    [Description("霜白 / Glacier")]
    Glacier = 12,

    [Description("羊皮纸 / Parchment")]
    Parchment = 13,

    [Description("环境 · 冰川 / Glacier Cave")]
    GlacierCave = 14,

    [Description("环境 · 地狱 / Inferno")]
    Inferno = 15,

    [Description("环境 · 星海 / Astral")]
    Astral = 16,

    [Description("环境 · 幽林 / Verdant")]
    Verdant = 17,

    [Description("环境 · 沙海 / Dunes")]
    Dunes = 18,

    [Description("环境 · 霓虹雨 / Neon Rain")]
    NeonRain = 19,
}

/// <summary>
/// 本模组 Dock 歌词带的显示方式。按播放进度驱动，四种模式共用同一份逐字时间轴；
/// 逐字渐变与打字机是 1.4.0 新增，经典整行保留原有观感。
/// </summary>
public enum LyricDisplayMode
{
    [Description("经典整行 / Classic")]
    Classic = 0,

    [Description("逐字显示 / Progressive")]
    Progressive = 1,

    [Description("逐字渐变 / Karaoke")]
    Karaoke = 2,

    [Description("打字机 / Typewriter")]
    Typewriter = 3,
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
    /// <summary>配置里的主题枚举换成真正的调色板；越界值回落到极光蓝。</summary>
    internal static UiTheme ToTheme(this ThemeChoice choice)
    {
        int index = (int)choice;
        UiTheme[] all = UiTheme.All;
        if (index < 0 || index >= all.Length)
        {
            return UiTheme.Aurora;
        }

        // All 改为惰性属性后槽位不会再是 null，这里仍留一道保险：万一未来又出现
        // 漏初始化的槽位，回落 Aurora 而不是把 null 一路传进渲染层。
        UiTheme? picked = all[index];
        return picked != null ? picked : UiTheme.Aurora;
    }

    /// <summary>
    /// 主题在配置里的枚举值反查。<see cref="ThemeChoice"/> 的数值与 <see cref="UiTheme.All"/>
    /// 的下标严格一一对应，所以按引用比对一次即可，新增主题不用再维护一长串 if。
    /// </summary>
    internal static ThemeChoice ToChoice(this UiTheme theme)
    {
        UiTheme[] all = UiTheme.All;
        for (int i = 0; i < all.Length; i++)
        {
            if (ReferenceEquals(all[i], theme))
            {
                return (ThemeChoice)i;
            }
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
