using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.Networking;

namespace LCMusicplayer.Music;

/// <summary>
/// 播放器：从磁盘读音频、交给一个独立 AudioSource 播放。
///
/// 解码一律走流式（streamAudio = true）：UnityWebRequest 只负责把压缩数据读进来，
/// PCM 解码由音频线程边放边做，切歌时主线程不再需要把整首歌一次性解出来，
/// 也就不会出现几百毫秒的冻帧。
///
/// 流式的代价是 clip 的数据一直由它那条 request 供给，所以 request 必须和 clip 同生共死：
/// 只有这份 clip 被换下、被挤出缓存，或者整个播放器停止时才释放，绝不能解完就 Dispose。
/// </summary>
internal sealed class TrackPlayer
{
    /// <summary>最多同时留三份解码结果，来回切歌直接复用，不用反复重开流。</summary>
    private const int CacheLimit = 3;

    /// <summary>流式 clip 刚挂上 AudioSource 时 isPlaying 还是 false，先给 1.5 秒宽限再判播完。</summary>
    private const float StartGraceSeconds = 1.5f;

    /// <summary>连续这么多帧都没在播，才算真的播完，避免缓冲抖动被误判成结束。</summary>
    private const int StallFrames = 3;

    /// <summary>一份解码结果：clip 本体，加上支撑它的那条流式请求。</summary>
    private sealed class Entry
    {
        internal AudioClip Clip = null!;
        internal UnityWebRequest? Request;
        internal bool Streaming;
        internal bool Released;
    }

    private readonly MonoBehaviour _host;
    private readonly AudioSource _source;
    private readonly ManualLogSource _log;
    private readonly Dictionary<string, Entry> _cache = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<string> _cacheOrder = new Queue<string>();

    private Coroutine? _loading;
    private UnityWebRequest? _request;
    private Entry? _current;
    private AudioClip? _clip;
    private string _currentPath = string.Empty;
    private string _loadingPath = string.Empty;
    private bool _paused;
    private bool _active;
    private bool _finished;

    private float _playStartedAt;
    private bool _startedSeen;
    private int _stallFrames;
    private bool _reloadTried;

    /// <summary>配置里的基础音量；真正写进 AudioSource 的是它乘上淡入淡出系数。</summary>
    private float _baseVolume = 0.35f;

    /// <summary>首尾各留几秒做淡入淡出。0 表示不做。</summary>
    private float _fadeSeconds = 3f;

    /// <summary>上一次写给 AudioSource 的音量，用来跳过没必要的重复赋值。</summary>
    private float _lastAppliedVolume = -1f;

    /// <summary>换到一首新曲子开播时触发，参数是曲目路径；卡片和歌词都靠它知道「该换歌了」。</summary>
    internal event Action<string>? TrackStarted;

    internal TrackPlayer(MonoBehaviour host, ManualLogSource log)
    {
        _host = host;
        _log = log;
        _source = host.gameObject.AddComponent<AudioSource>();
        _source.playOnAwake = false;
        _source.loop = false;
        _source.spatialBlend = 0f;
        // 与「播放 / 音量」配置的默认值 0.35 保持一致；真正的音量随后由 Plugin 按配置写入。
        _source.volume = _baseVolume;
        _lastAppliedVolume = _baseVolume;
    }

    /// <summary>淡入淡出时长（秒）。配置改了就热更新，正在放的这首立刻按新值算。</summary>
    internal float FadeSeconds
    {
        get => _fadeSeconds;
        set => _fadeSeconds = Mathf.Clamp(value, 0f, 30f);
    }

    /// <summary>正在播放或暂停中的曲目路径，没有则为空串。</summary>
    internal string CurrentPath => _currentPath;

    internal bool IsPaused => _paused;

    internal bool IsPlaying => _clip != null && _active && !_paused;

    /// <summary>当前曲目播放到百分之几（0~1）。流式 clip 的 length 早期可能为 0，此时返回 0。</summary>
    internal float Progress
    {
        get
        {
            AudioClip? clip = _clip;
            if (clip == null)
            {
                return 0f;
            }

            float length = clip.length;
            if (length <= 0.01f)
            {
                return 0f;
            }

            return Mathf.Clamp01(_source.time / length);
        }
    }

    /// <summary>当前播放位置（秒）。暂停时冻结在原处，供 Lyriclib 的歌词时间轴使用。</summary>
    internal double PositionSeconds => _clip != null && _active ? _source.time : 0d;

    /// <summary>当前曲目总时长（秒）。流式 clip 尚未探明长度时返回 0，Lyriclib 会按进度自行校正。</summary>
    internal double DurationSeconds
    {
        get
        {
            AudioClip? clip = _clip;
            if (clip == null)
            {
                return 0d;
            }

            float length = clip.length;
            return length > 0.01f ? length : 0d;
        }
    }

    /// <summary>
    /// 用户设置的基础音量。这里存的是「满音量」，实际写进 AudioSource 的值会再乘上
    /// 淡入淡出的系数，所以播放中途改音量不会把正在进行的淡入淡出打断。
    /// </summary>
    internal float Volume
    {
        get => _baseVolume;
        set
        {
            _baseVolume = Mathf.Clamp01(value);
            ApplyVolume(CurrentFadeFactor());
        }
    }

    /// <summary>播放指定曲目；如果点的就是当前这首，则从头重放或从暂停状态继续。</summary>
    internal void Play(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        // 同一首正在加载就等着，别为同一份文件重复开流。
        if (_loading != null && Same(_loadingPath, path))
        {
            return;
        }

        bool sameTrack = _clip != null && _loading == null && Same(_currentPath, path);
        if (sameTrack)
        {
            if (_paused)
            {
                Resume();
                return;
            }

            if (_active && _source.isPlaying)
            {
                return;
            }

            // 播完了（自动接下一首 / 单曲循环）或者用户又点了一次同一首：从头再来。
            Restart();
            return;
        }

        // 之前解过这首：直接换 clip 开播，一个字节都不用重读，来回切歌零等待。
        if (_cache.TryGetValue(path, out Entry? cached) && cached != null && !cached.Released)
        {
            SwapToCached(path, cached);
            return;
        }

        StartLoad(path);
    }

    internal void Pause()
    {
        if (_clip == null || _paused)
        {
            return;
        }

        _source.Pause();
        _paused = true;
    }

    internal void Resume()
    {
        if (_clip == null || !_paused)
        {
            return;
        }

        _source.UnPause();
        _paused = false;
        _active = true;
    }

    internal void Stop()
    {
        CancelLoad();

        // 先摘掉 AudioSource 上的引用，再释放 clip 和流式请求，顺序反了会踩到正在解码的流。
        _source.Stop();
        _source.clip = null;
        ApplyVolume(1f);

        Entry? current = _current;
        _current = null;
        _clip = null;
        _currentPath = string.Empty;
        _paused = false;
        _active = false;
        _finished = false;
        _startedSeen = false;
        _stallFrames = 0;

        foreach (Entry entry in _cache.Values)
        {
            if (!ReferenceEquals(entry, current))
            {
                Release(entry);
            }
        }

        _cache.Clear();
        _cacheOrder.Clear();

        Release(current);
    }

    /// <summary>每帧调用：播完之后返回一次 true，用于自动接下一首。</summary>
    internal bool ConsumeFinished()
    {
        if (!_finished)
        {
            return false;
        }

        _finished = false;
        return true;
    }

    internal void Tick()
    {
        UpdateFade();

        if (!_active || _paused || _clip == null)
        {
            return;
        }

        if (_source.isPlaying)
        {
            _startedSeen = true;
            _stallFrames = 0;
            return;
        }

        // 流式 clip 刚挂上去的头一两帧 isPlaying 一定是 false，这段时间不能判成播完。
        if (!_startedSeen && Time.unscaledTime - _playStartedAt < StartGraceSeconds)
        {
            return;
        }

        // 复用缓存里的流式 clip 时进度可能已经到底、seek 又不可靠：重开一路解码兜底。
        if (!_startedSeen && IsStreamingCurrent && !_reloadTried && !string.IsNullOrEmpty(_currentPath))
        {
            _reloadTried = true;
            _log.LogWarning(Loc.T($"流式重放没起来，重新开流：{Path.GetFileName(_currentPath)}", $"Streaming restart failed, reopening the stream: {Path.GetFileName(_currentPath)}"));
            StartLoad(_currentPath);
            return;
        }

        _stallFrames++;
        if (_stallFrames < StallFrames)
        {
            return;
        }

        _stallFrames = 0;
        _active = false;
        _finished = true;
    }

    private bool IsStreamingCurrent => _current != null && _current.Streaming;

    /// <summary>
    /// 每帧算一次淡入淡出系数并写进 AudioSource。只在首尾窗口里系数才会变，
    /// 中间那段算出来是 1，ApplyVolume 会按阈值跳过重复赋值，不会每帧都去碰原生音量。
    /// </summary>
    private void UpdateFade()
    {
        if (!_active || _clip == null)
        {
            // 没在放（停止 / 加载中）：把音量还回满值，下一首开播才不会一上来就是哑的。
            ApplyVolume(1f);
            return;
        }

        if (_paused)
        {
            return;
        }

        ApplyVolume(FadeFactor(_source.time, _clip.length, _fadeSeconds));
    }

    /// <summary>
    /// 淡入淡出系数：开头 <paramref name="fadeSeconds"/> 秒从 0 爬到 1，
    /// 结尾同样长度从 1 落回 0，两头都不做硬切。
    /// </summary>
    private static float FadeFactor(float position, float duration, float fadeSeconds)
    {
        if (fadeSeconds <= 0.001f)
        {
            return 1f;
        }

        // 时长还没探明（流式 clip 刚挂上那几帧）就先按满音量放，别把开头整段吞掉。
        if (duration <= 0.05f)
        {
            return 1f;
        }

        // 极短的音频（提示音之类）窗口不能超过一半，否则整体一直在渐变、听着像没声音。
        float window = Mathf.Min(fadeSeconds, duration * 0.5f);
        if (window <= 0.01f)
        {
            return 1f;
        }

        float fadeIn = Mathf.Clamp01(position / window);
        float fadeOut = Mathf.Clamp01((duration - position) / window);
        float factor = Mathf.Min(fadeIn, fadeOut);

        // 平方比线性柔和一点，末端不会听到「啪」的一下。
        return factor * factor;
    }

    /// <summary>写音量：基础音量 × 系数，变化太小就跳过，省掉一次原生调用。</summary>
    private void ApplyVolume(float factor)
    {
        float target = Mathf.Clamp01(_baseVolume * Mathf.Clamp01(factor));
        if (Mathf.Abs(target - _lastAppliedVolume) < 0.0005f)
        {
            return;
        }

        _lastAppliedVolume = target;
        _source.volume = target;
    }

    /// <summary>当前应该用的系数，供改音量时保持淡入淡出不被打断。</summary>
    private float CurrentFadeFactor()
    {
        if (!_active || _clip == null || _fadeSeconds <= 0.001f)
        {
            return 1f;
        }

        return FadeFactor(_source.time, _clip.length, _fadeSeconds);
    }

    /// <summary>从头重播当前这首。流式 clip 的 seek 不保证成功，失败由 Tick 的兜底重开流接手。</summary>
    private void Restart()
    {
        _source.Stop();

        float length = _clip != null ? _clip.length : 0f;
        if (length > 0.01f)
        {
            _source.time = 0f;
        }

        _source.Play();

        _paused = false;
        _active = true;
        _finished = false;
        _playStartedAt = Time.unscaledTime;
        _startedSeen = false;
        _stallFrames = 0;
        _reloadTried = false;

        // 重播也算「一首歌重新开始」：给它同款淡入，卡片也按新的一轮重新出场。
        ApplyVolume(FadeFactor(_source.time, _clip != null ? _clip.length : 0f, _fadeSeconds));
        NotifyTrackStarted(_currentPath);
    }

    private void StartLoad(string path)
    {
        CancelLoad();

        // 旧 clip 先停声但不销毁：等新曲接上再换，省掉一次「销毁 + 开流」叠在同一帧里。
        _source.Stop();
        _paused = false;
        _active = false;
        _finished = false;
        _startedSeen = false;
        _stallFrames = 0;
        _reloadTried = false;

        _currentPath = path;
        _loadingPath = path;
        _loading = _host.StartCoroutine(Load(path));
    }

    private IEnumerator Load(string path)
    {
        AudioType type = TypeOf(path);
        bool streaming = SupportsStreaming(type);
        string url = new Uri(path).AbsoluteUri;

        UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(url, type);

        // 这一行是这次卡顿的根因修复点：默认 streamAudio = false 会让 GetContent 在主线程
        // 把整首歌解成 PCM，切到没缓存的曲目必然冻几百毫秒。开了流式，解码交给音频线程边放边做。
        if (streaming && request.downloadHandler is DownloadHandlerAudioClip audioHandler)
        {
            audioHandler.streamAudio = true;
        }

        _request = request;

        yield return request.SendWebRequest();

        // 这一轮已经被后面的切歌接管了：这条 request 由 CancelLoad 负责释放，这里什么都不碰。
        if (!ReferenceEquals(_request, request))
        {
            yield break;
        }

        _request = null;

        if (request.result != UnityWebRequest.Result.Success)
        {
            string error = request.error;
            request.Dispose();
            _log.LogWarning(Loc.T($"无法加载音频：{Path.GetFileName(path)}（{error}）", $"Cannot load audio: {Path.GetFileName(path)} ({error})"));
            FailLoad();
            yield break;
        }

        AudioClip? clip = DownloadHandlerAudioClip.GetContent(request);
        if (clip == null)
        {
            request.Dispose();
            _log.LogWarning(Loc.T($"音频解码失败：{Path.GetFileName(path)}", $"Audio decode failed: {Path.GetFileName(path)}"));
            FailLoad();
            yield break;
        }

        // 流式 clip 的数据还在由这条 request 持续供给，必须挂到缓存条目上跟着 clip 一起活；
        // 非流式（wav）的 PCM 已经拷进内存，request 当场就可以放掉。
        Entry entry = new Entry
        {
            Clip = clip,
            Request = streaming ? request : null,
            Streaming = streaming,
        };

        if (!streaming)
        {
            request.Dispose();
        }

        Attach(entry, path);

        _loading = null;
        _loadingPath = string.Empty;
        _log.LogInfo(Loc.T($"开始播放：{Path.GetFileName(path)}", $"Now playing: {Path.GetFileName(path)}"));
    }

    private void FailLoad()
    {
        _loading = null;
        _loadingPath = string.Empty;
        _currentPath = string.Empty;
        _active = false;
        _finished = false;
    }

    /// <summary>把一份解码结果挂到 AudioSource 上开播，并登记进缓存。</summary>
    private void Attach(Entry entry, string path)
    {
        Entry? previous = _current;

        _source.Stop();
        _source.clip = entry.Clip;

        // 流式 clip 从 0 开始就是 0，不用也不该去写 time，写了可能触发一次不必要的 seek。
        if (!entry.Streaming && entry.Clip.length > 0.01f)
        {
            _source.time = 0f;
        }

        _source.Play();

        _clip = entry.Clip;
        _current = entry;
        _currentPath = path;
        _paused = false;
        _active = true;
        _finished = false;
        _playStartedAt = Time.unscaledTime;
        _startedSeen = false;
        _stallFrames = 0;
        _reloadTried = false;

        StoreCache(path, entry);

        // 旧的那份如果还在缓存里就留着，等它被挤出缓存时再释放。
        if (previous != null && !ReferenceEquals(previous, entry) && !IsCached(previous))
        {
            Release(previous);
        }

        // 开播这一刻就把音量设成淡入的起点，别让第一帧以满音量漏出来。
        ApplyVolume(FadeFactor(_source.time, entry.Clip.length, _fadeSeconds));
        NotifyTrackStarted(path);
    }

    /// <summary>通知外面「换歌了」。监听方出错不该把播放链路带崩，所以吞掉异常只记日志。</summary>
    private void NotifyTrackStarted(string path)
    {
        Action<string>? handler = TrackStarted;
        if (handler == null)
        {
            return;
        }

        try
        {
            handler(path);
        }
        catch (Exception error)
        {
            _log.LogWarning(Loc.T($"播放开始回调出错：{error.Message}", $"Playback-start callback threw: {error.Message}"));
        }
    }

    /// <summary>把已经在缓存里的结果直接顶上，走的是「零解码」那条路。</summary>
    private void SwapToCached(string path, Entry entry)
    {
        CancelLoad();
        Attach(entry, path);
        _log.LogInfo(Loc.T($"开始播放（缓存命中）：{Path.GetFileName(path)}", $"Now playing (cache hit): {Path.GetFileName(path)}"));
    }

    private void StoreCache(string path, Entry entry)
    {
        if (_cache.ContainsKey(path))
        {
            return;
        }

        _cache[path] = entry;
        _cacheOrder.Enqueue(path);

        while (_cacheOrder.Count > CacheLimit)
        {
            string key = _cacheOrder.Dequeue();
            if (!_cache.TryGetValue(key, out Entry? evicted) || evicted == null)
            {
                continue;
            }

            _cache.Remove(key);

            // 正在播的那一份不在这里释放，交给下一次换曲时的常规路径处理。
            if (!ReferenceEquals(evicted, _current))
            {
                Release(evicted);
            }
        }
    }

    private bool IsCached(Entry entry)
    {
        foreach (Entry cached in _cache.Values)
        {
            if (ReferenceEquals(cached, entry))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 释放一份解码结果：先销毁 clip，再放掉支撑它的流式请求。
    /// 顺序反过来会让正在被 clip 读取的流提前断开。
    /// </summary>
    private static void Release(Entry? entry)
    {
        if (entry == null || entry.Released)
        {
            return;
        }

        entry.Released = true;

        AudioClip? clip = entry.Clip;
        entry.Clip = null!;
        if (clip != null)
        {
            UnityEngine.Object.Destroy(clip);
        }

        UnityWebRequest? request = entry.Request;
        entry.Request = null;
        if (request != null)
        {
            request.Dispose();
        }

        entry.Streaming = false;
    }

    /// <summary>
    /// 掐掉正在进行的加载。协程被 StopCoroutine 掐断时不会走到任何 finally，
    /// 所以请求对象必须在这里显式释放，否则快速切歌会一点点漏掉文件句柄。
    /// 注意这里只处理「还没接上的那条」，当前 clip 的流式请求挂在条目上，由 Release 负责。
    /// </summary>
    private void CancelLoad()
    {
        if (_loading != null)
        {
            _host.StopCoroutine(_loading);
            _loading = null;
        }

        if (_request != null)
        {
            _request.Dispose();
            _request = null;
        }

        _loadingPath = string.Empty;
    }

    private static bool Same(string a, string b)
    {
        return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    private static bool SupportsStreaming(AudioType type)
    {
        // Unity 的流式解码只支持 MP3 / OGG，WAV 必须整段读进内存，硬开会拿到空 clip。
        return type == AudioType.MPEG || type == AudioType.OGGVORBIS;
    }

    private static AudioType TypeOf(string path)
    {
        string extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension == ".wav")
        {
            return AudioType.WAV;
        }

        if (extension == ".mp3")
        {
            return AudioType.MPEG;
        }

        return AudioType.OGGVORBIS;
    }
}
