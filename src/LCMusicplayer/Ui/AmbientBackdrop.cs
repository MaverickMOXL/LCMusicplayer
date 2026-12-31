using UnityEngine;

namespace LCMusicplayer.Ui;

/// <summary>
/// 环境主题的氛围层：一组零分配的确定性粒子（面板一圈 + 可选的全屏层）。
///
/// 设计约束：
/// 1) 环境主题不改变 Dock 的外观——没有背景纹理、不压暗游戏画面，卷轴和纯配色主题长得一样，
///    氛围全部来自粒子动效（只在播放音乐时显示，随渐入渐出时长平滑淡入淡出）；
/// 2) 粒子用预分配的 struct 数组原地更新，不碰 UnityEngine.Random，不影响游戏随机数序列；
/// 3) 没在播放时整层退到透明，之后每帧只剩一个 MoveTowards，零开销。
/// </summary>
internal static class AmbientBackdrop
{
    private const int ParticleCount = 28;

    /// <summary>全屏氛围层的粒子数：覆盖整个画面需要比面板更多，仍是纯浮点更新，零分配。</summary>
    private const int ScreenParticleCount = 72;

    private static AmbientKind _particleKind = AmbientKind.None;
    private static readonly Particle[] Particles = new Particle[ParticleCount];

    // ---- 全屏氛围层 ----
    // 面板粒子只糊在 Dock 周围；这一层让整个玩家画面都有同款氛围（雪 / 火星 / 星点 / 萤火 / 沙尘 / 雨），
    // 不依赖 Dock 是否打开，只在播放音乐时显示，淡入淡出用时跟切歌渐入渐出一致。
    private static AmbientKind _screenKind = AmbientKind.None;
    private static readonly Particle[] ScreenParticles = new Particle[ScreenParticleCount];
    private static float _screenAlpha;

    private struct Particle
    {
        public float X;
        public float Y;
        public float Speed;
        public float Size;
        public float Phase;
    }

    /// <summary>确保粒子按当前主题铺好初值；纯配色主题不创建任何资源。</summary>
    internal static void Ensure(AmbientKind kind)
    {
        if (kind == AmbientKind.None)
        {
            Dispose();
            return;
        }

        EnsureParticles(kind);
    }

    /// <summary>把一层轻量粒子画在 Dock 面板附近；只在 Repaint 事件调用。</summary>
    internal static void Draw(Rect panel, AmbientKind kind, UiTheme theme)
    {
        if (kind == AmbientKind.None)
        {
            return;
        }

        EnsureParticles(kind);
        DrawParticles(panel, kind, theme);
    }

    /// <summary>推动面板粒子；只在 Dock 打开、是环境主题且正在播放时调用。</summary>
    internal static void Tick(float deltaTime, AmbientKind kind)
    {
        if (kind == AmbientKind.None)
        {
            return;
        }

        EnsureParticles(kind);
        Advance(Particles, deltaTime, kind);
    }

    /// <summary>
    /// 推动全屏氛围层：粒子动画 + 淡入淡出透明度。每帧调用（不管 Dock 开不开），
    /// 淡入淡出用时与切歌渐入渐出一致；不满足显示条件时透明度平滑退到 0，
    /// 退干净后整层每帧只剩一个 MoveTowards，零开销。
    /// </summary>
    internal static void TickScreen(float deltaTime, UiTheme? theme, bool enabled, float fadeSeconds)
    {
        AmbientKind kind = enabled && theme != null && theme.IsAmbient ? theme.Ambient : AmbientKind.None;
        if (kind == AmbientKind.None && _screenAlpha <= 0f)
        {
            // 完全空闲（没在放、层已退干净）：整帧什么都不做，零开销。
            return;
        }

        float target = kind == AmbientKind.None ? 0f : 1f;
        _screenAlpha = Mathf.MoveTowards(_screenAlpha, target, deltaTime / Mathf.Max(0.1f, fadeSeconds));
        if (kind == AmbientKind.None || _screenAlpha <= 0f)
        {
            return;
        }

        EnsureScreenParticles(kind);
        Advance(ScreenParticles, deltaTime, kind);
    }

    /// <summary>把全屏氛围层画在所有 UI 后面；只在 Repaint 事件调用。</summary>
    internal static void DrawScreen(AmbientKind kind, UiTheme theme)
    {
        if (kind == AmbientKind.None || _screenAlpha <= 0.01f)
        {
            return;
        }

        StyleFor(kind, theme, out Color tint, out float alpha, out bool tall, out bool breathe);
        alpha *= 0.55f;

        // 粒子坐标是 [0,1] 归一化，直接映射到整块屏幕；尺寸比面板版更大才有存在感。
        float width = Screen.width;
        float height = Screen.height;
        float unit = DockDraw.U(1f);
        for (int i = 0; i < ScreenParticleCount; i++)
        {
            Particle p = ScreenParticles[i];
            float fade = breathe ? 0.30f + 0.70f * (0.5f + 0.5f * Mathf.Sin(p.Phase)) : 1f;
            if (kind == AmbientKind.Inferno)
            {
                fade *= 0.30f + 0.70f * (1f - p.Y);
            }

            float px = p.X * width;
            float py = (1f - p.Y) * height;
            float size = Mathf.Max(1f, p.Size * unit * (tall ? 1.5f : 3.6f));
            Rect r = tall
                ? new Rect(px, py, Mathf.Max(1f, unit * 1.4f), DockDraw.U(14f + p.Size * 16f))
                : new Rect(px, py, size, size);

            DockDraw.Fill(r, new Color(tint.r, tint.g, tint.b, alpha * fade * _screenAlpha));
        }
    }

    /// <summary>粒子运动逻辑：面板层与全屏层共用同一套按主题分派的行为。</summary>
    private static void Advance(Particle[] particles, float deltaTime, AmbientKind kind)
    {
        for (int i = 0; i < particles.Length; i++)
        {
            Particle p = particles[i];
            switch (kind)
            {
                case AmbientKind.GlacierCave:
                    // 霜雪：缓缓下落，随高度左右轻轻摆。
                    p.Y -= p.Speed * deltaTime;
                    p.X += Mathf.Sin(p.Phase + p.Y * 9f) * 0.018f * deltaTime;
                    break;

                case AmbientKind.Inferno:
                    // 余烬：从熔岩池上升，热流把它往两边带。
                    p.Y += p.Speed * deltaTime;
                    p.X += Mathf.Sin(p.Phase + p.Y * 11f) * 0.035f * deltaTime;
                    break;

                case AmbientKind.Astral:
                    // 星点几乎不动，只让闪烁相位往前走。
                    p.Phase += deltaTime * (1.2f + p.Speed * 6f);
                    break;

                case AmbientKind.Verdant:
                    // 萤火虫：小范围自由游动。
                    p.Phase += deltaTime * (0.7f + p.Speed * 2f);
                    p.X += Mathf.Cos(p.Phase * 1.3f) * 0.022f * deltaTime;
                    p.Y += Mathf.Sin(p.Phase * 0.9f) * 0.018f * deltaTime;
                    break;

                case AmbientKind.Dunes:
                    // 细沙：横向被风吹过，轻微上下起伏。
                    p.X += p.Speed * deltaTime;
                    p.Y += Mathf.Sin(p.Phase + p.X * 12f) * 0.010f * deltaTime;
                    break;

                case AmbientKind.NeonRain:
                    // 雨丝：斜着快速落下。
                    p.Y -= p.Speed * deltaTime * 2.6f;
                    p.X -= p.Speed * deltaTime * 0.42f;
                    break;
            }

            if (p.X < 0f)
            {
                p.X += 1f;
            }
            else if (p.X > 1f)
            {
                p.X -= 1f;
            }

            if (p.Y < 0f)
            {
                p.Y += 1f;
            }
            else if (p.Y > 1f)
            {
                p.Y -= 1f;
            }

            particles[i] = p;
        }
    }

    internal static void Dispose()
    {
        _particleKind = AmbientKind.None;
        _screenKind = AmbientKind.None;
        _screenAlpha = 0f;
    }

    /// <summary>确定性哈希，返回 [0, 1)：不依赖 UnityEngine.Random，也不产生任何分配。</summary>
    private static float Hash(int x, int y, int seed)
    {
        uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
        h = (h ^ (h >> 13)) * 1274126177u;
        return ((h ^ (h >> 16)) & 0x00FFFFFFu) / 16777216f;
    }

    // -----------------------------------------------------------------------
    // 粒子：预分配数组 + 确定性初值，逐帧只更新浮点数
    // -----------------------------------------------------------------------

    private static void EnsureParticles(AmbientKind kind)
    {
        if (_particleKind == kind)
        {
            return;
        }

        _particleKind = kind;
        Seed(Particles, 1);
    }

    /// <summary>全屏层的粒子独立播种（与面板层错开的种子），换主题时重新铺。</summary>
    private static void EnsureScreenParticles(AmbientKind kind)
    {
        if (_screenKind == kind)
        {
            return;
        }

        _screenKind = kind;
        Seed(ScreenParticles, 900);
    }

    /// <summary>用确定性哈希铺一组粒子初值；面板层与全屏层用不同的 salt 错开分布。</summary>
    private static void Seed(Particle[] particles, int salt)
    {
        for (int i = 0; i < particles.Length; i++)
        {
            float seedA = Hash(i, 1, 101 + salt);
            float seedB = Hash(i, 2, 211 + salt);
            float seedC = Hash(i, 3, 307 + salt);
            float seedD = Hash(i, 4, 409 + salt);
            float seedE = Hash(i, 5, 503 + salt);

            particles[i] = new Particle
            {
                X = seedA,
                Y = seedB,
                Speed = 0.035f + seedC * 0.075f,
                Size = 0.35f + seedD * 0.65f,
                Phase = seedE * 6.28318f,
            };
        }
    }

    /// <summary>按主题取粒子外观（色调 / 透明度 / 形状 / 呼吸），面板层与全屏层共用。</summary>
    private static void StyleFor(AmbientKind kind, UiTheme theme, out Color tint, out float alpha, out bool tall, out bool breathe)
    {
        tint = Color.white;
        alpha = 0.35f;
        tall = false;
        breathe = false;

        switch (kind)
        {
            case AmbientKind.GlacierCave:
                tint = Color.Lerp(theme.Selected, Color.white, 0.55f);
                alpha = 0.38f;
                break;
            case AmbientKind.Inferno:
                tint = new Color(1f, 0.48f, 0.12f);
                alpha = 0.46f;
                break;
            case AmbientKind.Astral:
                tint = new Color(0.82f, 0.92f, 1f);
                alpha = 0.55f;
                breathe = true;
                break;
            case AmbientKind.Verdant:
                tint = new Color(0.82f, 1f, 0.42f);
                alpha = 0.58f;
                breathe = true;
                break;
            case AmbientKind.Dunes:
                tint = new Color(1f, 0.82f, 0.50f);
                alpha = 0.28f;
                break;
            case AmbientKind.NeonRain:
                tint = Color.Lerp(theme.Selected, Color.white, 0.35f);
                alpha = 0.22f;
                tall = true;
                break;
        }
    }

    private static void DrawParticles(Rect panel, AmbientKind kind, UiTheme theme)
    {
        StyleFor(kind, theme, out Color tint, out float alpha, out bool tall, out bool breathe);

        float unit = DockDraw.U(1f);
        for (int i = 0; i < ParticleCount; i++)
        {
            Particle p = Particles[i];
            float fade = breathe ? 0.35f + 0.65f * (0.5f + 0.5f * Mathf.Sin(p.Phase)) : 1f;
            if (kind == AmbientKind.Inferno)
            {
                // 余烬越往上越淡。
                fade *= 0.30f + 0.70f * (1f - p.Y);
            }

            float px = panel.x + p.X * panel.width;
            float py = panel.y + (1f - p.Y) * panel.height;
            float size = Mathf.Max(1f, p.Size * unit * (tall ? 1.3f : 2.8f));
            Rect r = tall
                ? new Rect(px, py, Mathf.Max(1f, unit * 1.2f), DockDraw.U(10f + p.Size * 10f))
                : new Rect(px, py, size, size);

            DockDraw.Fill(r, new Color(tint.r, tint.g, tint.b, alpha * fade));
        }
    }
}
