using UnityEngine;

namespace LCMusicplayer;

/// <summary>
/// Dock 栏的一整套配色。
///
/// 每个界面元素、每张纹理都由当前主题现算，所以换主题只是改一个配置值，下一帧绘制就已经是新颜色，
/// 不用重开游戏。<see cref="Classic"/> 是最早的暖金基线，任何时候都能退回去。
/// </summary>
public sealed partial class UiTheme
{
    public readonly string Id;

    public readonly string NameEn;

    public readonly string NameZh;

    /// <summary>主题下拉菜单里显示的「中文名 / English Name」，构造期算一次，逐帧零字符串拼接。</summary>
    public readonly string BilingualLabel;

    // 窗口外壳与卡片。
    public readonly Color Window;

    public readonly Color Panel;

    public readonly Color CardFill;

    public readonly Color CardBorder;

    public readonly Color CardInner;

    public readonly Color Button;

    public readonly Color Active;

    public readonly Color Disabled;

    // 文字。
    public readonly Color TextBright;

    public readonly Color TextSoft;

    public readonly Color TextMuted;

    public readonly Color TextDim;

    public readonly Color ValueText;

    // 强调色与状态色。
    public readonly Color Accent;

    public readonly Color Selected;

    /// <summary>实心强调色按钮上的文字色。旧主题默认回落到 Window，浅色主题靠它保证 AA 对比度。</summary>
    public readonly Color OnAccent;

    public readonly Color Good;

    public readonly Color Warn;

    public readonly Color Info;

    public readonly Color Danger;

    // 胶囊标签（状态小条）。
    public readonly Color ChipInfoFill;

    public readonly Color ChipGoodFill;

    public readonly Color ChipWarnFill;

    public readonly Color ChipDangerFill;

    public readonly Color ChipInfoText;

    public readonly Color ChipGoodText;

    public readonly Color ChipWarnText;

    public readonly Color ChipDangerText;

    // 轮盘。
    public readonly Color WheelSlice;

    public readonly Color WheelSliceEmpty;

    public readonly Color WheelSliceHot;

    public readonly Color WheelHub;

    public readonly Color WheelHubHot;

    public readonly Color WheelText;

    public readonly Color WheelRow;

    public readonly Color WheelRowActive;

    public readonly Color WheelChipFill;

    public readonly Color WheelChipBorder;

    public readonly Color WheelChipOnFill;

    public readonly Color WheelChipOnBorder;

    public readonly Color WheelGlow;

    // 全屏背景压暗。
    public readonly Color Dim;

    // 歌词进度条。
    public readonly Color LyricFillStart;

    public readonly Color LyricFillEnd;

    public readonly Color LyricGlow;

    // 默认封面占位。
    public readonly Color NoteDisc;

    public readonly Color NoteGlyph;

    /// <summary>场景氛围类型；<see cref="AmbientKind.None"/> 表示纯配色主题，零氛围开销。</summary>
    public readonly AmbientKind Ambient;

    private UiTheme(
        string id, string nameEn, string nameZh,
        Color window, Color panel, Color cardFill, Color cardBorder, Color cardInner,
        Color button, Color active, Color disabled,
        Color textBright, Color textSoft, Color textMuted, Color textDim, Color valueText,
        Color accent, Color selected, Color good, Color warn, Color info, Color danger,
        Color chipInfoFill, Color chipGoodFill, Color chipWarnFill, Color chipDangerFill,
        Color chipInfoText, Color chipGoodText, Color chipWarnText, Color chipDangerText,
        Color wheelSlice, Color wheelSliceEmpty, Color wheelSliceHot,
        Color wheelHub, Color wheelHubHot, Color wheelText, Color wheelRow, Color wheelRowActive,
        Color wheelChipFill, Color wheelChipBorder, Color wheelChipOnFill, Color wheelChipOnBorder,
        Color wheelGlow, Color dim, Color lyricFillStart, Color lyricFillEnd, Color lyricGlow,
        Color noteDisc, Color noteGlyph, Color onAccent = default, AmbientKind ambient = AmbientKind.None)
    {
        Id = id;
        NameEn = nameEn;
        NameZh = nameZh;
        BilingualLabel = nameZh + " / " + nameEn;
        Window = window;
        Panel = panel;
        CardFill = cardFill;
        CardBorder = cardBorder;
        CardInner = cardInner;
        Button = button;
        Active = active;
        Disabled = disabled;
        TextBright = textBright;
        TextSoft = textSoft;
        TextMuted = textMuted;
        TextDim = textDim;
        ValueText = valueText;
        Accent = accent;
        Selected = selected;
        OnAccent = onAccent.a > 0f ? onAccent : window;
        Good = good;
        Warn = warn;
        Info = info;
        Danger = danger;
        ChipInfoFill = chipInfoFill;
        ChipGoodFill = chipGoodFill;
        ChipWarnFill = chipWarnFill;
        ChipDangerFill = chipDangerFill;
        ChipInfoText = chipInfoText;
        ChipGoodText = chipGoodText;
        ChipWarnText = chipWarnText;
        ChipDangerText = chipDangerText;
        WheelSlice = wheelSlice;
        WheelSliceEmpty = wheelSliceEmpty;
        WheelSliceHot = wheelSliceHot;
        WheelHub = wheelHub;
        WheelHubHot = wheelHubHot;
        WheelText = wheelText;
        WheelRow = wheelRow;
        WheelRowActive = wheelRowActive;
        WheelChipFill = wheelChipFill;
        WheelChipBorder = wheelChipBorder;
        WheelChipOnFill = wheelChipOnFill;
        WheelChipOnBorder = wheelChipOnBorder;
        WheelGlow = wheelGlow;
        Dim = dim;
        LyricFillStart = lyricFillStart;
        LyricFillEnd = lyricFillEnd;
        LyricGlow = lyricGlow;
        NoteDisc = noteDisc;
        NoteGlyph = noteGlyph;
        Ambient = ambient;
    }

    /// <summary>#RRGGBB 加一个单独的不透明度，这样一行配色还能写在一行里。</summary>
    private static Color C(uint rgb, float alpha = 1f)
    {
        return new Color(
            ((rgb >> 16) & 0xFF) / 255f,
            ((rgb >> 8) & 0xFF) / 255f,
            (rgb & 0xFF) / 255f,
            alpha);
    }

    /// <summary>经典暖金：最早的配色，退路基线，数值一个不差地留着。</summary>
    public static readonly UiTheme Classic = new UiTheme(
        "classic", "Classic", "经典金",
        new Color(0.08f, 0.06f, 0.04f, 0.97f),
        new Color(0.13f, 0.095f, 0.065f, 0.96f),
        new Color(0.155f, 0.1f, 0.055f, 0.97f),
        new Color(0.86f, 0.56f, 0.22f, 0.86f),
        new Color(0.3f, 0.2f, 0.1f, 0.82f),
        new Color(0.32f, 0.21f, 0.11f, 0.96f),
        new Color(0.31f, 0.21f, 0.11f, 0.96f),
        new Color(0.12f, 0.105f, 0.09f, 0.88f),
        new Color(1f, 0.91f, 0.76f),
        new Color(0.91f, 0.82f, 0.68f),
        new Color(0.72f, 0.63f, 0.5f),
        new Color(0.48f, 0.42f, 0.34f),
        new Color(0.95f, 0.86f, 0.72f),
        new Color(0.86f, 0.56f, 0.22f),
        new Color(0.6f, 0.95f, 0.65f),
        new Color(0.24f, 0.86f, 0.52f, 0.88f),
        new Color(1f, 0.7f, 0.22f, 0.9f),
        new Color(0.14f, 0.58f, 0.86f, 0.86f),
        new Color(1f, 0.28f, 0.2f, 0.92f),
        new Color(0.025f, 0.1f, 0.155f, 0.78f),
        new Color(0.035f, 0.145f, 0.095f, 0.78f),
        new Color(0.19f, 0.125f, 0.035f, 0.8f),
        new Color(0.19f, 0.045f, 0.04f, 0.82f),
        new Color(0.86f, 0.95f, 1f),
        new Color(0.86f, 1f, 0.9f),
        new Color(1f, 0.94f, 0.78f),
        new Color(1f, 0.86f, 0.82f),
        new Color(0.105f, 0.105f, 0.115f, 0.97f),
        new Color(0.075f, 0.075f, 0.085f, 0.72f),
        new Color(0.25f, 0.24f, 0.62f, 0.99f),
        new Color(0.16f, 0.16f, 0.17f, 0.99f),
        new Color(0.22f, 0.21f, 0.5f, 0.99f),
        new Color(0.87f, 0.87f, 0.9f),
        new Color(0.145f, 0.145f, 0.155f, 0.96f),
        new Color(0.34f, 0.27f, 0.8f, 0.98f),
        new Color(0.07f, 0.08f, 0.11f, 0.86f),
        new Color(0.30f, 0.33f, 0.40f, 0.9f),
        new Color(0.14f, 0.40f, 0.60f, 0.94f),
        new Color(0.46f, 0.74f, 0.98f, 1f),
        new Color(0.30f, 0.34f, 0.75f, 0.16f),
        new Color(0.012f, 0.016f, 0.025f, 0.62f),
        new Color(0.30f, 0.62f, 0.95f, 1f),
        new Color(0.62f, 0.88f, 1f, 1f),
        new Color(0.74f, 0.92f, 1f, 0.95f),
        new Color(0.28f, 0.28f, 0.32f),
        new Color(0.88f, 0.88f, 0.92f));

    /// <summary>深藏青玻璃配电光蓝 / 紫：出厂默认。</summary>
    public static readonly UiTheme Aurora = new UiTheme(
        "aurora", "Aurora", "极光蓝",
        C(0x0B0F18, 0.97f), C(0x121826, 0.96f), C(0x18202F, 0.97f),
        C(0x6E8BFF, 0.82f), C(0x243156, 0.78f), C(0x1E2942, 0.96f),
        C(0x2C3C60, 0.96f), C(0x0E121C, 0.88f),
        C(0xEAF0FF), C(0xC9D4F2), C(0x94A0C4), C(0x5A6485), C(0xDCE6FF),
        C(0x6E8BFF), C(0x6EE7FF), C(0x34D399), C(0xFBBF24), C(0x60A5FA), C(0xFB7185),
        C(0x0A1A2E, 0.78f), C(0x0A2018, 0.78f), C(0x2A1F08, 0.80f), C(0x2A0C12, 0.82f),
        C(0xBEE3FF), C(0xC9FFE4), C(0xFFE9B8), C(0xFFD3D8),
        C(0x151B2A, 0.97f), C(0x0D111B, 0.72f), C(0x3D4C8F, 0.99f),
        C(0x1B2233, 0.99f), C(0x2C355E, 0.99f), C(0xDDE4FF),
        C(0x1B2130, 0.96f), C(0x3A4C8A, 0.98f),
        C(0x161E30, 0.86f), C(0x394665, 0.90f), C(0x2E4E8F, 0.94f), C(0x7FB6FF, 1f),
        C(0x4F7DFF, 0.20f),
        C(0x05070D, 0.66f),
        C(0x3E7BFF, 1f), C(0x8FD8FF, 1f), C(0x9BD8FF, 0.95f),
        C(0x2A3450), C(0xDCE6FF));

    /// <summary>深紫檀配玫瑰 / 兰紫。</summary>
    public static readonly UiTheme Sakura = new UiTheme(
        "sakura", "Sakura", "樱花红",
        C(0x120A10, 0.97f), C(0x1E111A, 0.96f), C(0x281623, 0.97f),
        C(0xE58FB8, 0.82f), C(0x45253A, 0.78f), C(0x37202F, 0.96f),
        C(0x4B2A40, 0.96f), C(0x170E14, 0.88f),
        C(0xFFEAF4), C(0xF2CBDD), C(0xC79BB4), C(0x8A6379), C(0xFFDCEB),
        C(0xE58FB8), C(0xFF9EC7), C(0x7BE0B8), C(0xFFC46B), C(0xC9A7FF), C(0xFF6B81),
        C(0x291226, 0.78f), C(0x0F241D, 0.78f), C(0x2B1D08, 0.80f), C(0x2B0D13, 0.82f),
        C(0xF3D6FF), C(0xCFFFE9), C(0xFFE7BC), C(0xFFD2DA),
        C(0x1B1018, 0.97f), C(0x130B11, 0.72f), C(0x7A2F58, 0.99f),
        C(0x241520, 0.99f), C(0x4A2740, 0.99f), C(0xF6DCE8),
        C(0x241722, 0.96f), C(0x6A3454, 0.98f),
        C(0x241522, 0.86f), C(0x4A2C3D, 0.90f), C(0x7A3A60, 0.94f), C(0xF0A9CC, 1f),
        C(0xC95C93, 0.20f),
        C(0x0B0509, 0.66f),
        C(0xC96A9B, 1f), C(0xFFC2DE, 1f), C(0xFFC9E1, 0.95f),
        C(0x3A2433), C(0xFFEAF4));

    /// <summary>深墨绿配薄荷。</summary>
    public static readonly UiTheme Mint = new UiTheme(
        "mint", "Mint", "薄荷青",
        C(0x07110E, 0.97f), C(0x0D1B16, 0.96f), C(0x12241D, 0.97f),
        C(0x4FD1A5, 0.82f), C(0x1D3A2F, 0.78f), C(0x173127, 0.96f),
        C(0x1E4234, 0.96f), C(0x0A1410, 0.88f),
        C(0xE6FFF5), C(0xC2EEDD), C(0x86B8A6), C(0x52796B), C(0xD8FFF0),
        C(0x4FD1A5), C(0x6EF0C0), C(0x3EE6A0), C(0xF5C451), C(0x4CC9F0), C(0xFF6B6B),
        C(0x07231F, 0.78f), C(0x0A2418, 0.78f), C(0x2A1F08, 0.80f), C(0x2A0C12, 0.82f),
        C(0xC8FFF2), C(0xD6FFE9), C(0xFFEFC2), C(0xFFD4D4),
        C(0x111C17, 0.97f), C(0x0B1310, 0.72f), C(0x1F5A46, 0.99f),
        C(0x18261F, 0.99f), C(0x24503E, 0.99f), C(0xD6F5E8),
        C(0x17241E, 0.96f), C(0x2C5B46, 0.98f),
        C(0x15231D, 0.86f), C(0x315345, 0.90f), C(0x1F5A46, 0.94f), C(0x8BE8C4, 1f),
        C(0x2FA87F, 0.20f),
        C(0x040A08, 0.66f),
        C(0x2FA87F, 1f), C(0x9BF5CF, 1f), C(0xA9F5D4, 0.95f),
        C(0x223A2F), C(0xD8FFF0));

    /// <summary>近黑石墨配银色与冰蓝高光。</summary>
    public static readonly UiTheme Obsidian = new UiTheme(
        "obsidian", "Obsidian", "黑曜石",
        C(0x08090B, 0.97f), C(0x101215, 0.96f), C(0x16181D, 0.97f),
        C(0x9AA4B2, 0.72f), C(0x2A2E36, 0.78f), C(0x1C1F24, 0.96f),
        C(0x2A2E36, 0.96f), C(0x111316, 0.88f),
        C(0xF5F7FA), C(0xD5DAE2), C(0x98A1AE), C(0x5F6772), C(0xE8EDF4),
        C(0x8FD3FF), C(0x8FD3FF), C(0x56D364), C(0xE3B341), C(0x79C0FF), C(0xFF7B72),
        C(0x0F1A24, 0.78f), C(0x0E2014, 0.78f), C(0x261F0A, 0.80f), C(0x260E0D, 0.82f),
        C(0xC9E7FF), C(0xC6F6CB), C(0xFFEDB8), C(0xFFD3D0),
        C(0x14161A, 0.97f), C(0x0D0E11, 0.72f), C(0x3A4A63, 0.99f),
        C(0x1B1E24, 0.99f), C(0x2C333E, 0.99f), C(0xE1E5EB),
        C(0x1A1D23, 0.96f), C(0x3A404B, 0.98f),
        C(0x181B21, 0.86f), C(0x3A404B, 0.90f), C(0x2E4A66, 0.94f), C(0x9BD0FF, 1f),
        C(0x5A86B8, 0.20f),
        C(0x040506, 0.66f),
        C(0x4A8FD4, 1f), C(0xAFD8FF, 1f), C(0xC2E2FF, 0.95f),
        C(0x2C313A), C(0xE8EDF4));

    /// <summary>深空黑：中性灰底配电光蓝，面板几乎没有色相，全靠强调色撑住整套观感。</summary>
    public static readonly UiTheme DeepDark = new UiTheme(
        "deepdark", "Deep Dark", "深空黑",
        C(0x08090B, 0.97f), C(0x101215, 0.96f), C(0x16181C, 0.97f),
        C(0x3A4049, 0.85f), C(0x212630, 0.72f), C(0x1B1E24, 0.96f),
        C(0x2A2F38, 0.96f), C(0x0C0E11, 0.88f),
        C(0xF2F5F8), C(0xC8D0DA), C(0x8A94A2), C(0x5A6371), C(0xE6ECF3),
        C(0x7FA7FF), C(0x9BE8FF), C(0x4ADE80), C(0xF0B429), C(0x60A5FA), C(0xF47174),
        C(0x0A1524, 0.78f), C(0x0A1F14, 0.78f), C(0x241A06, 0.80f), C(0x240A0D, 0.82f),
        C(0xCBE2FF), C(0xB8F5D2), C(0xFFE7B0), C(0xFFC9CE),
        C(0x121418, 0.97f), C(0x0A0B0D, 0.72f), C(0x353B46, 0.99f),
        C(0x14171C, 0.99f), C(0x2A303A, 0.99f), C(0xE4EAF2),
        C(0x14171B, 0.96f), C(0x3A414D, 0.98f),
        C(0x14171C, 0.86f), C(0x3A4049, 0.90f), C(0x2A3550, 0.94f), C(0xA8CBFF, 1f),
        C(0x7FA7FF, 0.18f),
        C(0x030405, 0.62f),
        C(0x6FA8FF, 1f), C(0xCFE6FF, 1f), C(0xCFE6FF, 0.95f),
        C(0x232A34), C(0xE4EAF2));

    /// <summary>达尔库拉：JetBrains 编辑器的暖石墨配色，经典蓝配琥珀，看着像在写代码。</summary>
    public static readonly UiTheme Darcula = new UiTheme(
        "darcula", "Darcula", "达尔库拉",
        C(0x212121, 0.97f), C(0x2B2B2B, 0.96f), C(0x313335, 0.97f),
        C(0x4E5254, 0.85f), C(0x3C3F41, 0.72f), C(0x3C3F41, 0.96f),
        C(0x4E5157, 0.96f), C(0x1A1A1A, 0.88f),
        C(0xF2F2F2), C(0xC9C9C9), C(0x999999), C(0x6E6E6E), C(0xE8E8E8),
        C(0x589DF6), C(0x7EC8F0), C(0x8BC98B), C(0xFFC66D), C(0x6897BB), C(0xFF6B68),
        C(0x1F2A33, 0.78f), C(0x1D2A1D, 0.78f), C(0x2E2612, 0.80f), C(0x2E1A1A, 0.82f),
        C(0xBFDBF7), C(0xC6EFC6), C(0xFFE3B0), C(0xFFC9C7),
        C(0x303234, 0.97f), C(0x1F1F1F, 0.72f), C(0x3E5A78, 0.99f),
        C(0x35383A, 0.99f), C(0x4A5566, 0.99f), C(0xE4E4E4),
        C(0x2E3133, 0.96f), C(0x3E5A78, 0.98f),
        C(0x2E3133, 0.86f), C(0x4E5254, 0.90f), C(0x2E4C6B, 0.94f), C(0x8FC4F0, 1f),
        C(0x589DF6, 0.20f),
        C(0x121212, 0.66f),
        C(0x4A88C7, 1f), C(0x9BD1F5, 1f), C(0x9BD1F5, 0.95f),
        C(0x3C3F41), C(0xE8E8E8));

    /// <summary>虚幻蓝：蓝黑底配电光青，圆角外壳配雪层质感的那一套。</summary>
    public static readonly UiTheme Unreal = new UiTheme(
        "unreal", "Unreal", "虚幻蓝",
        C(0x121417, 0.97f), C(0x1A1D21, 0.96f), C(0x22262B, 0.97f),
        C(0x0E86D4, 0.80f), C(0x2E3A45, 0.72f), C(0x262B31, 0.96f),
        C(0x0E5A8A, 0.96f), C(0x0E1013, 0.88f),
        C(0xEAF4FF), C(0xC2D2E0), C(0x8A9AA8), C(0x5A6A78), C(0xDFF0FF),
        C(0x2AA6F0), C(0x00E0FF), C(0x4ED17A), C(0xFFB020), C(0x4FA8FF), C(0xFF5A5A),
        C(0x08202E, 0.78f), C(0x0A2018, 0.78f), C(0x2A1E06, 0.80f), C(0x2A0A0E, 0.82f),
        C(0xBFE8FF), C(0xC6FFDD), C(0xFFE2AE), C(0xFFD0D4),
        C(0x1A2228, 0.97f), C(0x101418, 0.72f), C(0x0E5A8A, 0.99f),
        C(0x1C252B, 0.99f), C(0x1E4F73, 0.99f), C(0xDFF0FF),
        C(0x1C2429, 0.96f), C(0x1E5378, 0.98f),
        C(0x1C2429, 0.86f), C(0x354B58, 0.90f), C(0x14567F, 0.94f), C(0x6FD3FF, 1f),
        C(0x00A0FF, 0.20f),
        C(0x04080B, 0.66f),
        C(0x0E86D4, 1f), C(0x7FE3FF, 1f), C(0x7FE3FF, 0.95f),
        C(0x243039), C(0xDFF0FF));

    /// <summary>
    /// 可选主题，按展示顺序排列。前 8 套保持原有色值不变；中间 6 套为 OKLCH 语义色板；最后 6 套为 1.3.0 环境主题。
    ///
    /// 这里必须用惰性属性而不是静态字段初始化器：本类是 partial 的，Nocturne~NeonRain 声明在
    /// UiTheme.NewThemes.cs / UiTheme.AmbientThemes.cs 里，而 C# 的静态字段初始化器按编译单元里的
    /// 文件顺序执行（AmbientThemes → 本文件 → NewThemes）。如果 All 用字段初始化器，构建数组时
    /// NewThemes 里的六套 OKLCH 主题还没初始化，数组里就是一串 null——玩家选到其中任何一套
    /// 都会让 ToTheme 返回 null，进而每一帧 OnGUI 抛 NRE，界面从此打不开。
    /// 惰性求值把数组的构建推迟到首次访问时，那时整个类型的静态初始化早已完成。
    /// </summary>
    private static UiTheme[]? _all;

    public static UiTheme[] All => _all ??= new UiTheme[]
    {
        Aurora, Classic, Sakura, Mint, Obsidian, DeepDark, Darcula, Unreal,
        Nocturne, Ember, Volt, Abyss, Glacier, Parchment,
        GlacierCave, Inferno, Astral, Verdant, Dunes, NeonRain
    };

    /// <summary>纯配色主题的数量，也是环境主题在 <see cref="All"/> 与下拉菜单里的起始下标。</summary>
    public const int PaletteCount = 14;

    /// <summary>是不是带场景氛围的环境主题。</summary>
    public bool IsAmbient => Ambient != AmbientKind.None;

    public string DisplayName(bool chinese)
    {
        return chinese ? NameZh : NameEn;
    }

    /// <summary>暖金基线。它在细节装饰上走最简路径，切回来就等于回到最初的界面。</summary>
    public bool IsClassic => string.Equals(Id, "classic", System.StringComparison.Ordinal);

    /// <summary>把配置里的值翻成主题；认不出来的值一律回落到极光蓝。</summary>
    public static UiTheme Get(string? id)
    {
        if (!string.IsNullOrEmpty(id))
        {
            string trimmed = id.Trim();
            for (int i = 0; i < All.Length; i++)
            {
                if (string.Equals(All[i].Id, trimmed, System.StringComparison.OrdinalIgnoreCase))
                {
                    return All[i];
                }
            }
            for (int i = 0; i < All.Length; i++)
            {
                if (string.Equals(All[i].NameZh, trimmed, System.StringComparison.Ordinal)
                    || string.Equals(All[i].NameEn, trimmed, System.StringComparison.OrdinalIgnoreCase))
                {
                    return All[i];
                }
            }

            // 早期版本的中文名继续认，老配置文件不用手动改。
            if (string.Equals(trimmed, "经典暖金", System.StringComparison.Ordinal)
                || string.Equals(trimmed, "Classic Gold", System.StringComparison.OrdinalIgnoreCase))
            {
                return Classic;
            }
            if (string.Equals(trimmed, "樱雾粉", System.StringComparison.Ordinal))
            {
                return Sakura;
            }
            if (string.Equals(trimmed, "曜黑银", System.StringComparison.Ordinal))
            {
                return Obsidian;
            }
        }
        return Aurora;
    }

    /// <summary>主题在 <see cref="All"/> 里的序号，用于轮换。</summary>
    public static int IndexOf(UiTheme theme)
    {
        for (int i = 0; i < All.Length; i++)
        {
            if (ReferenceEquals(All[i], theme))
            {
                return i;
            }
        }
        return 0;
    }
}
