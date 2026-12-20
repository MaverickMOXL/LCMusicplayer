using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace LCMusicplayer.Music;

/// <summary>
/// 从音频文件里挖出「歌名 / 作者 / 封面图」，挖不到的部分再交给同名图片和文件名兜底。
///
/// 只做只读的轻量解析：mp3 走 ID3v2，ogg 走 Vorbis Comment，wav 干脆没有标签，
/// 那就用「歌手 - 歌名」的文件名拆分加同目录的 cover.png 顶上。
/// 全部是纯字节处理，不依赖任何第三方标签库——模组多带一个依赖，玩家的安装就多一道坎。
/// </summary>
internal static class TrackMetadataReader
{
    /// <summary>标签区最大读取量，防止碰到损坏的大小字段时把整个文件读进内存。</summary>
    private const int MaxTagBytes = 8 * 1024 * 1024;

    /// <summary>封面图最大接受 8MB，再大就不是封面了，是专辑扫描件。</summary>
    private const int MaxCoverBytes = 8 * 1024 * 1024;

    /// <summary>同目录里这些名字被当作「整张专辑共用的封面」。</summary>
    private static readonly string[] CoverBaseNames = { "cover", "folder", "album", "albumart", "front", "artwork" };

    private static readonly string[] CoverExtensions = { ".jpg", ".jpeg", ".png" };

    /// <summary>一首歌的标签信息，字段为空串表示这一项没读到。</summary>
    internal sealed class Metadata
    {
        internal string Title = string.Empty;

        internal string Artist = string.Empty;

        internal byte[]? Cover;
    }

    /// <summary>
    /// 读一首歌的标签。任何 IO / 格式问题都不抛给调用方：读不出来就是「没有标签」，
    /// 播放本身绝不能因为标签坏了而受影响。
    /// </summary>
    internal static Metadata Read(string audioPath)
    {
        Metadata meta = new Metadata();

        try
        {
            string extension = Path.GetExtension(audioPath);
            if (string.Equals(extension, ".mp3", StringComparison.OrdinalIgnoreCase))
            {
                ReadId3(audioPath, meta);
            }
            else if (string.Equals(extension, ".ogg", StringComparison.OrdinalIgnoreCase))
            {
                ReadOggComments(audioPath, meta);
            }
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            // 标签读不出来不影响播放：下面还有同名图片和文件名兜底。
        }

        if (meta.Cover == null)
        {
            meta.Cover = FindCoverFile(audioPath);
        }

        FillFromFileName(audioPath, meta);
        return meta;
    }

    private static bool IsFileFailure(Exception ex)
    {
        return ex is IOException
            || ex is UnauthorizedAccessException
            || ex is ArgumentException
            || ex is NotSupportedException
            || ex is FormatException;
    }

    // ───────────────────────────── 文件名兜底 ─────────────────────────────

    private static void FillFromFileName(string audioPath, Metadata meta)
    {
        string fileName = Path.GetFileNameWithoutExtension(audioPath);
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        // 「歌手 - 歌名」是最常见的裸文件名写法，标签缺了就从这里拆。
        string artist = string.Empty;
        string title = fileName;
        int split = fileName.IndexOf(" - ", StringComparison.Ordinal);
        if (split > 0 && split + 3 < fileName.Length)
        {
            artist = fileName.Substring(0, split).Trim();
            title = fileName.Substring(split + 3).Trim();
        }

        if (string.IsNullOrEmpty(meta.Title) && title.Length > 0)
        {
            meta.Title = title;
        }

        if (string.IsNullOrEmpty(meta.Artist))
        {
            meta.Artist = artist;
        }
    }

    /// <summary>同名图片优先，其次是同目录的 cover / folder / album 之类的整专辑封面。</summary>
    private static byte[]? FindCoverFile(string audioPath)
    {
        string? folder = Path.GetDirectoryName(audioPath);
        if (string.IsNullOrEmpty(folder))
        {
            return null;
        }

        string baseName = Path.GetFileNameWithoutExtension(audioPath);
        for (int i = 0; i < CoverExtensions.Length; i++)
        {
            byte[]? sameName = TryReadImage(Path.Combine(folder, baseName + CoverExtensions[i]));
            if (sameName != null)
            {
                return sameName;
            }
        }

        for (int i = 0; i < CoverBaseNames.Length; i++)
        {
            for (int j = 0; j < CoverExtensions.Length; j++)
            {
                byte[]? shared = TryReadImage(Path.Combine(folder, CoverBaseNames[i] + CoverExtensions[j]));
                if (shared != null)
                {
                    return shared;
                }
            }
        }

        return null;
    }

    private static byte[]? TryReadImage(string path)
    {
        try
        {
            FileInfo info = new FileInfo(path);
            if (!info.Exists || info.Length <= 0 || info.Length > MaxCoverBytes)
            {
                return null;
            }

            byte[] bytes = File.ReadAllBytes(path);
            return IsImage(bytes) ? bytes : null;
        }
        catch (Exception ex) when (IsFileFailure(ex))
        {
            return null;
        }
    }

    // ───────────────────────────── ID3v2（mp3） ─────────────────────────────

    private static void ReadId3(string path, Metadata meta)
    {
        using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        byte[] header = new byte[10];
        if (ReadFull(stream, header, header.Length) < header.Length)
        {
            return;
        }

        if (header[0] != (byte)'I' || header[1] != (byte)'D' || header[2] != (byte)'3')
        {
            return;
        }

        int major = header[3];
        if (major < 2 || major > 4)
        {
            return;
        }

        int tagSize = SyncSafe(header, 6);
        if (tagSize <= 0 || tagSize > MaxTagBytes)
        {
            return;
        }

        byte[] body = new byte[tagSize];
        int read = ReadFull(stream, body, tagSize);
        if (read <= 0)
        {
            return;
        }

        int position = 0;
        while (position < read)
        {
            if (major == 2)
            {
                // v2.2 的帧头是 3 字节 ID + 3 字节长度，没有 flags。
                if (position + 6 > read)
                {
                    break;
                }

                string id = Ascii(body, position, 3);
                if (id[0] == '\0')
                {
                    break;
                }

                int size = (body[position + 3] << 16) | (body[position + 4] << 8) | body[position + 5];
                int dataStart = position + 6;
                if (size <= 0 || dataStart + size > read)
                {
                    break;
                }

                ApplyFrame(id, body, dataStart, size, meta);
                position = dataStart + size;
                continue;
            }

            // v2.3 / v2.4：4 字节 ID + 4 字节长度（v2.4 是 syncsafe）+ 2 字节 flags。
            if (position + 10 > read)
            {
                break;
            }

            string frameId = Ascii(body, position, 4);
            if (frameId[0] == '\0')
            {
                break;
            }

            int frameSize = major == 4 ? SyncSafe(body, position + 4) : BigEndian(body, position + 4);
            int frameData = position + 10;
            if (frameSize <= 0 || frameData + frameSize > read)
            {
                break;
            }

            ApplyFrame(frameId, body, frameData, frameSize, meta);
            position = frameData + frameSize;
        }
    }

    private static void ApplyFrame(string id, byte[] data, int start, int length, Metadata meta)
    {
        switch (id)
        {
            case "TIT2":
            case "TT2":
                if (string.IsNullOrEmpty(meta.Title))
                {
                    meta.Title = DecodeText(data, start, length);
                }

                break;

            case "TPE1":
            case "TP1":
                if (string.IsNullOrEmpty(meta.Artist))
                {
                    meta.Artist = DecodeText(data, start, length);
                }

                break;

            case "APIC":
            case "PIC":
                if (meta.Cover == null && length <= MaxCoverBytes)
                {
                    meta.Cover = ExtractImage(data, start, length);
                }

                break;

            default:
                break;
        }
    }

    /// <summary>
    /// 直接在帧数据里找 JPEG / PNG 的文件头，比老老实实解析「编码 + MIME + 图片类型 + 描述」
    /// 更抗造：各家的打标签工具把描述字段写歪的太多了。
    /// </summary>
    private static byte[]? ExtractImage(byte[] data, int start, int length)
    {
        int end = start + length;
        for (int i = start; i + 3 < end; i++)
        {
            bool jpeg = data[i] == 0xFF && data[i + 1] == 0xD8 && data[i + 2] == 0xFF;
            bool png = data[i] == 0x89 && data[i + 1] == 0x50 && data[i + 2] == 0x4E && data[i + 3] == 0x47;
            if (!jpeg && !png)
            {
                continue;
            }

            int size = end - i;
            if (size <= 0 || size > MaxCoverBytes)
            {
                return null;
            }

            byte[] image = new byte[size];
            Buffer.BlockCopy(data, i, image, 0, size);
            return image;
        }

        return null;
    }

    private static string DecodeText(byte[] data, int start, int length)
    {
        if (length <= 1)
        {
            return string.Empty;
        }

        byte encoding = data[start];
        int offset = start + 1;
        int count = length - 1;

        string text;
        switch (encoding)
        {
            case 1:
                text = DecodeUtf16(data, offset, count);
                break;
            case 2:
                text = Encoding.BigEndianUnicode.GetString(data, offset, count);
                break;
            case 3:
                text = Encoding.UTF8.GetString(data, offset, count);
                break;
            default:
                text = DecodeLatin1(data, offset, count);
                break;
        }

        return Clean(text);
    }

    private static string DecodeUtf16(byte[] data, int offset, int count)
    {
        if (count >= 2)
        {
            bool bigEndian = data[offset] == 0xFE && data[offset + 1] == 0xFF;
            bool littleEndian = data[offset] == 0xFF && data[offset + 1] == 0xFE;
            if (bigEndian || littleEndian)
            {
                offset += 2;
                count -= 2;
                Encoding encoding = bigEndian ? Encoding.BigEndianUnicode : Encoding.Unicode;
                return encoding.GetString(data, offset, count);
            }
        }

        return Encoding.Unicode.GetString(data, offset, count);
    }

    /// <summary>ID3 的默认编码是 ISO-8859-1，这里直接按字节映射，绕开代码页注册。</summary>
    private static string DecodeLatin1(byte[] data, int offset, int count)
    {
        char[] chars = new char[count];
        for (int i = 0; i < count; i++)
        {
            chars[i] = (char)data[offset + i];
        }

        return new string(chars);
    }

    private static string Clean(string text)
    {
        int end = text.IndexOf('\0', StringComparison.Ordinal);
        if (end >= 0)
        {
            text = text.Substring(0, end);
        }

        return text.Trim();
    }

    // ───────────────────────────── Vorbis Comment（ogg） ─────────────────────────────

    private static void ReadOggComments(string path, Metadata meta)
    {
        using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

        // Ogg 是分页的，注释头里那张 base64 封面经常超过一页，可能被切成好几页，
        // 所以要按「延续位」把页拼回完整的包，再交给解析器。
        List<byte> packet = new List<byte>(8192);
        int packets = 0;
        long budget = 4L * 1024 * 1024;

        while (budget > 0)
        {
            long before = stream.Position;
            byte[]? page = ReadPage(stream, out bool continued, out bool spansPages);
            if (page == null)
            {
                return;
            }

            budget -= stream.Position - before + 1;

            if (!continued)
            {
                packet.Clear();
            }

            packet.AddRange(page);

            if (spansPages)
            {
                continue;
            }

            packets++;
            if (packets == 2)
            {
                ParseCommentPacket(packet, meta);
                return;
            }

            packet.Clear();
        }
    }

    /// <summary>读一个完整的 Ogg 页，返回它的数据段；<paramref name="spansPages"/> 表示这个包还没收完。</summary>
    private static byte[]? ReadPage(Stream stream, out bool continued, out bool spansPages)
    {
        continued = false;
        spansPages = false;

        byte[] header = new byte[27];
        if (ReadFull(stream, header, header.Length) < header.Length)
        {
            return null;
        }

        if (header[0] != (byte)'O' || header[1] != (byte)'g' || header[2] != (byte)'g' || header[3] != (byte)'S')
        {
            return null;
        }

        continued = (header[5] & 0x01) != 0;
        int segments = header[26];
        if (segments <= 0)
        {
            return Array.Empty<byte>();
        }

        byte[] table = new byte[segments];
        if (ReadFull(stream, table, segments) < segments)
        {
            return null;
        }

        int size = 0;
        for (int i = 0; i < segments; i++)
        {
            size += table[i];
        }

        spansPages = table[segments - 1] == 255;

        byte[] payload = new byte[size];
        if (size > 0 && ReadFull(stream, payload, size) < size)
        {
            return null;
        }

        return payload;
    }

    private static void ParseCommentPacket(List<byte> packet, Metadata meta)
    {
        if (packet.Count < 11 || packet[0] != 3)
        {
            return;
        }

        if (packet[1] != (byte)'v' || packet[2] != (byte)'o' || packet[3] != (byte)'r'
            || packet[4] != (byte)'b' || packet[5] != (byte)'i' || packet[6] != (byte)'s')
        {
            return;
        }

        // 注释头里那张 base64 封面可能有好几 MB，所以只在开头拷一次，
        // 不要在每条注释里都 ToArray 一遍。
        byte[] bytes = packet.ToArray();
        int position = 7;
        if (position + 4 > bytes.Length)
        {
            return;
        }

        int vendorLength = ReadInt32(bytes, position);
        position += 4;
        if (vendorLength < 0 || position + vendorLength + 4 > bytes.Length)
        {
            return;
        }

        position += vendorLength;
        int count = ReadInt32(bytes, position);
        position += 4;
        if (count < 0 || count > 4096)
        {
            return;
        }

        for (int i = 0; i < count; i++)
        {
            if (position + 4 > bytes.Length)
            {
                return;
            }

            int length = ReadInt32(bytes, position);
            position += 4;
            if (length < 0 || position + length > bytes.Length)
            {
                return;
            }

            string entry = Encoding.UTF8.GetString(bytes, position, length);
            position += length;
            ApplyComment(entry, meta);
        }
    }

    private static void ApplyComment(string entry, Metadata meta)
    {
        int equals = entry.IndexOf('=', StringComparison.Ordinal);
        if (equals <= 0)
        {
            return;
        }

        string key = entry.Substring(0, equals).Trim().ToUpperInvariant();
        string value = entry.Substring(equals + 1).Trim();
        if (value.Length == 0)
        {
            return;
        }

        switch (key)
        {
            case "TITLE":
                if (string.IsNullOrEmpty(meta.Title))
                {
                    meta.Title = value;
                }

                break;

            case "ARTIST":
                if (string.IsNullOrEmpty(meta.Artist))
                {
                    meta.Artist = value;
                }

                break;

            // 标准写法：base64 的 FLAC PICTURE 块；老写法：直接 base64 一张图。
            case "METADATA_BLOCK_PICTURE":
                if (meta.Cover == null)
                {
                    meta.Cover = DecodePictureBlock(value);
                }

                break;

            case "COVERART":
                if (meta.Cover == null)
                {
                    meta.Cover = DecodeBase64Image(value);
                }

                break;

            default:
                break;
        }
    }

    private static byte[]? DecodePictureBlock(string base64)
    {
        byte[]? block = DecodeBase64(base64);
        if (block == null || block.Length < 32)
        {
            return null;
        }

        // FLAC 的 PICTURE 块：类型(4) MIME 长度(4) MIME 描述长度(4) 描述 宽高深色(16) 数据长度(4) 数据
        int mimeLength = BigEndian(block, 4);
        int position = 8 + mimeLength;
        if (mimeLength < 0 || position + 4 > block.Length)
        {
            return null;
        }

        int descriptionLength = BigEndian(block, position);
        position += 4 + descriptionLength;
        if (descriptionLength < 0 || position + 16 + 4 > block.Length)
        {
            return null;
        }

        position += 16;
        int dataLength = BigEndian(block, position);
        position += 4;
        if (dataLength <= 0 || dataLength > MaxCoverBytes || position + dataLength > block.Length)
        {
            return null;
        }

        byte[] image = new byte[dataLength];
        Buffer.BlockCopy(block, position, image, 0, dataLength);
        return IsImage(image) ? image : null;
    }

    private static byte[]? DecodeBase64Image(string base64)
    {
        byte[]? bytes = DecodeBase64(base64);
        return bytes != null && IsImage(bytes) ? bytes : null;
    }

    private static byte[]? DecodeBase64(string text)
    {
        try
        {
            byte[] bytes = Convert.FromBase64String(text);
            return bytes.Length > MaxCoverBytes ? null : bytes;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    // ───────────────────────────── 工具方法 ─────────────────────────────

    private static bool IsImage(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        {
            return true;
        }

        return bytes.Length >= 4 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47;
    }

    private static int ReadFull(Stream stream, byte[] buffer, int count)
    {
        int total = 0;
        while (total < count)
        {
            int read = stream.Read(buffer, total, count - total);
            if (read <= 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }

    private static string Ascii(byte[] data, int offset, int count)
    {
        char[] chars = new char[count];
        for (int i = 0; i < count; i++)
        {
            chars[i] = (char)data[offset + i];
        }

        return new string(chars);
    }

    /// <summary>4 字节 syncsafe 整数：每字节只用低 7 位，ID3v2 头与 v2.4 帧长都是这个写法。</summary>
    private static int SyncSafe(byte[] data, int offset)
    {
        return ((data[offset] & 0x7F) << 21)
            | ((data[offset + 1] & 0x7F) << 14)
            | ((data[offset + 2] & 0x7F) << 7)
            | (data[offset + 3] & 0x7F);
    }

    private static int BigEndian(byte[] data, int offset)
    {
        return (data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3];
    }

    private static int ReadInt32(byte[] data, int offset)
    {
        return data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24);
    }
}
