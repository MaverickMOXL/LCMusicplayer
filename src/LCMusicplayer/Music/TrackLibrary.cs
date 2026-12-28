using System;
using System.Collections.Generic;
using System.IO;

namespace LCMusicplayer.Music;

/// <summary>
/// 曲库：把音乐根目录下的音频文件列出来，并按所在文件夹分组。
///
/// 只扫描根目录一层和它的直接子文件夹，再深就不进了——玩家把歌按「文件夹 = 歌单」摆好即可，
/// 太深的层级在五行的卷轴里也看不完。
///
/// 根目录之外还可以挂若干「额外曲目文件夹」（见 <see cref="SetExtraFolders"/>），
/// 每个额外文件夹按同样的规则扫一层，直接并进同一份列表，歌名、分组、播放流程完全一致。
/// </summary>
internal sealed class TrackLibrary
{
    private static readonly string[] SupportedExtensions = { ".ogg", ".wav", ".mp3" };

    private readonly List<Track> _tracks = new List<Track>();
    private readonly List<string> _groups = new List<string>();

    // 上一轮扫描建出来的 Track，按路径索引。目录内容变了但绝大多数歌没变时直接复用旧对象，
    // 省掉每首歌一次 Track 分配和一次 GetFileNameWithoutExtension 的子串分配。
    private readonly Dictionary<string, Track> _trackCache = new Dictionary<string, Track>(StringComparer.OrdinalIgnoreCase);

    // 上一轮扫描时每个参与目录的指纹。打开 Dock 会调 Scan()，指纹一致就说明曲库没动，
    // 排序和整批对象重建都可以直接跳过。
    private readonly List<DirStamp> _stamps = new List<DirStamp>();

    // 根目录分组名是本地化文案，换语言后即使目录没变也得重建一次，否则「根目录」会停在旧语言上。
    private string _stampRootGroup = string.Empty;

    // 额外根目录（玩家在「管理额外曲目文件夹」里加进来的）。主目录照旧，这些目录只是并进来一起扫。
    private readonly List<string> _extraFolders = new List<string>();

    // 额外目录清单的签名。清单本身变了（增、删、换序）也算曲库变了，
    // 否则光比目录时间戳会漏掉「刚加进来的那个目录」，导致新歌扫不出来。
    private string _extraKey = string.Empty;

    internal TrackLibrary(string folder)
    {
        Folder = folder;
    }

    /// <summary>音乐根目录的绝对路径。</summary>
    internal string Folder { get; }

    internal IReadOnlyList<Track> Tracks => _tracks;

    /// <summary>按出现顺序去重的分组名，卷轴里用来显示「第几个歌单」。</summary>
    internal IReadOnlyList<string> Groups => _groups;

    internal bool IsEmpty => _tracks.Count == 0;

    /// <summary>当前并入扫描的额外目录清单（已规范化、去重，顺序与扫描顺序一致）。</summary>
    internal IReadOnlyList<string> ExtraFolders => _extraFolders;

    /// <summary>重新扫描整个曲库。目录不存在时会顺手建一个空目录，方便玩家往里放歌。</summary>
    internal void Scan()
    {
        // 快路径：目录指纹和上一轮完全一致，说明曲库没变，直接返回，列表一个字都不动。
        if (ProbeUnchanged())
        {
            return;
        }

        Rebuild();
    }

    /// <summary>
    /// 强制重扫：清掉指纹再重建。界面上点「立即刷新曲库」走这条路，
    /// 不看 🔍 指纹，玩家点一下就必须当场看到结果。
    /// </summary>
    internal void Refresh()
    {
        _stamps.Clear();
        Rebuild();
    }

    /// <summary>
    /// 换掉额外目录清单。只更新清单、作废指纹，不在这里重扫——
    /// 是否立刻入库由调用方按「添加文件夹后立即载入曲库」开关决定。
    /// 清单没变化时什么都不做，避免白白作废一次指纹。
    /// </summary>
    internal void SetExtraFolders(IReadOnlyList<string>? folders)
    {
        List<string> fresh = Normalize(folders);
        if (SameList(fresh, _extraFolders))
        {
            return;
        }

        _extraFolders.Clear();
        _extraFolders.AddRange(fresh);
        _extraKey = ExtraKey();

        // 清单变了，目录指纹一律作废：下次 Scan 必定走重建，新目录里的歌才会进来。
        _stamps.Clear();
    }

    /// <summary>某个目录贡献了多少首歌，供管理界面显示每个文件夹的曲目数。</summary>
    internal int CountTracksIn(string folder)
    {
        string full = NormalizePath(folder);
        if (full.Length == 0)
        {
            return 0;
        }

        full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string prefix = full + Path.DirectorySeparatorChar;

        int count = 0;
        for (int i = 0; i < _tracks.Count; i++)
        {
            if (_tracks[i].Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// 只读目录状态、不重建列表的探测。目录没变返回 true；读不到目录（没权限、路径非法）返回 false，
    /// 交给 <see cref="Rebuild"/> 走原来的「照常重扫」路线，行为与优化前完全一致。
    /// </summary>
    private bool ProbeUnchanged()
    {
        try
        {
            if (!Directory.Exists(Folder))
            {
                // 目录被删了：重建会顺手建一个空目录，不属于「没变」，交给重建路线。
                return false;
            }

            if (!string.Equals(_stampRootGroup, RootGroupName, StringComparison.Ordinal))
            {
                return false;
            }

            if (_stamps.Count == 0)
            {
                return false;
            }

            // 额外目录清单本身变了（加了 / 删了 / 换序）也算曲库变了，直接重建。
            if (!string.Equals(_extraKey, ExtraKey(), StringComparison.Ordinal))
            {
                return false;
            }

            List<DirStamp> current = new List<DirStamp>(_stamps.Count);

            string[] children = Directory.GetDirectories(Folder);
            Array.Sort(children, StringComparer.OrdinalIgnoreCase);

            current.Add(Stamp(Folder));
            foreach (string child in children)
            {
                current.Add(Stamp(child));
            }

            // 额外目录的指纹顺序必须和 Rebuild 里一致：先目录自己，再它排好序的直接子目录。
            // 目录不在了就跳过——这样「本来在、现在没了」会让指纹条数对不上，照样触发重建。
            for (int i = 0; i < _extraFolders.Count; i++)
            {
                string extra = _extraFolders[i];
                if (!Directory.Exists(extra))
                {
                    continue;
                }

                current.Add(Stamp(extra));

                string[] extraChildren = Directory.GetDirectories(extra);
                Array.Sort(extraChildren, StringComparer.OrdinalIgnoreCase);
                foreach (string child in extraChildren)
                {
                    current.Add(Stamp(child));
                }
            }

            return SameStamps(current);
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
        {
            // 连目录都读不出来的时候不能冒进：让重建路线去吞异常，界面上照旧显示「没有找到音频」。
            return false;
        }
    }

    /// <summary>逐项比对指纹，顺序也要一致——子目录列表本来就排过序，位置对不上就是有增删。</summary>
    private bool SameStamps(List<DirStamp> current)
    {
        if (_stamps.Count != current.Count)
        {
            return false;
        }

        for (int i = 0; i < current.Count; i++)
        {
            if (!current[i].SameAs(_stamps[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 取一个目录的指纹。目录的 LastWriteTimeUtc 只在增删 / 改名子项时才变，
    /// 单独改某个音频文件的内容不会动它——而 Track 只存路径、歌名、分组，本来也不关心文件内容，
    /// 所以再配一个文件数兜底（部分文件系统上目录时间戳不可靠）。
    /// </summary>
    private static DirStamp Stamp(string folder)
    {
        int count = 0;

        // 只数一遍文件名，不排序也不落数组：检测变化够用，代价比 GetFiles 低一个量级。
        foreach (string file in Directory.EnumerateFiles(folder))
        {
            count++;
        }

        return new DirStamp(folder, new DirectoryInfo(folder).LastWriteTimeUtc.Ticks, count);
    }

    /// <summary>
    /// 全量重建：清空列表后重新枚举目录。指纹对不上或者读目录失败时才会走到这里，
    /// 枚举过程中顺手记下新指纹，下次打开 Dock 就能走快路径。
    /// </summary>
    private void Rebuild()
    {
        _tracks.Clear();
        _groups.Clear();
        _stamps.Clear();

        // 先把上一轮的实例拷出来再清空缓存：复用的同时保证缓存里只留这一轮真正在用的对象。
        Dictionary<string, Track> previous = new Dictionary<string, Track>(_trackCache, StringComparer.OrdinalIgnoreCase);
        _trackCache.Clear();

        try
        {
            if (!Directory.Exists(Folder))
            {
                // 主目录被删了：照旧替他建一个空目录；建不出来就交给下面的异常分支。
                Directory.CreateDirectory(Folder);
            }

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 主目录：散装音频归「根目录」，每个直接子文件夹各成一组，规则和以前完全一样。
            AddFolder(Folder, RootGroupName, seen, previous);

            if (Directory.Exists(Folder))
            {
                _stamps.Add(Stamp(Folder));
                _stampRootGroup = RootGroupName;

                string[] children = Directory.GetDirectories(Folder);
                Array.Sort(children, StringComparer.OrdinalIgnoreCase);
                foreach (string child in children)
                {
                    AddFolder(child, Path.GetFileName(child), seen, previous);
                    _stamps.Add(Stamp(child));
                }
            }

            // 额外目录：目录自己用文件夹名当组名，它的直接子文件夹各成一组，和主目录同款规则。
            // 目录不存在直接跳过——额外目录是玩家手填的，不该替他在盘上凭空建目录。
            for (int i = 0; i < _extraFolders.Count; i++)
            {
                string extra = _extraFolders[i];
                if (!Directory.Exists(extra))
                {
                    continue;
                }

                AddFolder(extra, FolderNameOf(extra), seen, previous);
                _stamps.Add(Stamp(extra));

                string[] children = Directory.GetDirectories(extra);
                Array.Sort(children, StringComparer.OrdinalIgnoreCase);
                foreach (string child in children)
                {
                    AddFolder(child, Path.GetFileName(child), seen, previous);
                    _stamps.Add(Stamp(child));
                }
            }

            _extraKey = ExtraKey();
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
        {
            // 目录被占用或没权限就当没读到，界面上会如实显示「没有找到音频」。
            // 指纹只记到一半就作废，免得下次误判成「没变」而一直停在残缺的列表上。
            _stamps.Clear();
        }
    }

    /// <summary>根目录下的散装歌曲归到这一组。</summary>
    internal static string RootGroupName => Loc.T("根目录", "Root folder");

    private void AddFolder(string folder, string groupName, HashSet<string> seen, Dictionary<string, Track> previous)
    {
        string[] files = Directory.GetFiles(folder);
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);

        // 组名在真的收到第一首歌时才定下来：空目录不会占掉一个好名字，
        // 而同名目录（主目录和额外目录撞名、两个额外目录撞名）会依次补上「 (2)」「 (3)」。
        string group = groupName;
        bool groupFixed = false;
        bool addedGroup = false;

        foreach (string file in files)
        {
            string extension = Path.GetExtension(file);
            if (!IsSupported(extension) || !seen.Add(file))
            {
                continue;
            }

            if (!groupFixed)
            {
                group = UniqueGroup(groupName);
                groupFixed = true;
            }

            // 路径和分组都没变就沿用上一轮的对象：歌名不用重新切，Track 也不用重新分配。
            Track track;
            if (previous.TryGetValue(file, out Track? cached) && string.Equals(cached.Group, group, StringComparison.Ordinal))
            {
                track = cached;
            }
            else
            {
                track = new Track(file, Path.GetFileNameWithoutExtension(file), group);
            }

            _tracks.Add(track);
            _trackCache[file] = track;
            addedGroup = true;
        }

        if (addedGroup)
        {
            _groups.Add(group);
        }
    }

    /// <summary>组名去重：没被占用就用原名，占用就按「名字 (2)」「名字 (3)」往后找。</summary>
    private string UniqueGroup(string name)
    {
        string baseName = name.Length > 0 ? name : RootGroupName;
        if (!GroupTaken(baseName))
        {
            return baseName;
        }

        for (int i = 2; i < 1000; i++)
        {
            string candidate = baseName + " (" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";
            if (!GroupTaken(candidate))
            {
                return candidate;
            }
        }

        return baseName;
    }

    private bool GroupTaken(string name)
    {
        for (int i = 0; i < _groups.Count; i++)
        {
            if (string.Equals(_groups[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>额外目录的组名：取目录最后一段名字；盘符根（D:\）这种取不到名的退回完整路径。</summary>
    private static string FolderNameOf(string path)
    {
        string trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string name = Path.GetFileName(trimmed);
        return name.Length > 0 ? name : trimmed;
    }

    /// <summary>额外目录清单的签名，用来判断清单本身有没有变。</summary>
    private string ExtraKey()
    {
        if (_extraFolders.Count == 0)
        {
            return string.Empty;
        }

        return string.Join("\n", _extraFolders);
    }

    /// <summary>
    /// 规范化清单：去空白与引号、展开环境变量、转绝对路径、去掉主目录自己，再按不区分大小写去重。
    /// 填错的行直接丢掉，不让一个坏路径把整份清单带崩。
    /// </summary>
    private List<string> Normalize(IReadOnlyList<string>? folders)
    {
        List<string> result = new List<string>();
        if (folders == null)
        {
            return result;
        }

        for (int i = 0; i < folders.Count; i++)
        {
            string full = NormalizePath(folders[i]);
            if (full.Length == 0)
            {
                continue;
            }

            // 主目录已经在扫了，再当成额外目录加一遍只会让同一批歌进两次。
            if (string.Equals(full, NormalizePath(Folder), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            bool duplicate = false;
            for (int j = 0; j < result.Count; j++)
            {
                if (string.Equals(result[j], full, StringComparison.OrdinalIgnoreCase))
                {
                    duplicate = true;
                    break;
                }
            }

            if (!duplicate)
            {
                result.Add(full);
            }
        }

        return result;
    }

    /// <summary>
    /// 把一行路径收拾成绝对路径；空串、相对路径、非法路径一律返回空串。
    /// 管理界面也用它做校验，保证「界面里看到的路径」和「曲库真正扫的路径」是同一套规则。
    /// </summary>
    internal static string NormalizePath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return string.Empty;
        }

        string trimmed = path.Trim().Trim('"');
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        try
        {
            trimmed = Environment.ExpandEnvironmentVariables(trimmed);
            if (!Path.IsPathRooted(trimmed))
            {
                return string.Empty;
            }

            string full = Path.GetFullPath(trimmed);
            string trimmedFull = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return trimmedFull.Length == 0 ? full : trimmedFull;
        }
        catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
        {
            return string.Empty;
        }
    }

    private static bool SameList(List<string> a, List<string> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (!string.Equals(a[i], b[i], StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsSupported(string extension)
    {
        for (int i = 0; i < SupportedExtensions.Length; i++)
        {
            if (string.Equals(SupportedExtensions[i], extension, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 一个目录的变更指纹：路径、目录最后写入时间、目录里的文件数。
    /// 做成结构体是为了比对时一个字段都不用堆分配。
    /// </summary>
    private readonly struct DirStamp
    {
        private readonly string _path;
        private readonly long _writeTicks;
        private readonly int _fileCount;

        internal DirStamp(string path, long writeTicks, int fileCount)
        {
            _path = path;
            _writeTicks = writeTicks;
            _fileCount = fileCount;
        }

        internal bool SameAs(DirStamp other)
        {
            return _fileCount == other._fileCount
                && _writeTicks == other._writeTicks
                && string.Equals(_path, other._path, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>曲库里的一首歌。</summary>
    internal sealed class Track
    {
        internal Track(string path, string name, string group)
        {
            Path = path;
            Name = name;
            Group = group;
        }

        internal string Path { get; }

        internal string Name { get; }

        internal string Group { get; }
    }
}
