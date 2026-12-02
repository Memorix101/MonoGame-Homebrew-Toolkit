// System.IO.File, Directory, FileStream, Path (subset) for the MonoGame Homebrew Toolkit.
//
// The consoles have no file system a game could write to, and their read-only data lives in
// the content package: File and Directory read the package's raw files (MGCB /copy items and
// files the game project copies to its output, see tools/gameproj --files-out). Paths are
// relative to the game's directory, as on the PC ("Content\\Levels\\0.txt"); '\' and '/' and
// case do not matter, a leading "./" is ignored, and "Content/x" also finds the raw asset "x"
// of the content root (as TitleContainer does). Writes go to the game's saved files
// (SaveFiles.cs), which reads see first.

using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace System.IO
{
    internal static class PackageFiles
    {
        private const int AssetRaw = 5;

        [DllImport("__Internal")] private static extern int mgrt_content_find(string name);
        [DllImport("__Internal")] private static extern int mgrt_content_type(int asset);
        [DllImport("__Internal")] private static extern int mgrt_content_size(int asset);
        [DllImport("__Internal")] private static extern void mgrt_content_copy(int asset, byte[] buffer);
        [DllImport("__Internal")] private static extern int mgrt_content_dir_exists(string path);

        public static string Normalize(string path)
        {
            if (path == null) ThrowHelper.ArgumentNull();
            string p = path.Replace('\\', '/');
            while (p.StartsWith("./")) p = p.Substring(2);
            return p;
        }

        public static int Find(string path)
        {
            string p = Normalize(path);
            int asset = mgrt_content_find(p);
            if (asset >= 0 && mgrt_content_type(asset) == AssetRaw) return asset;
            int slash = p.IndexOf('/');
            if (slash > 0)
            {
                asset = mgrt_content_find(p.Substring(slash + 1));
                if (asset >= 0 && mgrt_content_type(asset) == AssetRaw) return asset;
            }
            return -1;
        }

        public static byte[] Read(string path)
        {
            int asset = Find(path);
            if (asset < 0) throw new FileNotFoundException("Could not find file '" + path + "'.");
            byte[] data = new byte[mgrt_content_size(asset)];
            mgrt_content_copy(asset, data);
            return data;
        }

        public static bool DirectoryExists(string path)
        {
            string p = Normalize(path);
            if (mgrt_content_dir_exists(p) != 0) return true;
            int slash = p.IndexOf('/');
            return slash > 0 && mgrt_content_dir_exists(p.Substring(slash + 1)) != 0;
        }
    }

    // Reads see the saved files first, then the package's raw files; writes go to the saved
    // files (SaveFiles). Text is UTF-8 without a BOM, as in .NET.
    public static class File
    {
        internal static byte[] ReadOrNull(string path)
        {
            if (path == null) ThrowHelper.ArgumentNull();
            byte[] saved = SaveFiles.Read(path);
            if (saved != null) return saved;
            return PackageFiles.Find(path) >= 0 ? PackageFiles.Read(path) : null;
        }

        public static bool Exists(string path)
        {
            return path != null && (SaveFiles.Exists(path) || PackageFiles.Find(path) >= 0);
        }

        public static byte[] ReadAllBytes(string path)
        {
            byte[] data = ReadOrNull(path);
            if (data == null) throw new FileNotFoundException("Could not find file '" + path + "'.");
            return data;
        }

        public static string ReadAllText(string path)
        {
            using (var reader = new StreamReader(OpenRead(path))) return reader.ReadToEnd();
        }

        public static string ReadAllText(string path, Encoding encoding) { return ReadAllText(path); }

        public static string[] ReadAllLines(string path)
        {
            var lines = new List<string>();
            using (var reader = new StreamReader(OpenRead(path)))
            {
                string line;
                while ((line = reader.ReadLine()) != null) lines.Add(line);
            }
            return lines.ToArray();
        }

        public static IEnumerable<string> ReadLines(string path)
        {
            var lines = new List<string>();
            foreach (var line in ReadAllLines(path)) lines.Add(line);
            return lines;
        }

        public static FileStream OpenRead(string path) { return new FileStream(path, FileMode.Open, FileAccess.Read); }

        public static StreamReader OpenText(string path) { return new StreamReader(OpenRead(path)); }

        public static FileStream OpenWrite(string path) { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write); }

        public static FileStream Open(string path, FileMode mode) { return new FileStream(path, mode); }

        public static FileStream Open(string path, FileMode mode, FileAccess access) { return new FileStream(path, mode, access); }

        public static FileStream Open(string path, FileMode mode, FileAccess access, FileShare share) { return new FileStream(path, mode, access); }

        public static FileStream Create(string path) { return new FileStream(path, FileMode.Create, FileAccess.ReadWrite); }

        public static StreamWriter CreateText(string path) { return new StreamWriter(path, false); }

        public static StreamWriter AppendText(string path) { return new StreamWriter(path, true); }

        public static void WriteAllBytes(string path, byte[] bytes)
        {
            if (path == null || bytes == null) ThrowHelper.ArgumentNull();
            SaveFiles.Write(path, bytes, bytes.Length);
        }

        public static void WriteAllText(string path, string contents)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(contents ?? "");
            WriteAllBytes(path, bytes);
        }

        public static void WriteAllText(string path, string contents, Encoding encoding)
        {
            WriteAllBytes(path, encoding.GetBytes(contents ?? ""));
        }

        public static void WriteAllLines(string path, IEnumerable<string> contents)
        {
            var text = new StringBuilder();
            foreach (var line in contents) text.Append(line).Append(Environment.NewLine);
            WriteAllText(path, text.ToString());
        }

        public static void WriteAllLines(string path, string[] contents)
        {
            var text = new StringBuilder();
            foreach (var line in contents) text.Append(line).Append(Environment.NewLine);
            WriteAllText(path, text.ToString());
        }

        public static void AppendAllText(string path, string contents)
        {
            byte[] old = ReadOrNull(path) ?? new byte[0];
            byte[] add = Encoding.UTF8.GetBytes(contents ?? "");
            var all = new byte[old.Length + add.Length];
            Array.Copy(old, all, old.Length);
            Array.Copy(add, 0, all, old.Length, add.Length);
            WriteAllBytes(path, all);
        }

        public static void AppendAllLines(string path, IEnumerable<string> contents)
        {
            var text = new StringBuilder();
            foreach (var line in contents) text.Append(line).Append(Environment.NewLine);
            AppendAllText(path, text.ToString());
        }

        // Saved files only (the package cannot change).
        public static void Delete(string path)
        {
            if (path == null) ThrowHelper.ArgumentNull();
            SaveFiles.Delete(path);
        }

        public static void Copy(string sourceFileName, string destFileName) { Copy(sourceFileName, destFileName, false); }

        public static void Copy(string sourceFileName, string destFileName, bool overwrite)
        {
            if (!overwrite && Exists(destFileName)) throw new IOException("The file '" + destFileName + "' already exists.");
            WriteAllBytes(destFileName, ReadAllBytes(sourceFileName));
        }

        public static void Move(string sourceFileName, string destFileName)
        {
            if (Exists(destFileName)) throw new IOException("Cannot create a file when that file already exists.");
            WriteAllBytes(destFileName, ReadAllBytes(sourceFileName));
            SaveFiles.Delete(sourceFileName);
        }
    }

    public static class Directory
    {
        // directories created without files in them yet (CreateDirectory)
        internal static readonly List<string> Created = new List<string>();

        public static bool Exists(string path)
        {
            if (path == null) return false;
            return PackageFiles.DirectoryExists(path) || SaveFiles.DirectoryExists(path, Created);
        }

        public static DirectoryInfo CreateDirectory(string path)
        {
            if (path == null) ThrowHelper.ArgumentNull();
            string d = SaveFiles.Normalize(path).TrimEnd('/');
            for (string p = d; p.Length > 0; p = SaveFiles.DirectoryOf(p))
                if (!SaveFiles.DirectoryExists(p, Created)) Created.Add(p);
            return new DirectoryInfo(path);
        }

        // Saved files in the directory, as .NET names them: the given path, a separator, the name.
        public static string[] GetFiles(string path) { return GetFiles(path, "*"); }

        public static string[] GetFiles(string path, string searchPattern)
        {
            string d = SaveFiles.Normalize(path).TrimEnd('/');
            var files = SaveFiles.FilesIn(d, searchPattern);
            var result = new string[files.Count];
            for (int i = 0; i < files.Count; i++) result[i] = Path.Combine(path, files[i]);
            return result;
        }

        public static string[] GetDirectories(string path) { return GetDirectories(path, "*"); }

        public static string[] GetDirectories(string path, string searchPattern)
        {
            string d = SaveFiles.Normalize(path).TrimEnd('/');
            var dirs = SaveFiles.DirectoriesIn(d, searchPattern, Created);
            var result = new string[dirs.Count];
            for (int i = 0; i < dirs.Count; i++) result[i] = Path.Combine(path, dirs[i]);
            return result;
        }

        public static void Delete(string path) { Delete(path, false); }

        public static void Delete(string path, bool recursive)
        {
            string d = SaveFiles.Normalize(path).TrimEnd('/');
            var inside = new List<string>();
            foreach (var name in SaveFiles.Names())
                if (name.ToLowerInvariant().StartsWith(d.ToLowerInvariant() + "/")) inside.Add(name);
            if (inside.Count > 0 && !recursive) throw new IOException("The directory is not empty. : '" + path + "'");
            foreach (var name in inside) SaveFiles.Delete(name);
            for (int i = Created.Count - 1; i >= 0; i--)
            {
                string c = Created[i].ToLowerInvariant();
                if (c == d.ToLowerInvariant() || c.StartsWith(d.ToLowerInvariant() + "/")) Created.RemoveAt(i);
            }
        }
    }

    public sealed class DirectoryInfo
    {
        public DirectoryInfo(string path)
        {
            if (path == null) ThrowHelper.ArgumentNull();
            FullName = path;
            Name = Path.GetFileName(path.TrimEnd('/', '\\'));
        }

        public string FullName { get; private set; }
        public string Name { get; private set; }
        public bool Exists { get { return Directory.Exists(FullName); } }
        public void Create() { Directory.CreateDirectory(FullName); }
        public override string ToString() { return FullName; }
    }

    public enum FileMode
    {
        CreateNew = 1,
        Create = 2,
        Open = 3,
        OpenOrCreate = 4,
        Truncate = 5,
        Append = 6,
    }

    [Flags]
    public enum FileAccess
    {
        Read = 1,
        Write = 2,
        ReadWrite = 3,
    }

    [Flags]
    public enum FileShare
    {
        None = 0,
        Read = 1,
        Write = 2,
        ReadWrite = 3,
        Delete = 4,
        Inheritable = 16,
    }

    public class DirectoryNotFoundException : IOException
    {
        public DirectoryNotFoundException() : base("Could not find a part of the path.") { }
        public DirectoryNotFoundException(string message) : base(message) { }
    }

    public class EndOfStreamException : IOException
    {
        public EndOfStreamException() : base("Unable to read beyond the end of the stream.") { }
        public EndOfStreamException(string message) : base(message) { }
    }

    // A file as a stream: its bytes in memory (from the saved files, else from the package),
    // written back to the saved files by Flush and Dispose when anything was written or the
    // mode creates the file.
    public class FileStream : Stream
    {
        private readonly MemoryStream _data;
        private readonly string _name;
        private readonly FileAccess _access;
        private readonly bool _saveOnly;
        private bool _dirty, _closed;

        public FileStream(string path, FileMode mode) : this(path, mode, mode == FileMode.Append ? FileAccess.Write : FileAccess.ReadWrite) { }

        public FileStream(string path, FileMode mode, FileAccess access) : this(path, mode, access, false) { }

        public FileStream(string path, FileMode mode, FileAccess access, FileShare share) : this(path, mode, access, false) { }

        // saveOnly: the name is a saved file's key, the package is not looked at (isolated
        // storage, XNA storage containers)
        internal FileStream(string path, FileMode mode, FileAccess access, bool saveOnly)
        {
            if (path == null) ThrowHelper.ArgumentNull();
            _name = path;
            _access = access;
            _saveOnly = saveOnly;
            byte[] existing = saveOnly ? SaveFiles.Read(path) : File.ReadOrNull(path);
            bool write = (access & FileAccess.Write) != 0;
            if ((mode == FileMode.Create || mode == FileMode.CreateNew || mode == FileMode.Truncate ||
                 mode == FileMode.Append) && !write)
                throw new ArgumentException("Combining FileMode: " + mode + " with FileAccess: " + access + " is invalid.");
            switch (mode)
            {
                case FileMode.CreateNew:
                    if (existing != null) throw new IOException("The file '" + path + "' already exists.");
                    existing = null;
                    _dirty = true;
                    break;
                case FileMode.Create:
                    existing = null;
                    _dirty = true;
                    break;
                case FileMode.Open:
                    if (existing == null) throw new FileNotFoundException("Could not find file '" + path + "'.");
                    break;
                case FileMode.OpenOrCreate:
                    if (existing == null && write) _dirty = true;
                    if (existing == null && !write) throw new FileNotFoundException("Could not find file '" + path + "'.");
                    break;
                case FileMode.Truncate:
                    if (existing == null) throw new FileNotFoundException("Could not find file '" + path + "'.");
                    existing = null;
                    _dirty = true;
                    break;
                case FileMode.Append:
                    if (existing == null) _dirty = true;
                    break;
            }
            _data = new MemoryStream();
            if (existing != null) _data.Write(existing, 0, existing.Length);
            _data.Position = mode == FileMode.Append ? _data.Length : 0;
        }

        public string Name { get { return _name; } }
        public override bool CanRead { get { return !_closed && (_access & FileAccess.Read) != 0; } }
        public override bool CanSeek { get { return !_closed; } }
        public override bool CanWrite { get { return !_closed && (_access & FileAccess.Write) != 0; } }
        public override long Length { get { return _data.Length; } }
        public override long Position { get { return _data.Position; } set { _data.Position = value; } }

        public override void Flush()
        {
            if (!_dirty || _closed) return;
            SaveFiles.Write(_name, _data.GetBuffer(), (int)_data.Length);
            _dirty = false;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (!CanRead) ThrowHelper.NotSupported();
            return _data.Read(buffer, offset, count);
        }

        public override int ReadByte()
        {
            if (!CanRead) ThrowHelper.NotSupported();
            return _data.ReadByte();
        }

        public override long Seek(long offset, SeekOrigin origin) { return _data.Seek(offset, origin); }

        public override void SetLength(long value)
        {
            if (!CanWrite) ThrowHelper.NotSupported();
            _data.SetLength(value);
            _dirty = true;
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (!CanWrite) ThrowHelper.NotSupported();
            _data.Write(buffer, offset, count);
            _dirty = true;
        }

        public override void WriteByte(byte value)
        {
            if (!CanWrite) ThrowHelper.NotSupported();
            _data.WriteByte(value);
            _dirty = true;
        }

        protected override void Dispose(bool disposing)
        {
            if (_closed) return;
            Flush();
            _closed = true;
            _data.Close();
        }
    }

    public static class Path
    {
        public static readonly char DirectorySeparatorChar = '/';
        public static readonly char AltDirectorySeparatorChar = '\\';

        public static string Combine(string path1, string path2)
        {
            if (path1 == null || path2 == null) ThrowHelper.ArgumentNull();
            if (path2.Length == 0) return path1;
            if (path1.Length == 0 || path2[0] == '/' || path2[0] == '\\') return path2;
            char last = path1[path1.Length - 1];
            return last == '/' || last == '\\' ? path1 + path2 : path1 + "/" + path2;
        }

        public static string Combine(string path1, string path2, string path3) { return Combine(Combine(path1, path2), path3); }

        public static string GetFileName(string path)
        {
            if (path == null) return null;
            int i = Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\'));
            return path.Substring(i + 1);
        }

        public static string GetExtension(string path)
        {
            if (path == null) return null;
            string name = GetFileName(path);
            int dot = name.LastIndexOf('.');
            return dot >= 0 ? name.Substring(dot) : "";
        }

        public static string GetFileNameWithoutExtension(string path)
        {
            if (path == null) return null;
            string name = GetFileName(path);
            int dot = name.LastIndexOf('.');
            return dot >= 0 ? name.Substring(0, dot) : name;
        }

        public static string GetDirectoryName(string path)
        {
            if (path == null) return null;
            int i = Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\'));
            return i >= 0 ? path.Substring(0, i) : "";
        }

        public static string ChangeExtension(string path, string extension)
        {
            if (path == null) return null;
            string withoutExt = Combine(GetDirectoryName(path), GetFileNameWithoutExtension(path));
            if (GetDirectoryName(path).Length == 0) withoutExt = GetFileNameWithoutExtension(path);
            if (extension == null) return withoutExt;
            return withoutExt + (extension.StartsWith(".") ? extension : "." + extension);
        }
    }
}

namespace System.Text
{
    // Encoding.UTF8 (GetString / GetBytes) and Encoding.ASCII, as .NET (invalid UTF-8 becomes
    // U+FFFD; the UTF-8 BOM is not skipped by GetString, as in .NET).
    public abstract class Encoding
    {
        private static readonly Encoding s_utf8 = new UTF8Encoding();
        private static readonly Encoding s_ascii = new ASCIIEncoding();

        public static Encoding UTF8 { get { return s_utf8; } }
        public static Encoding ASCII { get { return s_ascii; } }

        public string GetString(byte[] bytes)
        {
            if (bytes == null) ThrowHelper.ArgumentNull();
            return GetString(bytes, 0, bytes.Length);
        }

        public abstract string GetString(byte[] bytes, int index, int count);
        public abstract byte[] GetBytes(string s);
    }

    public class UTF8Encoding : Encoding
    {
        public override string GetString(byte[] bytes, int index, int count)
        {
            if (bytes == null) ThrowHelper.ArgumentNull();
            if (index < 0 || count < 0 || bytes.Length - index < count) ThrowHelper.ArgumentOutOfRange();
            var chars = new char[count];
            int n = 0, end = index + count, i = index;
            while (i < end)
            {
                int b = bytes[i++];
                if (b < 0x80) { chars[n++] = (char)b; continue; }
                int extra, code;
                if ((b & 0xE0) == 0xC0) { extra = 1; code = b & 0x1F; }
                else if ((b & 0xF0) == 0xE0) { extra = 2; code = b & 0x0F; }
                else if ((b & 0xF8) == 0xF0) { extra = 3; code = b & 0x07; }
                else { chars[n++] = '�'; continue; }
                bool ok = true;
                for (int k = 0; k < extra; k++)
                {
                    if (i >= end || (bytes[i] & 0xC0) != 0x80) { ok = false; break; }
                    code = (code << 6) | (bytes[i++] & 0x3F);
                }
                if (!ok) { chars[n++] = '�'; continue; }
                if (code > 0xFFFF)
                {
                    if (n + 2 > chars.Length)
                    {
                        var bigger = new char[chars.Length + 16];
                        for (int k = 0; k < n; k++) bigger[k] = chars[k];
                        chars = bigger;
                    }
                    code -= 0x10000;
                    chars[n++] = (char)(0xD800 + (code >> 10));
                    chars[n++] = (char)(0xDC00 + (code & 0x3FF));
                }
                else chars[n++] = (char)code;
            }
            return new string(chars, 0, n);
        }

        public override byte[] GetBytes(string s)
        {
            if (s == null) ThrowHelper.ArgumentNull();
            var bytes = new List<byte>(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                int c = s[i];
                if (c >= 0xD800 && c <= 0xDBFF && i + 1 < s.Length && s[i + 1] >= 0xDC00 && s[i + 1] <= 0xDFFF)
                {
                    c = 0x10000 + ((c - 0xD800) << 10) + (s[++i] - 0xDC00);
                }
                if (c < 0x80) bytes.Add((byte)c);
                else if (c < 0x800) { bytes.Add((byte)(0xC0 | (c >> 6))); bytes.Add((byte)(0x80 | (c & 0x3F))); }
                else if (c < 0x10000)
                {
                    bytes.Add((byte)(0xE0 | (c >> 12))); bytes.Add((byte)(0x80 | ((c >> 6) & 0x3F))); bytes.Add((byte)(0x80 | (c & 0x3F)));
                }
                else
                {
                    bytes.Add((byte)(0xF0 | (c >> 18))); bytes.Add((byte)(0x80 | ((c >> 12) & 0x3F)));
                    bytes.Add((byte)(0x80 | ((c >> 6) & 0x3F))); bytes.Add((byte)(0x80 | (c & 0x3F)));
                }
            }
            return bytes.ToArray();
        }
    }

    public class ASCIIEncoding : Encoding
    {
        public override string GetString(byte[] bytes, int index, int count)
        {
            if (bytes == null) ThrowHelper.ArgumentNull();
            if (index < 0 || count < 0 || bytes.Length - index < count) ThrowHelper.ArgumentOutOfRange();
            var chars = new char[count];
            for (int i = 0; i < count; i++)
            {
                int b = bytes[index + i];
                chars[i] = b < 0x80 ? (char)b : '?';
            }
            return new string(chars, 0, count);
        }

        public override byte[] GetBytes(string s)
        {
            if (s == null) ThrowHelper.ArgumentNull();
            var bytes = new byte[s.Length];
            for (int i = 0; i < s.Length; i++) bytes[i] = s[i] < 0x80 ? (byte)s[i] : (byte)'?';
            return bytes;
        }
    }
}
