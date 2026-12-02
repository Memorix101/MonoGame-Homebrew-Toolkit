// Reads a MonoGame content project (Content.mgcb): for each asset its source file, importer,
// processor and processor parameters, or a plain copy.

using System;
using System.Collections.Generic;
using System.IO;

namespace Mgrt.Pipeline
{
    internal sealed class MgcbItem
    {
        public string SourcePath;   // relative to the content directory (or absolute), '/' separated
        public string Link;         // "source;link": the path in the output, else null
        public string Importer;
        public string Processor;
        public bool Copy;
        public readonly Dictionary<string, string> Parameters = new Dictionary<string, string>();

        // The name Content.Load uses: the path without extension (raw copies keep it).
        public string AssetName
        {
            get
            {
                var path = Link ?? SourcePath;
                if (Copy) return path;
                var ext = Path.GetExtension(path);
                return ext.Length > 0 ? path.Substring(0, path.Length - ext.Length) : path;
            }
        }
    }

    internal static class Mgcb
    {
        public static List<MgcbItem> Read(string path)
        {
            var items = new List<MgcbItem>();
            string importer = null, processor = null;
            var parameters = new Dictionary<string, string>();

            foreach (var raw in File.ReadAllLines(path))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                if (line.StartsWith("/reference:"))   // a pipeline extension, relative to the .mgcb
                {
                    var reference = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)), line.Substring(11).Replace('\\', '/'));
                    if (File.Exists(reference)) Custom.LoadReference(reference);
                }
                else if (line.StartsWith("/importer:")) importer = line.Substring(10);
                else if (line.StartsWith("/processor:")) { processor = line.Substring(11); parameters.Clear(); }
                else if (line.StartsWith("/processorParam:"))
                {
                    var kv = line.Substring(16);
                    var eq = kv.IndexOf('=');
                    if (eq > 0) parameters[kv.Substring(0, eq)] = kv.Substring(eq + 1);
                }
                else if (line.StartsWith("/build:") || line.StartsWith("/copy:"))
                {
                    var copy = line.StartsWith("/copy:");
                    var value = line.Substring(copy ? 6 : 7);
                    var semicolon = value.IndexOf(';');        // "source;link": the link is the output name
                    var source = (semicolon >= 0 ? value.Substring(0, semicolon) : value).Replace('\\', '/');
                    var link = semicolon >= 0 ? value.Substring(semicolon + 1).Replace('\\', '/') : null;
                    var item = new MgcbItem { SourcePath = source, Link = link, Importer = importer, Processor = processor, Copy = copy };
                    foreach (var p in parameters) item.Parameters[p.Key] = p.Value;
                    items.Add(item);
                }
            }
            return items;
        }
    }
}
