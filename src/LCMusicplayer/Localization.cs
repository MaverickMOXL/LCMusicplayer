using System.ComponentModel;
using UnityEngine;

namespace LCMusicplayer;

/// <summary>
/// 模组的语言开关。改完要重开游戏：配置项的描述文本是绑定那一刻求值的，
/// 中途换语言只会让面板上的文字和已经画出来的界面各说各话。
/// </summary>
public enum ModLanguage
{
    /// <summary>跟随系统语言。</summary>
    [Description("自动 / Auto")]
    Auto = 0,

    /// <summary>简体中文。</summary>
    [Description("简体中文 / Chinese")]
    Chinese = 1,

    /// <summary>英文。</summary>
    [Description("English")]
    English = 2,
}

/// <summary>
/// 本地化取词。文案就在调用处中英并排写（<see cref="T"/>），不做字符串表：
/// 一是漏词当场就能看见，二是改文案时两种语言摆在一起，不会只改了一半。
/// 语言只在 Awake 最前面定一次，运行期不变——这样所有缓存过的文本（曲目计数、
/// 主题名、占位提示）都不用跟着切语言重建。
/// </summary>
internal static class Loc
{
    /// <summary>配置里选的那一项；选「自动」时这里仍是 Auto，真正落地的结果看 <see cref="English"/>。</summary>
    internal static ModLanguage Choice { get; private set; } = ModLanguage.Auto;

    /// <summary>本次运行是不是走英文。</summary>
    internal static bool English { get; private set; }

    /// <summary>是不是走中文。给 <c>UiTheme.DisplayName(bool chinese)</c> 这类现成接口用。</summary>
    internal static bool Chinese => !English;

    /// <summary>定下本次运行的语言。</summary>
    internal static void Set(ModLanguage choice)
    {
        Choice = choice;
        switch (choice)
        {
            case ModLanguage.Chinese:
                English = false;
                break;
            case ModLanguage.English:
                English = true;
                break;
            default:
                English = !SystemPrefersChinese();
                break;
        }
    }

    /// <summary>取一句文案：中文在前，英文在后。</summary>
    internal static string T(string chinese, string english)
    {
        return English ? english : chinese;
    }

    /// <summary>
    /// 「自动」时看系统语言。没去读游戏内的语言设置，是因为那边的接口要走 Assembly-CSharp 的
    /// 反射、版本一换就可能失效；而中文玩家的系统语言基本都是中文，真想指定的直接在配置里选。
    /// </summary>
    private static bool SystemPrefersChinese()
    {
        switch (Application.systemLanguage)
        {
            case SystemLanguage.Chinese:
            case SystemLanguage.ChineseSimplified:
            case SystemLanguage.ChineseTraditional:
                return true;
            default:
                return false;
        }
    }
}
