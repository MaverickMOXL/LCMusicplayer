using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BepInEx.Logging;
using UnityEngine;

namespace LCMusicplayer.Music;

/// <summary>
/// 曲目封面与作者信息的取货点：读取和解析丢到后台线程，解码成贴图则必须在主线程，
/// 所以这里分成「请求」和「每帧收账」两步。
///
/// 为什么要后台：一首带封面的 ogg 有几百 KB 到几 MB，同步读会直接在切歌那一帧卡一下，
/// 而切歌正好是玩家最容易察觉卡顿的时刻。
/// </summary>
internal sealed class CoverProvider
{
    /// <summary>只留最近用过的几首，切回来时不用重读，也不会一直占着显存。</summary>
    private const int CacheLimit = 8;

    /// <summary>一首歌的封面信息。<see cref="Done"/> 为 false 表示还在后台读。</summary>
    internal sealed class Cover
    {
        internal Cover(string path, string fallbackTitle)
        {
            Path = path;
            Title = fallbackTitle;
        }

        internal string Path { get; }

        internal string Title { get; set; }

        internal string Artist { get; set; } = string.Empty;

        internal Texture2D? Texture { get; set; }

        internal bool Done { get; set; }

        internal Task<TrackMetadataReader.Metadata>? Job { get; set; }
    }

    /// <summary>贴图最长边上限。卡片封面撑死画到两百来像素，原图动辄上千，缩一下省显存也省采样。</summary>
    private const int MaxTextureSize = 256;

    private readonly Dictionary<string, Cover> _cache = new Dictionary<string, Cover>(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _order = new List<string>();

    /// <summary>只放「后台还在读」的那几首。Tick 只扫这个表，缓存变多也不会变慢。</summary>
    private readonly List<Cover> _pending = new List<Cover>();

    private readonly ManualLogSource _log;

    private string _current = string.Empty;

    internal CoverProvider(ManualLogSource log)
    {
        _log = log;
    }

    /// <summary>取一首歌的封面信息，没读过就在后台开读；同一首反复请求只会读一次。</summary>
    internal Cover Get(string path, string fallbackTitle)
    {
        _current = path;

        if (_cache.TryGetValue(path, out Cover? cached))
        {
            return cached;
        }

        Cover cover = new Cover(path, fallbackTitle);
        cover.Job = Task.Run(() => TrackMetadataReader.Read(path));
        _cache[path] = cover;
        _order.Add(path);
        _pending.Add(cover);
        Trim();
        return cover;
    }

    /// <summary>主线程每帧调一次：把后台读完的标签接过来，并解码成贴图。</summary>
    internal void Tick()
    {
        // 没有正在读的就不干活，正常游玩时这里一帧只花一次判空。
        for (int i = _pending.Count - 1; i >= 0; i--)
        {
            Cover cover = _pending[i];
            Task<TrackMetadataReader.Metadata>? job = cover.Job;
            if (job == null || !job.IsCompleted)
            {
                continue;
            }

            _pending.RemoveAt(i);
            cover.Job = null;

            TrackMetadataReader.Metadata? meta = null;
            if (job.Status == TaskStatus.RanToCompletion)
            {
                meta = job.Result;
            }
            else if (job.IsFaulted)
            {
                _log.LogWarning(Loc.T($"读取歌曲信息失败：{cover.Path}", $"Failed to read track info: {cover.Path}"));
            }

            if (meta != null)
            {
                if (!string.IsNullOrEmpty(meta.Title))
                {
                    cover.Title = meta.Title;
                }

                cover.Artist = meta.Artist;
                cover.Texture = CreateTexture(meta.Cover);
            }

            cover.Done = true;
        }
    }

    /// <summary>插件卸载时把贴图还回去，别留一堆 HideAndDontSave 的对象给 Unity 抱怨。</summary>
    internal void Release()
    {
        foreach (KeyValuePair<string, Cover> pair in _cache)
        {
            DestroyTexture(pair.Value);
        }

        _cache.Clear();
        _order.Clear();
        _pending.Clear();
    }

    private void Trim()
    {
        while (_order.Count > CacheLimit)
        {
            string oldest = _order[0];
            _order.RemoveAt(0);

            // 正在显示的那首永远不踢。
            if (string.Equals(oldest, _current, StringComparison.OrdinalIgnoreCase))
            {
                _order.Add(oldest);
                break;
            }

            if (!_cache.TryGetValue(oldest, out Cover? cover))
            {
                continue;
            }

            if (cover.Job != null)
            {
                // 还在读的先留着，读完再说。
                _order.Add(oldest);
                break;
            }

            _cache.Remove(oldest);
            DestroyTexture(cover);
        }
    }

    private void DestroyTexture(Cover cover)
    {
        if (cover.Texture == null)
        {
            return;
        }

        UnityEngine.Object.Destroy(cover.Texture);
        cover.Texture = null;
    }

    private Texture2D? CreateTexture(byte[]? bytes)
    {
        if (bytes == null || bytes.Length == 0)
        {
            return null;
        }

        Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        texture.hideFlags = HideFlags.HideAndDontSave;

        try
        {
            // 只认 png / jpg，别的格式（比如 webp）Unity 解不了，就当没有封面。
            if (!ImageConversion.LoadImage(texture, bytes, false))
            {
                UnityEngine.Object.Destroy(texture);
                return null;
            }
        }
        catch (Exception ex) when (ex is UnityException || ex is ArgumentException)
        {
            UnityEngine.Object.Destroy(texture);
            return null;
        }

        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;

        // 原图比需要的尺寸大就先缩一半再缩到底：GPU 只存一张小图，每帧采样也快。
        Texture2D? small = Downscale(texture);
        if (small != null)
        {
            UnityEngine.Object.Destroy(texture);
            return small;
        }

        // 不再需要从 CPU 侧读像素了，让 Unity 把内存里那份副本也还回去。
        texture.Apply(false, true);
        return texture;
    }

    /// <summary>把超过 <see cref="MaxTextureSize"/> 的封面等比缩到上限以内；本来就够小就返回 null。</summary>
    private static Texture2D? Downscale(Texture2D source)
    {
        int longest = Mathf.Max(source.width, source.height);
        if (longest <= MaxTextureSize)
        {
            return null;
        }

        float ratio = (float)MaxTextureSize / longest;
        int width = Mathf.Max(1, Mathf.RoundToInt(source.width * ratio));
        int height = Mathf.Max(1, Mathf.RoundToInt(source.height * ratio));

        RenderTexture temporary = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        RenderTexture previous = RenderTexture.active;
        Texture2D? result = null;

        try
        {
            Graphics.Blit(source, temporary);
            RenderTexture.active = temporary;

            result = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
            };

            result.ReadPixels(new Rect(0f, 0f, width, height), 0, 0, false);
            result.Apply(false, true);
            result.wrapMode = TextureWrapMode.Clamp;
            result.filterMode = FilterMode.Bilinear;
            return result;
        }
        catch (Exception ex) when (ex is UnityException || ex is ArgumentException)
        {
            if (result != null)
            {
                UnityEngine.Object.Destroy(result);
            }

            return null;
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(temporary);
        }
    }
}
