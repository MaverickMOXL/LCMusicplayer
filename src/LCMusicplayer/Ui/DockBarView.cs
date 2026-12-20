using System;
using LCMusicplayer.Music;
using UnityEngine;

namespace LCMusicplayer.Ui;

/// <summary>
/// 屏幕顶部那条 Dock 栏：五格纵向卷轴，滚到中间的那首歌就是当前选中项。
///
/// 所有颜色、圆角、字号都取自 <see cref="UiTheme"/>，没有任何写死的色值，
/// 所以换主题只是换一份调色板，布局和交互完全不动。
///
/// 背景是透明的：只画卷轴、文字和主题色块，不再铺整屏的压暗层和面板底色，
/// 所以开着 Dock 也能看清游戏画面。
/// </summary>
internal sealed class DockBarView
{
    private const int RowsVisible = 5;
    private const float RowHeight = 66f;
    private const float RowGap = 6f;
    private const float PanelWidth = 640f;
    private const float TopMargin = 40f;
    private const float RowInset = 28f;
    private const float HeaderHeight = 88f;
    private const float FooterHeight = 44f;

    /// <summary>底栏上方那条歌词带的高度，没有歌词时留空占位，面板高度不会跳变。</summary>
    private const float LyricBandHeight = 62f;

    private readonly TrackLibrary _library;
    private readonly TrackPlayer _player;

    private UiTheme _theme;
    private DockThemeAssets? _assets;
    private float _assetsScale = -1f;

    private int _index;
    private float _scroll;
    private float _target;
    private float _velocity;

    // 主题色下拉菜单：点右上角的胶囊展开，选一项就写回配置。
    private bool _menuOpen;
    private Rect _chip;
    private Rect _menu;

    // 文本与宽度按需缓存：IMGUI 一帧要跑好几遍，每帧都 ToString / CalcSize 会攒出不少垃圾。
    private string[] _numberText = Array.Empty<string>();
    private string _countText = string.Empty;
    private int _countTotal = -1;
    private int _countGroups = -1;
    private int _countIndex = -1;
    private float _chipWidth = -1f;
    private float _menuWidth = -1f;
    private string _themeLabel = string.Empty;

    // 「正在播的是哪一首」每帧都要判断。以前是每一行都拿路径做一次不区分大小写的比较，
    // 七行就是七次；现在每次绘制只解一次下标，路径没变就直接复用。
    private string _playingPathCache = string.Empty;
    private int _playingIndexCache = -1;

    internal DockBarView(TrackLibrary library, TrackPlayer player, UiTheme theme)
    {
        _library = library;
        _player = player;
        _theme = theme;
    }

    internal bool IsOpen { get; private set; }

    /// <summary>主题下拉菜单是否展开。</summary>
    internal bool IsMenuOpen => _menuOpen;

    /// <summary>底栏那行按键提示，由宿主按当前配置拼好传进来。</summary>
    internal string Hints { get; set; } = string.Empty;

    /// <summary>当前歌词行，由宿主从 Lyriclib 取来。空串表示这帧没有歌词可显示。</summary>
    internal string LyricLine { get; set; } = string.Empty;

    /// <summary>下一句歌词，空串就不画。</summary>
    internal string LyricNextLine { get; set; } = string.Empty;

    /// <summary>没有歌词时歌词带上的说明文字，避免玩家以为歌词功能坏了。</summary>
    internal string LyricPlaceholder { get; set; } = string.Empty;

    /// <summary>
    /// 歌词带的不透明度，1 完全显示、0 完全隐藏。宿主在「暂停很久」时把它淡到 0，
    /// 再次播放再淡回来；面板高度不受影响，所以 Dock 不会跟着跳。
    /// </summary>
    internal float LyricAlpha { get; set; } = 1f;

    internal UiTheme Theme => _theme;

    /// <summary>
    /// 共享同一份主题素材给「正在播放」卡片用：Dock 收起时素材照样按需构建，
    /// 不额外造第二套纹理，换主题两边一起变。
    /// </summary>
    internal DockThemeAssets Assets
    {
        get
        {
            EnsureAssets();
            return _assets!;
        }
    }

    /// <summary>玩家在菜单里点了哪套主题，由宿主写回配置，主题只有一个来源。</summary>
    internal Action<ThemeChoice>? ThemePicked { get; set; }

    internal TrackLibrary.Track? Selected => _library.Tracks.Count == 0 ? null : _library.Tracks[WrapIndex(_index, _library.Tracks.Count)];

    /// <summary>当前选中项在曲库里的下标，空曲库返回 -1。</summary>
    internal int SelectedIndex => _library.Tracks.Count == 0 ? -1 : WrapIndex(_index, _library.Tracks.Count);

    internal void SetTheme(UiTheme theme)
    {
        _theme = theme;
        _themeLabel = string.Empty;
        _chipWidth = -1f;
        _menuWidth = -1f;
        RebuildAssets();
    }

    /// <summary>
    /// 打开 Dock。这里刻意完全不碰 Cursor：玩家的光标锁定 / 隐藏状态由游戏自己管，
    /// Dock 只是一条显示在屏幕顶部的面板，不应该把游戏光标拽出来。
    /// </summary>
    internal void Show()
    {
        IsOpen = true;
        SyncSelectionToPlayback();
    }

    internal void Hide()
    {
        IsOpen = false;
        _menuOpen = false;
    }

    /// <summary>直接把卷轴挪到某一首，用于随机播放这类跳跃。</summary>
    internal void SelectIndex(int index)
    {
        int total = _library.Tracks.Count;
        if (total == 0)
        {
            return;
        }

        _index = WrapIndex(index, total);
        _scroll = _index;
        _target = _index;
        _velocity = 0f;
    }

    internal void MoveSelection(int delta)
    {
        int total = _library.Tracks.Count;
        if (total == 0 || delta == 0)
        {
            return;
        }

        _index = WrapIndex(_index + delta, total);
        _target += delta;
    }

    /// <summary>当前选中项：没在放就开播，在放就暂停 / 继续。</summary>
    internal void TogglePlaySelected()
    {
        TrackLibrary.Track? track = Selected;
        if (track == null)
        {
            return;
        }

        if (string.Equals(_player.CurrentPath, track.Path, StringComparison.OrdinalIgnoreCase))
        {
            if (_player.IsPaused)
            {
                _player.Resume();
            }
            else if (_player.IsPlaying)
            {
                _player.Pause();
            }
            else
            {
                _player.Play(track.Path);
            }

            return;
        }

        _player.Play(track.Path);
    }

    internal void Tick(float deltaTime)
    {
        int total = _library.Tracks.Count;
        if (total == 0)
        {
            _index = 0;
            _scroll = 0f;
            _target = 0f;
            _velocity = 0f;
            return;
        }

        if (_index >= total)
        {
            _index = total - 1;
        }

        if (_velocity == 0f && Mathf.Abs(_target - _index) > 0.5f)
        {
            // 曲库变动后让卷轴缓缓归位，不要瞬间跳。
            _target = _index;
        }

        float diff = _target - _scroll;
        _velocity += (diff * 240f - _velocity * 26f) * deltaTime;
        _scroll += _velocity * deltaTime;

        if (Mathf.Abs(_target - _scroll) < 0.002f && Mathf.Abs(_velocity) < 0.02f)
        {
            _scroll = _target;
            _velocity = 0f;

            // 连续滚很多圈后，把累积的圈数抹掉，浮点数不会越滚越大。
            int laps = Mathf.FloorToInt(_scroll / total);
            if (laps != 0)
            {
                _scroll -= laps * total;
                _target -= laps * total;
            }
        }
    }

    internal void SyncSelectionToPlayback()
    {
        int playing = PlayingIndex();
        if (playing < 0)
        {
            return;
        }

        _index = playing;
        _scroll = _index;
        _target = _index;
        _velocity = 0f;
    }

    internal void Draw()
    {
        if (!IsOpen)
        {
            return;
        }

        EnsureAssets();
        DockThemeAssets assets = _assets!;

        // 背景透明：不铺整屏压暗层，也不画面板底色，Dock 直接浮在游戏画面上。
        Rect panel = PanelRect();

        Rect header = new Rect(
            panel.x + DockDraw.U(RowInset),
            panel.y + DockDraw.U(16f),
            panel.width - DockDraw.U(RowInset) * 2f,
            DockDraw.U(HeaderHeight) - DockDraw.U(22f));

        Rect content = new Rect(
            panel.x,
            panel.y + DockDraw.U(HeaderHeight),
            panel.width,
            panel.height - DockDraw.U(HeaderHeight) - DockDraw.U(FooterHeight) - DockDraw.U(LyricBandHeight));

        Rect lyrics = new Rect(
            panel.x + DockDraw.U(RowInset),
            panel.yMax - DockDraw.U(FooterHeight) - DockDraw.U(LyricBandHeight),
            panel.width - DockDraw.U(RowInset) * 2f,
            DockDraw.U(LyricBandHeight) - DockDraw.U(6f));

        Rect footer = new Rect(
            panel.x + DockDraw.U(RowInset),
            panel.yMax - DockDraw.U(FooterHeight),
            panel.width - DockDraw.U(RowInset) * 2f,
            DockDraw.U(28f));

        // 命中区域每帧都得是新的，点击才准；绘制只在 Repaint 那一遍做。
        UpdateChipRect(header, assets);
        if (_menuOpen)
        {
            _menu = MenuRect(assets);
        }

        Event? current = Event.current;
        if (current == null || current.type == EventType.Repaint)
        {
            DrawHeader(header, assets);
            DrawProgress(header, assets);

            if (_library.IsEmpty)
            {
                DrawEmpty(content, assets);
            }
            else
            {
                DrawRows(content, assets);
            }

            DrawLyrics(lyrics, assets);

            // 提示文字默认是空的（玩家自己绑的键位不需要提示），空串就别白跑一次 Label。
            if (Hints.Length > 0)
            {
                GUI.Label(footer, Hints, assets.Hint);
            }

            // 菜单画在最上层，展开时压住卷轴；点击统一在最后处理，顺序不会有歧义。
            DrawThemeMenu(assets);
        }

        HandleClicks();
    }

    private float Scale => Mathf.Max(0.4f, DockDraw.UnitScale);

    private Rect PanelRect()
    {
        float width = DockDraw.U(PanelWidth);
        float height = DockDraw.U(HeaderHeight + FooterHeight)
            + RowsVisible * DockDraw.U(RowHeight)
            + (RowsVisible - 1) * DockDraw.U(RowGap)
            + DockDraw.U(RowInset) - DockDraw.U(RowGap);

        height += DockDraw.U(LyricBandHeight);

        return new Rect((Screen.width - width) * 0.5f, DockDraw.U(TopMargin), width, height);
    }

    /// <summary>
    /// 歌词带：一条细分隔线 + 当前行 + 下一行。歌词由 Lyriclib 解析并算出当前句，
    /// 这里只负责显示，没有歌词时显示宿主给的说明文字，面板高度始终不变。
    /// </summary>
    private void DrawLyrics(Rect band, DockThemeAssets assets)
    {
        // 整条歌词带（包括那条分隔线）一起乘上透明度：暂停久了宿主会把它淡到 0，
        // 完全不画，但外层给这条带预留的高度还在，所以 Dock 不会因为歌词消失而跳一下。
        float alpha = Mathf.Clamp01(LyricAlpha);
        if (alpha <= 0.01f)
        {
            return;
        }

        Color previous = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, alpha);

        try
        {
            DockDraw.Fill(new Rect(band.x, band.y, band.width, Mathf.Max(1f, DockDraw.U(1f))),
                          DockDraw.WithAlpha(_theme.Accent, 0.22f));

            string line = LyricLine;
            if (string.IsNullOrEmpty(line))
            {
                string placeholder = LyricPlaceholder;
                if (!string.IsNullOrEmpty(placeholder))
                {
                    GUI.Label(band, placeholder, assets.LyricLine);
                }

                return;
            }

            Rect current = new Rect(band.x, band.y + DockDraw.U(10f), band.width, DockDraw.U(26f));
            GUI.Label(current, line, assets.LyricLine);

            string next = LyricNextLine;
            if (!string.IsNullOrEmpty(next))
            {
                Rect nextRect = new Rect(band.x, band.y + DockDraw.U(36f), band.width, DockDraw.U(20f));
                GUI.Label(nextRect, next, assets.LyricNextLine);
            }
        }
        finally
        {
            // GUI.color 是全局状态，不还原会把后面所有控件一起染透明。
            GUI.color = previous;
        }
    }

    /// <summary>右上角主题胶囊的命中区域，宽度只在换主题 / 换分辨率时才需要重算。</summary>
    private void UpdateChipRect(Rect header, DockThemeAssets assets)
    {
        if (_chipWidth < 0f)
        {
            _chipWidth = Mathf.Max(TextWidth(assets, CurrentThemeLabel(), assets.Count) + DockDraw.U(44f), DockDraw.U(120f));
        }

        float chipHeight = DockDraw.U(26f);
        _chip = new Rect(header.xMax - _chipWidth, header.y, _chipWidth, chipHeight);
    }

    private void DrawHeader(Rect header, DockThemeAssets assets)
    {
        float titleHeight = DockDraw.U(26f);
        GUI.Label(new Rect(header.x, header.y, header.width * 0.6f, titleHeight), TitleText, assets.Title);

        // 右上角：主题色下拉入口，胶囊上是「中文名 / 英文名」，点一下展开五套主题。
        DockDraw.Capsule(_chip, assets.Row);
        DockDraw.Fill(new Rect(_chip.x + DockDraw.U(2f), _chip.y + _chip.height - DockDraw.U(2f), _chip.width - DockDraw.U(4f), DockDraw.U(2f)), _theme.Accent);
        GUI.Label(
            new Rect(_chip.x + DockDraw.U(10f), _chip.y, _chip.width - DockDraw.U(34f), _chip.height),
            CurrentThemeLabel(),
            assets.Count);
        GUI.Label(
            new Rect(_chip.xMax - DockDraw.U(24f), _chip.y, DockDraw.U(18f), _chip.height),
            _menuOpen ? "▲" : "▼",
            assets.Hint);

        GUI.Label(
            new Rect(header.x, header.y + titleHeight, header.width, DockDraw.U(20f)),
            CountText(),
            assets.Count);
    }

    /// <summary>标题和当前主题名都是常量，只算一次，省掉每帧的字符串拼接。</summary>
    private const string TitleText = "LCMusicplayer · Dock";

    /// <summary>当前主题的双语名，换主题时由 <see cref="SetTheme"/> 清缓存。</summary>
    private string CurrentThemeLabel()
    {
        if (_themeLabel.Length == 0)
        {
            _themeLabel = ThemeLabel(_theme);
        }

        return _themeLabel;
    }

    /// <summary>「第几首 / 共几首 · 几个歌单」，各项没变就复用上次的字符串。</summary>
    private string CountText()
    {
        int total = _library.Tracks.Count;
        int groups = _library.Groups.Count;
        int display = CurrentDisplayIndex();
        if (_countText.Length > 0 && _countTotal == total && _countGroups == groups && _countIndex == display)
        {
            return _countText;
        }

        _countTotal = total;
        _countGroups = groups;
        _countIndex = display;
        _countText = total == 0
            ? Loc.T("0 首", "0 tracks")
            : Loc.English
                ? $"{display} / {total} tracks · {groups} lists"
                : $"{display} / {total} 首 · {groups} 个歌单";
        return _countText;
    }

    /// <summary>列表序号文本，按曲库长度缓存成数组，滚动时不再每格 ToString。</summary>
    private string NumberText(int index)
    {
        int total = _library.Tracks.Count;
        if (_numberText.Length != total)
        {
            string[] fresh = new string[total];
            for (int i = 0; i < total; i++)
            {
                fresh[i] = (i + 1).ToString("00", System.Globalization.CultureInfo.InvariantCulture);
            }

            _numberText = fresh;
        }

        return _numberText[index];
    }

    private void DrawProgress(Rect header, DockThemeAssets assets)
    {
        if (string.IsNullOrEmpty(_player.CurrentPath))
        {
            return;
        }

        float barY = header.yMax - DockDraw.U(4f);
        Rect bar = new Rect(header.x, barY, header.width, DockDraw.U(4f));
        DockDraw.Fill(bar, DockDraw.WithAlpha(_theme.CardInner, 0.95f));
        DockDraw.Fill(new Rect(bar.x, bar.y, bar.width * _player.Progress, bar.height), _theme.Accent);
    }

    private void DrawRows(Rect content, DockThemeAssets assets)
    {
        int total = _library.Tracks.Count;
        int center = Mathf.RoundToInt(_scroll);
        int playing = PlayingIndex();
        float step = DockDraw.U(RowHeight) + DockDraw.U(RowGap);
        float centerY = content.y + content.height * 0.5f;

        for (int offset = -RowsVisible / 2 - 1; offset <= RowsVisible / 2 + 1; offset++)
        {
            int slot = center + offset;
            int index = WrapIndex(slot, total);
            if (index < 0)
            {
                continue;
            }

            float distance = slot - _scroll;
            float t = Mathf.Abs(distance);
            if (t > 2.6f)
            {
                continue;
            }

            Rect row = RowRect(content, centerY, distance, step, t);
            if (row.yMax < content.y - DockDraw.U(RowHeight) || row.y > content.yMax + DockDraw.U(RowHeight))
            {
                continue;
            }

            DrawRow(row, index, t, assets, index == playing);
        }
    }

    private Rect RowRect(Rect content, float centerY, float distance, float step, float t)
    {
        float grow = Mathf.Lerp(1f, 0.84f, Mathf.Clamp01(t / 2f));
        float width = (content.width - DockDraw.U(RowInset) * 2f) * grow;
        float height = DockDraw.U(RowHeight) * Mathf.Lerp(1f, 0.82f, Mathf.Clamp01(t / 2f));
        float y = centerY + distance * step - height * 0.5f;
        return new Rect(content.x + (content.width - width) * 0.5f, y, width, height);
    }

    private void DrawRow(Rect row, int index, float t, DockThemeAssets assets, bool playing)
    {
        TrackLibrary.Track track = _library.Tracks[index];
        bool selected = t < 0.35f;

        float alpha = Mathf.Clamp01(1.15f - t * 0.42f);
        Texture2D texture = playing ? assets.RowPlaying : selected ? assets.RowSelected : assets.Row;

        // 纹理自带颜色，用 GUI.color 统一调透明度，越远的条目越淡。
        Color previous = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, alpha);
        DockDraw.Capsule(row, texture);
        GUI.color = previous;

        // 左端：序号，选中项换成强调色当游标。
        GUIStyle numberStyle = assets.Body;
        Color numberColor = numberStyle.normal.textColor;
        numberStyle.normal.textColor = DockDraw.WithAlpha(selected ? _theme.Accent : _theme.TextDim, alpha);
        GUI.Label(
            new Rect(row.x + DockDraw.U(14f), row.y, DockDraw.U(38f), row.height),
            NumberText(index),
            numberStyle);
        numberStyle.normal.textColor = numberColor;

        if (playing)
        {
            float dot = DockDraw.U(6f);
            DockDraw.Fill(
                new Rect(row.x + DockDraw.U(52f), row.y + (row.height - dot) * 0.5f, dot, dot),
                DockDraw.WithAlpha(_theme.Selected, alpha));
        }

        // 中间：歌名，越靠近中心字号越大。
        GUIStyle nameStyle = t < 0.35f ? assets.RowNames[0] : t < 1.35f ? assets.RowNames[1] : assets.RowNames[2];
        Color nameColor = nameStyle.normal.textColor;
        nameStyle.normal.textColor = DockDraw.WithAlpha(nameColor, alpha);
        GUI.Label(
            new Rect(row.x + DockDraw.U(58f), row.y, row.width - DockDraw.U(150f), row.height),
            track.Name,
            nameStyle);
        nameStyle.normal.textColor = nameColor;

        // 右端：所属歌单。
        GUIStyle groupStyle = assets.Hint;
        Color groupColor = groupStyle.normal.textColor;
        groupStyle.alignment = TextAnchor.MiddleRight;
        groupStyle.normal.textColor = DockDraw.WithAlpha(_theme.TextMuted, alpha);
        GUI.Label(
            new Rect(row.xMax - DockDraw.U(140f), row.y, DockDraw.U(124f), row.height),
            track.Group,
            groupStyle);
        groupStyle.normal.textColor = groupColor;
        groupStyle.alignment = TextAnchor.MiddleCenter;
    }

    /// <summary>主题的双语标签：中文名 / 英文原名。</summary>
    private static string ThemeLabel(UiTheme theme)
    {
        return theme.NameZh + " / " + theme.NameEn;
    }

    private static float TextWidth(DockThemeAssets assets, string text, GUIStyle style)
    {
        return style.CalcSize(new GUIContent(text)).x;
    }

    private Rect MenuRect(DockThemeAssets assets)
    {
        // 宽度按最长的那条双语名字算，五套主题换着显示也不会被截断；算一次就缓存。
        if (_menuWidth < 0f)
        {
            float width = DockDraw.U(150f);
            foreach (UiTheme theme in UiTheme.All)
            {
                float needed = TextWidth(assets, ThemeLabel(theme), assets.MenuItemCurrent) + DockDraw.U(46f);
                if (needed > width)
                {
                    width = needed;
                }
            }

            _menuWidth = width;
        }

        float height = UiTheme.All.Length * DockDraw.U(30f) + DockDraw.U(8f) * 2f;
        return new Rect(_chip.xMax - _menuWidth, _chip.yMax + DockDraw.U(6f), _menuWidth, height);
    }

    /// <summary>展开式主题下拉菜单，每项一行「中文名 / 英文名」，当前主题加粗并打勾。</summary>
    private void DrawThemeMenu(DockThemeAssets assets)
    {
        if (!_menuOpen)
        {
            return;
        }

        _menu = MenuRect(assets);
        DockDraw.NineSlice(_menu, assets.Menu, 0.25f, DockDraw.U(16f));

        float padding = DockDraw.U(8f);
        float itemHeight = DockDraw.U(30f);
        Vector2 mouse = MousePosition();

        for (int i = 0; i < UiTheme.All.Length; i++)
        {
            UiTheme theme = UiTheme.All[i];
            Rect item = new Rect(
                _menu.x + padding,
                _menu.y + padding + i * itemHeight,
                _menu.width - padding * 2f,
                itemHeight - DockDraw.U(2f));

            bool current = string.Equals(theme.Id, _theme.Id, StringComparison.Ordinal);
            if (current)
            {
                DockDraw.Capsule(item, assets.RowSelected);
            }
            else if (item.Contains(mouse))
            {
                DockDraw.Capsule(item, assets.MenuHover);
            }

            GUI.Label(
                new Rect(item.x + DockDraw.U(12f), item.y, item.width - DockDraw.U(32f), item.height),
                ThemeLabel(theme),
                current ? assets.MenuItemCurrent : assets.MenuItem);

            if (current)
            {
                GUI.Label(
                    new Rect(item.xMax - DockDraw.U(22f), item.y, DockDraw.U(16f), item.height),
                    "✓",
                    assets.MenuItemCurrent);
            }
        }
    }

    /// <summary>主题下拉的点击处理：只认鼠标左键，卷轴仍然交给按键和滚轮。</summary>
    private void HandleClicks()
    {
        Event? current = Event.current;
        if (current == null || current.type != EventType.MouseDown || current.button != 0)
        {
            return;
        }

        Vector2 mouse = current.mousePosition;
        if (_chip.Contains(mouse))
        {
            _menuOpen = !_menuOpen;
            current.Use();
            return;
        }

        if (!_menuOpen)
        {
            return;
        }

        if (!_menu.Contains(mouse))
        {
            _menuOpen = false;
            current.Use();
            return;
        }

        float padding = DockDraw.U(8f);
        float itemHeight = DockDraw.U(30f);
        int hit = Mathf.FloorToInt((mouse.y - _menu.y - padding) / itemHeight);
        if (hit >= 0 && hit < UiTheme.All.Length)
        {
            UiTheme picked = UiTheme.All[hit];
            _menuOpen = false;
            SetTheme(picked);

            // 主题只存一份：交给宿主写回 LethalConfig，配置变了再统一应用。
            ThemePicked?.Invoke(picked.ToChoice());
        }

        current.Use();
    }

    /// <summary>IMGUI 的鼠标坐标与 Rect 同为左上原点，直接用。</summary>
    private static Vector2 MousePosition()
    {
        return Event.current != null ? Event.current.mousePosition : Vector2.zero;
    }

    private void DrawEmpty(Rect content, DockThemeAssets assets)
    {
        float lineHeight = DockDraw.U(24f);
        float y = content.y + content.height * 0.5f - lineHeight * 1.6f;

        GUI.Label(new Rect(content.x, y, content.width, lineHeight), Loc.T("音乐文件夹里还没有音频", "No audio in the music folder yet"), assets.Body);
        y += lineHeight;

        // 只提示支持哪些格式，不再把曲库目录的绝对路径打在界面上。
        GUI.Label(
            new Rect(content.x + DockDraw.U(40f), y, content.width - DockDraw.U(80f), lineHeight * 1.6f),
            Loc.T("支持 .ogg / .wav / .mp3，按文件夹分歌单", "Supports .ogg / .wav / .mp3; each folder becomes a playlist"),
            assets.BodyWrap);
    }

    private void EnsureAssets()
    {
        float scale = Scale;
        if (_assets == null || Mathf.Abs(scale - _assetsScale) > 0.01f)
        {
            RebuildAssets();
        }
    }

    private void RebuildAssets()
    {
        _assets?.Dispose();
        _assetsScale = Scale;
        _assets = DockThemeAssets.Build(_theme, _assetsScale);

        // 字号随分辨率变了，之前量出来的宽度全部作废。
        _chipWidth = -1f;
        _menuWidth = -1f;
    }

    /// <summary>
    /// 当前在播曲目的下标，没有在播返回 -1。路径没变就把上次算出来的结果直接复用，
    /// 于是一帧绘制里只需要一次字符串比较，而不是每行一次。
    /// </summary>
    private int PlayingIndex()
    {
        string path = _player.CurrentPath ?? string.Empty;

        if (_playingIndexCache >= 0
            && string.Equals(path, _playingPathCache, StringComparison.Ordinal)
            && _playingIndexCache < _library.Tracks.Count
            && string.Equals(_library.Tracks[_playingIndexCache].Path, path, StringComparison.OrdinalIgnoreCase))
        {
            return _playingIndexCache;
        }

        _playingPathCache = path;
        _playingIndexCache = -1;
        if (path.Length == 0)
        {
            return -1;
        }

        for (int i = 0; i < _library.Tracks.Count; i++)
        {
            if (string.Equals(_library.Tracks[i].Path, path, StringComparison.OrdinalIgnoreCase))
            {
                _playingIndexCache = i;
                return i;
            }
        }

        return -1;
    }

    private int CurrentDisplayIndex()
    {
        int total = _library.Tracks.Count;
        if (total == 0)
        {
            return 0;
        }

        return WrapIndex(_index, total) + 1;
    }

    /// <summary>把任意整数折成一个合法下标；空曲库返回 -1。</summary>
    private static int WrapIndex(int index, int total)
    {
        if (total <= 0)
        {
            return -1;
        }

        int wrapped = index % total;
        return wrapped < 0 ? wrapped + total : wrapped;
    }
}
