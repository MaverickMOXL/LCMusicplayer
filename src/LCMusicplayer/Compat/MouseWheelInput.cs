using System;
using System.Reflection;
using UnityEngine;

namespace LCMusicplayer.Compat;

/// <summary>
/// 滚轮数值的读取入口。
///
/// 游戏把输入接管给了 Input System（Player Settings 里 Active Input Handling = Input System Package），
/// 这种工程里再读 <see cref="Input.mouseScrollDelta"/> 会每帧抛 InvalidOperationException，
/// 既刷爆日志又直接拖垮帧率。
///
/// 所以这里优先走 Input System 的 Mouse.current.scroll，只在 Input System 彻底不存在时才退回旧接口。
/// 类型全部用反射拿：工程里没有直接引用 Unity.InputSystem 程序集，硬写命名空间会编译不过；
/// 反射结果缓存在静态字段里，探测只做一次，之后每帧只剩一次属性取值加一次方法调用，不产生任何异常。
/// 两条路都不通时返回 0，滚轮静默失效，绝不向外抛。
/// </summary>
internal static class MouseWheelInput
{
    private const int ModeUnknown = 0;
    private const int ModeInputSystem = 1;
    private const int ModeLegacy = 2;
    private const int ModeUnavailable = 3;

    private static int _mode = ModeUnknown;
    private static PropertyInfo? _mouseCurrent;
    private static PropertyInfo? _mouseScroll;
    private static MethodInfo? _scrollReadValue;
    private static object? _scrollControl;
    private static int _failures;

    /// <summary>读出这一帧的滚轮增量；不可用时返回 0。</summary>
    internal static float Read()
    {
        switch (_mode)
        {
            case ModeInputSystem:
                return ReadInputSystem();

            case ModeLegacy:
                return ReadLegacy();

            case ModeUnavailable:
                return 0f;

            default:
                return Probe();
        }
    }

    /// <summary>第一次调用时决定走哪条路：能拿到 Input System 的 Mouse 就用它，否则退回旧接口。</summary>
    private static float Probe()
    {
        try
        {
            Type? mouse = FindType("UnityEngine.InputSystem.Mouse", "Unity.InputSystem");
            if (mouse != null)
            {
                PropertyInfo? current = mouse.GetProperty("current", BindingFlags.Public | BindingFlags.Static);
                PropertyInfo? scroll = mouse.GetProperty("scroll", BindingFlags.Public | BindingFlags.Instance);
                MethodInfo? readValue = scroll?.PropertyType.GetMethod("ReadValue", Type.EmptyTypes);
                if (current != null && scroll != null && readValue != null)
                {
                    _mouseCurrent = current;
                    _mouseScroll = scroll;
                    _scrollReadValue = readValue;
                    _mode = ModeInputSystem;
                    return ReadInputSystem();
                }
            }
        }
        catch (Exception)
        {
            // 探测失败就当没有 Input System，交给下面的旧接口分支。
        }

        _mode = ModeLegacy;
        return ReadLegacy();
    }

    private static Type? FindType(string fullName, string assemblyName)
    {
        Type? type = Type.GetType($"{fullName}, {assemblyName}", false);
        if (type != null)
        {
            return type;
        }

        Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
        for (int i = 0; i < assemblies.Length; i++)
        {
            type = assemblies[i].GetType(fullName, false);
            if (type != null)
            {
                return type;
            }
        }

        return null;
    }

    /// <summary>Input System 的滚轮；Mouse 所在设备被换掉时控件会失效，丢掉缓存重来一次。</summary>
    private static float ReadInputSystem()
    {
        try
        {
            object? mouse = _mouseCurrent!.GetValue(null);
            if (mouse == null)
            {
                _scrollControl = null;
                return 0f;
            }

            if (_scrollControl == null)
            {
                _scrollControl = _mouseScroll!.GetValue(mouse);
                if (_scrollControl == null)
                {
                    return 0f;
                }
            }

            object? value = _scrollReadValue!.Invoke(_scrollControl, null);
            if (value is Vector2 vector)
            {
                _failures = 0;
                return vector.y;
            }

            return 0f;
        }
        catch (Exception)
        {
            // 控件缓存过期是正常现象（换鼠标 / 重连手柄），清掉缓存下次重新取。
            _scrollControl = null;
            _failures++;
            if (_failures >= 3)
            {
                _mode = ModeUnavailable;
                Plugin.Log?.LogWarning(Loc.T("滚轮读取不可用：InputSystem 的 Mouse 无法访问，滚轮选歌失效，请改用「上一首 / 下一首」热键。", "Mouse wheel unavailable: InputSystem Mouse cannot be reached, so wheel scrolling is off; use the previous/next hotkeys instead."));
            }

            return 0f;
        }
    }

    /// <summary>旧输入接口；只在没有 Input System 的老工程里会走到这里。</summary>
    private static float ReadLegacy()
    {
        try
        {
            return Input.mouseScrollDelta.y;
        }
        catch (Exception)
        {
            // 旧接口也被禁用了，那就真的没得读，别再每个帧都来一次。
            _mode = ModeUnavailable;
            Plugin.Log?.LogWarning(Loc.T("滚轮读取不可用：输入接口被完全禁用，请改用「上一首 / 下一首」热键。", "Mouse wheel unavailable: input is fully disabled; use the previous/next hotkeys instead."));
            return 0f;
        }
    }
}
