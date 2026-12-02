// Data collected by the scanners.

using System.Collections.Generic;

namespace Mgrt.Scanner
{
    internal enum ApiArea { Xna, Bcl, ThirdParty }

    // One use of an external API member or type, identified by its documentation comment ID
    // (the same IDs as in C# XML docs, e.g. "M:Microsoft.Xna.Framework.Vector2.op_Addition(...)").
    internal sealed class ApiUse
    {
        public string Id;
        public ApiArea Area;
        public string Location;   // "file:line" or "assembly!Type::Method"
    }

    // A language or runtime feature the translator or runtime does not support.
    internal sealed class FeatureUse
    {
        public string Feature;
        public bool Blocking;     // true: blocks the game; false: needs translator work
        public string Location;
    }

    internal sealed class ScanResult
    {
        public string Name;
        public List<ApiUse> Apis = new List<ApiUse>();
        public List<FeatureUse> Features = new List<FeatureUse>();
        public List<string> CompileErrors = new List<string>();
        public List<string> Sources = new List<string>();
        public int SourceLines;
        public List<string> Notes = new List<string>();
    }
}

namespace Mgrt.Scanner
{
    internal static class FeatureRules
    {
        // Real concurrency blocks a game; Interlocked, Monitor (lock), Thread.CurrentThread /
        // ManagedThreadId (emitted by old compilers into iterators) and Thread.Sleep are
        // ordinary APIs that a single-threaded runtime can provide.
        public static bool IsThreading(string ns, string id)
        {
            if (ns == "System.Threading.Tasks" || ns.StartsWith("System.Threading.Tasks.")) return true;
            if (ns != "System.Threading") return false;
            return id.StartsWith("M:System.Threading.Thread.#ctor") || id.StartsWith("M:System.Threading.Thread.Start") ||
                   id.StartsWith("M:System.Threading.ThreadPool.") || id.StartsWith("M:System.Threading.Timer.#ctor") ||
                   id.StartsWith("T:System.Threading.Tasks.Parallel");
        }
    }
}
