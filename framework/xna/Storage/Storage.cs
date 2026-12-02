// Microsoft.Xna.Framework.Storage (XNA 4.0 / MonoGame 3.5 API): StorageDevice and
// StorageContainer, kept with the game's saved files under "Storage/<container>/" (the PC a
// file, the Dreamcast the VMU; framework/bcl SaveFiles). There is one device and no selector
// dialog: BeginShowSelector and BeginOpenContainer complete at once (CompletedSynchronously,
// the callback is called before they return, the wait handle is set).

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Microsoft.Xna.Framework.Storage
{
    public class StorageDeviceNotConnectedException : InvalidOperationException
    {
        public StorageDeviceNotConnectedException() : base("The storage device is not connected.") { }
        public StorageDeviceNotConnectedException(string message) : base(message) { }
    }

    internal sealed class CompletedResult : IAsyncResult
    {
        private readonly ManualResetEvent _handle = new ManualResetEvent(true);

        public CompletedResult(object state, object value)
        {
            AsyncState = state;
            Value = value;
        }

        public object Value { get; private set; }
        public object AsyncState { get; private set; }
        public WaitHandle AsyncWaitHandle { get { return _handle; } }
        public bool CompletedSynchronously { get { return true; } }
        public bool IsCompleted { get { return true; } }
    }

    public sealed class StorageDevice
    {
        private static readonly StorageDevice device = new StorageDevice();

        private StorageDevice() { }

        public static event EventHandler<EventArgs> DeviceChanged;

        public bool IsConnected { get { return true; } }
        public long FreeSpace { get { return 64 * 1024; } }
        public long TotalSpace { get { return 128 * 1024; } }

        private static IAsyncResult Complete(object value, AsyncCallback callback, object state)
        {
            var result = new CompletedResult(state, value);
            if (callback != null) callback(result);
            return result;
        }

        public static IAsyncResult BeginShowSelector(AsyncCallback callback, object state)
        {
            return Complete(device, callback, state);
        }

        public static IAsyncResult BeginShowSelector(PlayerIndex player, AsyncCallback callback, object state)
        {
            return Complete(device, callback, state);
        }

        public static IAsyncResult BeginShowSelector(int sizeInBytes, int directoryCount, AsyncCallback callback, object state)
        {
            return Complete(device, callback, state);
        }

        public static IAsyncResult BeginShowSelector(PlayerIndex player, int sizeInBytes, int directoryCount, AsyncCallback callback, object state)
        {
            return Complete(device, callback, state);
        }

        public static StorageDevice EndShowSelector(IAsyncResult result)
        {
            var r = result as CompletedResult;
            if (r == null) throw new ArgumentException("result");
            return (StorageDevice)r.Value;
        }

        public IAsyncResult BeginOpenContainer(string displayName, AsyncCallback callback, object state)
        {
            if (displayName == null) throw new ArgumentNullException("displayName");
            return Complete(new StorageContainer(this, displayName), callback, state);
        }

        public StorageContainer EndOpenContainer(IAsyncResult result)
        {
            var r = result as CompletedResult;
            if (r == null) throw new ArgumentException("result");
            return (StorageContainer)r.Value;
        }

        public void DeleteContainer(string titleName)
        {
            string prefix = StorageContainer.Prefix(titleName).ToLowerInvariant() + "/";
            var all = new List<string>();
            foreach (var name in SaveFilesProxy.Names()) if (name.ToLowerInvariant().StartsWith(prefix)) all.Add(name);
            foreach (var name in all) File.Delete(name);
        }
    }

    // The saved files' names, through Directory (SaveFiles is internal to the BCL).
    internal static class SaveFilesProxy
    {
        public static List<string> Names()
        {
            var result = new List<string>();
            Collect("Storage", result);
            return result;
        }

        private static void Collect(string dir, List<string> result)
        {
            foreach (var f in Directory.GetFiles(dir)) result.Add(f);
            foreach (var d in Directory.GetDirectories(dir)) Collect(d, result);
        }
    }

    public sealed class StorageContainer : IDisposable
    {
        private readonly string _root;

        internal StorageContainer(StorageDevice device, string displayName)
        {
            StorageDevice = device;
            DisplayName = displayName;
            _root = Prefix(displayName);
            Directory.CreateDirectory(_root);
        }

        internal static string Prefix(string displayName)
        {
            return "Storage/" + displayName.Replace('\\', '_').Replace('/', '_');
        }

        public event EventHandler<EventArgs> Disposing;

        public string DisplayName { get; private set; }
        public StorageDevice StorageDevice { get; private set; }
        public bool IsDisposed { get; private set; }

        private string Path(string file)
        {
            if (IsDisposed) throw new ObjectDisposedException("StorageContainer");
            if (file == null) throw new ArgumentNullException("file");
            return _root + "/" + file.Replace('\\', '/').TrimStart('/');
        }

        public void CreateDirectory(string directory) { Directory.CreateDirectory(Path(directory)); }
        public bool DirectoryExists(string directory) { return Directory.Exists(Path(directory)); }
        public void DeleteDirectory(string directory) { Directory.Delete(Path(directory), true); }

        public bool FileExists(string file) { return File.Exists(Path(file)); }
        public void DeleteFile(string file) { File.Delete(Path(file)); }

        public Stream CreateFile(string file) { return new FileStream(Path(file), FileMode.Create, FileAccess.ReadWrite); }
        public Stream OpenFile(string file, FileMode fileMode) { return new FileStream(Path(file), fileMode); }
        public Stream OpenFile(string file, FileMode fileMode, FileAccess fileAccess) { return new FileStream(Path(file), fileMode, fileAccess); }
        public Stream OpenFile(string file, FileMode fileMode, FileAccess fileAccess, FileShare fileShare) { return new FileStream(Path(file), fileMode, fileAccess); }

        // names relative to the container, as XNA gives them
        public string[] GetFileNames() { return GetFileNames("*"); }

        public string[] GetFileNames(string searchPattern)
        {
            string p = (searchPattern ?? "*").Replace('\\', '/');
            int slash = p.LastIndexOf('/');
            string dir = slash < 0 ? _root : _root + "/" + p.Substring(0, slash);
            string pattern = slash < 0 ? p : p.Substring(slash + 1);
            var files = Directory.GetFiles(dir, pattern);
            for (int i = 0; i < files.Length; i++) files[i] = files[i].Substring(_root.Length + 1);
            return files;
        }

        public string[] GetDirectoryNames() { return GetDirectoryNames("*"); }

        public string[] GetDirectoryNames(string searchPattern)
        {
            var dirs = Directory.GetDirectories(_root, searchPattern ?? "*");
            for (int i = 0; i < dirs.Length; i++) dirs[i] = dirs[i].Substring(_root.Length + 1);
            return dirs;
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            if (Disposing != null) Disposing(this, EventArgs.Empty);
            IsDisposed = true;
        }
    }
}
