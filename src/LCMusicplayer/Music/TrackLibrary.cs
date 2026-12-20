using System;
using System.Collections.Generic;
using System.IO;

namespace LCMusicplayer.Music;

/// <summary>
/// 曲库：把音乐根目录下的音频文件列出来，并按所在文件夹分组。
///
/// 只扫描根目录一层和它的直接子文件夹，再深就不进了——玩家把歌按「文件夹 = 歌单」摆好即可，
/// 太深的层级在五行的卷轴里也看不完。
/// </summary>
internal sealed class TrackLibrary
{
    private static readonly string[] SupportedExtensions = { ".ogg", ".wav", ".mp3" };

    private readonly List<Track> _tracks = new List<Track>();
    private readonly List<string> _groups = new List<string>();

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

    /// <summary>重新扫描整个曲库。目录不存在时会顺手建一个空目录，方便玩家往里放歌。</summary>
    internal void Scan()
    {
        _tracks.Clear();
        _groups.Clear();

        try
        {
            if (!Directory.Exists(Folder))
            {
                Directory.CreateDirectory(Folder);
                return;
            }

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AddFolder(Folder, RootGroupName, seen);

            string[] children = Directory.GetDirectories(Folder);
            Array.Sort(children, StringComparer.OrdinalIgnoreCase);
            foreach (string child in children)
            {
                AddFolder(child, Path.GetFileName(child), seen);
            }
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
        {
            // 目录被占用或没权限就当没读到，界面上会如实显示「没有找到音频」。
        }
    }

    /// <summary>根目录下的散装歌曲归到这一组。</summary>
    internal static string RootGroupName => Loc.T("根目录", "Root folder");

    private void AddFolder(string folder, string group, HashSet<string> seen)
    {
        string[] files = Directory.GetFiles(folder);
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);

        bool addedGroup = false;
        foreach (string file in files)
        {
            string extension = Path.GetExtension(file);
            if (!IsSupported(extension) || !seen.Add(file))
            {
                continue;
            }

            _tracks.Add(new Track(file, Path.GetFileNameWithoutExtension(file), group));
            addedGroup = true;
        }

        if (addedGroup && !_groups.Contains(group))
        {
            _groups.Add(group);
        }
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
