using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using LethalConfig;
using LethalConfig.ConfigItems;
using LethalConfig.ConfigItems.Options;

namespace LCMusicplayer.Compat;

/// <summary>
/// LethalConfig 的接入层。主题色、渐入渐出这些「玩家会想当场调一下」的项交给它，
/// 这里只负责把配置项登记成下拉菜单 / 勾选框 / 滑块，玩家在游戏「设置 → Mods → LCMusicplayer」里就能改。
/// </summary>
internal static class LethalConfigCompat
{
    /// <summary>LethalConfig 的插件 GUID。</summary>
    internal const string LethalConfigGuid = "ainavt.lc.lethalconfig";

    /// <summary>LethalConfig 是否已安装。</summary>
    internal static bool Enabled { get; private set; }

    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
    internal static void Initialize(ConfigEntry<ModLanguage> language, ConfigEntry<ThemeChoice> theme, ConfigEntry<bool> fadeEnabled, ConfigEntry<float> fadeSeconds, ConfigEntry<float> cardScale)
    {
        try
        {
            Enabled = Chainloader.PluginInfos.ContainsKey(LethalConfigGuid);
        }
        catch (Exception)
        {
            Enabled = false;
        }

        if (!Enabled)
        {
            Plugin.Log?.LogInfo(Loc.T("未检测到 LethalConfig：主题色、渐入渐出、卡片大小只能在配置文件里改。", "LethalConfig not found: theme color, fades and card scale can only be changed in the config file."));
            return;
        }

        try
        {
            LethalConfigBridge.Register(language, theme, fadeEnabled, fadeSeconds, cardScale);
            Plugin.Log?.LogInfo(Loc.T("已在 LethalConfig 登记「主题色」「切歌渐入渐出」「渐入渐出时长」「正在播放卡片大小比例」。", "Registered in LethalConfig: theme color, fade transitions, fade duration and now-playing card scale."));
        }
        catch (Exception ex)
        {
            Enabled = false;
            Plugin.Log?.LogWarning(Loc.T($"LethalConfig 登记失败，主题色、渐入渐出与卡片大小回到配置文件里改：{ex.Message}", $"LethalConfig registration failed; change theme color, fades and card scale in the config file instead: {ex.Message}"));
        }
    }
}

/// <summary>真正引用 LethalConfig 类型的隔离类，未安装时不会被加载。</summary>
internal static class LethalConfigBridge
{
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
    internal static void Register(ConfigEntry<ModLanguage> language, ConfigEntry<ThemeChoice> theme, ConfigEntry<bool> fadeEnabled, ConfigEntry<float> fadeSeconds, ConfigEntry<float> cardScale)
    {
        Assembly assembly = Assembly.GetExecutingAssembly();

        EnumDropDownOptions languageOptions = new EnumDropDownOptions
        {
            Section = Loc.T("通用", "General"),
            Name = Loc.T("语言", "Language"),
            Description = Loc.T("界面与提示的语言。改完需要重启游戏才生效。", "Language of the interface and the toasts. Restart the game to apply it."),
            RequiresRestart = true,
        };

        LethalConfigManager.AddConfigItem(
            new EnumDropDownConfigItem<ModLanguage>(language, languageOptions),
            assembly);

        EnumDropDownOptions themeOptions = new EnumDropDownOptions
        {
            Section = Loc.T("外观", "Appearance"),
            Name = Loc.T("主题色", "Theme color"),
            Description = Loc.T("给 Dock 栏上色，五套任选：极光蓝 / Aurora、经典金 / Classic、樱花红 / Sakura、薄荷青 / Mint、黑曜石 / Obsidian。", "Colors the dock bar. Five presets: Aurora, Classic, Sakura, Mint, Obsidian."),
            RequiresRestart = false,
        };

        LethalConfigManager.AddConfigItem(
            new EnumDropDownConfigItem<ThemeChoice>(theme, themeOptions),
            assembly);

        BoolCheckBoxOptions fadeOptions = new BoolCheckBoxOptions
        {
            Section = Loc.T("播放", "Playback"),
            Name = Loc.T("切歌渐入渐出", "Fade transitions"),
            Description = Loc.T("每首歌开头淡入、结尾淡出，关掉就是直接硬切。", "Fade in at the start and fade out at the end; turn it off to cut straight into the next song."),
            RequiresRestart = false,
        };

        LethalConfigManager.AddConfigItem(
            new BoolCheckBoxConfigItem(fadeEnabled, fadeOptions),
            assembly);

        FloatSliderOptions secondsOptions = new FloatSliderOptions
        {
            Section = Loc.T("播放", "Playback"),
            Name = Loc.T("渐入渐出时长（秒）", "Fade duration (seconds)"),
            Description = Loc.T("开头淡入、结尾淡出各占多少秒，默认 3 秒。", "How many seconds the fade in and the fade out take. Defaults to 3."),
            Min = 0f,
            Max = 15f,
            RequiresRestart = false,
        };

        LethalConfigManager.AddConfigItem(
            new FloatSliderConfigItem(fadeSeconds, secondsOptions),
            assembly);

        FloatSliderOptions cardScaleOptions = new FloatSliderOptions
        {
            Section = Loc.T("外观", "Appearance"),
            Name = Loc.T("正在播放卡片大小比例", "Now-playing card scale"),
            Description = Loc.T("右上角正在播放卡片的缩放比例，1 是默认大小。屏幕大就调大，嫌挡视线就调小。", "Scale of the now-playing card in the top right corner; 1 is the default size."),
            Min = 0.5f,
            Max = 2.5f,
            RequiresRestart = false,
        };

        LethalConfigManager.AddConfigItem(
            new FloatSliderConfigItem(cardScale, cardScaleOptions),
            assembly);
    }
}
