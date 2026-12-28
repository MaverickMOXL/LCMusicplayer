using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using LCMusicplayer.Compat;
using LCMusicplayer.Music;
using LCMusicplayer.Ui;
using UnityEngine;

namespace LCMusicplayer;

/// <summary>
/// LCMusicplayer：把 LethalVoiceHotkey 里停在屏幕上方的 Dock 音乐栏单独拎出来的模组。
///
/// 只保留「歌单卷轴 + 主题配色」这两件事：曲库里滚一滚选歌，播放键自己绑；
/// 前作五套配色（Aurora / Classic / Sakura / Mint / Obsidian）全部保留、色值一点没改，并同步新增 DeepDark / Darcula / Unreal 三套，现共八套。
/// 按键交给 LethalCompany_InputUtils 管，主题色交给 LethalConfig 管。
/// </summary>
[BepInDependency(InputUtilsCompat.InputUtilsGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(LethalConfigCompat.LethalConfigGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("com.rune580.LethalCompanyInputUtils")]
[BepInDependency("ainavt.lc.lethalconfig", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("Lyriclib", BepInDependency.DependencyFlags.SoftDependency)]
[BepInPlugin(MyPluginInfo.Id, MyPluginInfo.Name, MyPluginInfo.Version)]
[BepInProcess("Lethal Company.exe")]
public class Plugin : BaseUnityPlugin
{
    /// <summary>界面与提示的语言。必须最先绑定：下面所有配置项的描述都按它取词。</summary>
    private ConfigEntry<ModLanguage> _language = null!;

    /// <summary>播放音量。</summary>
    private ConfigEntry<float> _volume = null!;

    /// <summary>一首放完自动接下一首。</summary>
    private ConfigEntry<bool> _autoNext = null!;

    /// <summary>切歌模式：顺序播放 / 单曲循环 / 随机播放。</summary>
    private ConfigEntry<PlayMode> _playMode = null!;

    /// <summary>选中的主题，会写回配置文件；LethalConfig 里那个下拉菜单改的就是它。</summary>
    private ConfigEntry<ThemeChoice> _themeChoice = null!;

    /// <summary>自定义曲库根目录，留空则用插件目录下的 Music。</summary>
    private ConfigEntry<string> _musicFolder = null!;

    /// <summary>打开 Dock 时重新扫一遍文件夹，新丢进去的歌不用重启游戏。</summary>
    private ConfigEntry<bool> _rescanOnOpen = null!;

    /// <summary>切歌时开头淡入、结尾淡出，避免硬切的「啪」声。</summary>
    private ConfigEntry<bool> _fadeEnabled = null!;

    /// <summary>淡入 / 淡出各占多少秒，默认 3 秒。</summary>
    private ConfigEntry<float> _fadeSeconds = null!;

    /// <summary>右上角正在播放卡片的大小比例，1 就是默认比例。</summary>
    private ConfigEntry<float> _cardScale = null!;

    /// <summary>
    /// 额外的曲目文件夹清单：一行一个绝对路径，分号也认。主音乐目录之外再多扫这几个根目录，
    /// 一般是玩家把歌分散在几个盘 / 几个下载目录里的时候用。
    /// </summary>
    private ConfigEntry<string> _extraFolders = null!;

    /// <summary>
    /// 在「额外曲目文件夹管理」里加完文件夹之后要不要立刻重扫曲库。
    /// 只管「加完是否立刻刷新」这一步；关掉也不会漏掉新歌，下次打开 Dock 或点刷新照样载入。
    /// </summary>
    private ConfigEntry<bool> _encodeOnAdd = null!;

    private TrackLibrary _library = null!;
    private TrackPlayer _player = null!;
    private DockBarView _dock = null!;

    /// <summary>额外曲目文件夹的管理窗口，从 LethalConfig 的按钮打开。</summary>
    private FolderManagerView _folderView = null!;

    /// <summary>封面 / 歌名 / 作者的读取器，读盘在后台线程，解码回主线程。</summary>
    private CoverProvider _covers = null!;

    /// <summary>右上角「正在播放」卡片。</summary>
    private NowPlayingToast _toast = null!;

    /// <summary>触控板那类小增量滚轮攒到一格才动，避免一次滚动跳好几首。</summary>
    private float _wheelAccum;

    /// <summary>上一帧是否已经成功把播放状态推给了 Lyriclib，用于停止时收尾。</summary>
    private bool _lyricPushed;

    /// <summary>上一帧 Lyriclib 是否可用，只在状态翻转时打一行日志。</summary>
    private bool _lyricAvailable;

    /// <summary>上一次推送歌词的曲目路径，换歌时才重拼提示文字。</summary>
    private string _lyricPath = string.Empty;

    /// <summary>当前曲目的文件名（不带扩展名），换歌时才取一次，别每帧去切路径。</summary>
    private string _lyricFileName = string.Empty;

    /// <summary>距离上一次推歌词攒了多少秒，攒够一个间隔才真正调一次 Lyriclib。</summary>
    private float _lyricClock = LyricPushInterval;

    /// <summary>
    /// 推歌词的间隔（秒）。Lyriclib 的外部时钟 1.5 秒收不到推送才过期，原来每帧调一次反射
    /// 纯属浪费：每帧至少一次 MethodInfo.Invoke 加两次 double 装箱，60 帧就是几十次。
    /// 现在 0.04 秒一次（25Hz），歌词行本来就是百毫秒级的精度，肉眼一点差别都没有。
    /// </summary>
    private const float LyricPushInterval = 0.04f;

    /// <summary>当前曲目缺歌词时的提示，随曲目生成一次。</summary>
    private string _lyricMissingText = string.Empty;

    /// <summary>暂停 / 停播多久之后把歌词收起来（秒），0 表示从不收起。</summary>
    private ConfigEntry<float> _lyricIdleHide = null!;

    /// <summary>歌词已经多久没跟着播放了（秒，不受 timeScale 影响，暂停时照样在走）。</summary>
    private float _lyricIdleSeconds;

    /// <summary>歌词带当前的不透明度：1 完全显示，0 完全收起，中间是渐隐途中的值。</summary>
    private float _lyricAlpha = 1f;

    /// <summary>歌词是否已经被彻底收起来了，只在状态翻转时去调一次 Lyriclib 的总开关。</summary>
    private bool _lyricHidden;

    /// <summary>渐隐 / 渐显用时（秒）。等待多久可配，这段过渡固定：太快像闪屏，太慢像卡住。</summary>
    private const float LyricFadeSeconds = 0.45f;

    /// <summary>Awake 里从旧版（中文键名）配置抄下来的原始值，只用来给新键做一次性继承。</summary>
    private Dictionary<string, string> _legacySettings = new();

    internal static ManualLogSource Log { get; private set; } = null!;

    /// <summary>
    /// 把 cfg 文件里现有的键值原样读一份。BepInEx 的 ConfigFile 只暴露已经 Bind 过的项，
    /// 旧中文键在 0.1.9 里不再 Bind，只能自己扫文件，才能把值搬给新键。
    /// </summary>
    private void LoadLegacySnapshot()
    {
        try
        {
            string path = Config.ConfigFilePath;
            if (!File.Exists(path))
            {
                return;
            }

            string section = string.Empty;
            foreach (string rawLine in File.ReadAllLines(path))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";"))
                {
                    continue;
                }

                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    section = line.Substring(1, line.Length - 2).Trim();
                    continue;
                }

                int eq = line.IndexOf('=');
                if (eq <= 0)
                {
                    continue;
                }

                string key = line.Substring(0, eq).Trim();
                string value = line.Substring(eq + 1).Trim().Trim('"');
                _legacySettings[$"{section}/{key}"] = value;
            }
        }
        catch (Exception ex)
        {
            Log?.LogWarning($"读取旧配置失败，跳过继承：{ex.Message}");
        }
    }

    /// <summary>
    /// 0.1.8 的配置键名全是中文，0.1.9 起键名跟着语言走。升级上来的玩家文件里只有旧的中文键，
    /// 所以新键读到的会是默认值：这里把旧值搬过来，只有新键还在默认值时才动手，玩家自己设过的优先。
    /// </summary>
    private void InheritLegacy<T>(ConfigEntry<T> entry, string legacySection, string legacyName)
    {
        if (!_legacySettings.TryGetValue($"{legacySection}/{legacyName}", out var raw) || string.IsNullOrEmpty(raw))
        {
            return;
        }

        if (!object.Equals(entry.Value, entry.DefaultValue))
        {
            return;
        }

        try
        {
            entry.Value = TomlTypeConverter.ConvertToValue<T>(raw);
            Log?.LogInfo($"配置继承：{legacySection}/{legacyName} -> {entry.Definition.Section}/{entry.Definition.Key} = {entry.BoxedValue}");
        }
        catch (Exception ex)
        {
            Log?.LogWarning($"配置继承失败 {legacySection}/{legacyName}：{ex.Message}");
        }
    }

    private void Awake()
    {
        Log = Logger;

        // 0.1.8 的配置键名全是中文，0.1.9 起键名跟着语言走；先把文件里还没绑定的原始值抄一份，
        // 下面每绑一项就从旧中文键里继承一次，免得升级后玩家的设置（尤其是音乐文件夹）掉回默认值。
        LoadLegacySnapshot();


        // 语言项自己不能跟着语言改键名：键名一变，读到的就是默认值，永远切不过去。
        // 所以它的键固定成 General / Language，只有描述写成中英并排。
        _language = Config.Bind(
            "General",
            "Language",
            ModLanguage.Auto,
            "自动 / Auto：跟随系统语言；简体中文 / Chinese；English。改完需要重启游戏。 / "
            + "Auto follows your system language; pick Chinese or English to override it. Restart the game after changing this.");
        InheritLegacy(_language, "通用", "语言");
        Loc.Set(_language.Value);
        _lyricMissingText = Loc.T("歌词：这一首没有 .lrc 歌词", "Lyrics: no .lrc file for this one");

        _volume = Config.Bind(Loc.T("播放", "Playback"), Loc.T("音量", "Volume"), 0.35f, Loc.T("0 到 1 之间，改完立即生效。默认 0.35，不压过游戏音效。", "0 to 1, applied immediately. Defaults to 0.35 so it never drowns out the game audio."));
        _autoNext = Config.Bind(Loc.T("播放", "Playback"), Loc.T("自动下一首", "Auto next track"), true, Loc.T("一首播完自动接着放下一首；关掉就播完即停。", "Play the next track automatically; turn it off to stop after each song."));
        _playMode = Config.Bind(Loc.T("播放", "Playback"), Loc.T("切歌模式", "Play mode"),
            PlayMode.Sequential,
            Loc.T("顺序播放 / 单曲播放 / 单曲循环 / 随机播放。也可以用「切换切歌模式」热键循环切。", "Sequential / play once / repeat one / shuffle. The cycle play mode hotkey flips through them in game."));
        _themeChoice = Config.Bind(Loc.T("外观", "Appearance"), Loc.T("主题色", "Theme color"),
            ThemeChoice.Aurora,
            Loc.T("给 Dock 栏上色：极光蓝 / Aurora、经典金 / Classic、樱花红 / Sakura、薄荷青 / Mint、黑曜石 / Obsidian、深空黑 / Deep Dark、达尔库拉 / Darcula、虚幻蓝 / Unreal。装了 LethalConfig 就能在游戏里直接选。", "Colors the dock bar: Aurora, Classic, Sakura, Mint, Obsidian, Deep Dark, Darcula or Unreal. With LethalConfig installed you can pick it in game."));
        _musicFolder = Config.Bind(Loc.T("曲库", "Library"), Loc.T("音乐文件夹", "Music folder"), string.Empty, Loc.T("留空表示使用插件目录下的 LCMusicplayer/Music。也可以填绝对路径，例如 D:/Music/LethalCompany。", "Leave empty to use LCMusicplayer/Music next to the plugin. An absolute path such as D:/Music/LethalCompany also works."));
        _rescanOnOpen = Config.Bind(Loc.T("曲库", "Library"), Loc.T("打开时重新扫描", "Rescan on open"), true, Loc.T("每次打开 Dock 都重新读一遍文件夹，新加的歌不用重启游戏。", "Rescan the folder every time the dock opens, so newly added songs show up without a restart."));
        _extraFolders = Config.Bind(Loc.T("曲库", "Library"), Loc.T("额外曲目文件夹", "Extra track folders"), string.Empty, Loc.T("主音乐目录之外还想扫的文件夹，一行一个绝对路径（分号也认），例如 D:/Music/Extra。装了 LethalConfig 就能在游戏里用按钮加，不用手写。", "Extra folders to scan besides the main music folder: one absolute path per line (semicolons also work), such as D:/Music/Extra. With LethalConfig installed you can add them in game with a button."));
        _encodeOnAdd = Config.Bind(Loc.T("曲库", "Library"), Loc.T("添加文件夹后立即载入曲库", "Load a folder right after adding it"), true, Loc.T("在「额外曲目文件夹管理」里加完文件夹就立刻重扫曲库，新歌马上能在 Dock 里看到、直接播放。关掉的话只记下清单，等下次打开 Dock 或点「立即刷新曲库」才载入。只是扫描登记，不转码、不复制任何文件。", "Rescan the library right after a folder is added in the folder manager, so new tracks appear in the dock and play immediately. Turn it off to only save the list and load it when the dock opens next or when you press Refresh. Scanning only: nothing is transcoded or copied."));
        _fadeEnabled = Config.Bind(Loc.T("播放", "Playback"), Loc.T("切歌渐入渐出", "Fade transitions"),
            true,
            Loc.T("开播时音量从 0 淡入，一首歌结束前再淡出，切歌不再「啪」一下硬切。默认开启。", "Fade in from silence and fade out before the track ends, so switching songs no longer clicks. On by default."));
        _fadeSeconds = Config.Bind(Loc.T("播放", "Playback"), Loc.T("渐入渐出时长（秒）", "Fade duration (seconds)"),
            3f,
            Loc.T("开头淡入、结尾淡出各占多少秒，默认 3 秒。填 0.1 以下的极小值等于关掉。", "How many seconds the fade in and the fade out take. Defaults to 3; anything below 0.1 is effectively off."));
        _lyricIdleHide = Config.Bind(Loc.T("歌词", "Lyrics"), Loc.T("暂停后自动收起歌词的等待秒数", "Hide lyrics after pause (seconds)"),
            5f,
            Loc.T("音乐暂停或停播这么久之后，歌词自动渐隐消失，直到再次播放才淡回来。默认 5 秒；填 0 表示从不收起。", "Pause the music for this long and the lyrics fade away until the next track starts. Defaults to 5; 0 never hides them."));
        _cardScale = Config.Bind(Loc.T("外观", "Appearance"), Loc.T("正在播放卡片大小比例", "Now-playing card scale"),
            1f,
            Loc.T("右上角正在播放卡片的缩放比例，1 等于现在的默认大小。屏幕大看不清就调高（最大 2.5），嫌挡视线就调低（最小 0.5）。实际大小还会跟着屏幕分辨率自动缩放。", "Scale of the now-playing card in the top right corner; 1 is the default size. Raise it (max 2.5) on big screens, lower it (min 0.5) if it blocks your view. Resolution scaling still applies on top of this."));

        // 0.1.8 的键名是中文，这里按「新键还是默认值才搬」的规矩继承一遍。
        InheritLegacy(_volume, "播放", "音量");
        InheritLegacy(_autoNext, "播放", "自动下一首");
        InheritLegacy(_playMode, "播放", "切歌模式");
        InheritLegacy(_themeChoice, "外观", "主题色");
        InheritLegacy(_musicFolder, "曲库", "音乐文件夹");
        InheritLegacy(_rescanOnOpen, "曲库", "打开时重新扫描");
        InheritLegacy(_fadeEnabled, "播放", "切歌渐入渐出");
        InheritLegacy(_fadeSeconds, "播放", "渐入渐出时长（秒）");
        InheritLegacy(_lyricIdleHide, "歌词", "暂停后自动收起歌词的等待秒数");
        InheritLegacy(_cardScale, "外观", "正在播放卡片大小比例");

        _library = new TrackLibrary(ResolveMusicFolder());

        // 额外目录要在第一次扫描之前就告诉曲库，否则首轮扫出来的歌会比配置少几首，
        // 得等到玩家打开一次 Dock 才补齐。这里只登记清单，不额外触发一次扫描。
        _library.SetExtraFolders(ParseExtraFolders(_extraFolders.Value));
        _library.Scan();

        _player = new TrackPlayer(this, Logger);
        _player.Volume = Mathf.Clamp01(_volume.Value);
        ApplyFade();

        // 卡片自己会 Tick 封面读取器，但停播时也要跟着收，所以放在这里统一管。
        _covers = new CoverProvider(Logger);
        _toast = new NowPlayingToast(_covers) { Scale = _cardScale.Value };

        // 「开始播放一首歌」只在这里挂一次，所有播放入口（热键、滚轮、自动下一首、随机）都会经过它。
        _player.TrackStarted += OnTrackStarted;

        _dock = new DockBarView(_library, _player, _themeChoice.Value.ToTheme());

        // 额外曲目文件夹管理窗口：LethalConfig 那个按钮点开的就是它。
        _folderView = new FolderManagerView(_library, _extraFolders, _encodeOnAdd);
        _folderView.SetTheme(_themeChoice.Value.ToTheme());

        // Dock 右上角那个下拉菜单选完只做一件事：写回配置。主题从此只有「外观 / 主题色」一个来源。
        _dock.ThemePicked = choice => _themeChoice.Value = choice;

        _volume.SettingChanged += (_, _) => ApplyVolume();
        _themeChoice.SettingChanged += (_, _) => ApplyTheme();
        _playMode.SettingChanged += (_, _) => OnPlayModeChanged();
        _fadeEnabled.SettingChanged += (_, _) => ApplyFade();
        _fadeSeconds.SettingChanged += (_, _) => ApplyFade();
        _cardScale.SettingChanged += (_, _) => ApplyCardScale();

        // 清单被改（管理界面写回，或玩家直接改配置文件）：先交给曲库，再按开关决定要不要立刻重扫。
        _extraFolders.SettingChanged += (_, _) => OnExtraFoldersChanged();

        // Dock 里的文案是每帧现取词的，这里只要把 Loc 换掉再重算一次热键提示，界面当场就跟着变语言。
        // 配置面板里的键名和说明是绑定时生成的，那一块仍然要重启游戏才会重生成。
        _language.SettingChanged += (_, _) =>
        {
            Loc.Set(_language.Value);
            _lyricMissingText = Loc.T("歌词：这一首没有 .lrc 歌词", "Lyrics: no .lrc file for this one");
            RefreshHints();
        };

        // 先把按键交给 InputUtils，再拼底栏提示：顺序反了提示会一直停在「未检测到 InputUtils」。
        InputUtilsCompat.Initialize();
        LethalConfigCompat.Initialize(_language, _themeChoice, _fadeEnabled, _fadeSeconds, _cardScale, _encodeOnAdd, () => _folderView.Open());

        ApplyTheme();
        RefreshHints();

        Log.LogInfo(Loc.English
            ? $"{MyPluginInfo.Name} {MyPluginInfo.Version} loaded. Library {_library.Tracks.Count} tracks, folder {_library.Folder}, "
              + $"theme {_dock.Theme.DisplayName(false)}, InputUtils {(InputUtilsCompat.HasKeybinds ? "connected" : "not connected")}, "
              + $"language English (option {Loc.Choice})."
            : $"{MyPluginInfo.Name} {MyPluginInfo.Version} 已加载，曲库 {_library.Tracks.Count} 首，目录 {_library.Folder}，"
              + $"主题 {_dock.Theme.DisplayName(true)}，InputUtils {(InputUtilsCompat.HasKeybinds ? "已接入" : "未接入")}，"
              + $"语言 简体中文（配置项 {Loc.Choice}）。");
    }

    private void Update()
    {
        if (_dock == null)
        {
            return;
        }

        // 音量只在配置变动时写一次（见 SettingChanged）：每帧重复写 AudioSource.volume
        // 会白跑一次原生调用，属于看不见的开销。淡入淡出是例外，它本来就要逐帧微调，
        // 但只在首尾几秒生效，中间那段算出来不变会自动跳过赋值。
        _player.Tick();

        // 卡片的计时与封面读取都挂在它自己身上，Dock 关着也照样更新。
        _toast.Tick();
        _dock.Tick(Time.deltaTime);
        _folderView?.Tick(Time.deltaTime);
        UpdateLyrics();
        UpdateLyricFade();

        if (_player.ConsumeFinished())
        {
            // 单曲播放：这首放完就停在原地，既不重播也不接下一首。
            // 单独的「自动下一首」开关在这里让位于模式本身——选了单曲播放就是要它停。
            if (_playMode.Value != PlayMode.PlayOnce && _autoNext.Value)
            {
                AdvanceAndPlay();
            }
        }

        HandleKeybinds();
        HandleMouseWheel();
    }

    private void OnGUI()
    {
        if (_dock == null)
        {
            return;
        }

        // 分辨率换算比例每帧只刷一次：没换分辨率就是个整数比较，后面几百次绘制都读缓存。
        DockDraw.RefreshUnit();

        // 管理界面打开时把 Dock 让出去：它会整屏压暗，底下的 Dock 既看不见，
        // 也会抢在它前面吃掉鼠标按下——同一块区域点一次触发两个动作，很难看。
        if (_folderView != null && _folderView.IsOpen)
        {
            _folderView.Draw();
            return;
        }

        _dock.Draw();

        // 卡片跟 Dock 是两个独立的东西：Dock 收起来时也该看得到「换了什么歌」。
        // 只在重绘事件里画，Layout / 鼠标事件画了等于白画；没有卡片时连这一层都不进。
        if (Event.current.type == EventType.Repaint && _toast.IsVisible)
        {
            _toast.Draw(_dock.Assets, _dock.Theme);
        }
    }

    private void OnDestroy()
    {
        _player?.Stop();
        LyriclibCompat.Clear();

        if (_player != null)
        {
            _player.TrackStarted -= OnTrackStarted;
        }

        // 卡片自建的纹理和封面缓存都是 HideAndDontSave 的，不主动销毁就会跟着场景泄漏。
        _toast?.Dispose();
        _covers?.Release();
        _folderView?.Dispose();
    }

    /// <summary>
    /// 歌词的唯一入口：把当前曲目 / 播放位置 / 总时长推给 Lyriclib，让它自己解析 .lrc、算当前句，
    /// 再把算好的当前句和下一句拿回来交给 Dock 显示。Lyriclib 还会顺带在自己的 HUD 上显示歌词。
    ///
    /// Lyriclib 的外部时钟 1.5 秒收不到推送就过期，所以暂停时也继续推（时间冻结不变），
    /// 这样暂停时歌词不会闪没。
    /// </summary>
    private void UpdateLyrics()
    {
        bool available = LyriclibCompat.IsAvailable;
        if (available != _lyricAvailable)
        {
            _lyricAvailable = available;
            Log.LogInfo(available
                ? Loc.T("歌词：已接上 Lyriclib 公开 API，歌词随播放显示。", "Lyrics: Lyriclib public API connected, lyrics follow playback.")
                : Loc.T("歌词：未检测到 Lyriclib，装好并启用后会自动接上。", "Lyrics: Lyriclib not found; it hooks up automatically once installed and enabled."));
        }

        if (!available)
        {
            _lyricPushed = false;
            _dock.LyricLine = string.Empty;
            _dock.LyricNextLine = string.Empty;
            _dock.LyricPlaceholder = Loc.T("歌词：未检测到已启用的 Lyriclib", "Lyrics: no enabled Lyriclib found");
            return;
        }

        string path = _player.CurrentPath;
        if (string.IsNullOrEmpty(path))
        {
            if (_lyricPushed)
            {
                _lyricPushed = false;
                LyriclibCompat.Clear();
            }

            _dock.LyricLine = string.Empty;
            _dock.LyricNextLine = string.Empty;
            _dock.LyricPlaceholder = Loc.T("歌词：选一首歌开始播放", "Lyrics: pick a song to start playing");
            return;
        }

        string fileName;
        if (!string.Equals(path, _lyricPath, StringComparison.OrdinalIgnoreCase))
        {
            // 换歌时才切一次文件名、拼这段说明文字，避免每帧建新字符串。
            _lyricPath = path;
            _lyricFileName = Path.GetFileNameWithoutExtension(path);
            fileName = _lyricFileName;
            _lyricMissingText = Loc.T("歌词：" + fileName + " 没有同名 .lrc 歌词", "Lyrics: " + fileName + " has no matching .lrc file");

            // 换歌算一次「人还在」，收起计时重新开始；新歌立刻推一次，别等下一个间隔。
            _lyricIdleSeconds = 0f;
            _lyricClock = LyricPushInterval;
        }
        else
        {
            fileName = _lyricFileName;
        }

        // 反射推送 + 读四个属性是有成本的，攒够间隔才做一次；中间这几帧直接返回，
        // Dock 上留着上一次拿到的句子，视觉上完全看不出来。
        _lyricClock += Time.unscaledDeltaTime;
        if (_lyricClock < LyricPushInterval)
        {
            return;
        }

        _lyricClock = 0f;

        LyriclibCompat.Push(path, _player.PositionSeconds, _player.DurationSeconds, fileName);
        _lyricPushed = true;

        if (!LyriclibCompat.IsLyricsReady)
        {
            _dock.LyricLine = string.Empty;
            _dock.LyricNextLine = string.Empty;
            _dock.LyricPlaceholder = Loc.T("歌词：Lyriclib 正在初始化", "Lyrics: Lyriclib is starting up");
            return;
        }

        _dock.LyricLine = LyriclibCompat.CurrentLine;
        _dock.LyricNextLine = LyriclibCompat.NextLine;

        _dock.LyricPlaceholder = LyriclibCompat.HasLyrics ? Loc.T("歌词：等前奏结束…", "Lyrics: waiting for the intro to end...") : _lyricMissingText;
    }

    /// <summary>
    /// 播放停下来（暂停、播完不走下一首、换歌卡在加载）超过配置的等待秒数，就把歌词淡出去，
    /// 直到玩家再次播放为止。判断依据是「此刻没有在播放」，而不是「按过暂停键」，
    /// 所以玩家挂了机、切到别的窗口回来，也不会看到屏幕上一直挂着一行字。
    ///
    /// 计时用 unscaledDeltaTime：游戏内按 Esc 或读盘时 timeScale 是 0，普通 deltaTime 会冻住。
    /// </summary>
    private void UpdateLyricFade()
    {
        float wait = _lyricIdleHide.Value;
        bool playing = _player.IsPlaying;

        if (playing)
        {
            _lyricIdleSeconds = 0f;
        }
        else
        {
            _lyricIdleSeconds += Time.unscaledDeltaTime;
        }

        // wait <= 0：玩家把这个功能关了，歌词就一直留着。
        bool keepVisible = playing || wait <= 0f || _lyricIdleSeconds < wait;
        float target = keepVisible ? 1f : 0f;

        _lyricAlpha = Mathf.MoveTowards(_lyricAlpha, target, Time.unscaledDeltaTime / LyricFadeSeconds);
        _dock.LyricAlpha = _lyricAlpha;

        // Dock 上那条歌词带是我们自己画的，透明度直接控制；Lyriclib 自己的 HUD 是它画的，
        // 只能通过公开 API 一起收，否则 Dock 淡没了、屏幕中间还挂着一行。只在翻转时各调一次。
        if (keepVisible)
        {
            if (_lyricHidden)
            {
                _lyricHidden = false;
                LyriclibCompat.SetVisible(true);
            }
        }
        else if (!_lyricHidden && _lyricAlpha <= 0.01f)
        {
            _lyricHidden = true;
            LyriclibCompat.SetVisible(false);
        }
    }

    /// <summary>
    /// 热键全部来自 InputUtils，键位是玩家自己在「设置 → 按键绑定」里绑的。
    /// 这里只处理标记位，不碰任何键名，也就没有任何硬编码键位。
    /// </summary>
    private void HandleKeybinds()
    {
        if (InputKeybinds.TakeToggleDock())
        {
            ToggleDock();
        }

        if (InputKeybinds.TakePrevious())
        {
            StepSelection(-1, true);
        }

        if (InputKeybinds.TakeNext())
        {
            StepSelection(1, true);
        }

        if (InputKeybinds.TakePlayPause())
        {
            TogglePlayPause();
        }

        if (InputKeybinds.TakePlayMode())
        {
            CyclePlayMode();
        }
    }

    /// <summary>
    /// 播放 / 暂停热键：Dock 开着就作用于选中项；收起时按住也能暂停 / 继续当前这首，
    /// 还没有任何曲目在放就直接播放当前选中项，热键在任何界面下都有反应。
    /// </summary>
    private void TogglePlayPause()
    {
        if (_dock.IsOpen)
        {
            _dock.TogglePlaySelected();
            return;
        }

        if (_player.IsPlaying)
        {
            _player.Pause();
        }
        else if (_player.IsPaused)
        {
            _player.Resume();
        }
        else
        {
            PlaySelected();
        }
    }

    /// <summary>
    /// Dock 开着的时候，鼠标滚轮只负责翻选中项：滚一下挪一格，绝不碰播放。
    /// 数值统一从 <see cref="MouseWheelInput"/> 取，读不到就静默失效，不会每帧抛异常。
    /// </summary>
    private void HandleMouseWheel()
    {
        if (!_dock.IsOpen || _dock.IsMenuOpen)
        {
            _wheelAccum = 0f;
            return;
        }

        float raw = MouseWheelInput.Read();
        if (Mathf.Approximately(raw, 0f))
        {
            return;
        }

        int notches;
        if (Mathf.Abs(raw) >= 10f)
        {
            // 一格通常是 ±120；一帧里给了很大的数也最多认三格，避免一次跳掉半个歌单。
            notches = Mathf.Clamp(Mathf.RoundToInt(raw / 120f), -3, 3);
            if (notches == 0)
            {
                notches = raw > 0f ? 1 : -1;
            }

            _wheelAccum = 0f;
        }
        else
        {
            // 触控板之类的小增量先攒着，攒够一格再动。
            _wheelAccum += raw;
            notches = (int)_wheelAccum;
            if (notches != 0)
            {
                _wheelAccum -= notches;
            }

            notches = Mathf.Clamp(notches, -3, 3);
        }

        if (notches == 0)
        {
            return;
        }

        StepSelection(notches, false);
    }

    /// <summary>
    /// 上下换选中项。热键（<paramref name="switchPlayback"/> = true）不管 Dock 开没开都生效，
    /// 并且直接切到那一首开始播；滚轮传 false，只在 Dock 打开时翻选中项，绝不触发播放。
    ///
    /// 随机播放模式下热键换歌不走列表顺序，而是从全部曲目里随手挑一首（挑到的不会是当前这首），
    /// 也就是「随机列表 + 手动切歌」的用法；上一首和下一首一样都是随机挑，
    /// 因为随机列表本来就没有前后可言。滚轮不受影响，仍然只是移动选中项。
    /// </summary>
    private void StepSelection(int delta, bool switchPlayback)
    {
        if (!switchPlayback && !_dock.IsOpen)
        {
            return;
        }

        if (_library.Tracks.Count == 0)
        {
            return;
        }

        if (switchPlayback && _playMode.Value == PlayMode.Shuffle)
        {
            PlayRandom();
            return;
        }

        _dock.MoveSelection(delta);

        if (switchPlayback)
        {
            PlaySelected();
        }
    }

    private void ToggleDock()
    {
        if (_dock.IsOpen)
        {
            _dock.Hide();
            return;
        }

        if (_rescanOnOpen.Value)
        {
            _library.Scan();
        }

        _dock.Show();
    }

    /// <summary>一首放完后的去向，按当前切歌模式走。</summary>
    private void AdvanceAndPlay()
    {
        switch (_playMode.Value)
        {
            case PlayMode.PlayOnce:
                // Update 里已经拦掉单曲播放，这里只做兜底：不重播、不换歌。
                return;

            case PlayMode.RepeatOne:
                if (!string.IsNullOrEmpty(_player.CurrentPath))
                {
                    _player.Play(_player.CurrentPath);
                }
                else
                {
                    PlaySelected();
                }

                return;

            case PlayMode.Shuffle:
                PlayRandom();
                return;

            default:
                _dock.MoveSelection(1);
                PlaySelected();
                return;
        }
    }

    private void PlayRandom()
    {
        int total = _library.Tracks.Count;
        if (total == 0)
        {
            return;
        }

        int current = _dock.SelectedIndex;
        int pick = UnityEngine.Random.Range(0, total);
        if (total > 1 && pick == current)
        {
            pick = (pick + 1) % total;
        }

        _dock.SelectIndex(pick);
        PlaySelected();
    }

    private void PlaySelected()
    {
        TrackLibrary.Track? track = _dock.Selected;
        if (track != null)
        {
            _player.Play(track.Path);
        }
    }

    /// <summary>热键循环切换切歌模式，写回配置，底栏提示同步刷新。</summary>
    private void CyclePlayMode()
    {
        _playMode.Value = _playMode.Value.Next();
    }

    /// <summary>
    /// 切歌模式变了：不管来自热键循环切还是 LethalConfig 里直接改，都刷一次底栏提示，
    /// 并在右上角弹一张模式卡片，让玩家不用盯着配置面板也知道现在是哪个模式。
    /// </summary>
    private void OnPlayModeChanged()
    {
        RefreshHints();

        if (_toast == null)
        {
            return;
        }

        PlayMode mode = _playMode.Value;
        _toast.ShowNotice(mode.Label(), mode.Hint(), mode.Icon());
    }

    private void ApplyTheme()
    {
        _dock.SetTheme(_themeChoice.Value.ToTheme());

        // 管理窗口复用的是同一套 Dock 配色，换主题时一起换，别让它停在旧颜色上。
        _folderView?.SetTheme(_themeChoice.Value.ToTheme());
    }

    /// <summary>
    /// 把「额外曲目文件夹」配置里的那串清单拆成路径数组。换行、分号、竖线都当分隔符，
    /// 顺手去掉两头的空白和可能被一起粘进来的引号；空行直接丢掉。真正的合法性校验在曲库那边做。
    /// </summary>
    private static string[] ParseExtraFolders(string raw)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return System.Array.Empty<string>();
        }

        string[] parts = raw.Split(
            new[] { '\n', '\r', ';', '|' },
            System.StringSplitOptions.RemoveEmptyEntries);

        List<string> folders = new List<string>(parts.Length);
        for (int i = 0; i < parts.Length; i++)
        {
            string entry = parts[i].Trim().Trim('"');
            if (entry.Length > 0)
            {
                folders.Add(entry);
            }
        }

        return folders.ToArray();
    }

    /// <summary>
    /// 额外目录清单变了：先把清单交给曲库（它只记路径，不读盘），
    /// 再按「添加文件夹后立即载入曲库」这个开关决定要不要当场重扫一次。
    ///
    /// 开着就立刻 Refresh：新歌毫秒级进 Dock，点一下就能播，不需要重启也不需要转码；
    /// 关着就只留清单，等下次打开 Dock 或者玩家点「立即刷新曲库」时再扫。
    /// </summary>
    private void OnExtraFoldersChanged()
    {
        _library.SetExtraFolders(ParseExtraFolders(_extraFolders.Value));

        if (!_encodeOnAdd.Value)
        {
            return;
        }

        _library.Refresh();
    }

    private void ApplyVolume()
    {
        _player.Volume = Mathf.Clamp01(_volume.Value);
    }

    /// <summary>把「开关 + 秒数」两项配置合成播放器要的一个参数；关掉时传 0，等于不做渐变。</summary>
    private void ApplyFade()
    {
        if (_player == null)
        {
            return;
        }

        bool fadeOn = _fadeEnabled.Value && _fadeSeconds.Value > 0.05f;
        _player.FadeSeconds = fadeOn ? Mathf.Clamp(_fadeSeconds.Value, 0.1f, 30f) : 0f;
    }

    /// <summary>同步卡片缩放比例，改完下一次画卡片就按新大小来。</summary>
    private void ApplyCardScale()
    {
        if (_toast == null)
        {
            return;
        }

        _toast.Scale = _cardScale.Value;
    }

    /// <summary>播放器通知「开始播新的一首」：让右上角卡片出场。</summary>
    private void OnTrackStarted(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        // 元数据里没读到歌名时用文件名兜底，别让卡片第一行空着。
        _toast.Show(path, Path.GetFileNameWithoutExtension(path));
    }

    private void RefreshHints()
    {
        // 玩家自己绑的键位不需要提示；切歌模式会随配置变化而更新，所以留个空壳让值保持最新。
        // 想重新显示时取消下面这行的注释即可。
        _dock.Hints = string.Empty;
    }

    private string ResolveMusicFolder()
    {
        string configured = _musicFolder.Value == null ? string.Empty : _musicFolder.Value.Trim();
        if (configured.Length > 0)
        {
            return Environment.ExpandEnvironmentVariables(configured);
        }

        return Path.Combine(Paths.PluginPath, "LCMusicplayer", "Music");
    }
}
