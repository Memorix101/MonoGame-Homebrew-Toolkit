// System.IO.IsolatedStorage: how MonoGame games save. One store for the game (application,
// domain, assembly and machine stores are the same), kept with the game's saved files under
// "IsolatedStorage/" (SaveFiles). Paths inside the store are '/' or '\' separated.

using System.Collections.Generic;

namespace System.IO.IsolatedStorage
{
    public class IsolatedStorageException : Exception
    {
        public IsolatedStorageException() : base("An error occurred in isolated storage.") { }
        public IsolatedStorageException(string message) : base(message) { }
    }

    public enum IsolatedStorageScope
    {
        None = 0, User = 1, Domain = 2, Assembly = 4, Roaming = 8, Machine = 16, Application = 32,
    }

    public sealed class IsolatedStorageFile : IDisposable
    {
        internal const string Root = "IsolatedStorage";
        private static readonly List<string> created = new List<string>();
        private bool _closed;

        private IsolatedStorageFile() { }

        public static IsolatedStorageFile GetUserStoreForApplication() { return new IsolatedStorageFile(); }
        public static IsolatedStorageFile GetUserStoreForDomain() { return new IsolatedStorageFile(); }
        public static IsolatedStorageFile GetUserStoreForAssembly() { return new IsolatedStorageFile(); }
        public static IsolatedStorageFile GetMachineStoreForApplication() { return new IsolatedStorageFile(); }
        public static IsolatedStorageFile GetMachineStoreForDomain() { return new IsolatedStorageFile(); }
        public static IsolatedStorageFile GetMachineStoreForAssembly() { return new IsolatedStorageFile(); }
        public static bool IsEnabled { get { return true; } }

        internal static string Key(string path)
        {
            if (path == null) ThrowHelper.ArgumentNull();
            string p = SaveFiles.Normalize(path).TrimEnd('/');
            return p.Length == 0 ? Root : Root + "/" + p;
        }

        private void Check() { if (_closed) throw new InvalidOperationException("Store must be open for this operation."); }

        public long AvailableFreeSpace { get { return 64 * 1024; } }
        public long Quota { get { return 64 * 1024; } }
        public long UsedSize
        {
            get
            {
                long used = 0;
                foreach (var name in SaveFiles.Names())
                    if (name.StartsWith(Root + "/")) { var data = SaveFiles.Read(name); if (data != null) used += data.Length; }
                return used;
            }
        }

        public bool FileExists(string path) { Check(); return SaveFiles.Exists(Key(path)); }

        public bool DirectoryExists(string path) { Check(); return SaveFiles.DirectoryExists(Key(path), created); }

        public void CreateDirectory(string dir)
        {
            Check();
            string key = Key(dir);
            for (string p = key; p.Length > Root.Length; p = SaveFiles.DirectoryOf(p))
                if (!SaveFiles.DirectoryExists(p, created)) created.Add(p);
        }

        public void DeleteFile(string file)
        {
            Check();
            if (!SaveFiles.Delete(Key(file)) && !SaveFiles.Exists(Key(file)))
                throw new IsolatedStorageException("Unable to delete file.");
        }

        public void DeleteDirectory(string dir)
        {
            Check();
            string key = Key(dir);
            if (SaveFiles.FilesIn(key, "*").Count > 0 || SaveFiles.DirectoriesIn(key, "*", created).Count > 0)
                throw new IsolatedStorageException("Unable to delete directory.");
            for (int i = created.Count - 1; i >= 0; i--) if (SaveFiles.SameName(created[i], key)) created.RemoveAt(i);
        }

        // searchPattern may name a directory: "saves/*.dat"
        public string[] GetFileNames() { return GetFileNames("*"); }

        public string[] GetFileNames(string searchPattern)
        {
            Check();
            string p = SaveFiles.Normalize(searchPattern ?? "*");
            string dir = SaveFiles.DirectoryOf(p), pattern = dir.Length == 0 ? p : p.Substring(dir.Length + 1);
            return SaveFiles.FilesIn(Key(dir), pattern).ToArray();
        }

        public string[] GetDirectoryNames() { return GetDirectoryNames("*"); }

        public string[] GetDirectoryNames(string searchPattern)
        {
            Check();
            string p = SaveFiles.Normalize(searchPattern ?? "*");
            string dir = SaveFiles.DirectoryOf(p), pattern = dir.Length == 0 ? p : p.Substring(dir.Length + 1);
            return SaveFiles.DirectoriesIn(Key(dir), pattern, created).ToArray();
        }

        public IsolatedStorageFileStream OpenFile(string path, FileMode mode) { return new IsolatedStorageFileStream(path, mode, this); }

        public IsolatedStorageFileStream OpenFile(string path, FileMode mode, FileAccess access) { return new IsolatedStorageFileStream(path, mode, access, this); }

        public IsolatedStorageFileStream OpenFile(string path, FileMode mode, FileAccess access, FileShare share) { return new IsolatedStorageFileStream(path, mode, access, share, this); }

        public IsolatedStorageFileStream CreateFile(string path) { return new IsolatedStorageFileStream(path, FileMode.Create, FileAccess.ReadWrite, this); }

        public void CopyFile(string sourceFileName, string destinationFileName) { CopyFile(sourceFileName, destinationFileName, false); }

        public void CopyFile(string sourceFileName, string destinationFileName, bool overwrite)
        {
            Check();
            byte[] data = SaveFiles.Read(Key(sourceFileName));
            if (data == null) throw new FileNotFoundException("Could not find file '" + sourceFileName + "'.");
            if (!overwrite && SaveFiles.Exists(Key(destinationFileName))) throw new IsolatedStorageException("Operation not permitted.");
            SaveFiles.Write(Key(destinationFileName), data, data.Length);
        }

        public void MoveFile(string sourceFileName, string destinationFileName)
        {
            CopyFile(sourceFileName, destinationFileName, false);
            SaveFiles.Delete(Key(sourceFileName));
        }

        public void Remove()
        {
            foreach (var name in SaveFiles.Names())
                if (name.StartsWith(Root + "/")) SaveFiles.Delete(name);
            created.Clear();
        }

        public bool IncreaseQuotaTo(long newQuotaSize) { return true; }

        public void Close() { _closed = true; }
        public void Dispose() { _closed = true; }
    }

    public class IsolatedStorageFileStream : FileStream
    {
        public IsolatedStorageFileStream(string path, FileMode mode)
            : this(path, mode, mode == FileMode.Append ? FileAccess.Write : FileAccess.ReadWrite, null) { }
        public IsolatedStorageFileStream(string path, FileMode mode, FileAccess access)
            : this(path, mode, access, null) { }
        public IsolatedStorageFileStream(string path, FileMode mode, IsolatedStorageFile isf)
            : this(path, mode, mode == FileMode.Append ? FileAccess.Write : FileAccess.ReadWrite, isf) { }
        public IsolatedStorageFileStream(string path, FileMode mode, FileAccess access, IsolatedStorageFile isf)
            : base(IsolatedStorageFile.Key(path), mode, access, true) { }
        public IsolatedStorageFileStream(string path, FileMode mode, FileAccess access, FileShare share, IsolatedStorageFile isf)
            : base(IsolatedStorageFile.Key(path), mode, access, true) { }
    }
}
