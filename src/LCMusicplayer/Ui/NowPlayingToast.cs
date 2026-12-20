using System;
using LCMusicplayer.Music;
using UnityEngine;

namespace LCMusicplayer.Ui;

/// <summary>
/// 屏幕右上角的「正在播放」卡片：左边封面，右边第一行歌名、第二行作者。
///
/// 每次开一首新曲子都会从右侧滑进来、停几秒、再渐隐退场，不影响 Dock 栏的开关状态。
/// 计时用 <see cref="Time.unscaledDeltaTime"/>，这样游戏按 Esc 暂停（timeScale 归零）时
/// 卡片该退场还是会退场，不会一直贴在屏幕上。
/// </summary>
internal sealed class NowPlayingToast
{
    // 以下尺寸都是 1080p 下的设计像素，实际绘制前统一乘 DockDraw.U()。
    private const float CardPadding = 14f;
    private const float CoverSize = 72f;
    private const float TextGap = 16f;
    private const float TitleHeight = 28f;
    private const float ArtistHeight = 19f;
    private const float LineGap = 5f;
    private const float MaxTextWidth = 268f;
    private const float MinTextWidth = 90f;
    private const float MarginRight = 32f;
    private const float MarginTop = 96f;
    private const float CornerSize = 14f;

    // 卡片上的两条细装饰：顶部强调色条、底部剩余时间条。
    private const float EdgeBarHeight = 2f;
    private const float GlowPad = 7f;

    // 出场 / 停留 / 退场：合计约 4.8 秒，刚好够看清歌名又不挡视线。
    private const float EnterSeconds = 0.3f;
    private const float HoldSeconds = 4f;
    private const float ExitSeconds = 0.52f;
    private const float EnterSlide = 26f;
    private const float ExitSlide = 14f;

    /// <summary>整段动画的总时长，Tick 里用它判断卡片该不该收。</summary>
    private const float TotalSeconds = EnterSeconds + HoldSeconds + ExitSeconds;

    private readonly CoverProvider _covers;

    private CoverProvider.Cover? _cover;

    // 除了「正在播放」，这张卡片还要兼任轻提示：切歌模式、播放开关这类没有封面的消息
    // 走 ShowNotice，内容存在下面三个字段里，封面格子改画一个符号。
    private string _noticeTitle = string.Empty;
    private string _noticeSubtitle = string.Empty;
    private string _noticeIcon = string.Empty;

    // 图标格子里的符号要单独一套居中样式：DockThemeAssets.Title 是左对齐给歌名用的，
    // 直接拿来画符号就会贴在格子左边。字号也跟着格子走，别用 20px 的小字占 72px 的格。
    private const float IconFontSize = 30f;
    private GUIStyle? _iconStyle;
    private UiTheme? _iconStyleTheme;
    private float _iconStyleScale = -1f;

    /// <summary>卡片整体缩放（默认 1 就是 1080p 设计比例），给高分屏 / 超宽屏加一档适配。</summary>
    private float _scale = 1f;

    /// <summary>顶部强调色条的渐变纹理，主题一换就要重建（颜色烘进纹理里了）。</summary>
    private Texture2D? _topBar;
    private UiTheme? _topBarTheme;

    /// <summary>封面背后的柔光纹理，纯白遮罩，颜色在绘制时乘上去。</summary>
    private Texture2D? _glow;

    /// <summary>小于 0 表示现在没有卡片；否则是从出场那一刻起的秒数。</summary>
    private float _elapsed = -1f;

    // 量出来的文本宽度只在歌名 / 分辨率变化时重算，别每帧都去 CalcSize。
    private string _measuredTitle = string.Empty;
    private string _measuredArtist = string.Empty;
    private string _fittedTitle = string.Empty;
    private string _fittedArtist = string.Empty;
    private float _measuredUnit = -1f;
    private float _textWidth;

    internal NowPlayingToast(CoverProvider covers)
    {
        _covers = covers;
    }

    /// <summary>卡片是否正在屏幕上（还没退场完）。绘制方靠它省掉一整套布局计算。</summary>
    internal bool IsVisible => (_cover != null || _noticeTitle.Length > 0) && _elapsed >= 0f;

    /// <summary>
    /// 卡片缩放比例：1 等于 1080p 下的设计尺寸，实际像素还会再乘 <see cref="DockDraw.U(float)"/>，
    /// 也就是「分辨率缩放 × 这个比例」。改了就重算文本宽度。
    /// </summary>
    internal float Scale
    {
        get => _scale;
        set
        {
            float clamped = Mathf.Clamp(value, 0.5f, 2.5f);
            if (Mathf.Abs(clamped - _scale) < 0.001f)
            {
                return;
            }

            _scale = clamped;
            _measuredUnit = -1f;
        }
    }

    /// <summary>开始播放一首曲子：卡片重新出场，封面没读过就在后台开读。</summary>
    internal void Show(string path, string fallbackTitle)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        ClearNotice();
        _cover = _covers.Get(path, fallbackTitle);
        _elapsed = 0f;
    }

    /// <summary>
    /// 弹一张不带封面的提示卡，比如切换切歌模式。左边封面格子画一个符号，
    /// 第一行标题、第二行副标题；走和「正在播放」同一套进出场动画，玩家不用学第二套视觉效果。
    /// </summary>
    internal void ShowNotice(string title, string subtitle, string icon)
    {
        if (string.IsNullOrEmpty(title))
        {
            return;
        }

        _cover = null;
        _noticeTitle = title;
        _noticeSubtitle = subtitle ?? string.Empty;
        _noticeIcon = string.IsNullOrEmpty(icon) ? "♪" : icon;
        _elapsed = 0f;
    }

    /// <summary>把提示内容清空，让卡片退场后什么都不剩。</summary>
    private void ClearNotice()
    {
        _noticeTitle = string.Empty;
        _noticeSubtitle = string.Empty;
        _noticeIcon = string.Empty;
    }

    /// <summary>每帧推进一次：接后台读完的封面，并让计时往前走。</summary>
    internal void Tick()
    {
        _covers.Tick();

        if (_elapsed < 0f)
        {
            return;
        }

        // 掉帧时别让一帧跳过整段动画，最多按 0.1 秒算。
        _elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        if (_elapsed >= TotalSeconds)
        {
            _elapsed = -1f;
            _cover = null;
            ClearNotice();
        }
    }

    /// <summary>绘制卡片。素材跟着 Dock 的主题走，换主题时样式自动同步。</summary>
    internal void Draw(DockThemeAssets assets, UiTheme theme)
    {
        if (_elapsed < 0f)
        {
            return;
        }

        // 内容有两种来源：正在播放（封面 + 歌名 + 作者），以及 ShowNotice 发来的纯文字提示。
        // 先把要画的三个量取出来，后面的布局代码就不用区分是哪种卡片了。
        bool notice = _cover == null && _noticeTitle.Length > 0;
        string title = notice ? _noticeTitle : _cover?.Title ?? string.Empty;
        if (string.IsNullOrEmpty(title))
        {
            return;
        }

        string rawArtist = notice ? _noticeSubtitle : _cover?.Artist ?? string.Empty;
        Texture2D? coverTexture = notice ? null : _cover?.Texture;
        string placeholder = notice ? _noticeIcon : "♪";

        // 出场、停留、退场三个阶段共用一次计算：透明度、横向偏移、剩余时长的缓动都在这儿算完。
        Pose pose = Evaluate();
        if (pose.Alpha <= 0.01f)
        {
            return;
        }

        float unit = DockDraw.UnitScale * _scale;
        // 提示卡没有作者可写，空着就行，别退回到「未知作者」。
        string artist = string.IsNullOrEmpty(rawArtist) ? (notice ? string.Empty : Loc.T("未知作者", "Unknown artist")) : rawArtist;
        Measure(assets, title, artist, unit);

        float cardWidth = CardPadding * 2f + CoverSize + TextGap + _textWidth / unit;
        float cardHeight = CardPadding * 2f + CoverSize;
        Rect card = new Rect(
            Screen.width - (MarginRight + cardWidth) * unit + pose.Slide * unit,
            MarginTop * unit,
            cardWidth * unit,
            cardHeight * unit);

        // GUI.color 是全局状态，用完必须还原，否则后面的 Dock 会被一起染透明。
        Color previous = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, pose.Alpha);

        try
        {
            DockDraw.NineSlice(card, assets.Menu, 0.25f, CornerSize * unit);

            Rect coverRect = new Rect(
                card.x + CardPadding * unit,
                card.y + CardPadding * unit,
                CoverSize * unit,
                CoverSize * unit);

            // 封面背后垫一圈主题色柔光：IMGUI 没法给贴图裁圆角，用光晕把方角糊掉，远看就是圆角卡片。
            Rect glowRect = new Rect(
                coverRect.x - GlowPad * unit,
                coverRect.y - GlowPad * unit,
                coverRect.width + GlowPad * unit * 2f,
                coverRect.height + GlowPad * unit * 2f);
            DrawGlow(glowRect, theme, pose.Alpha);

            if (coverTexture != null)
            {
                // ScaleAndCrop：封面多半不是正方形，让它铺满这一格、多余的部分裁掉，
                // 比直接拉伸成一张变形的脸体面得多。
                GUI.DrawTexture(coverRect, coverTexture, ScaleMode.ScaleAndCrop);
                DockDraw.Outline(coverRect, DockDraw.WithAlpha(theme.Accent, 0.5f), Mathf.Max(1f, unit));
            }
            else
            {
                // 没有封面就画个占位符号（提示卡放模式图标），别让卡片左边空一块。
                DockDraw.Fill(coverRect, DockDraw.WithAlpha(theme.CardInner, 0.95f));
                DockDraw.Outline(coverRect, DockDraw.WithAlpha(theme.Accent, 0.35f), Mathf.Max(1f, unit));
                GUI.Label(coverRect, placeholder, IconStyle(assets, theme));
            }

            float textX = coverRect.xMax + TextGap * unit;

            // 竖分隔线：一条 1px 的细线，把图和字的层次分开，跟参考模组的那种排版一个路子。
            // 只占中间一段、颜色压淡，拉满整个格子高度会显得死板又抢眼。
            float dividerHeight = coverRect.height * 0.5f;
            DockDraw.Fill(
                new Rect(coverRect.xMax + TextGap * unit * 0.5f, coverRect.center.y - dividerHeight * 0.5f, Mathf.Max(1f, unit), dividerHeight),
                DockDraw.WithAlpha(theme.CardBorder, 0.45f));

            float textTop = card.y + (card.height - (TitleHeight + LineGap + ArtistHeight) * unit) * 0.5f;
            GUI.Label(new Rect(textX, textTop, _textWidth, TitleHeight * unit), _fittedTitle, assets.Title);
            GUI.Label(
                new Rect(textX, textTop + (TitleHeight + LineGap) * unit, _textWidth, ArtistHeight * unit),
                _fittedArtist,
                assets.Subtitle);

            // 顶部强调色条：随出场动画从左往右展开，颜色由主题定。
            DrawTopBar(card, theme, unit);

            // 底部剩余时间条：从整条缩到没有，提示「这张卡还能看多久」。
            if (pose.Life > 0.001f)
            {
                float inner = card.width - CornerSize * unit * 2f;
                float barWidth = inner * pose.Life;
                DockDraw.Fill(
                    new Rect(card.xMax - CornerSize * unit - barWidth, card.yMax - EdgeBarHeight * unit, barWidth, EdgeBarHeight * unit),
                    DockDraw.WithAlpha(theme.Accent, 0.5f));
            }
        }
        finally
        {
            GUI.color = previous;
        }
    }

    /// <summary>顶部强调色条。宽度跟着入场动画走，出场那一刻不整条硬闪出来。</summary>
    private void DrawTopBar(Rect card, UiTheme theme, float unit)
    {
        if (_topBar == null || !ReferenceEquals(_topBarTheme, theme))
        {
            if (_topBar != null)
            {
                UnityEngine.Object.Destroy(_topBar);
            }

            _topBarTheme = theme;
            _topBar = DockDraw.MakeFadeTexX(64, DockDraw.WithAlpha(theme.Accent, 0.95f), DockDraw.WithAlpha(theme.Accent, 0f));
        }

        float width = (card.width - CornerSize * unit * 2f) * Mathf.Clamp01(_elapsed / (EnterSeconds + 0.25f));
        if (width <= 0.5f)
        {
            return;
        }

        GUI.DrawTexture(
            new Rect(card.x + CornerSize * unit, card.y + 1f, width, EdgeBarHeight * unit),
            _topBar,
            ScaleMode.StretchToFill,
            true);
    }

    /// <summary>封面柔光。颜色在绘制时乘，纹理本身只是一张白色遮罩。</summary>
    private void DrawGlow(Rect rect, UiTheme theme, float alpha)
    {
        if (_glow == null)
        {
            _glow = DockDraw.MakeGlowTex(32);
        }

        // 调用方已经把 GUI.color 压到卡片透明度上了，这里只临时换成主题色，画完还回去。
        Color outer = GUI.color;
        Color accent = theme.Accent;
        GUI.color = new Color(accent.r, accent.g, accent.b, 0.22f * alpha);
        GUI.DrawTexture(rect, _glow, ScaleMode.StretchToFill, true);
        GUI.color = outer;
    }

    /// <summary>
    /// 封面格子里的符号样式：水平垂直都居中、字号比歌名大一号。
    /// 样式里烘了主题色和 UI 缩放，所以这两样一变就重建，别留着旧配色。
    /// </summary>
    private GUIStyle IconStyle(DockThemeAssets assets, UiTheme theme)
    {
        if (_iconStyle != null
            && ReferenceEquals(_iconStyleTheme, theme)
            && Mathf.Abs(_iconStyleScale - assets.Scale) < 0.001f)
        {
            return _iconStyle;
        }

        int fontSize = Mathf.Max(9, Mathf.RoundToInt(IconFontSize * assets.Scale));
        _iconStyle = DockThemeAssets.Label(TextAnchor.MiddleCenter, theme.TextBright, fontSize, FontStyle.Bold);
        _iconStyleTheme = theme;
        _iconStyleScale = assets.Scale;
        return _iconStyle;
    }

    /// <summary>卸载时把自建的纹理销毁干净。</summary>
    internal void Dispose()
    {
        if (_topBar != null)
        {
            UnityEngine.Object.Destroy(_topBar);
            _topBar = null;
            _topBarTheme = null;
        }

        if (_glow != null)
        {
            UnityEngine.Object.Destroy(_glow);
            _glow = null;
        }

        _cover = null;
        ClearNotice();
        _elapsed = -1f;
    }

    /// <summary>一帧的动画状态。三个量都是纯函数算出来的，直接打包返回，省得重复求缓动。</summary>
    private readonly struct Pose
    {
        internal readonly float Alpha;
        internal readonly float Slide;
        internal readonly float Life;

        internal Pose(float alpha, float slide, float life)
        {
            Alpha = alpha;
            Slide = slide;
            Life = life;
        }
    }

    /// <summary>算出这一帧的透明度、横向偏移、剩余时长。</summary>
    private Pose Evaluate()
    {
        if (_elapsed < EnterSeconds)
        {
            float inT = Ease(_elapsed / EnterSeconds);
            return new Pose(inT, (1f - inT) * EnterSlide, 1f);
        }

        float leaving = _elapsed - EnterSeconds - HoldSeconds;
        if (leaving <= 0f)
        {
            float life = Mathf.Clamp01(1f - (_elapsed - EnterSeconds) / (HoldSeconds + ExitSeconds));
            return new Pose(1f, 0f, life);
        }

        float outT = Ease(leaving / ExitSeconds);
        return new Pose(1f - outT, outT * ExitSlide, 0f);
    }

    /// <summary>平滑到两端的缓动，直线淡入淡出看着太生硬。</summary>
    private static float Ease(float t)
    {
        float clamped = Mathf.Clamp01(t);
        return clamped * clamped * (3f - 2f * clamped);
    }

    /// <summary>量文本宽度并按需补省略号；结果缓存，同一个歌名一帧只算一次。</summary>
    private void Measure(DockThemeAssets assets, string title, string artist, float unit)
    {
        if (Mathf.Abs(unit - _measuredUnit) < 0.001f
            && string.Equals(_measuredTitle, title, StringComparison.Ordinal)
            && string.Equals(_measuredArtist, artist, StringComparison.Ordinal))
        {
            return;
        }

        _measuredUnit = unit;
        _measuredTitle = title;
        _measuredArtist = artist;

        float titleWidth = assets.Title.CalcSize(new GUIContent(title)).x;
        float artistWidth = assets.Subtitle.CalcSize(new GUIContent(artist)).x;
        _textWidth = Mathf.Clamp(Mathf.Max(titleWidth, artistWidth), MinTextWidth * unit, MaxTextWidth * unit);

        _fittedTitle = Fit(assets.Title, title, _textWidth);
        _fittedArtist = Fit(assets.Subtitle, artist, _textWidth);
    }

    private static string Fit(GUIStyle style, string text, float maxWidth)
    {
        if (string.IsNullOrEmpty(text) || style.CalcSize(new GUIContent(text)).x <= maxWidth)
        {
            return text;
        }

        // 宽度随字数只会单调变大，所以用二分找最长放得下的前缀：
        // 长歌名从「一个字一个字往回退」改成十几次比较，CalcSize 与临时字符串都少一大截。
        int low = 0;
        int high = text.Length - 1;
        int best = 0;
        while (low <= high)
        {
            int mid = (low + high) >> 1;
            string candidate = text.Substring(0, mid) + "…";
            if (style.CalcSize(new GUIContent(candidate)).x <= maxWidth)
            {
                best = mid;
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        return best > 0 ? text.Substring(0, best) + "…" : "…";
    }
}
