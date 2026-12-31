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
    internal static void Initialize(
        ConfigEntry<ModLanguage> language,
        ConfigEntry<ThemeChoice> theme,
        ConfigEntry<bool> fadeEnabled,
        ConfigEntry<float> fadeSeconds,
        ConfigEntry<float> cardScale,
        ConfigEntry<bool> ambientFullscreen,
        ConfigEntry<bool> encodeOnAdd,
        ConfigEntry<bool> dockLyrics,
        ConfigEntry<bool> lyriclibHud,
        ConfigEntry<bool> hudRestyle,
        ConfigEntry<bool> hudHideBackdrop,
        ConfigEntry<LyricDisplayMode> lyricStyle,
        Action openFolderManager)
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
            Plugin.Log?.LogInfo(Loc.T("未检测到 LethalConfig：主题色、渐入渐出、卡片大小只能在配置文件里改，额外曲目文件夹也只能在配置里填路径。", "LethalConfig not found: theme color, fades and card scale can only be changed in the config file, and extra track folders can only be typed into the config file too."));
            return;
        }

        try
        {
            LethalConfigBridge.Register(language, theme, fadeEnabled, fadeSeconds, cardScale, ambientFullscreen, encodeOnAdd, dockLyrics, lyriclibHud, hudRestyle, hudHideBackdrop, lyricStyle, openFolderManager);
            Plugin.Log?.LogInfo(Loc.T("已在 LethalConfig 登记「主题色」「切歌渐入渐出」「渐入渐出时长」「正在播放卡片大小比例」「环境粒子全屏氛围」「额外曲目文件夹管理」「添加文件夹后立即载入曲库」「显示本模组歌词」「显示 Lyriclib 歌词」「接管 Lyriclib HUD 样式」「隐藏接管 HUD 背景」「歌词显示方式」。", "Registered in LethalConfig: theme color, fade transitions, fade duration, now-playing card scale, fullscreen ambient particles, the extra track folder manager, the load-immediately switch, dock lyrics, Lyriclib lyrics, the HUD restyle switch, the HUD backdrop switch and lyric display style."));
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
    internal static void Register(
        ConfigEntry<ModLanguage> language,
        ConfigEntry<ThemeChoice> theme,
        ConfigEntry<bool> fadeEnabled,
        ConfigEntry<float> fadeSeconds,
        ConfigEntry<float> cardScale,
        ConfigEntry<bool> ambientFullscreen,
        ConfigEntry<bool> encodeOnAdd,
        ConfigEntry<bool> dockLyrics,
        ConfigEntry<bool> lyriclibHud,
        ConfigEntry<bool> hudRestyle,
        ConfigEntry<bool> hudHideBackdrop,
        ConfigEntry<LyricDisplayMode> lyricStyle,
        Action openFolderManager)
    {
        Assembly assembly = Assembly.GetExecutingAssembly();

        // 按钮：点了就在游戏里弹出自绘的「额外曲目文件夹管理」窗口，加完文件夹不用退出游戏。
        string folderSection = Loc.T("曲库", "Library");
        string folderButtonText = Loc.T("打开管理界面", "Open manager");

        LethalConfigManager.AddConfigItem(
            new GenericButtonConfigItem(
                folderSection,
                Loc.T("额外曲目文件夹管理", "Manage extra track folders"),
                Loc.T("打开游戏内的管理界面：把别的盘、别的目录里的歌也并进曲库，添加后立刻能播。", "Opens the in-game manager so songs from other drives or folders join the library and play right away."),
                folderButtonText,
                BuildFolderHandler(openFolderManager)),
            assembly);

        BoolCheckBoxOptions encodeOptions = new BoolCheckBoxOptions
        {
            Section = folderSection,
            Name = Loc.T("添加文件夹后立即载入曲库", "Load a folder right after adding it"),
            Description = Loc.T("开着：加完文件夹当场重扫曲库，新歌马上出现在 Dock 里。关掉：只记下文件夹，等下次打开 Dock 或点「立即刷新曲库」才载入。", "On: the library is rescanned as soon as a folder is added, so new songs show up immediately. Off: the folder is only remembered and loaded on the next dock open or after pressing refresh."),
            RequiresRestart = false,
        };

        LethalConfigManager.AddConfigItem(
            new BoolCheckBoxConfigItem(encodeOnAdd, encodeOptions),
            assembly);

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
            Description = Loc.T("给 Dock 栏上色或切换整套环境氛围，共二十套：前十四套为纯配色（含霜白、羊皮纸两套浅色），1.3.0 新增六套环境主题（冰川、地狱、星海、幽林、沙海、霓虹雨），带专属场景氛围层与粒子，改完立即生效。", "Colors the dock bar or switches the whole ambient scene, twenty presets: fourteen palettes (including two light themes) plus six 1.3.0 environment themes (Glacier Cave, Inferno, Astral, Verdant, Dunes, Neon Rain) with their own backdrop and particles, applied immediately."),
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

        BoolCheckBoxOptions ambientFullscreenOptions = new BoolCheckBoxOptions
        {
            Section = Loc.T("外观", "Appearance"),
            Name = Loc.T("环境粒子全屏氛围", "Fullscreen ambient particles"),
            Description = Loc.T("选中环境氛围主题（冰川/地狱/星海/幽林/沙海/霓虹雨）且正在播放音乐时，主题粒子飘满整个屏幕而不只是 Dock 面板周围，淡入淡出与「渐入渐出时长」同步。暂停或没放歌时特效平滑隐去。关掉则粒子只在 Dock 面板附近显示。默认开启。", "With an ambient theme selected (glacier / inferno / astral / verdant / dunes / neon rain) while music is playing, its particles drift across the whole screen instead of just around the dock panel, fading with the same duration as track transitions. Effects fade out smoothly when paused. Turn off to keep particles near the dock only. On by default."),
            RequiresRestart = false,
        };

        LethalConfigManager.AddConfigItem(
            new BoolCheckBoxConfigItem(ambientFullscreen, ambientFullscreenOptions),
            assembly);

        BoolCheckBoxOptions dockLyricsOptions = new BoolCheckBoxOptions
        {
            Section = Loc.T("歌词", "Lyrics"),
            Name = Loc.T("显示本模组歌词", "Show dock lyrics"),
            Description = Loc.T("开关 Dock 底部那条歌词带（当前句 + 下一句）。关掉后 Dock 不再给它留位置，Lyriclib 自己的 HUD 不受影响。默认开启。", "Toggle the dock's lyric band (current and next line). Turning it off reclaims the band's space; Lyriclib's own HUD is unaffected. On by default."),
            RequiresRestart = false,
        };

        LethalConfigManager.AddConfigItem(
            new BoolCheckBoxConfigItem(dockLyrics, dockLyricsOptions),
            assembly);

        BoolCheckBoxOptions lyriclibHudOptions = new BoolCheckBoxOptions
        {
            Section = Loc.T("歌词", "Lyrics"),
            Name = Loc.T("显示 Lyriclib 歌词", "Show Lyriclib lyrics"),
            Description = Loc.T("开关 Lyriclib 自己画在屏幕上的歌词 HUD。关掉后只剩 Dock 上的歌词带，Lyriclib 仍会在后台解析 .lrc 供 Dock 使用。默认开启。", "Toggle the lyric HUD drawn by Lyriclib itself. Turning it off leaves only the dock's lyric band; Lyriclib still parses .lrc files in the background for the dock. On by default."),
            RequiresRestart = false,
        };

        LethalConfigManager.AddConfigItem(
            new BoolCheckBoxConfigItem(lyriclibHud, lyriclibHudOptions),
            assembly);

        BoolCheckBoxOptions hudRestyleOptions = new BoolCheckBoxOptions
        {
            Section = Loc.T("歌词", "Lyrics"),
            Name = Loc.T("接管 Lyriclib HUD 样式", "Restyle Lyriclib HUD"),
            Description = Loc.T("把 Lyriclib 画在屏幕上的歌词 HUD 换成本模组的主题样式（面板 + 逐字卡拉 OK + 进度线，配色跟随主题）。歌词解析与时间轴仍完全由 Lyriclib 负责。关掉则恢复 Lyriclib 原生样式。默认开启。", "Replaces Lyriclib's on-screen lyric HUD with this mod's themed rendering (panel + per-character karaoke + progress line in the current theme). Lyriclib still handles all lyric parsing and timing. Turn off to restore Lyriclib's native look. On by default."),
            RequiresRestart = false,
        };

        LethalConfigManager.AddConfigItem(
            new BoolCheckBoxConfigItem(hudRestyle, hudRestyleOptions),
            assembly);

        BoolCheckBoxOptions hudHideBackdropOptions = new BoolCheckBoxOptions
        {
            Section = Loc.T("歌词", "Lyrics"),
            Name = Loc.T("隐藏接管 HUD 背景", "Hide restyled HUD backdrop"),
            Description = Loc.T("隐藏接管样式 HUD 的深色面板背景：开启后只显示歌词文字、进度线与间奏呼吸点，文字自动换成高亮浅色并加黑色描边，任何场景都清晰醒目。仅在「接管 Lyriclib HUD 样式」开启时有效。默认不隐藏。", "Hides the restyled HUD's dark panel backdrop: only lyric text, the progress line and interlude dots are drawn, with bright text colors and a black outline that stay readable in any scene. Only applies when 'Restyle Lyriclib HUD' is on. Off by default."),
            RequiresRestart = false,
        };

        LethalConfigManager.AddConfigItem(
            new BoolCheckBoxConfigItem(hudHideBackdrop, hudHideBackdropOptions),
            assembly);

        EnumDropDownOptions lyricStyleOptions = new EnumDropDownOptions
        {
            Section = Loc.T("歌词", "Lyrics"),
            Name = Loc.T("歌词显示方式", "Lyric display style"),
            Description = Loc.T("经典整行 / 逐字显示 / 逐字渐变（默认，卡拉 OK 式平滑点亮）/ 打字机（逐字打入带光标）。按同名 .lrc 播放进度驱动，改完立即生效。", "Classic / Progressive / Karaoke (default, smooth per-character glow) / Typewriter (character-by-character with caret). Driven by the matching .lrc timeline, applied immediately."),
            RequiresRestart = false,
        };

        LethalConfigManager.AddConfigItem(
            new EnumDropDownConfigItem<LyricDisplayMode>(lyricStyle, lyricStyleOptions),
            assembly);
    }

    /// <summary>
    /// 把「打开管理界面」包一层：按钮回调跑在 LethalConfig 的事件链里，
    /// 这里一旦漏出异常会把它整个设置页带崩，所以只往外送一条日志。
    /// </summary>
    private static GenericButtonOptions.GenericButtonHandler BuildFolderHandler(Action open)
    {
        return () =>
        {
            try
            {
                open();
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning(Loc.T($"打开额外曲目文件夹管理界面失败：{ex.Message}", $"Failed to open the extra track folder manager: {ex.Message}"));
            }
        };
    }
}
