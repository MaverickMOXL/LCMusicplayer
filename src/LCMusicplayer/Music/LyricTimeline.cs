using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace LCMusicplayer.Music;

/// <summary>
/// 一行歌词：完整文本、按字素拆开的字形，以及每个字素在曲目里的起始秒数。
/// 字素宽度只在字号变化时量一次，逐帧绘制直接读缓存，零字符串拼接、零对象分配。
/// </summary>
internal sealed class LyricLineData
{
    internal readonly float Time;

    internal readonly string Text;

    internal readonly string[] Glyphs;

    internal readonly float[] GlyphTimes;

    internal readonly float[] GlyphWidths;

    internal float TotalWidth;

    internal float MeasuredFontSize = -1f;

    private static readonly GUIContent WidthProbe = new GUIContent();

    internal LyricLineData(float time, string text, string[] glyphs, float[] glyphTimes)
    {
        Time = time;
        Text = text;
        Glyphs = glyphs;
        GlyphTimes = glyphTimes;
        GlyphWidths = new float[glyphs.Length];
    }

    /// <summary>按当前 GUIStyle 量一遍每个字素的宽度；字号没变就直接跳过。</summary>
    internal void Measure(GUIStyle style, float fontSize)
    {
        if (MeasuredFontSize == fontSize)
        {
            return;
        }

        MeasuredFontSize = fontSize;
        float total = 0f;
        for (int i = 0; i < Glyphs.Length; i++)
        {
            WidthProbe.text = Glyphs[i];
            float w = style.CalcSize(WidthProbe).x;
            GlyphWidths[i] = w;
            total += w;
        }

        TotalWidth = total;
    }

    /// <summary>查询某一时刻该唱到第几个字素；0 表示还没到第一个字，Glyphs.Length 表示全亮。</summary>
    internal int GlyphIndexAt(float time)
    {
        int lo = 0;
        int hi = GlyphTimes.Length;
        while (lo < hi)
        {
            int mid = (lo + hi) >> 1;
            if (GlyphTimes[mid] <= time)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }
}

/// <summary>
/// 同名 .lrc 的离线时间轴：换歌时解析一次，给逐字显示 / 逐字渐变 / 打字机提供精确进度。
///
/// 真实曲库里的 .lrc 几乎都是行级时间戳，所以：
/// - 优先支持增强 LRC 的 &lt;mm:ss.xx&gt; 逐字时间戳；
/// - 普通行级 LRC 按「行起点 → 下一行起点」划分窗口，再按字符权重（汉字 1、字母 0.55、
///   空格 0.25、标点 0.35）均分出每个字的起始时间，中英混排的节奏更贴近演唱；
/// - 支持 UTF-8 BOM、[offset:±ms] 标签、一行多个时间戳和空行（间奏）。
///
/// 找不到 .lrc 或解析不出任何带时间的行时返回 null，宿主退回 Lyriclib 的整行显示。
/// </summary>
internal sealed class LyricTimeline
{
    private const float MaxLineWindow = 8f;
    private const float DefaultLineWindow = 4.5f;

    private readonly LyricLineData[] _lines;

    private LyricTimeline(LyricLineData[] lines)
    {
        _lines = lines;
    }

    /// <summary>加载与音频同名的 .lrc；同目录下大小写不一致的文件名也能认出来。</summary>
    internal static LyricTimeline? Load(string audioPath)
    {
        if (string.IsNullOrEmpty(audioPath))
        {
            return null;
        }

        string? dir = Path.GetDirectoryName(audioPath);
        string? name = Path.GetFileNameWithoutExtension(audioPath);
        if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(name) || !Directory.Exists(dir))
        {
            return null;
        }

        string lrcPath = Path.Combine(dir, name + ".lrc");
        if (!File.Exists(lrcPath))
        {
            try
            {
                foreach (string candidate in Directory.EnumerateFiles(dir, "*.lrc"))
                {
                    if (string.Equals(Path.GetFileNameWithoutExtension(candidate), name, StringComparison.OrdinalIgnoreCase))
                    {
                        lrcPath = candidate;
                        break;
                    }
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        if (!File.Exists(lrcPath))
        {
            return null;
        }

        try
        {
            // Encoding.UTF8 会自动剥掉 BOM；样本歌词里第一行就带 BOM。
            string content = File.ReadAllText(lrcPath, Encoding.UTF8);
            return Parse(content);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>某一时刻该显示哪一行；返回下标，没到第一行返回 -1。</summary>
    internal int FindLine(float time)
    {
        int lo = 0;
        int hi = _lines.Length - 1;
        int found = -1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            if (_lines[mid].Time <= time)
            {
                found = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return found;
    }

    internal LyricLineData? LineAt(int index)
    {
        return index >= 0 && index < _lines.Length ? _lines[index] : null;
    }

    /// <summary>下一行非空歌词；用于歌词带的小字预览。</summary>
    internal LyricLineData? NextNonEmpty(int index)
    {
        for (int i = index + 1; i < _lines.Length; i++)
        {
            if (_lines[i].Glyphs.Length > 0)
            {
                return _lines[i];
            }
        }

        return null;
    }

    // -----------------------------------------------------------------------
    // 解析
    // -----------------------------------------------------------------------

    private sealed class RawEntry
    {
        internal float Time;
        internal string Text = string.Empty;
        internal List<float>? WordTimes;
    }

    /// <summary>
    /// 从已知路径的 .lrc 直接解析：HUD 样式接管外部音乐源（别的 mod 在放歌）时，
    /// 我们拿不到音频文件路径，只有 Lyriclib 公开的歌词文件路径。
    /// </summary>
    internal static LyricTimeline? LoadFromLyricPath(string lyricPath)
    {
        if (string.IsNullOrEmpty(lyricPath) || !File.Exists(lyricPath))
        {
            return null;
        }

        try
        {
            // Encoding.UTF8 会自动剥掉 BOM。
            return Parse(File.ReadAllText(lyricPath, Encoding.UTF8));
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static LyricTimeline? Parse(string content)
    {
        List<RawEntry> entries = new List<RawEntry>();
        float offset = 0f;
        string[] lines = content.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0)
            {
                continue;
            }

            // [offset:+500] / [offset:-500]，单位毫秒。
            if (line.StartsWith("[offset:", StringComparison.OrdinalIgnoreCase))
            {
                int close = line.IndexOf(']');
                if (close > 8)
                {
                    string raw = line.Substring(8, close - 8).Trim();
                    if (float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float ms))
                    {
                        offset = ms / 1000f;
                    }
                }

                continue;
            }

            // 找出行首所有连续的时间戳 [mm:ss.xx]，一个时间戳对应一条歌词。
            int pos = 0;
            List<float> stamps = new List<float>(2);
            while (pos < line.Length && line[pos] == '[')
            {
                int close = line.IndexOf(']', pos + 1);
                if (close < 0)
                {
                    break;
                }

                string inner = line.Substring(pos + 1, close - pos - 1);
                if (TryParseStamp(inner, out float seconds))
                {
                    stamps.Add(seconds + offset);
                    pos = close + 1;
                }
                else
                {
                    // [ar:...] / [ti:...] 这类元数据标签，整行跳过。
                    stamps.Clear();
                    break;
                }
            }

            if (stamps.Count == 0)
            {
                continue;
            }

            string body = pos < line.Length ? line.Substring(pos).Trim() : string.Empty;
            List<float>? wordTimes = null;
            string plain = ExtractWordTimes(body, out wordTimes);

            for (int s = 0; s < stamps.Count; s++)
            {
                entries.Add(new RawEntry
                {
                    Time = stamps[s],
                    Text = plain,
                    WordTimes = wordTimes,
                });
            }
        }

        if (entries.Count == 0)
        {
            return null;
        }

        entries.Sort((a, b) => a.Time.CompareTo(b.Time));

        // 先算出每条记录（含空行）的结束时间，空行的时间戳正好截断上一句的演唱窗口。
        LyricLineData?[] built = new LyricLineData?[entries.Count];
        for (int i = 0; i < entries.Count; i++)
        {
            RawEntry entry = entries[i];
            string[] glyphs = SplitGlyphs(entry.Text);
            if (glyphs.Length == 0)
            {
                continue;
            }

            float start = entry.Time;
            float window = DefaultLineWindow;
            for (int j = i + 1; j < entries.Count; j++)
            {
                float candidate = entries[j].Time - start;
                if (candidate > 0.05f)
                {
                    window = Mathf.Min(candidate, MaxLineWindow);
                    break;
                }
            }

            float[] times = BuildGlyphTimes(glyphs, start, window, entry.WordTimes);
            built[i] = new LyricLineData(start, entry.Text, glyphs, times);
        }

        List<LyricLineData> final = new List<LyricLineData>(built.Length);
        for (int i = 0; i < built.Length; i++)
        {
            if (built[i] != null)
            {
                final.Add(built[i]!);
            }
        }

        return final.Count > 0 ? new LyricTimeline(final.ToArray()) : null;
    }

    /// <summary>解析 [mm:ss.xx] 或 [hh:mm:ss.xx]；分钟可超过两位，毫秒 1~3 位都认。</summary>
    private static bool TryParseStamp(string inner, out float seconds)
    {
        seconds = 0f;
        int colon = inner.IndexOf(':');
        if (colon <= 0)
        {
            return false;
        }

        int colon2 = inner.IndexOf(':', colon + 1);
        float minutes;
        float secs;
        string frac;

        if (colon2 > 0)
        {
            if (!float.TryParse(inner.Substring(0, colon), NumberStyles.Float, CultureInfo.InvariantCulture, out float hours)
                || !float.TryParse(inner.Substring(colon + 1, colon2 - colon - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out minutes))
            {
                return false;
            }

            int dot = inner.IndexOf('.', colon2 + 1);
            string secPart = dot > 0 ? inner.Substring(colon2 + 1, dot - colon2 - 1) : inner.Substring(colon2 + 1);
            if (!float.TryParse(secPart, NumberStyles.Float, CultureInfo.InvariantCulture, out secs))
            {
                return false;
            }

            frac = dot > 0 ? inner.Substring(dot + 1) : string.Empty;
            seconds = hours * 3600f + minutes * 60f + ParseFraction(frac) + secs;
            return true;
        }

        if (!float.TryParse(inner.Substring(0, colon), NumberStyles.Float, CultureInfo.InvariantCulture, out minutes))
        {
            return false;
        }

        int dot1 = inner.IndexOf('.', colon + 1);
        string secPart1 = dot1 > 0 ? inner.Substring(colon + 1, dot1 - colon - 1) : inner.Substring(colon + 1);
        if (!float.TryParse(secPart1, NumberStyles.Float, CultureInfo.InvariantCulture, out secs))
        {
            return false;
        }

        frac = dot1 > 0 ? inner.Substring(dot1 + 1) : string.Empty;
        seconds = minutes * 60f + secs + ParseFraction(frac);
        return true;
    }

    private static float ParseFraction(string frac)
    {
        if (frac.Length == 0)
        {
            return 0f;
        }

        string normalized = frac.Length > 3 ? frac.Substring(0, 3) : frac;
        return float.Parse("0." + normalized, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    /// <summary>抽出增强 LRC 的 &lt;mm:ss.xx&gt; 逐字时间戳；普通 LRC 返回空列表。</summary>
    private static string ExtractWordTimes(string body, out List<float>? wordTimes)
    {
        wordTimes = null;
        if (body.IndexOf('<') < 0)
        {
            return body;
        }

        List<float> times = new List<float>();
        StringBuilder plain = new StringBuilder(body.Length);
        int i = 0;
        while (i < body.Length)
        {
            if (body[i] == '<')
            {
                int close = body.IndexOf('>', i + 1);
                if (close > i && TryParseStamp(body.Substring(i + 1, close - i - 1), out float t))
                {
                    times.Add(t);
                    i = close + 1;
                    continue;
                }
            }

            plain.Append(body[i]);
            i++;
        }

        if (times.Count > 0)
        {
            wordTimes = times;
        }

        return plain.ToString();
    }

    /// <summary>按字素切分，代理对（emoji 等增补字符）保持完整，不拆成乱码。</summary>
    private static string[] SplitGlyphs(string text)
    {
        if (text.Length == 0)
        {
            return Array.Empty<string>();
        }

        List<string> glyphs = new List<string>(text.Length);
        int i = 0;
        while (i < text.Length)
        {
            int len = char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]) ? 2 : 1;
            glyphs.Add(text.Substring(i, len));
            i += len;
        }

        return glyphs.ToArray();
    }

    /// <summary>给每个字素定起始时间：优先用真实逐字时间戳，否则按字符权重在行窗口内分配。</summary>
    private static float[] BuildGlyphTimes(string[] glyphs, float start, float window, List<float>? wordTimes)
    {
        float[] result = new float[glyphs.Length];
        if (wordTimes != null && wordTimes.Count > 0)
        {
            for (int i = 0; i < glyphs.Length; i++)
            {
                result[i] = i < wordTimes.Count ? Mathf.Max(start, wordTimes[i]) : start + window;
            }

            return result;
        }

        float[] weights = new float[glyphs.Length];
        float total = 0f;
        for (int i = 0; i < glyphs.Length; i++)
        {
            float w = WeightOf(glyphs[i]);
            weights[i] = w;
            total += w;
        }

        // 留 8% 余量，让最后一个字在下一行开始前刚好唱完。
        float span = window * 0.92f;
        float accum = 0f;
        for (int i = 0; i < glyphs.Length; i++)
        {
            result[i] = start + accum / Mathf.Max(0.001f, total) * span;
            accum += weights[i];
        }

        return result;
    }

    /// <summary>汉字/假名最重，标点与空白最轻，让逐字进度跟着语速走而不是死板均分。</summary>
    private static float WeightOf(string glyph)
    {
        char c = glyph[0];
        if (char.IsWhiteSpace(c))
        {
            return 0.25f;
        }

        if (c < 0x80 && !char.IsLetterOrDigit(c))
        {
            return 0.35f;
        }

        if (c >= 0x2E80 && c <= 0x9FFF || c >= 0xAC00 && c <= 0xD7AF || c >= 0xF900 && c <= 0xFAFF)
        {
            return 1.0f;
        }

        return 0.58f;
    }
}
