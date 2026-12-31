using System;
using System.Reflection;
using UnityEngine;

namespace LCMusicplayer.Compat;

/// <summary>
/// Lyriclib 的接入层。歌词解析、时间轴、HUD 显示全都交给 Lyriclib，这里只做两件事：
/// 1) 每帧把「正在放哪个文件 / 放到第几秒 / 总长多少」推给它（LyriclibApi.PushPlayback）；
/// 2) 把 Lyriclib 算出来的当前句、下一句读回来，交给 Dock 显示。
///
/// 全程走反射：LCMusicplayer 不硬依赖 Lyriclib 的 DLL，没装或者版本对不上就静默降级，
/// 绝不抛异常、绝不卡帧。
/// </summary>
internal static class LyriclibCompat
{
    /// <summary>Lyriclib 公开 API 的完整类型名。</summary>
    private const string ApiTypeName = "Lyriclib.LyriclibApi";

    /// <summary>找类失败后的重试间隔（秒）。Lyriclib 现在是软依赖，加载顺序不保证。</summary>
    private const float RetryInterval = 5f;

    private static bool _bound;
    private static bool _available;
    private static float _nextRetryAt;
    private static int _failures;

    private static MethodInfo? _pushPlayback;
    private static MethodInfo? _clearPlayback;
    private static PropertyInfo? _isLyricsReady;
    private static PropertyInfo? _hasLyrics;
    private static PropertyInfo? _currentLine;
    private static PropertyInfo? _nextLine;

    /// <summary>SetLyricsVisible(bool)：Lyriclib 自己那块 HUD 的总开关，老版本可能没有这个方法。</summary>
    private static MethodInfo? _setVisible;

    /// <summary>
    /// 属性读取的强类型委托：绑定时用 CreateDelegate 把 public static getter 直接编译成
    /// Func&lt;T&gt;，之后每次读取都是一次普通静态调用——零反射查找、零 bool/double 装箱分配。
    /// 老版本的 PropertyInfo 留着兜底，签名编译不出来时退回反射读取。
    /// </summary>
    private static Func<bool>? _getIsLyricsReady;
    private static Func<bool>? _getHasLyrics;
    private static Func<string>? _getCurrentLine;
    private static Func<string>? _getNextLine;
    private static Func<double>? _getPlaybackTime;
    private static Func<string>? _getLyricPath;
    private static Func<bool>? _getOverlayShown;

    private static PropertyInfo? _playbackTime;
    private static PropertyInfo? _lyricPath;
    private static PropertyInfo? _overlayShown;

    // PushPlayback 是每帧调的，参数数组复用，免得每帧都 new 一个 object[]。
    private static readonly object?[] PushArgs = new object?[4];

    // SetLyricsVisible 只在显隐翻转时调，参数数组同样复用。
    private static readonly object?[] VisibleArgs = new object?[1];

    /// <summary>Lyriclib 是否可用（找得到类、签名也对得上）。</summary>
    internal static bool IsAvailable
    {
        get
        {
            Ensure();
            return _available;
        }
    }

    /// <summary>Lyriclib 的歌词引擎是否已经初始化完成。</summary>
    internal static bool IsLyricsReady => Read(_getIsLyricsReady, _isLyricsReady);

    /// <summary>当前曲目是否真的解析出了歌词。</summary>
    internal static bool HasLyrics => Read(_getHasLyrics, _hasLyrics);

    /// <summary>当前该唱的那一句。</summary>
    internal static string CurrentLine => Read(_getCurrentLine, _currentLine);

    /// <summary>下一句，用于 Dock 上的小字提示。</summary>
    internal static string NextLine => Read(_getNextLine, _nextLine);

    /// <summary>
    /// Lyriclib 算好的播放位置（已含它配置里的同步偏移）。读不到或不在播放时返回 -1，
    /// 调用方据此退回自己的播放时钟。
    /// </summary>
    internal static double PlaybackTime
    {
        get
        {
            if (_getPlaybackTime != null && IsAvailable)
            {
                try
                {
                    return _getPlaybackTime();
                }
                catch (Exception ex)
                {
                    Fail(ex);
                    return -1.0;
                }
            }

            if (_playbackTime == null || !IsAvailable)
            {
                return -1.0;
            }

            try
            {
                return _playbackTime.GetValue(null, null) is double t ? t : -1.0;
            }
            catch (Exception ex)
            {
                Fail(ex);
                return -1.0;
            }
        }
    }

    /// <summary>Lyriclib 当前实际在用的 .lrc 路径；没有就返回空串。</summary>
    internal static string LyricPath => Read(_getLyricPath, _lyricPath);

    /// <summary>
    /// Lyriclib 这帧「本想显示自己的 HUD 吗」。接管样式时它就是我们判断「外部音乐源正在放歌」的依据：
    /// 它对 auto-detect 到的播放返回 true。老版本没有这个成员就返回 false，不影响主体功能。
    /// </summary>
    internal static bool OverlayShown => Read(_getOverlayShown, _overlayShown);

    /// <summary>
    /// 把播放状态推给 Lyriclib。播放中（含暂停）应每帧调用；Lyriclib 侧的时钟 1.5 秒收不到推送就会过期。
    /// </summary>
    internal static void Push(string audioPath, double timeSeconds, double durationSeconds, string displayName)
    {
        if (string.IsNullOrEmpty(audioPath) || !IsAvailable || _pushPlayback == null)
        {
            return;
        }

        PushArgs[0] = audioPath;
        PushArgs[1] = timeSeconds;
        PushArgs[2] = durationSeconds;
        PushArgs[3] = displayName;

        try
        {
            _pushPlayback.Invoke(null, PushArgs);
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    /// <summary>停止播放时调用：让 Lyriclib 收起 HUD、清空当前曲目。</summary>
    internal static void Clear()
    {
        if (!IsAvailable || _clearPlayback == null)
        {
            return;
        }

        try
        {
            _clearPlayback.Invoke(null, null);
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    /// <summary>
    /// 收起 / 放开 Lyriclib 自己那块歌词 HUD。Dock 上的歌词带由我们自己的透明度控制，
    /// 但 Lyriclib 的 HUD 是它自己画的，只能靠这个总开关一起收，否则 Dock 收起来了、
    /// 屏幕中间还挂着一行字。老版本 Lyriclib 没有这个方法，那就只收 Dock 那一条。
    /// </summary>
    internal static void SetVisible(bool visible)
    {
        if (!IsAvailable || _setVisible == null)
        {
            return;
        }

        VisibleArgs[0] = visible;

        try
        {
            _setVisible.Invoke(null, VisibleArgs);
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    private static void Ensure()
    {
        if (_bound)
        {
            return;
        }

        if (Time.realtimeSinceStartup < _nextRetryAt)
        {
            return;
        }

        _nextRetryAt = Time.realtimeSinceStartup + RetryInterval;

        Type? api = FindApiType();
        if (api == null)
        {
            return;
        }

        _pushPlayback = api.GetMethod(
            "PushPlayback",
            BindingFlags.Public | BindingFlags.Static,
            null,
            new[] { typeof(string), typeof(double), typeof(double), typeof(string) },
            null);

        _clearPlayback = api.GetMethod(
            "ClearPlayback",
            BindingFlags.Public | BindingFlags.Static,
            null,
            Type.EmptyTypes,
            null);

        _isLyricsReady = api.GetProperty("IsLyricsReady", BindingFlags.Public | BindingFlags.Static);
        _hasLyrics = api.GetProperty("HasLyrics", BindingFlags.Public | BindingFlags.Static);
        _currentLine = api.GetProperty("CurrentLine", BindingFlags.Public | BindingFlags.Static);
        _nextLine = api.GetProperty("NextLine", BindingFlags.Public | BindingFlags.Static);
        _setVisible = api.GetMethod(
            "SetLyricsVisible",
            BindingFlags.Public | BindingFlags.Static,
            null,
            new[] { typeof(bool) },
            null);

        // 下面三个是 HUD 样式接管用的「增强成员」，缺了就退回旧行为，不进 complete 判断。
        _playbackTime = api.GetProperty("PlaybackTime", BindingFlags.Public | BindingFlags.Static);
        _lyricPath = api.GetProperty("CurrentLyricPath", BindingFlags.Public | BindingFlags.Static);
        _overlayShown = FindLyricsType()?.GetProperty("IsOverlayVisible", BindingFlags.Public | BindingFlags.Static);

        // 把 public static getter 编译成强类型委托：之后所有读取都是普通静态调用，
        // 没有反射查找，也没有 bool/double 的装箱分配。编译不出来（签名不符等）就
        // 留 null，读取路径自动退回 PropertyInfo 反射，行为不变只是慢一点。
        _getIsLyricsReady = MakeGetter<bool>(_isLyricsReady);
        _getHasLyrics = MakeGetter<bool>(_hasLyrics);
        _getCurrentLine = MakeGetter<string>(_currentLine);
        _getNextLine = MakeGetter<string>(_nextLine);
        _getPlaybackTime = MakeGetter<double>(_playbackTime);
        _getLyricPath = MakeGetter<string>(_lyricPath);
        _getOverlayShown = MakeGetter<bool>(_overlayShown);

        // SetLyricsVisible 是后加的成员，缺了不影响歌词主体功能，所以不进 complete 判断。
        bool complete = _pushPlayback != null
                        && _clearPlayback != null
                        && _isLyricsReady != null
                        && _hasLyrics != null
                        && _currentLine != null
                        && _nextLine != null;

        _bound = true;
        _available = complete;

        if (!complete)
        {
            Plugin.Log?.LogWarning(Loc.T("装到了 Lyriclib，但公开 API 签名对不上（需要 2.0.0 及以上），歌词功能停用。", "Lyriclib is installed but its public API signature does not match (2.0.0+ required); lyrics are disabled."));
        }
    }

    private static Type? FindApiType()
    {
        // 最常见的情况：Lyriclib.dll 已经加载，按程序集限定名直接取。
        try
        {
            Type? direct = Type.GetType(ApiTypeName + ", Lyriclib", false);
            if (direct != null)
            {
                return direct;
            }
        }
        catch (Exception)
        {
            // 程序集名被改过之类，退到全量扫描。
        }

        try
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type[] types;
                try
                {
                    types = assemblies[i].GetTypes();
                }
                catch (Exception)
                {
                    continue;
                }

                for (int j = 0; j < types.Length; j++)
                {
                    Type type = types[j];
                    if (type != null && string.Equals(type.FullName, ApiTypeName, StringComparison.Ordinal))
                    {
                        return type;
                    }
                }
            }
        }
        catch (Exception)
        {
            // 取不到就当作没装，下次再试。
        }

        return null;
    }

    /// <summary>Lyriclib 内部引擎类型（Lyriclib.Lyrics.LyriclibLyrics），只用于读 IsOverlayVisible 这类增强状态。</summary>
    private static Type? FindLyricsType()
    {
        try
        {
            Type? direct = Type.GetType("Lyriclib.Lyrics.LyriclibLyrics, Lyriclib", false);
            if (direct != null)
            {
                return direct;
            }
        }
        catch (Exception)
        {
            // 程序集名被改过之类，退到全量扫描。
        }

        try
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type[] types;
                try
                {
                    types = assemblies[i].GetTypes();
                }
                catch (Exception)
                {
                    continue;
                }

                for (int j = 0; j < types.Length; j++)
                {
                    Type type = types[j];
                    if (type != null && string.Equals(type.FullName, "Lyriclib.Lyrics.LyriclibLyrics", StringComparison.Ordinal))
                    {
                        return type;
                    }
                }
            }
        }
        catch (Exception)
        {
            // 取不到就当作没有，功能照常降级。
        }

        return null;
    }

    private static bool ReadBool(PropertyInfo? property)
    {
        if (property == null || !IsAvailable)
        {
            return false;
        }

        try
        {
            object? value = property.GetValue(null, null);
            return value is bool flag && flag;
        }
        catch (Exception ex)
        {
            Fail(ex);
            return false;
        }
    }

    /// <summary>
    /// 统一的属性读取入口：优先走编译好的强类型委托（零反射、零装箱），
    /// 委托不存在时退回 PropertyInfo 反射。两者行为一致，只是快慢之别。
    /// </summary>
    private static bool Read(Func<bool>? getter, PropertyInfo? property)
    {
        if (!IsAvailable)
        {
            return false;
        }

        if (getter != null)
        {
            try
            {
                return getter();
            }
            catch (Exception ex)
            {
                Fail(ex);
                return false;
            }
        }

        return ReadBool(property);
    }

    private static string Read(Func<string>? getter, PropertyInfo? property)
    {
        if (!IsAvailable)
        {
            return string.Empty;
        }

        if (getter != null)
        {
            try
            {
                return getter() ?? string.Empty;
            }
            catch (Exception ex)
            {
                Fail(ex);
                return string.Empty;
            }
        }

        return ReadString(property);
    }

    /// <summary>
    /// 把 public static getter 编译成 Func&lt;T&gt;。签名不符、类型不匹配或目标方法不可见时
    /// 返回 null，调用方退回反射读取，绝不抛异常。
    /// </summary>
    private static Func<T>? MakeGetter<T>(PropertyInfo? property)
    {
        MethodInfo? getter = property?.GetGetMethod();
        if (getter == null || !getter.IsStatic || getter.ReturnType != typeof(T))
        {
            return null;
        }

        try
        {
            return (Func<T>)Delegate.CreateDelegate(typeof(Func<T>), null, getter);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string ReadString(PropertyInfo? property)
    {
        if (property == null || !IsAvailable)
        {
            return string.Empty;
        }

        try
        {
            return property.GetValue(null, null) as string ?? string.Empty;
        }
        catch (Exception ex)
        {
            Fail(ex);
            return string.Empty;
        }
    }

    /// <summary>
    /// 偶发的调用异常不值得整块功能下线，但连续出错说明 API 真的不兼容，就停掉免得每帧刷日志。
    /// </summary>
    private static void Fail(Exception ex)
    {
        _failures++;
        if (_failures == 1)
        {
            Plugin.Log?.LogWarning(Loc.T($"调用 Lyriclib 公开 API 失败，将静默降级：{ex.Message}", $"Calling the Lyriclib public API failed, degrading silently: {ex.Message}"));
        }
        else if (_failures >= 3)
        {
            _available = false;
            Plugin.Log?.LogWarning(Loc.T("Lyriclib 公开 API 连续调用失败，本次游戏内停用歌词显示。", "The Lyriclib public API kept failing; lyrics are disabled for this session."));
        }
    }
}
