using System;
using LCMusicplayer.Music;
using UnityEngine;

namespace LCMusicplayer.Ui;

/// <summary>
/// Lyriclib HUD 的样式接管层。
///
/// 前置仍完全是 Lyriclib：它负责找歌词、解析 .lrc、算播放位置（含它自己的同步偏移），
/// 我们只是在「显示」这一步把它自带的 TMP HUD 换成本模组主题的 IMGUI 渲染——
/// 面板、配色、逐字卡拉 OK、进度细线、间奏呼吸点全都跟随当前主题。
/// Lyriclib 自带的 HUD 通过公开 API SetLyricsVisible(false) 收起，引擎本身照常运行。
///
/// 渲染纪律与 DockBarView 一致：逐字路径零字符串拼接、零对象分配，
/// 行宽按字号缓存，整行文本的宽度只在文本变化时测一次。
/// </summary>
internal sealed class LyricOverlayView
{
    private const float KaraokeFade = 0.18f;
    private const float TypewriterFlash = 0.16f;

    /// <summary>行进入动画的时长（秒），与 Dock 歌词带保持一致。</summary>
    private const float LineSwapSeconds = 0.28f;

    // ---- 无背景模式的专用字色 ----
    // 浅色主题的正文字色是为浅色面板设计的，没有面板托底时会陷进黑暗的游戏画面里。
    // 所以背景一隐藏就不再读主题字色，改用固定的高亮浅色，再配黑色描边保证任何场景都读得清。

    /// <summary>无背景模式的当前句已唱字色（近白）。</summary>
    private static readonly Color BareBright = new Color(0.97f, 0.98f, 1f);

    /// <summary>无背景模式的当前句未唱字色（亮灰蓝，比主题的 muted 明显提亮）。</summary>
    private static readonly Color BareMuted = new Color(0.66f, 0.70f, 0.78f);

    /// <summary>无背景模式的下一句小字颜色。</summary>
    private static readonly Color BareNext = new Color(0.78f, 0.81f, 0.88f);

    /// <summary>面板整体淡入淡出用时（秒）。</summary>
    private const float FadeSeconds = 0.35f;

    /// <summary>是否处于接管状态（开关打开 + Lyriclib 可用 + HUD 开关打开）。</summary>
    internal bool Enabled { get; set; }

    internal UiTheme Theme { get; set; } = null!;

    internal DockThemeAssets Assets { get; set; } = null!;

    internal LyricDisplayMode Mode { get; set; } = LyricDisplayMode.Karaoke;

    /// <summary>逐字时间轴：本模组自己的曲目用它，外部音乐源用 Lyriclib 公开的歌词路径加载。</summary>
    internal LyricTimeline? Timeline { get; set; }

    /// <summary>播放位置（秒）。本模组播放时用自带时钟（逐帧新鲜），外部音乐源用 Lyriclib 的 PlaybackTime。</summary>
    internal double PlaybackTime { get; set; }

    /// <summary>没有逐字时间轴时的当前句整行（Lyriclib 的 CurrentLine）。</summary>
    internal string Line { get; set; } = string.Empty;

    /// <summary>没有逐字时间轴时的下一句（Lyriclib 的 NextLine）。</summary>
    internal string Next { get; set; } = string.Empty;

    /// <summary>宿主给的额外不透明度（暂停收起时的整体渐隐），与内容自身的淡入淡出相乘。</summary>
    internal float Alpha { get; set; } = 1f;

    /// <summary>是否绘制面板背景胶囊。false 时只画歌词文字、进度线与间奏点，背景完全透明，文字直接浮在游戏画面上。</summary>
    internal bool ShowBackdrop { get; set; } = true;

    /// <summary>面板当前不透明度，向目标值平滑过渡。</summary>
    private float _alpha;

    /// <summary>当前句下标，用于检测换行并触发行进入动画。</summary>
    private int _lineIndex = int.MinValue;

    /// <summary>这一帧算出的行下标，与 _lineIndex 不同就是换了行。</summary>
    private int _linePending = int.MinValue;

    /// <summary>最近一次换行的时刻（unscaled）。</summary>
    private float _lineSwap = -10f;

    /// <summary>当前句已唱字素的累计宽度，逐字循环里顺带累加，驱动进度细线。</summary>
    private float _sungWidth;

    // 整行文本的测量缓存：文本或字号变了才重新 CalcSize（那次调用会分配，不能每帧来）。
    private string _fbLine = string.Empty;
    private float _fbLineWidth;
    private string _fbNext = string.Empty;
    private float _fbNextWidth;
    private int _fbFontSize = -1;

    /// <summary>每帧重绘事件调用。内部自己判断有没有内容、要不要淡入淡出。</summary>
    internal void Draw()
    {
        if (!Enabled || Theme == null || Assets == null)
        {
            return;
        }

        float time = (float)PlaybackTime;

        LyricLineData? line = null;
        LyricLineData? upcoming = null;
        string text;
        string next;
        bool interlude = false;

        if (Timeline != null)
        {
            int index = Timeline.FindLine(time);
            line = Timeline.LineAt(index);
            upcoming = Timeline.NextNonEmpty(index);
            text = line?.Text ?? string.Empty;
            next = upcoming?.Text ?? string.Empty;
            interlude = text.Length == 0 && upcoming != null;
            _linePending = index;
        }
        else
        {
            text = Line;
            next = Next;
            _linePending = text.Length > 0 ? 0 : -1;
        }

        bool hasContent = text.Length > 0 || next.Length > 0 || interlude;
        float target = hasContent ? 1f : 0f;
        _alpha = Mathf.MoveTowards(_alpha, target, Time.unscaledDeltaTime / FadeSeconds);
        float fade = _alpha * Mathf.Clamp01(Alpha);
        if (fade <= 0.01f)
        {
            return;
        }

        // 无背景模式：字色换成高亮浅色 + 黑色描边，避免浅色主题的字陷进黑暗场景。
        bool bare = !ShowBackdrop;

        // ---- 尺寸：宽度按这一句的文字实际宽度撑开，夹在上下限里。 ----
        int fontSize = Assets.OverlayGlyph.fontSize;
        float lineHeight = DockDraw.U(40f);
        float textWidth;
        if (line != null)
        {
            line.Measure(Assets.OverlayGlyph, fontSize);
            textWidth = line.TotalWidth;
        }
        else
        {
            textWidth = MeasureCached(Assets.OverlayLine, text, fontSize, ref _fbLine, ref _fbLineWidth);
        }

        float nextWidth = MeasureCached(Assets.OverlayNext, next, fontSize, ref _fbNext, ref _fbNextWidth);

        float width = Mathf.Clamp(
            Mathf.Max(textWidth, nextWidth) + DockDraw.U(84f),
            DockDraw.U(360f),
            DockDraw.U(820f));
        float height = DockDraw.U(126f);

        // 与 Lyriclib 默认的 HudAboveHotbar 同一个锚点：底部中心向上 U(250)，
        // 玩家从「Lyriclib 样式」切到「接管样式」位置不会跳。
        Rect panel = new Rect(
            (Screen.width - width) * 0.5f,
            Screen.height - DockDraw.U(250f) - height * 0.5f,
            width,
            height);

        if (ShowBackdrop)
        {
            GUI.color = new Color(1f, 1f, 1f, fade);
            DockDraw.NineSlice(panel, Assets.Menu, 0.25f, DockDraw.U(18f));
        }

        // ---- 行进入动画：换行后 0.28 秒淡入上浮，与 Dock 歌词带同款。 ----
        if (_linePending != _lineIndex)
        {
            _lineIndex = _linePending;
            _lineSwap = Time.unscaledTime;
        }

        float appear = Mathf.Clamp01((Time.unscaledTime - _lineSwap) / LineSwapSeconds);
        float ease = appear * appear * (3f - 2f * appear);
        float rise = (1f - ease) * DockDraw.U(6f);
        float lineAlpha = fade * (0.4f + 0.6f * ease);

        Rect current = new Rect(
            panel.x + DockDraw.U(24f),
            panel.y + DockDraw.U(14f) + rise,
            panel.width - DockDraw.U(48f),
            lineHeight);

        _sungWidth = 0f;

        Color previous = GUI.color;
        try
        {
            if (string.IsNullOrEmpty(text))
            {
                if (interlude)
                {
                    DrawInterlude(panel, lineAlpha);
                }

                return;
            }

            // 没有逐字时间轴、经典模式、或行太长会挤出面板时，退回整行居中，保证不裁字。
            if (line == null || Mode == LyricDisplayMode.Classic || textWidth > current.width * 0.96f)
            {
                if (bare)
                {
                    Color keep = Assets.OverlayLine.normal.textColor;
                    Assets.OverlayLine.normal.textColor = BareBright;
                    DrawOutlined(current, text, Assets.OverlayLine, lineAlpha);
                    Assets.OverlayLine.normal.textColor = keep;
                }
                else
                {
                    GUI.color = new Color(1f, 1f, 1f, lineAlpha);
                    GUI.Label(current, text, Assets.OverlayLine);
                }
            }
            else
            {
                DrawGlyphs(current, line, Assets, lineAlpha, bare);

                // 卡拉 OK 进度细线：与 Dock 歌词带同款，按已唱字素实际宽度填充。
                if (line.TotalWidth > 0f && _sungWidth > 0f)
                {
                    float trackWidth = line.TotalWidth;
                    float trackX = current.x + (current.width - trackWidth) * 0.5f;
                    float trackY = current.yMax + DockDraw.U(7f);
                    float trackH = Mathf.Max(1f, DockDraw.U(2.5f));

                    DockDraw.Fill(
                        new Rect(trackX, trackY, trackWidth, trackH),
                        DockDraw.WithAlpha(Theme.Accent, 0.18f * lineAlpha));

                    GUI.color = new Color(1f, 1f, 1f, lineAlpha);
                    GUI.DrawTexture(
                        new Rect(trackX, trackY, trackWidth * Mathf.Clamp01(_sungWidth / line.TotalWidth), trackH),
                        Assets.LyricProgress,
                        ScaleMode.StretchToFill,
                        true);
                }
            }

            if (string.IsNullOrEmpty(next))
            {
                return;
            }

            // 下一句小字随「快接上了」逐渐变亮；没有逐字时间轴时保持固定柔和透明度。
            float nextAlpha = lineAlpha * 0.62f;
            if (line != null && upcoming != null)
            {
                float window = Mathf.Max(0.5f, upcoming.Time - line.Time);
                float near = Mathf.Clamp01(1f - (upcoming.Time - time) / (window * 0.4f));
                nextAlpha = lineAlpha * Mathf.Lerp(0.62f, 1f, near);
            }

            GUI.color = new Color(1f, 1f, 1f, nextAlpha);
            Rect nextRect = new Rect(
                panel.x + DockDraw.U(24f),
                current.yMax + DockDraw.U(11f) + rise * 0.5f,
                panel.width - DockDraw.U(48f),
                DockDraw.U(26f));
            if (bare)
            {
                Color keep = Assets.OverlayNext.normal.textColor;
                Assets.OverlayNext.normal.textColor = BareNext;
                DrawOutlined(nextRect, next, Assets.OverlayNext, nextAlpha);
                Assets.OverlayNext.normal.textColor = keep;
            }
            else
            {
                GUI.Label(nextRect, next, Assets.OverlayNext);
            }
        }
        finally
        {
            GUI.color = previous;
        }
    }

    /// <summary>逐字绘制当前句，逻辑与 DockBarView.DrawGlyphs 一致（四种模式 + 打字机光标）。</summary>
    private void DrawGlyphs(Rect current, LyricLineData line, DockThemeAssets assets, float alpha, bool bare)
    {
        float x = current.x + (current.width - line.TotalWidth) * 0.5f;
        float y = current.y;
        float h = current.height;
        float u = DockDraw.U(1f);
        float time = (float)PlaybackTime;
        int sung = line.GlyphIndexAt(time);

        // 无背景模式：固定高亮字色，不随主题（浅色主题的字色没有面板托底会看不见）。
        Color unsung = bare ? BareMuted : Theme.TextMuted;
        Color bright = bare ? BareBright : Theme.TextBright;
        Color hot = Theme.Accent;

        for (int i = 0; i < line.Glyphs.Length; i++)
        {
            float width = line.GlyphWidths[i];

            if (i < sung)
            {
                _sungWidth += width;
            }

            if (Mode == LyricDisplayMode.Typewriter)
            {
                if (i >= sung)
                {
                    break;
                }

                float age = time - line.GlyphTimes[i];
                Color typed = age < TypewriterFlash
                    ? Color.Lerp(hot, bright, Mathf.Clamp01(age / TypewriterFlash))
                    : bright;
                DrawGlyphRect(new Rect(x, y, width + u, h), line.Glyphs[i], assets.OverlayGlyph, typed, alpha, bare);
                x += width;
                continue;
            }

            Color tint;
            if (Mode == LyricDisplayMode.Progressive)
            {
                tint = i < sung ? bright : unsung;
            }
            else
            {
                float p = Mathf.Clamp01((time - line.GlyphTimes[i]) / KaraokeFade);
                tint = Color.Lerp(unsung, bright, p);
                if (i == sung - 1 && p > 0f && p < 1f)
                {
                    tint = Color.Lerp(tint, hot, (1f - Mathf.Abs(p * 2f - 1f)) * 0.55f);
                }
            }

            DrawGlyphRect(new Rect(x, y, width + u, h), line.Glyphs[i], assets.OverlayGlyph, tint, alpha, bare);
            x += width;
        }

        // 打字机光标：还没打完时闪烁，打完自动消失；细条外垫一圈强调色柔光。
        if (Mode == LyricDisplayMode.Typewriter && sung < line.Glyphs.Length)
        {
            float blink = Mathf.Sin(Time.unscaledTime * 11.4f) > -0.15f ? 0.9f : 0.15f;
            Rect cursor = new Rect(x + DockDraw.U(3f), y + DockDraw.U(6f), Mathf.Max(1f, DockDraw.U(2.5f)), h - DockDraw.U(12f));

            DockDraw.Fill(
                new Rect(cursor.x - DockDraw.U(2f), cursor.y - DockDraw.U(2f), cursor.width + DockDraw.U(4f), cursor.height + DockDraw.U(4f)),
                DockDraw.WithAlpha(Theme.Accent, alpha * blink * 0.45f));
            DockDraw.Fill(cursor, DockDraw.WithAlpha(Color.white, alpha * blink));
        }
    }

    /// <summary>间奏呼吸点：三个相位错开的柔光圆斑，与 Dock 歌词带同款。</summary>
    private void DrawInterlude(Rect panel, float alpha)
    {
        float size = DockDraw.U(13f);
        float gap = DockDraw.U(26f);
        float x = panel.x + (panel.width - gap * 2f) * 0.5f - size * 0.5f;
        float y = panel.y + panel.height * 0.5f - size * 0.5f;
        Color accent = Theme.Accent;

        for (int i = 0; i < 3; i++)
        {
            float phase = Time.unscaledTime * 2.2f - i * 0.6f;
            float a = alpha * (0.16f + 0.34f * (0.5f + 0.5f * Mathf.Sin(phase)));
            GUI.color = new Color(accent.r, accent.g, accent.b, a);
            GUI.DrawTexture(new Rect(x + i * gap, y, size, size), Assets.LyricDot, ScaleMode.StretchToFill, true);
        }
    }

    /// <summary>
    /// 逐字绘制：无背景模式下先画四向黑色描边再画字，任何游戏场景都读得清；
    /// 有背景时与原来一样单次绘制。
    /// </summary>
    private void DrawGlyphRect(Rect rect, string glyph, GUIStyle style, Color tint, float alpha, bool bare)
    {
        if (bare)
        {
            float o = Mathf.Max(1f, DockDraw.U(1.5f));
            GUI.color = new Color(0f, 0f, 0f, alpha * 0.82f);
            GUI.Label(new Rect(rect.x - o, rect.y, rect.width, rect.height), glyph, style);
            GUI.Label(new Rect(rect.x + o, rect.y, rect.width, rect.height), glyph, style);
            GUI.Label(new Rect(rect.x, rect.y - o, rect.width, rect.height), glyph, style);
            GUI.Label(new Rect(rect.x, rect.y + o, rect.width, rect.height), glyph, style);
        }

        GUI.color = new Color(tint.r, tint.g, tint.b, alpha);
        GUI.Label(rect, glyph, style);
    }

    /// <summary>整行文本绘制：无背景模式下同样加四向黑色描边。</summary>
    private void DrawOutlined(Rect rect, string text, GUIStyle style, float alpha)
    {
        float o = Mathf.Max(1f, DockDraw.U(1.5f));
        GUI.color = new Color(0f, 0f, 0f, alpha * 0.82f);
        GUI.Label(new Rect(rect.x - o, rect.y, rect.width, rect.height), text, style);
        GUI.Label(new Rect(rect.x + o, rect.y, rect.width, rect.height), text, style);
        GUI.Label(new Rect(rect.x, rect.y - o, rect.width, rect.height), text, style);
        GUI.Label(new Rect(rect.x, rect.y + o, rect.width, rect.height), text, style);
        GUI.color = new Color(1f, 1f, 1f, alpha);
        GUI.Label(rect, text, style);
    }

    /// <summary>
    /// 整行文本的宽度测量缓存：文本与字号都没变就直接返回旧值。
    /// GUIStyle.CalcSize 每次都会分配 GUIContent 和 Vector2，绝不能进逐帧路径。
    /// </summary>
    private float MeasureCached(GUIStyle style, string text, int fontSize, ref string cachedText, ref float cachedWidth)
    {
        if (_fbFontSize != fontSize)
        {
            _fbFontSize = fontSize;
            cachedText = "\u0000changed";
            cachedWidth = 0f;
        }

        if (string.IsNullOrEmpty(text))
        {
            return 0f;
        }

        if (string.Equals(text, cachedText, StringComparison.Ordinal))
        {
            return cachedWidth;
        }

        cachedText = text;
        cachedWidth = style.CalcSize(new GUIContent(text)).x;
        return cachedWidth;
    }
}
