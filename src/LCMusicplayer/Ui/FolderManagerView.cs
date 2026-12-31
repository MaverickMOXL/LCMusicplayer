using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using LCMusicplayer.Music;
using UnityEngine;

namespace LCMusicplayer.Ui;

/// <summary>
/// 「额外曲目文件夹管理」窗口：LethalConfig 里那个按钮打开的就是它。
///
/// 这里只干三件事：列出现有的额外文件夹（带状态和曲目数）、往里加 / 删、以及按需让曲库重扫一遍。
/// 不做任何转码、不复制文件——添加只是把路径写进配置，然后让 <see cref="TrackLibrary"/> 多扫一个根目录，
/// 新歌靠现有的流式解码直接播，所以「添加完立刻能放」是毫秒级的事。
///
/// 窗口自己管光标：打开时把光标放出来（不然在设置页里点不到东西），关闭时原样还回去。
/// </summary>
internal sealed class FolderManagerView
{
    /// <summary>输入框的控件名，用来判断回车时焦点是不是还在输入框里。</summary>
    private const string InputControl = "LCMusicplayer.ExtraFolderField";

    /// <summary>输入框最多收多少字符，够塞下一条很长的绝对路径了。</summary>
    private const int MaxPathLength = 400;

    // 下面全是设计稿尺寸（1080p 下的像素值），真正绘制时统一过一遍 DockDraw.U()。
    private const float PanelWidth = 820f;
    private const float PanelHeight = 580f;
    private const float Inset = 24f;
    // 一行只放文件夹名：行高 34、行距 6，七行铺满中段，行与行之间留出呼吸的缝。
    private const float RowHeight = 34f;
    private const float RowGap = 6f;
    private const int RowsVisible = 7;
    private const float InputHeight = 38f;
    private const float ButtonHeight = 36f;
    private const float ButtonWidth = 132f;

    /// <summary>一条提示在界面上停留多少秒。</summary>
    private const float MessageSeconds = 8f;

    private readonly TrackLibrary _library;
    private readonly ConfigEntry<string> _extraFolders;
    private readonly ConfigEntry<bool> _encodeOnAdd;

    /// <summary>界面上显示的清单。写回配置的是它，读配置时也按它刷新。</summary>
    private readonly List<string> _folders = new List<string>();

    /// <summary>上一次从配置里读到的原文，用来发现「玩家在配置文件里直接改了」。</summary>
    private string _raw = string.Empty;

    private UiTheme _theme;

    private DockThemeAssets? _assets;
    private float _assetsScale = -1f;

    // 这几张是本界面自己用的强调色零件：选中游标、状态胶囊、实心主按钮、顶部渐隐条。
    private Texture2D _cursorBar = null!;
    private Texture2D _chipInfo = null!;
    private Texture2D _chipWarn = null!;
    private Texture2D _buttonPrimary = null!;
    private Texture2D _buttonPrimaryHover = null!;
    private Texture2D _headerFade = null!;

    private GUIStyle _title = null!;
    private GUIStyle _subtitle = null!;
    private GUIStyle _switchOn = null!;
    private GUIStyle _switchOff = null!;
    private GUIStyle _rowName = null!;
    private GUIStyle _rowNameMissing = null!;
    private GUIStyle _rowIndex = null!;
    private GUIStyle _rowIndexSelected = null!;
    private GUIStyle _chipInfoText = null!;
    private GUIStyle _chipWarnText = null!;
    private GUIStyle _sectionLabel = null!;
    private GUIStyle _buttonPrimaryText = null!;
    private GUIStyle _empty = null!;
    private GUIStyle _emptyTitle = null!;
    private GUIStyle _button = null!;
    private GUIStyle _buttonDisabled = null!;
    private GUIStyle _field = null!;
    private GUIStyle _fieldHint = null!;
    private GUIStyle _message = null!;
    private GUIStyle _messageWarn = null!;
    private GUIStyle _count = null!;

    private string _input = string.Empty;
    private int _selected = -1;
    private int _firstRow;

    private string _messageText = string.Empty;
    private bool _messageIsWarn;
    private float _messageLeft;

    private bool _cursorSaved;
    private bool _cursorVisible;
    private CursorLockMode _cursorLock;

    internal FolderManagerView(TrackLibrary library, ConfigEntry<string> extraFolders, ConfigEntry<bool> encodeOnAdd)
    {
        _library = library;
        _extraFolders = extraFolders;
        _encodeOnAdd = encodeOnAdd;

        // Dock 还没建主题时先按默认配色建一份，Plugin 随后会用当前主题调 SetTheme。
        _theme = ThemeChoice.Aurora.ToTheme();
        ReloadFromConfig();
    }

    internal bool IsOpen { get; private set; }

    /// <summary>换主题：纹理和文字样式整组重建，下次绘制就用新配色。</summary>
    internal void SetTheme(UiTheme theme)
    {
        if (theme == null || ReferenceEquals(theme, _theme))
        {
            return;
        }

        _theme = theme;
        DisposeAssets();
    }

    internal void Open()
    {
        if (IsOpen)
        {
            return;
        }

        IsOpen = true;
        ReloadFromConfig();
        _firstRow = 0;
        _selected = _folders.Count > 0 ? 0 : -1;
        _input = string.Empty;
        _messageText = string.Empty;
        _messageLeft = 0f;

        // 游戏在设置页里通常已经把光标放出来了，但也可能还锁着；统一按「可见 + 不锁」处理，
        // 关闭时再还原，玩家原本的手感一点不受影响。
        _cursorVisible = Cursor.visible;
        _cursorLock = Cursor.lockState;
        _cursorSaved = true;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        Plugin.Log?.LogInfo(Loc.T("打开额外曲目文件夹管理界面。", "Opened the extra track folder manager."));
    }

    internal void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        IsOpen = false;

        if (_cursorSaved)
        {
            Cursor.visible = _cursorVisible;
            Cursor.lockState = _cursorLock;
            _cursorSaved = false;
        }
    }

    internal void Tick(float deltaTime)
    {
        if (!IsOpen)
        {
            return;
        }

        // 打开期间每帧兜一次光标：游戏别的地方可能又把它锁回去，锁着就点不动按钮。
        if (!Cursor.visible)
        {
            Cursor.visible = true;
        }

        if (Cursor.lockState != CursorLockMode.None)
        {
            Cursor.lockState = CursorLockMode.None;
        }

        if (_messageLeft > 0f)
        {
            _messageLeft = Mathf.Max(0f, _messageLeft - deltaTime);
            if (_messageLeft <= 0f)
            {
                _messageText = string.Empty;
            }
        }

        // 玩家可能在配置文件里直接改了清单：和上一份原文对不上就重读，界面不会和配置打架。
        if (!string.Equals(_raw, _extraFolders.Value, StringComparison.Ordinal))
        {
            ReloadFromConfig();
        }
    }

    /// <summary>释放纹理与样式。插件卸载时调用一次即可。</summary>
    internal void Dispose()
    {
        Close();
        DisposeAssets();
    }

    internal void Draw()
    {
        if (!IsOpen)
        {
            return;
        }

        EnsureAssets();
        DockThemeAssets assets = _assets!;

        Rect panel = PanelRect();
        Rect body = new Rect(
            panel.x + U(Inset),
            panel.y + U(Inset),
            panel.width - U(Inset) * 2f,
            panel.height - U(Inset) * 2f);

        // 标题左边一根强调色竖条，比纯文字更像「窗口标题」，一眼就知道这页在管什么。
        Rect titleBar = new Rect(body.x, body.y + U(5), U(4), U(18));
        Rect title = new Rect(body.x + U(18), body.y, body.width - U(104) - U(18), U(28));
        Rect closeButton = new Rect(body.xMax - U(96), body.y + U(2), U(96), U(28));
        Rect subtitle = new Rect(body.x + U(18), title.yMax + U(2), body.width - U(18), U(16));
        Rect headerFade = new Rect(body.x, subtitle.yMax + U(6), body.width, U(2));
        Rect switchLine = new Rect(body.x + U(18), headerFade.yMax + U(8), body.width - U(18), U(18));
        Rect section = new Rect(body.x + U(18), switchLine.yMax + U(6), body.width - U(18), U(18));

        Rect list = new Rect(
            body.x,
            section.yMax + U(6),
            body.width,
            U(RowsVisible * RowHeight + (RowsVisible - 1) * RowGap));

        Rect field = new Rect(body.x, list.yMax + U(12), body.width - U(ButtonWidth) - U(10), U(InputHeight));
        Rect addButton = new Rect(field.xMax + U(10), field.y, U(ButtonWidth), U(InputHeight));

        Rect removeButton = new Rect(body.x, field.yMax + U(10), U(ButtonWidth), U(ButtonHeight));
        Rect refreshButton = new Rect(removeButton.xMax + U(10), removeButton.y, U(ButtonWidth), U(ButtonHeight));
        Rect footerLine = new Rect(body.x, removeButton.yMax + U(10), body.width, U(1));
        Rect footer = new Rect(body.x + U(14), footerLine.yMax + U(6), body.width - U(14), U(20));

        int maxFirst = Mathf.Max(0, _folders.Count - RowsVisible);
        _firstRow = Mathf.Clamp(_firstRow, 0, maxFirst);
        int lastRow = Mathf.Min(_folders.Count, _firstRow + RowsVisible);

        Event? current = Event.current;
        Vector2 mouse = current != null ? current.mousePosition : Vector2.zero;

        if (current == null || current.type == EventType.Repaint)
        {
            // 整屏压暗：设置页还在后面，不压暗的话两层文字会糊在一起。
            DockDraw.Fill(new Rect(0f, 0f, Screen.width, Screen.height), DockDraw.WithAlpha(_theme.Dim, 0.72f));
            DockDraw.NineSlice(panel, assets.Menu, 0.25f, U(18f));

            DockDraw.Fill(titleBar, _theme.Accent);
            GUI.Label(title, Loc.T("额外曲目文件夹管理", "Extra track folders"), _title);
            GUI.Label(subtitle, Loc.T("主音乐目录：", "Main music folder: ") + _library.Folder, _subtitle);

            // 标题下的渐隐横条：左端实、右端化开，把「标题区」和「内容区」分开，又不出现硬边框。
            GUI.DrawTexture(headerFade, _headerFade, ScaleMode.StretchToFill, true);

            GUI.Label(switchLine, SwitchText(), _encodeOnAdd.Value ? _switchOn : _switchOff);
            GUI.Label(section, Loc.T("已添加的文件夹", "Added folders") + "  " + _folders.Count.ToString(), _sectionLabel);

            DrawButtonVisual(assets, closeButton, Loc.T("关闭", "Close"), true, false, closeButton.Contains(mouse));

            if (_folders.Count == 0)
            {
                // 空态给一块带强调色描边的卡片，比一行空底更容易看懂「这里现在是空的」。
                DockDraw.NineSlice(list, assets.Menu, 0.25f, U(14f));
                DockDraw.Capsule(new Rect(list.center.x - U(4), list.y + U(22), U(8), U(8)), _cursorBar);
                GUI.Label(
                    new Rect(list.x, list.y + U(36), list.width, U(22)),
                    Loc.T("还没有额外曲目文件夹", "No extra folders yet"),
                    _emptyTitle);
                GUI.Label(
                    new Rect(list.x + U(24), list.y + U(60), list.width - U(48), list.height - U(72)),
                    Loc.T(
                        "把文件夹的完整路径填到下面，点「添加」就能把里面的歌并进曲库。",
                        "Paste a full folder path below and press Add to pull its tracks into the library."),
                    _empty);
            }
            else
            {
                for (int i = _firstRow; i < lastRow; i++)
                {
                    DrawRow(assets, RowRect(list, i - _firstRow), i, mouse);
                }

                // 条目超出可视行时，右沿给一条细滚动条，位置靠自己算，跟列表完全同步。
                if (_folders.Count > RowsVisible)
                {
                    Rect track = new Rect(list.xMax - U(3), list.y, U(3), list.height);
                    DockDraw.Fill(track, DockDraw.WithAlpha(_theme.CardBorder, 0.3f));

                    float thumbHeight = Mathf.Max(U(24), list.height * RowsVisible / (float)_folders.Count);
                    float progress = maxFirst > 0 ? _firstRow / (float)maxFirst : 0f;
                    Rect thumb = new Rect(
                        track.x,
                        list.y + (list.height - thumbHeight) * Mathf.Clamp01(progress),
                        track.width,
                        thumbHeight);
                    DockDraw.Fill(thumb, DockDraw.WithAlpha(_theme.Accent, 0.85f));
                }
            }

            // 输入框底：先铺圆角底，再让 TextField 把文字画在上面。
            bool focused = string.Equals(GUI.GetNameOfFocusedControl(), InputControl, StringComparison.Ordinal);
            DockDraw.Capsule(field, assets.Row);

            Rect pathChip = new Rect(field.x + U(8), field.y + (field.height - U(22)) * 0.5f, U(46), U(22));
            DockDraw.Capsule(pathChip, _chipInfo);
            GUI.Label(pathChip, Loc.T("路径", "Path"), _chipInfoText);

            if (_input.Length == 0)
            {
                Rect hintRect = new Rect(field.x + U(62), field.y, field.width - U(72), field.height);
                GUI.Label(hintRect, Loc.T("例如 D:/Music/LethalCompanyExtra", "for example D:/Music/LethalCompanyExtra"), _fieldHint);
            }

            // 输入框下沿一条细线，聚焦时点亮成强调色：不抢眼，但一眼知道键盘现在对着谁。
            DockDraw.Fill(
                new Rect(field.x + U(10), field.yMax - U(2), field.width - U(20), U(2)),
                DockDraw.WithAlpha(focused ? _theme.Accent : _theme.CardBorder, focused ? 0.95f : 0.45f));

            DrawButtonVisual(assets, addButton, Loc.T("添加", "Add"), true, true, addButton.Contains(mouse));

            bool canRemove = _selected >= 0 && _selected < _folders.Count;
            DrawButtonVisual(assets, removeButton, Loc.T("移除选中", "Remove selected"), canRemove, false, canRemove && removeButton.Contains(mouse));
            DrawButtonVisual(assets, refreshButton, Loc.T("立即刷新曲库", "Refresh library now"), true, false, refreshButton.Contains(mouse));

            DockDraw.Fill(footerLine, DockDraw.WithAlpha(_theme.CardBorder, 0.55f));
            DockDraw.Fill(new Rect(footer.x, footer.y + U(7), U(6), U(6)), _theme.Good);

            if (_messageText.Length > 0)
            {
                Rect messageRect = new Rect(
                    footer.x + U(14),
                    footer.y,
                    Mathf.Max(U(80), footer.width - U(300)),
                    footer.height);
                GUI.Label(messageRect, _messageText, _messageIsWarn ? _messageWarn : _message);
            }

            string countText = Loc.T("曲库共 ", "Library: ") + _library.Tracks.Count.ToString() + Loc.T(" 首", " tracks");
            if (_folders.Count > RowsVisible)
            {
                countText = Loc.T("滚轮翻看全部 ", "Scroll to see all ") + _folders.Count.ToString()
                    + Loc.T(" 个文件夹 · ", " folders · ") + countText;
            }

            GUI.Label(new Rect(footer.xMax - U(280), footer.y, U(280), footer.height), countText, _count);
        }

        // 输入框要处理键盘事件，所以不能只在 Repaint 那遍调用。
        GUI.SetNextControlName(InputControl);
        _input = GUI.TextField(field, _input, MaxPathLength, _field);

        HandleInput(current, list, closeButton, addButton, removeButton, refreshButton);
    }

    /// <summary>回车等于点「添加」；点击、滚轮都在这里统一处理，顺序和绘制顺序一致。</summary>
    private void HandleInput(Event? current, Rect list, Rect closeButton, Rect addButton, Rect removeButton, Rect refreshButton)
    {
        if (current == null)
        {
            return;
        }

        if (current.type == EventType.KeyDown
            && (current.keyCode == KeyCode.Return || current.keyCode == KeyCode.KeypadEnter)
            && string.Equals(GUI.GetNameOfFocusedControl(), InputControl, StringComparison.Ordinal))
        {
            current.Use();
            TryAdd();
            return;
        }

        Vector2 mouse = current.mousePosition;

        if (current.type == EventType.ScrollWheel && list.Contains(mouse))
        {
            _firstRow += current.delta.y > 0f ? 1 : -1;
            _firstRow = Mathf.Clamp(_firstRow, 0, Mathf.Max(0, _folders.Count - RowsVisible));
            current.Use();
            return;
        }

        if (current.type != EventType.MouseDown || current.button != 0)
        {
            return;
        }

        if (closeButton.Contains(mouse))
        {
            current.Use();
            Close();
            return;
        }

        if (addButton.Contains(mouse))
        {
            current.Use();
            TryAdd();
            return;
        }

        if (removeButton.Contains(mouse))
        {
            current.Use();
            RemoveSelected();
            return;
        }

        if (refreshButton.Contains(mouse))
        {
            current.Use();
            RefreshLibrary();
            return;
        }

        if (!list.Contains(mouse))
        {
            return;
        }

        float step = U(RowHeight + RowGap);
        int slot = Mathf.FloorToInt((mouse.y - list.y) / Mathf.Max(1f, step));
        if (slot < 0 || slot >= RowsVisible)
        {
            return;
        }

        // 点在行与行之间的缝隙里不算选中：那一小块本来就没有行。
        float offsetY = mouse.y - list.y - slot * step;
        if (offsetY > U(RowHeight))
        {
            return;
        }

        int index = _firstRow + slot;
        if (index < 0 || index >= _folders.Count)
        {
            return;
        }

        current.Use();
        _selected = index;
    }

    private void DrawRow(DockThemeAssets assets, Rect rect, int index, Vector2 mouse)
    {
        string path = _folders[index];
        bool exists = Directory.Exists(path);
        bool selected = index == _selected;
        bool hovered = rect.Contains(mouse);

        DockDraw.Capsule(rect, selected ? assets.RowSelected : (hovered ? assets.MenuHover : assets.Row));

        // 选中游标：左沿一小段强调色竖条。整行换色在窄行上不够醒目，加根竖条一眼就能定位。
        if (selected)
        {
            DockDraw.Capsule(
                new Rect(rect.x + U(8), rect.y + (rect.height - U(16)) * 0.5f, U(4), U(16)),
                _cursorBar);
        }

        // 一行只放：序号 + 文件夹名 + 状态胶囊。完整路径不再画出来。
        float lineY = rect.y + (rect.height - U(20)) * 0.5f;
        Rect indexRect = new Rect(rect.x + U(20), lineY, U(30), U(20));
        GUI.Label(indexRect, (index + 1).ToString("00"), selected ? _rowIndexSelected : _rowIndex);

        Rect chipRect = new Rect(rect.xMax - U(14) - U(96), rect.y + (rect.height - U(22)) * 0.5f, U(96), U(22));
        float nameLeft = rect.x + U(56);
        Rect nameRect = new Rect(nameLeft, lineY, Mathf.Max(U(40), chipRect.x - U(10) - nameLeft), U(20));

        GUI.Label(nameRect, FolderNameOf(path), exists ? _rowName : _rowNameMissing);

        if (exists)
        {
            DockDraw.Capsule(chipRect, _chipInfo);
            GUI.Label(chipRect, _library.CountTracksIn(path).ToString() + Loc.T(" 首", " tracks"), _chipInfoText);
        }
        else
        {
            DockDraw.Capsule(chipRect, _chipWarn);
            GUI.Label(chipRect, Loc.T("不存在", "Missing"), _chipWarnText);
        }
    }

    private void DrawButtonVisual(DockThemeAssets assets, Rect rect, string label, bool enabled, bool primary, bool hovered)
    {
        // 主按钮走实心强调色 + 深色字，次要按钮走浅卡片底：一眼分得清哪颗是「现在该点的」。
        if (!enabled)
        {
            DockDraw.Capsule(rect, assets.Row);
            GUI.Label(rect, label, _buttonDisabled);
            return;
        }

        if (primary)
        {
            DockDraw.Capsule(rect, hovered ? _buttonPrimaryHover : _buttonPrimary);
            GUI.Label(rect, label, _buttonPrimaryText);
            return;
        }

        DockDraw.Capsule(rect, hovered ? assets.MenuHover : assets.Row);
        GUI.Label(rect, label, _button);
    }

    private string SwitchText()
    {
        if (_encodeOnAdd.Value)
        {
            return Loc.T(
                "添加文件夹后立即载入曲库：开 —— 加完就能在 Dock 里看到，点一下直接播。",
                "Load a folder right after adding: on - new tracks show up in the dock and play right away.");
        }

        return Loc.T(
            "添加文件夹后立即载入曲库：关 —— 只记下清单，点「立即刷新曲库」或下次打开 Dock 才会载入。",
            "Load a folder right after adding: off - only the list is saved; press Refresh now or reopen the dock to load it.");
    }

    /// <summary>添加：只登记路径，不碰盘上的任何文件。</summary>
    private void TryAdd()
    {
        string typed = _input == null ? string.Empty : _input.Trim().Trim('"');
        if (typed.Length == 0)
        {
            Warn(Loc.T("先在上面填一个文件夹的完整路径。", "Type a full folder path above first."));
            return;
        }

        string full = TrackLibrary.NormalizePath(typed);
        if (full.Length == 0)
        {
            Warn(Loc.T(
                "这不是有效的绝对路径，请填成 D:/Music/Extra 这样的完整路径。",
                "That is not a valid absolute path; use something like D:/Music/Extra."));
            return;
        }

        if (!Directory.Exists(full))
        {
            Warn(Loc.T("找不到这个文件夹：", "Folder not found: ") + full);
            return;
        }

        if (string.Equals(full, TrackLibrary.NormalizePath(_library.Folder), StringComparison.OrdinalIgnoreCase))
        {
            Warn(Loc.T("这就是主音乐目录，已经在扫描了，不用再加一遍。", "That is the main music folder; it is already being scanned."));
            return;
        }

        for (int i = 0; i < _folders.Count; i++)
        {
            if (string.Equals(TrackLibrary.NormalizePath(_folders[i]), full, StringComparison.OrdinalIgnoreCase))
            {
                Warn(Loc.T("这个文件夹已经在清单里了：", "Already in the list: ") + full);
                return;
            }
        }

        _folders.Add(full);
        _selected = _folders.Count - 1;
        _firstRow = Mathf.Clamp(_folders.Count - 1, 0, Mathf.Max(0, _folders.Count - RowsVisible));
        _input = string.Empty;
        WriteConfig();

        if (_encodeOnAdd.Value)
        {
            // 写完配置，Plugin 那边的 SettingChanged 已经把清单交给曲库并重扫过了，这里只报结果。
            Say(Loc.T("已添加并载入：", "Added and loaded: ") + full
                + Loc.T("（曲库现在 ", " (library now ") + _library.Tracks.Count.ToString() + Loc.T(" 首）", " tracks)"));
        }
        else
        {
            Say(Loc.T("已添加：", "Added: ") + full
                + Loc.T("。开关关着，点「立即刷新曲库」或下次打开 Dock 才会载入。", ". The switch is off; press Refresh now or reopen the dock to load it."));
        }

        Plugin.Log?.LogInfo(Loc.T($"额外曲目文件夹已添加：{full}", $"Extra track folder added: {full}"));
    }

    private void RemoveSelected()
    {
        if (_selected < 0 || _selected >= _folders.Count)
        {
            Warn(Loc.T("先在清单里点一行选中要移除的文件夹。", "Click a row in the list to select the folder you want to remove."));
            return;
        }

        string removed = _folders[_selected];
        _folders.RemoveAt(_selected);
        if (_selected >= _folders.Count)
        {
            _selected = _folders.Count - 1;
        }

        _firstRow = Mathf.Clamp(_firstRow, 0, Mathf.Max(0, _folders.Count - RowsVisible));
        WriteConfig();

        Say(Loc.T("已移除：", "Removed: ") + removed
            + Loc.T("（曲库现在 ", " (library now ") + _library.Tracks.Count.ToString() + Loc.T(" 首）", " tracks)"));
        Plugin.Log?.LogInfo(Loc.T($"额外曲目文件夹已移除：{removed}", $"Extra track folder removed: {removed}"));
    }

    /// <summary>不管开关怎么设，都可以手动让曲库重扫一遍。</summary>
    private void RefreshLibrary()
    {
        _library.SetExtraFolders(_folders);
        _library.Refresh();

        Say(Loc.T("曲库已刷新，共 ", "Library refreshed: ") + _library.Tracks.Count.ToString() + Loc.T(" 首。", " tracks."));
        Plugin.Log?.LogInfo(Loc.T($"手动刷新曲库，共 {_library.Tracks.Count} 首。", $"Library refreshed manually: {_library.Tracks.Count} tracks."));
    }

    /// <summary>把清单写回配置。写的那一刻 Plugin 会接管「要不要立刻重扫」。</summary>
    private void WriteConfig()
    {
        string joined = string.Join("\n", _folders.ToArray());
        _raw = joined;
        _extraFolders.Value = joined;
    }

    /// <summary>按配置里的原文重建界面清单。空行、纯分隔符都跳过，路径原样保留（不合法也能看见并在行里标出来）。</summary>
    private void ReloadFromConfig()
    {
        _raw = _extraFolders.Value ?? string.Empty;
        _folders.Clear();

        string[] parts = _raw.Split(new[] { '\n', '\r', ';', '|' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            string entry = parts[i].Trim().Trim('"');
            if (entry.Length == 0)
            {
                continue;
            }

            bool duplicate = false;
            for (int j = 0; j < _folders.Count; j++)
            {
                if (string.Equals(_folders[j], entry, StringComparison.OrdinalIgnoreCase))
                {
                    duplicate = true;
                    break;
                }
            }

            if (!duplicate)
            {
                _folders.Add(entry);
            }
        }

        if (_selected >= _folders.Count)
        {
            _selected = _folders.Count - 1;
        }

        _firstRow = Mathf.Clamp(_firstRow, 0, Mathf.Max(0, _folders.Count - RowsVisible));
    }

    private void Say(string text)
    {
        _messageText = text;
        _messageIsWarn = false;
        _messageLeft = MessageSeconds;
    }

    private void Warn(string text)
    {
        _messageText = text;
        _messageIsWarn = true;
        _messageLeft = MessageSeconds * 1.5f;
    }

    private static string FolderNameOf(string path)
    {
        string trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string name = Path.GetFileName(trimmed);
        return name.Length > 0 ? name : trimmed;
    }

    private Rect PanelRect()
    {
        float width = U(PanelWidth);
        float height = U(PanelHeight);
        float x = (Screen.width - width) * 0.5f;
        float y = (Screen.height - height) * 0.5f;
        return new Rect(Mathf.Max(0f, x), Mathf.Max(0f, y), width, height);
    }

    private static Rect RowRect(Rect list, int slot)
    {
        return new Rect(
            list.x,
            list.y + slot * U(RowHeight + RowGap),
            list.width,
            U(RowHeight));
    }

    private static float U(float value)
    {
        return DockDraw.U(value);
    }

    private static int FontSize(float designSize, float scale)
    {
        return Mathf.Max(9, Mathf.RoundToInt(designSize * scale));
    }

    private void EnsureAssets()
    {
        float scale = Mathf.Max(0.4f, DockDraw.UnitScale);
        if (_assets != null && Mathf.Abs(scale - _assetsScale) < 0.001f)
        {
            return;
        }

        DisposeAssets();
        _assetsScale = scale;
        _assets = DockThemeAssets.Build(_theme, scale);

        _title = DockThemeAssets.Label(TextAnchor.MiddleLeft, _theme.TextBright, FontSize(20f, scale), FontStyle.Bold);
        _subtitle = DockThemeAssets.Label(TextAnchor.MiddleLeft, _theme.TextDim, FontSize(12f, scale), FontStyle.Normal);
        _switchOn = DockThemeAssets.Label(TextAnchor.MiddleLeft, _theme.Good, FontSize(12f, scale), FontStyle.Normal);
        _switchOff = DockThemeAssets.Label(TextAnchor.MiddleLeft, _theme.Warn, FontSize(12f, scale), FontStyle.Normal);
        _rowName = DockThemeAssets.Label(TextAnchor.MiddleLeft, _theme.TextBright, FontSize(16f, scale), FontStyle.Bold);
        _rowNameMissing = DockThemeAssets.Label(TextAnchor.MiddleLeft, _theme.Warn, FontSize(16f, scale), FontStyle.Bold);
        _rowIndex = DockThemeAssets.Label(TextAnchor.MiddleLeft, _theme.TextDim, FontSize(12f, scale), FontStyle.Normal);
        _rowIndexSelected = DockThemeAssets.Label(TextAnchor.MiddleLeft, _theme.Accent, FontSize(12f, scale), FontStyle.Bold);
        _chipInfoText = DockThemeAssets.Label(TextAnchor.MiddleCenter, _theme.ChipInfoText, FontSize(12f, scale), FontStyle.Bold);
        _chipWarnText = DockThemeAssets.Label(TextAnchor.MiddleCenter, _theme.ChipWarnText, FontSize(12f, scale), FontStyle.Bold);
        _sectionLabel = DockThemeAssets.Label(TextAnchor.MiddleLeft, _theme.TextMuted, FontSize(12f, scale), FontStyle.Bold);
        _empty = DockThemeAssets.Label(TextAnchor.MiddleCenter, _theme.TextMuted, FontSize(13f, scale), FontStyle.Normal);
        _empty.wordWrap = true;
        _emptyTitle = DockThemeAssets.Label(TextAnchor.MiddleCenter, _theme.TextSoft, FontSize(16f, scale), FontStyle.Bold);
        _button = DockThemeAssets.Label(TextAnchor.MiddleCenter, _theme.TextBright, FontSize(14f, scale), FontStyle.Normal);
        _buttonDisabled = DockThemeAssets.Label(TextAnchor.MiddleCenter, _theme.TextDim, FontSize(14f, scale), FontStyle.Normal);
        _buttonPrimaryText = DockThemeAssets.Label(TextAnchor.MiddleCenter, _theme.OnAccent, FontSize(14f, scale), FontStyle.Bold);
        _field = DockThemeAssets.Label(TextAnchor.MiddleLeft, _theme.TextBright, FontSize(14f, scale), FontStyle.Normal);
        // 左边留出一颗「路径」胶囊的位置，输入的文字从胶囊右侧开始。
        _field.padding = new RectOffset(Mathf.RoundToInt(U(62f)), Mathf.RoundToInt(U(10f)), 0, 0);
        _fieldHint = DockThemeAssets.Label(TextAnchor.MiddleLeft, _theme.TextDim, FontSize(13f, scale), FontStyle.Normal);
        _message = DockThemeAssets.Label(TextAnchor.MiddleLeft, _theme.TextSoft, FontSize(13f, scale), FontStyle.Normal);
        _messageWarn = DockThemeAssets.Label(TextAnchor.MiddleLeft, _theme.Warn, FontSize(13f, scale), FontStyle.Normal);
        _count = DockThemeAssets.Label(TextAnchor.MiddleRight, _theme.TextSoft, FontSize(13f, scale), FontStyle.Normal);

        // 本界面自己的强调色零件：同样的圆角纹理工厂，颜色直接取当前主题，换主题时一起重建。
        Color accent = _theme.Accent;
        _cursorBar = DockDraw.MakeRoundTex(64, 64, 32f, accent, accent, 1f);
        _chipInfo = DockDraw.MakeRoundTex(
            128, 64, 32f, _theme.ChipInfoFill, DockDraw.WithAlpha(_theme.Info, 0.55f), 2f);
        _chipWarn = DockDraw.MakeRoundTex(
            128, 64, 32f, _theme.ChipWarnFill, DockDraw.WithAlpha(_theme.Warn, 0.55f), 2f);
        _buttonPrimary = DockDraw.MakeRoundTex(128, 64, 32f, accent, accent, 2f);
        _buttonPrimaryHover = DockDraw.MakeRoundTex(
            128, 64, 32f,
            Color.Lerp(accent, Color.white, 0.18f),
            Color.Lerp(accent, Color.white, 0.4f),
            2f);
        _headerFade = DockDraw.MakeFadeTexX(128, DockDraw.WithAlpha(accent, 0.85f), DockDraw.WithAlpha(accent, 0f));
    }

    private void DisposeAssets()
    {
        _assets?.Dispose();
        _assets = null;
        _assetsScale = -1f;

        DestroyTex(_cursorBar);
        DestroyTex(_chipInfo);
        DestroyTex(_chipWarn);
        DestroyTex(_buttonPrimary);
        DestroyTex(_buttonPrimaryHover);
        DestroyTex(_headerFade);
    }

    private static void DestroyTex(Texture2D? texture)
    {
        if (texture != null)
        {
            UnityEngine.Object.Destroy(texture);
        }
    }
}
