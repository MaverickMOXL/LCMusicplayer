using System;
using System.Runtime.CompilerServices;
using System.Threading;
using BepInEx.Bootstrap;
using LethalCompanyInputUtils.Api;
using LethalCompanyInputUtils.BindingPathEnums;
using UnityEngine.InputSystem;

namespace LCMusicplayer.Compat;

/// <summary>
/// 按键触发后的标记位。
///
/// 这里刻意不出现任何 InputUtils 的类型：没装 InputUtils 时，插件每帧照样会来读这些标记，
/// 只要这个类本身能被安全加载，就不会因为缺少参照程序集而崩。
/// </summary>
internal static class InputKeybinds
{
    private static int _toggleDock;
    private static int _previous;
    private static int _next;
    private static int _playPause;
    private static int _playMode;

    internal static void PressToggleDock()
    {
        Interlocked.Exchange(ref _toggleDock, 1);
    }

    internal static bool TakeToggleDock()
    {
        return Interlocked.Exchange(ref _toggleDock, 0) == 1;
    }

    internal static void PressPrevious()
    {
        Interlocked.Exchange(ref _previous, 1);
    }

    internal static bool TakePrevious()
    {
        return Interlocked.Exchange(ref _previous, 0) == 1;
    }

    internal static void PressNext()
    {
        Interlocked.Exchange(ref _next, 1);
    }

    internal static bool TakeNext()
    {
        return Interlocked.Exchange(ref _next, 0) == 1;
    }

    internal static void PressPlayPause()
    {
        Interlocked.Exchange(ref _playPause, 1);
    }

    internal static bool TakePlayPause()
    {
        return Interlocked.Exchange(ref _playPause, 0) == 1;
    }

    internal static void PressPlayMode()
    {
        Interlocked.Exchange(ref _playMode, 1);
    }

    internal static bool TakePlayMode()
    {
        return Interlocked.Exchange(ref _playMode, 0) == 1;
    }
}

/// <summary>
/// LethalCompany_InputUtils 的接入层。
///
/// 这是软依赖：没装的时候不能执行到任何一句碰 InputUtils 类型的代码，
/// 否则 JIT 解析方法时会因为找不到参照程序集直接抛 TypeLoadException。
/// 真正碰 InputUtils 的东西全部塞进 <see cref="InputUtilsBootstrap"/>，
/// 入口方法打上 NoInlining + NoOptimization，确保确认装了才会被 JIT。
/// </summary>
internal static class InputUtilsCompat
{
    /// <summary>InputUtils 的插件 GUID。</summary>
    internal const string InputUtilsGuid = "com.rune580.LethalCompanyInputUtils";

    /// <summary>InputUtils 是否已安装。</summary>
    internal static bool Available { get; private set; }

    /// <summary>热键是否已经交给 InputUtils 管理。</summary>
    internal static bool HasKeybinds { get; private set; }

    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
    internal static void Initialize()
    {
        try
        {
            Available = Chainloader.PluginInfos.ContainsKey(InputUtilsGuid);
        }
        catch (Exception)
        {
            Available = false;
        }

        if (!Available)
        {
            Plugin.Log?.LogWarning(
                Loc.T("未检测到 LethalCompany_InputUtils：Dock 的热键无处注册，装上前游戏里就没有任何按键能呼出 Dock。", "LethalCompany_InputUtils not found: the dock hotkeys have nowhere to register, so no key can open the dock."));
            return;
        }

        try
        {
            InputUtilsBootstrap.Ensure();
            HasKeybinds = true;
            Plugin.Log?.LogInfo(
                Loc.T("已接入 LethalCompany_InputUtils：请在游戏「设置 → 按键绑定 → LCMusicplayer」里自行绑定按键（默认全部未绑定）。", "LethalCompany_InputUtils detected: bind the keys yourself under Settings -> Key Bindings -> LCMusicplayer (all unbound by default)."));
        }
        catch (Exception ex)
        {
            HasKeybinds = false;
            Plugin.Log?.LogWarning(Loc.T($"InputUtils 热键注册失败：{ex.Message}", $"InputUtils hotkey registration failed: {ex.Message}"));
        }
    }
}

/// <summary>真正引用 InputUtils 类型的隔离类，未安装时不会被加载。</summary>
internal static class InputUtilsBootstrap
{
    private static Keybinds? _keybinds;

    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
    internal static void Ensure()
    {
        if (_keybinds != null)
        {
            return;
        }

        Keybinds keybinds = new Keybinds();
        keybinds.ToggleDock.performed += _ => InputKeybinds.PressToggleDock();
        keybinds.PreviousTrack.performed += _ => InputKeybinds.PressPrevious();
        keybinds.NextTrack.performed += _ => InputKeybinds.PressNext();
        keybinds.PlayPause.performed += _ => InputKeybinds.PressPlayPause();
        keybinds.CyclePlayMode.performed += _ => InputKeybinds.PressPlayMode();
        _keybinds = keybinds;
    }
}

/// <summary>
/// Dock 栏的全部动作。默认键位一律是 <see cref="KeyboardControl.None"/>，
/// 玩家进游戏后自己绑，不会跟任何整合包抢键。
/// </summary>
internal sealed class Keybinds : LcInputActions
{
    /// <summary>按键绑定界面里的分组名。</summary>
    public const string Section = "LCMusicplayer";

    /// <summary>打开 / 收起顶部 Dock 音乐栏。</summary>
    [InputAction(KeyboardControl.None, Name = "打开/收起 Dock / Toggle dock", GamepadControl = GamepadControl.None)]
    public InputAction ToggleDock { get; set; } = null!;

    /// <summary>选中上一首；正在播放时直接切过去。</summary>
    [InputAction(KeyboardControl.None, Name = "上一首 / Previous track", GamepadControl = GamepadControl.None)]
    public InputAction PreviousTrack { get; set; } = null!;

    /// <summary>选中下一首；正在播放时直接切过去。</summary>
    [InputAction(KeyboardControl.None, Name = "下一首 / Next track", GamepadControl = GamepadControl.None)]
    public InputAction NextTrack { get; set; } = null!;

    /// <summary>播放 / 暂停当前选中项。</summary>
    [InputAction(KeyboardControl.None, Name = "播放/暂停 / Play pause", GamepadControl = GamepadControl.None)]
    public InputAction PlayPause { get; set; } = null!;

    /// <summary>循环切换切歌模式：顺序播放 → 单曲循环 → 随机播放。</summary>
    [InputAction(KeyboardControl.None, Name = "切换切歌模式 / Cycle play mode", GamepadControl = GamepadControl.None)]
    public InputAction CyclePlayMode { get; set; } = null!;
}
