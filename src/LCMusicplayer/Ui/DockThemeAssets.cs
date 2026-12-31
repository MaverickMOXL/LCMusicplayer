using System.Collections.Generic;
using UnityEngine;

namespace LCMusicplayer.Ui;

/// <summary>
/// 按系统字体现做一个能显示中文的动态字体，按字号缓存，免得每帧重建。
/// IMGUI 自带的字体没有中文字形，歌名一出现中文就会变成方块，所以这里统一走系统字体。
/// </summary>
internal static class UiFont
{
    private static readonly string[] Candidates =
    {
        "Microsoft YaHei UI",
        "Microsoft YaHei",
        "PingFang SC",
        "Noto Sans CJK SC",
        "Source Han Sans SC",
        "WenQuanYi Micro Hei",
        "Arial Unicode MS",
        "Arial",
    };

    private static readonly Dictionary<int, Font> Cache = new Dictionary<int, Font>();

    internal static Font? Get(int pixelSize)
    {
        if (pixelSize < 8)
        {
            pixelSize = 8;
        }

        if (Cache.TryGetValue(pixelSize, out Font? cached) && cached != null)
        {
            return cached;
        }

        Font? font = Font.CreateDynamicFontFromOSFont(Candidates, pixelSize);
        if (font == null && GUI.skin != null)
        {
            font = GUI.skin.font;
        }

        if (font != null)
        {
            Cache[pixelSize] = font;
        }

        return font;
    }

    internal static void Clear()
    {
        Cache.Clear();
    }
}

/// <summary>
/// 绘图小工具：圆角纹理、三段切片、九宫格、纯色块。
/// 所有尺寸都按 1080p 设计，运行期乘屏幕高度得到实际像素，保证 720p 和 4K 观感一致。
/// </summary>
internal static class DockDraw
{
    private static Texture2D? _solid;

    // 一帧里 U() 会被调用几百次（每个矩形、每行文字都要换算一遍），
    // Screen.height 是原生调用、除法也不便宜，所以把比例缓存下来，每帧开头刷一次。
    private static float _unitScale = -1f;
    private static int _unitHeight = -1;

    /// <summary>当前分辨率相对 1080p 的缩放比例，供外部需要成批换算的地方直接读。</summary>
    internal static float UnitScale
    {
        get
        {
            if (_unitScale < 0f)
            {
                RefreshUnit();
            }

            return _unitScale;
        }
    }

    /// <summary>
    /// 每帧开头调一次即可：屏幕分辨率变了才重算比例，没变就是个整数比较，
    /// 比每次绘制都去读 Screen.height 便宜得多。
    /// </summary>
    internal static void RefreshUnit()
    {
        int height = Screen.height;
        if (height == _unitHeight && _unitScale > 0f)
        {
            return;
        }

        _unitHeight = height;
        _unitScale = height / 1080f;
    }

    /// <summary>把设计稿尺寸换算成当前分辨率下的像素。</summary>
    internal static float U(float value)
    {
        if (_unitScale < 0f)
        {
            RefreshUnit();
        }

        return value * _unitScale;
    }

    internal static Color WithAlpha(Color color, float alpha)
    {
        color.a = alpha;
        return color;
    }

    internal static Texture2D Solid
    {
        get
        {
            if (_solid == null)
            {
                _solid = new Texture2D(1, 1, TextureFormat.RGBA32, false)
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
                _solid.SetPixel(0, 0, Color.white);
                _solid.Apply();
            }

            return _solid;
        }
    }

    internal static void Fill(Rect rect, Color color)
    {
        if (color.a <= 0f)
        {
            return;
        }

        GUI.DrawTexture(rect, Solid, ScaleMode.StretchToFill, true, 0f, color, 0f, 0f);
    }

    /// <summary>四边描边，宽度按像素算，边框不会因为缩放变虚。</summary>
    internal static void Outline(Rect rect, Color color, float thickness)
    {
        if (thickness <= 0f || color.a <= 0f)
        {
            return;
        }

        Fill(new Rect(rect.x, rect.y, rect.width, thickness), color);
        Fill(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), color);
        Fill(new Rect(rect.x, rect.y + thickness, thickness, rect.height - thickness * 2f), color);
        Fill(new Rect(rect.xMax - thickness, rect.y + thickness, thickness, rect.height - thickness * 2f), color);
    }

    /// <summary>
    /// 建一张可写纹理，顺手设好 hideFlags。像素统一走 SetPixels32 + 一次 Apply：
    /// 逐像素 SetPixel 每次都要过一遍托管到原生的封送，换主题时四张行纹理叠起来就是那一下卡顿。
    /// </summary>
    private static Texture2D NewTexture(int width, int height)
    {
        return new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            hideFlags = HideFlags.HideAndDontSave
        };
    }

    /// <summary>单像素宽的竖直渐变，用作卷轴上下沿的渐隐遮罩。</summary>
    internal static Texture2D MakeFadeTex(int height, bool fromTop)
    {
        Texture2D texture = NewTexture(1, height);
        Color32[] pixels = new Color32[height];
        for (int y = 0; y < height; y++)
        {
            // 纹理坐标向上、屏幕坐标向下：上沿遮罩越往下越透明。
            float t = (float)y / Mathf.Max(1, height - 1);
            float alpha = fromTop ? t : 1f - t;
            pixels[y] = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha));
        }

        texture.SetPixels32(pixels);
        texture.Apply();
        return texture;
    }

    /// <summary>横向渐变（左端 → 右端）：卡片顶部的强调色条用它做「左实右隐」。</summary>
    internal static Texture2D MakeFadeTexX(int width, Color left, Color right)
    {
        Texture2D texture = NewTexture(width, 1);
        Color32[] pixels = new Color32[width];
        for (int x = 0; x < width; x++)
        {
            float t = (float)x / Mathf.Max(1, width - 1);
            pixels[x] = Color.Lerp(left, right, t);
        }

        texture.SetPixels32(pixels);
        texture.Apply();
        return texture;
    }

    /// <summary>竖直颜色渐变（顶部最亮、底部全透明，二次缓动），歌词带底光专用。</summary>
    internal static Texture2D MakeFadeTexV(Color top, int height)
    {
        Texture2D texture = NewTexture(1, height);
        Color32[] pixels = new Color32[height];
        for (int y = 0; y < height; y++)
        {
            // 纹理坐标向上、屏幕坐标向下：t=1 是画面上的顶部，亮度随往下走按平方衰减。
            float t = (float)y / Mathf.Max(1, height - 1);
            pixels[y] = new Color(top.r, top.g, top.b, top.a * t * t);
        }

        texture.SetPixels32(pixels);
        texture.Apply();
        return texture;
    }

    /// <summary>两端渐隐、中间亮的分隔线纹理，用来给歌词带做柔和的过渡线。</summary>
    internal static Texture2D MakeRuleTex(int width, Color accent)
    {
        Texture2D texture = NewTexture(width, 1);
        Color32[] pixels = new Color32[width];
        for (int x = 0; x < width; x++)
        {
            float t = (float)x / Mathf.Max(1, width - 1);
            float bell = Mathf.Sin(t * Mathf.PI);
            float alpha = bell * bell * accent.a;
            pixels[x] = new Color(accent.r, accent.g, accent.b, alpha);
        }

        texture.SetPixels32(pixels);
        texture.Apply();
        return texture;
    }

    /// <summary>径向光晕：中心亮、边缘全透明，垫在封面后面柔化方角。</summary>
    internal static Texture2D MakeGlowTex(int size)
    {
        Texture2D texture = NewTexture(size, size);
        Color32[] pixels = new Color32[size * size];
        float center = (size - 1) * 0.5f;
        float radius = Mathf.Max(1f, size * 0.5f);

        for (int y = 0; y < size; y++)
        {
            int row = y * size;
            for (int x = 0; x < size; x++)
            {
                float dx = (x - center) / radius;
                float dy = (y - center) / radius;
                float distance = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = Mathf.Clamp01(1f - distance);
                pixels[row + x] = new Color(1f, 1f, 1f, alpha * alpha);
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply();
        return texture;
    }

    /// <summary>
    /// 圆角矩形纹理。中间平直段在水平方向占一半宽度，配合 <see cref="Capsule"/> 的三段切片，
    /// 条底拉多宽端头都是正圆角，不会被横向拉扁。
    /// </summary>
    internal static Texture2D MakeRoundTex(int width, int height, float radius, Color fill, Color stroke, float strokePx)
    {
        Texture2D texture = NewTexture(width, height);

        // 整张图的像素都在这里定下来，一次 SetPixels32 交上去，省掉每个像素一次 SetPixel 调用。
        Color32[] pixels = new Color32[width * height];
        float halfWidth = width * 0.5f;
        float halfHeight = height * 0.5f;
        float straightX = halfWidth - radius;
        float straightY = halfHeight - radius;
        float edge = Mathf.Max(1f, strokePx);

        // 只有描边与抗锯齿那一圈需要开方：用平方距离先把纯填充区和纯透明区一次筛掉，
        // 换主题重建 5 张圆角纹理时，Mathf.Sqrt 调用量降一个数量级，画面逐像素完全一致。
        float outer2 = (radius + 0.5f) * (radius + 0.5f);
        float inner = Mathf.Max(0f, radius - edge);
        float inner2 = inner * inner;

        for (int y = 0; y < height; y++)
        {
            int row = y * width;
            for (int x = 0; x < width; x++)
            {
                float dx = Mathf.Max(Mathf.Abs(x + 0.5f - halfWidth) - straightX, 0f);
                float dy = Mathf.Max(Mathf.Abs(y + 0.5f - halfHeight) - straightY, 0f);
                float d2 = dx * dx + dy * dy;

                if (d2 > outer2)
                {
                    pixels[row + x] = new Color(0f, 0f, 0f, 0f);
                    continue;
                }

                if (d2 <= inner2)
                {
                    // 此时 distance <= -edge，且 edge >= 1，clamp01(0.5 - distance) 恒为 1。
                    pixels[row + x] = fill;
                    continue;
                }

                float distance = Mathf.Sqrt(d2) - radius;
                Color color = distance > -edge ? stroke : fill;
                color.a *= Mathf.Clamp01(0.5f - distance);
                pixels[row + x] = color;
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply();
        return texture;
    }

    /// <summary>把圆角纹理按「左端帽 / 平直段 / 右端帽」三段画进任意宽高的矩形，端头不走形。</summary>
    internal static void Capsule(Rect rect, Texture2D texture)
    {
        if (texture == null || rect.width <= 0f || rect.height <= 0f)
        {
            return;
        }

        float cap = rect.height * 0.5f;
        if (rect.width <= rect.height)
        {
            GUI.DrawTexture(rect, texture, ScaleMode.StretchToFill, true);
            return;
        }

        GUI.DrawTextureWithTexCoords(
            new Rect(rect.x, rect.y, cap, rect.height), texture, new Rect(0f, 0f, 0.25f, 1f));
        GUI.DrawTextureWithTexCoords(
            new Rect(rect.x + cap, rect.y, rect.width - cap * 2f, rect.height), texture, new Rect(0.25f, 0f, 0.5f, 1f));
        GUI.DrawTextureWithTexCoords(
            new Rect(rect.xMax - cap, rect.y, cap, rect.height), texture, new Rect(0.75f, 0f, 0.25f, 1f));
    }

    /// <summary>
    /// 九宫格画圆角面板：四角固定大小、四边与中心拉伸，大面板的圆角不会被拉成椭圆。
    /// 纹理四角各占 <paramref name="cornerFraction"/> 的宽高。
    /// </summary>
    internal static void NineSlice(Rect rect, Texture2D texture, float cornerFraction, float cornerSize)
    {
        if (texture == null || rect.width <= 0f || rect.height <= 0f)
        {
            return;
        }

        float fraction = Mathf.Clamp(cornerFraction, 0.02f, 0.5f);
        float corner = Mathf.Min(cornerSize, Mathf.Min(rect.width, rect.height) * 0.5f);
        float middleU = 1f - fraction * 2f;
        float middleW = rect.width - corner * 2f;
        float middleH = rect.height - corner * 2f;

        // 四角。
        GUI.DrawTextureWithTexCoords(
            new Rect(rect.x, rect.y, corner, corner), texture, new Rect(0f, 1f - fraction, fraction, fraction));
        GUI.DrawTextureWithTexCoords(
            new Rect(rect.xMax - corner, rect.y, corner, corner), texture, new Rect(1f - fraction, 1f - fraction, fraction, fraction));
        GUI.DrawTextureWithTexCoords(
            new Rect(rect.x, rect.yMax - corner, corner, corner), texture, new Rect(0f, 0f, fraction, fraction));
        GUI.DrawTextureWithTexCoords(
            new Rect(rect.xMax - corner, rect.yMax - corner, corner, corner), texture, new Rect(1f - fraction, 0f, fraction, fraction));

        // 四边。
        if (middleW > 0f)
        {
            GUI.DrawTextureWithTexCoords(
                new Rect(rect.x + corner, rect.y, middleW, corner), texture, new Rect(fraction, 1f - fraction, middleU, fraction));
            GUI.DrawTextureWithTexCoords(
                new Rect(rect.x + corner, rect.yMax - corner, middleW, corner), texture, new Rect(fraction, 0f, middleU, fraction));
        }

        if (middleH > 0f)
        {
            GUI.DrawTextureWithTexCoords(
                new Rect(rect.x, rect.y + corner, corner, middleH), texture, new Rect(0f, fraction, fraction, middleU));
            GUI.DrawTextureWithTexCoords(
                new Rect(rect.xMax - corner, rect.y + corner, corner, middleH), texture, new Rect(1f - fraction, fraction, fraction, middleU));
        }

        // 中心。
        if (middleW > 0f && middleH > 0f)
        {
            GUI.DrawTextureWithTexCoords(
                new Rect(rect.x + corner, rect.y + corner, middleW, middleH), texture, new Rect(fraction, fraction, middleU, middleU));
        }
    }
}

/// <summary>
/// 一套主题对应的纹理与文字样式。主题换了就整组重建，绝不让旧配色留在屏幕上。
/// </summary>
internal sealed class DockThemeAssets
{
    private const int RowTexWidth = 128;
    private const int RowTexHeight = 64;
    private const float RowTexRadius = 32f;
    private const int PanelTexSize = 64;
    private const float PanelTexRadius = 16f;

    private DockThemeAssets()
    {
    }

    internal Texture2D Menu { get; private set; } = null!;

    internal Texture2D MenuHover { get; private set; } = null!;

    internal Texture2D Row { get; private set; } = null!;

    internal Texture2D RowSelected { get; private set; } = null!;

    internal Texture2D RowPlaying { get; private set; } = null!;

    internal GUIStyle Title { get; private set; } = null!;

    internal GUIStyle Subtitle { get; private set; } = null!;

    internal GUIStyle Count { get; private set; } = null!;

    internal GUIStyle Hint { get; private set; } = null!;

    internal GUIStyle MenuItem { get; private set; } = null!;

    internal GUIStyle MenuItemCurrent { get; private set; } = null!;

    internal GUIStyle Body { get; private set; } = null!;

    internal GUIStyle BodyWrap { get; private set; } = null!;

    internal GUIStyle[] RowNames { get; private set; } = null!;

    /// <summary>卷轴行左端的序号（选中项之外的普通色）。</summary>
    internal GUIStyle RowIndex { get; private set; } = null!;

    /// <summary>卷轴行左端的序号，选中项用强调色当游标。</summary>
    internal GUIStyle RowIndexSelected { get; private set; } = null!;

    /// <summary>卷轴行右端的所属歌单，右对齐。</summary>
    internal GUIStyle RowGroup { get; private set; } = null!;

    /// <summary>歌词带当前行。</summary>
    internal GUIStyle LyricLine { get; private set; } = null!;

    /// <summary>歌词带下一行。</summary>
    internal GUIStyle LyricNextLine { get; private set; } = null!;

    /// <summary>逐字绘制用的白色底样式，字色由 GUI.color 逐个字承载，避免改脏共享样式。</summary>
    internal GUIStyle LyricGlyph { get; private set; } = null!;

    /// <summary>歌词带顶部的两端渐隐分隔线。</summary>
    internal Texture2D LyricRule { get; private set; } = null!;

    /// <summary>歌词带的竖直渐变底光：贴着分隔线最亮，往下渐隐到全透明。</summary>
    internal Texture2D LyricBackdrop { get; private set; } = null!;

    /// <summary>行内进度细线的填充：左端强调色实、往右端淡出，像卡拉 OK 的划线。</summary>
    internal Texture2D LyricProgress { get; private set; } = null!;

    /// <summary>间奏呼吸点的柔光圆斑：中心亮、边缘全透明。</summary>
    internal Texture2D LyricDot { get; private set; } = null!;

    /// <summary>HUD 样式接管层的当前句整行（没有逐字时间轴 / 行太长溢出时退回整行）。</summary>
    internal GUIStyle OverlayLine { get; private set; } = null!;

    /// <summary>HUD 样式接管层的逐字白色底样式，字色由 GUI.color 逐个字承载。</summary>
    internal GUIStyle OverlayGlyph { get; private set; } = null!;

    /// <summary>HUD 样式接管层的下一句小字。</summary>
    internal GUIStyle OverlayNext { get; private set; } = null!;

    internal float Scale { get; private set; }

    internal static DockThemeAssets Build(UiTheme theme, float scale)
    {
        DockThemeAssets assets = new DockThemeAssets { Scale = scale };

        // 下拉菜单需要一块实心底，不然浮在游戏画面上看不清；配色照样跟着主题走。
        assets.Menu = DockDraw.MakeRoundTex(
            PanelTexSize, PanelTexSize, PanelTexRadius, DockDraw.WithAlpha(theme.Panel, 0.97f),
            DockDraw.WithAlpha(theme.Accent, 0.75f), 2f);

        assets.MenuHover = DockDraw.MakeRoundTex(
            RowTexWidth, RowTexHeight, RowTexRadius, Color.Lerp(theme.CardFill, theme.Active, 0.45f),
            DockDraw.WithAlpha(theme.Accent, 0.9f), 2f);

        assets.Row = DockDraw.MakeRoundTex(
            RowTexWidth, RowTexHeight, RowTexRadius, DockDraw.WithAlpha(theme.CardFill, 0.92f),
            DockDraw.WithAlpha(theme.CardBorder, 0.9f), 2f);

        assets.RowSelected = DockDraw.MakeRoundTex(
            RowTexWidth, RowTexHeight, RowTexRadius, Color.Lerp(theme.CardFill, theme.Active, 0.55f), theme.Accent, 2f);

        assets.RowPlaying = DockDraw.MakeRoundTex(
            RowTexWidth, RowTexHeight, RowTexRadius, Color.Lerp(theme.CardFill, theme.Active, 0.3f), theme.Selected, 2f);

        assets.Title = Label(TextAnchor.MiddleLeft, theme.TextBright, UiFontSize(20f, scale), FontStyle.Bold);
        assets.Subtitle = Label(TextAnchor.MiddleLeft, theme.TextMuted, UiFontSize(13f, scale), FontStyle.Normal);
        assets.Count = Label(TextAnchor.MiddleRight, theme.TextBright, UiFontSize(13f, scale), FontStyle.Bold);
        assets.Hint = Label(TextAnchor.MiddleCenter, theme.TextMuted, UiFontSize(13f, scale), FontStyle.Normal);
        assets.MenuItem = Label(TextAnchor.MiddleLeft, theme.TextSoft, UiFontSize(15f, scale), FontStyle.Normal);
        assets.MenuItemCurrent = Label(TextAnchor.MiddleLeft, theme.TextBright, UiFontSize(15f, scale), FontStyle.Bold);
        assets.Body = Label(TextAnchor.MiddleCenter, theme.TextSoft, UiFontSize(14f, scale), FontStyle.Normal);
        assets.BodyWrap = Label(TextAnchor.MiddleCenter, theme.TextMuted, UiFontSize(13f, scale), FontStyle.Normal);
        assets.BodyWrap.wordWrap = true;
        assets.LyricLine = Label(TextAnchor.MiddleCenter, theme.TextBright, UiFontSize(18f, scale), FontStyle.Bold);
        assets.LyricNextLine = Label(TextAnchor.MiddleCenter, theme.TextMuted, UiFontSize(13f, scale), FontStyle.Normal);
        assets.LyricGlyph = Label(TextAnchor.MiddleLeft, Color.white, UiFontSize(18f, scale), FontStyle.Bold);
        assets.LyricRule = DockDraw.MakeRuleTex(128, DockDraw.WithAlpha(theme.Accent, 0.55f));
        assets.LyricBackdrop = DockDraw.MakeFadeTexV(DockDraw.WithAlpha(theme.Accent, theme.IsAmbient ? 0.16f : 0.11f), 24);
        assets.LyricProgress = DockDraw.MakeFadeTexX(64, theme.Accent, DockDraw.WithAlpha(theme.Accent, 0.3f));
        assets.LyricDot = DockDraw.MakeGlowTex(24);
        assets.OverlayLine = Label(TextAnchor.MiddleCenter, theme.TextBright, UiFontSize(30f, scale), FontStyle.Bold);
        assets.OverlayGlyph = Label(TextAnchor.MiddleLeft, Color.white, UiFontSize(30f, scale), FontStyle.Bold);
        assets.OverlayNext = Label(TextAnchor.MiddleCenter, theme.TextMuted, UiFontSize(19f, scale), FontStyle.Normal);

        Color[] nameColors = { theme.TextBright, theme.TextSoft, theme.TextMuted };
        int[] nameSizes = { 21, 17, 14 };
        assets.RowNames = new GUIStyle[3];
        for (int i = 0; i < 3; i++)
        {
            assets.RowNames[i] = Label(
                TextAnchor.MiddleCenter, nameColors[i], UiFontSize(nameSizes[i], scale),
                i == 0 ? FontStyle.Bold : FontStyle.Normal);
        }

        // 卷轴行里会用到的「颜色 + 对齐」组合全部预先建好：IMGUI 下共享 GUIStyle 每帧被写一次
        // textColor / alignment 都会把样式状态弄脏，七行三处写入纯属浪费。
        // 每行的淡出统一交给 GUI.color 承载，所以这里只存不透明的基础色。
        assets.RowIndex = Label(TextAnchor.MiddleCenter, theme.TextDim, UiFontSize(14f, scale), FontStyle.Normal);
        assets.RowIndexSelected = Label(TextAnchor.MiddleCenter, theme.Accent, UiFontSize(14f, scale), FontStyle.Normal);
        assets.RowGroup = Label(TextAnchor.MiddleRight, theme.TextMuted, UiFontSize(13f, scale), FontStyle.Normal);

        return assets;
    }

    private static int UiFontSize(float designSize, float scale)
    {
        return Mathf.Max(9, Mathf.RoundToInt(designSize * scale));
    }

    internal static GUIStyle Label(TextAnchor anchor, Color color, int fontSize, FontStyle fontStyle)
    {
        GUIStyle style = new GUIStyle
        {
            alignment = anchor,
            wordWrap = false,
            clipping = TextClipping.Clip,
            fontStyle = fontStyle,
            fontSize = fontSize,
            richText = false,
        };
        Font? font = UiFont.Get(fontSize);
        if (font != null)
        {
            style.font = font;
        }

        style.normal.textColor = color;
        return style;
    }

    internal void Dispose()
    {
        Destroy(Menu);
        Destroy(MenuHover);
        Destroy(Row);
        Destroy(RowSelected);
        Destroy(RowPlaying);
        Destroy(LyricRule);
        Destroy(LyricBackdrop);
        Destroy(LyricProgress);
        Destroy(LyricDot);
    }

    private static void Destroy(Texture2D? texture)
    {
        if (texture != null)
        {
            UnityEngine.Object.Destroy(texture);
        }
    }
}
