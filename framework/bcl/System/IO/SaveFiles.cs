// The game's saved files (runtime/core/mgrt_save.c): what File, FileStream, Directory,
// IsolatedStorageFile and XNA's StorageContainer write. Kept by the platform in one block (PC
// a file next to the data directory, Dreamcast a VMU file) and read back at the next start.
// Names compare without regard to case and '\' or '/', as on Windows.

using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace System.IO
{
    internal static class SaveFiles
    {
        [DllImport("__Internal")] private static extern int mgrt_save_size(string name);
        [DllImport("__Internal")] private static extern void mgrt_save_read(string name, byte[] buffer);
        [DllImport("__Internal")] private static extern int mgrt_save_write(string name, byte[] data, int length);
        [DllImport("__Internal")] private static extern int mgrt_save_delete(string name);
        [DllImport("__Internal")] private static extern int mgrt_save_count();
        [DllImport("__Internal")] private static extern int mgrt_save_name(int index, byte[] buffer);

        public static string Normalize(string path)
        {
            if (path == null) ThrowHelper.ArgumentNull();
            string p = path.Replace('\\', '/');
            while (p.StartsWith("./")) p = p.Substring(2);
            while (p.StartsWith("/")) p = p.Substring(1);
            return p;
        }

        public static bool Exists(string path) { return mgrt_save_size(Normalize(path)) >= 0; }

        public static byte[] Read(string path)
        {
            string name = Normalize(path);
            int size = mgrt_save_size(name);
            if (size < 0) return null;
            var data = new byte[size];
            mgrt_save_read(name, data);
            return data;
        }

        // false: the platform could not keep it (no VMU, full); it stays for this run.
        public static bool Write(string path, byte[] data, int length)
        {
            return mgrt_save_write(Normalize(path), data, length) == 0;
        }

        public static bool Delete(string path) { return mgrt_save_delete(Normalize(path)) > 0; }

        public static List<string> Names()
        {
            var names = new List<string>();
            var buffer = new byte[512];
            int count = mgrt_save_count();
            for (int i = 0; i < count; i++)
            {
                int n = mgrt_save_name(i, buffer);
                if (n >= 0) names.Add(Encoding.UTF8.GetString(buffer, 0, n));
            }
            return names;
        }

        // Directory part of a normalized name ("" for the root).
        public static string DirectoryOf(string name)
        {
            int slash = name.LastIndexOf('/');
            return slash < 0 ? "" : name.Substring(0, slash);
        }

        public static bool SameName(string a, string b)
        {
            return a.ToLowerInvariant() == b.ToLowerInvariant();
        }

        // Files directly in `directory` (normalized, "" for the root) whose names match the
        // pattern ('*' and '?', case insensitive): their names without the directory.
        public static List<string> FilesIn(string directory, string pattern)
        {
            var result = new List<string>();
            foreach (var name in Names())
            {
                if (!SameName(DirectoryOf(name), directory)) continue;
                string file = directory.Length == 0 ? name : name.Substring(directory.Length + 1);
                if (Matches(file, pattern)) result.Add(file);
            }
            return result;
        }

        // Directories directly in `directory` that hold saved files (and those created).
        public static List<string> DirectoriesIn(string directory, string pattern, IEnumerable<string> created)
        {
            var result = new List<string>();
            var all = new List<string>();
            foreach (var name in Names())
                for (string d = DirectoryOf(name); d.Length > 0; d = DirectoryOf(d)) all.Add(d);
            foreach (var d in created) all.Add(d);
            foreach (var d in all)
            {
                if (!SameName(DirectoryOf(d), directory)) continue;
                string sub = directory.Length == 0 ? d : d.Substring(directory.Length + 1);
                if (!Matches(sub, pattern)) continue;
                bool seen = false;
                foreach (var r in result) if (SameName(r, sub)) seen = true;
                if (!seen) result.Add(sub);
            }
            return result;
        }

        public static bool DirectoryExists(string directory, IEnumerable<string> created)
        {
            string d = Normalize(directory).TrimEnd('/');
            if (d.Length == 0) return true;
            foreach (var c in created) if (SameName(c, d)) return true;
            foreach (var name in Names())
                for (string p = DirectoryOf(name); p.Length > 0; p = DirectoryOf(p))
                    if (SameName(p, d)) return true;
            return false;
        }

        public static bool Matches(string name, string pattern)
        {
            if (pattern == null || pattern == "*" || pattern == "*.*") return true;
            return Match(name.ToLowerInvariant(), 0, pattern.ToLowerInvariant(), 0);
        }

        private static bool Match(string s, int si, string p, int pi)
        {
            while (pi < p.Length)
            {
                char c = p[pi];
                if (c == '*')
                {
                    for (int k = si; k <= s.Length; k++)
                        if (Match(s, k, p, pi + 1)) return true;
                    return false;
                }
                if (si >= s.Length) return false;
                if (c != '?' && c != s[si]) return false;
                si++;
                pi++;
            }
            return si == s.Length;
        }
    }
}
