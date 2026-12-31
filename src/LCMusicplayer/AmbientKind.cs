namespace LCMusicplayer;

/// <summary>
/// 环境主题的场景类型。<see cref="None"/> 表示 1.3.0 之前的纯配色主题，
/// 不会创建任何氛围纹理、不跑任何粒子，保持原有零额外开销。
/// 其余每一项对应 <c>Ui/AmbientBackdrop.cs</c> 里一套程序化场景与粒子效果。
/// </summary>
public enum AmbientKind
{
    None = 0,

    /// <summary>冰川洞窟：冰棱尖峰 + 霜雪飘落。</summary>
    GlacierCave,

    /// <summary>地狱熔炉：熔岩裂纹 + 余烬上升。</summary>
    Inferno,

    /// <summary>深空星海：星云 + 星点 + 流星。</summary>
    Astral,

    /// <summary>幽深林间：树冠剪影 + 萤火虫。</summary>
    Verdant,

    /// <summary>落日沙海：层叠沙丘 + 风沙。</summary>
    Dunes,

    /// <summary>赛博雨夜：霓虹光柱 + 斜落雨丝。</summary>
    NeonRain,
}
