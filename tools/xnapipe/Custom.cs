// A game's own content pipeline extensions (--reference, /reference: in Content.mgcb): their
// importers and processors, found by type name. What such a processor produces, and a
// model's Tag, is compiled by MonoGame's ContentCompiler into an XNB (uncompressed), which the
// runtime reads with ContentReader (framework/xna/Content/ContentReader.cs). The names of the
// readers the XNBs need are collected for mgrtlink (--readers-out), which makes them.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Microsoft.Xna.Framework.Content.Pipeline;
using Microsoft.Xna.Framework.Content.Pipeline.Processors;
using Microsoft.Xna.Framework.Content.Pipeline.Serialization.Compiler;

namespace Mgrt.Pipeline
{
    internal static class Custom
    {
        private static readonly List<Assembly> extensions = new List<Assembly>();
        public static readonly SortedSet<string> ReaderNames = new SortedSet<string>(StringComparer.Ordinal);

        public static void LoadReference(string path)
        {
            var full = Path.GetFullPath(path);
            if (extensions.Any(a => string.Equals(a.Location, full, StringComparison.Ordinal))) return;
            extensions.Add(Assembly.LoadFrom(full));
        }

        private static IEnumerable<Type> Candidates()
        {
            foreach (var asm in extensions)
            {
                Type[] types;
                try { types = asm.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
                foreach (var t in types) yield return t;
            }
            foreach (var t in typeof(ModelProcessor).Assembly.GetTypes()) yield return t;
        }

        public static Type FindProcessor(string name)
        {
            return Candidates().FirstOrDefault(t => t.Name == name && !t.IsAbstract && typeof(IContentProcessor).IsAssignableFrom(t));
        }

        public static Type FindImporter(string name)
        {
            return Candidates().FirstOrDefault(t => t.Name == name && !t.IsAbstract && typeof(IContentImporter).IsAssignableFrom(t));
        }

        public static bool IsModelProcessor(string name)
        {
            if (name == "ModelProcessor") return true;
            var type = FindProcessor(name);
            return type != null && typeof(ModelProcessor).IsAssignableFrom(type);
        }

        // An object as an XNB, and the reader names it lists.
        // rootDirectory: the output root; relocation: the directory of the asset being written
        // (external references are written relative to it, as MonoGame does).
        public static byte[] CompileXnb(object value, string rootDirectory, string relocation = null)
        {
            var compiler = new ContentCompiler();
            using (var stream = new MemoryStream())
            {
                compiler.Compile(stream, value, TargetPlatform.DesktopGL, Microsoft.Xna.Framework.Graphics.GraphicsProfile.HiDef,
                                 false, rootDirectory, relocation ?? rootDirectory);
                var xnb = stream.ToArray();
                CollectReaders(xnb);
                return xnb;
            }
        }

        private static void CollectReaders(byte[] xnb)
        {
            var r = new BinaryReader(new MemoryStream(xnb), Encoding.UTF8);
            r.ReadBytes(6);
            r.ReadInt32();
            int count = r.Read7BitEncodedInt();
            for (int i = 0; i < count; i++)
            {
                ReaderNames.Add(Normalize(r.ReadString()));
                r.ReadInt32();
            }
        }

        // as ContentTypeReaderManager.Normalize in the runtime: no assembly qualifiers
        public static string Normalize(string name)
        {
            var sb = new StringBuilder();
            bool skip = false;
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c == '[' || c == ']') { skip = false; sb.Append(c); continue; }
                if (c == ',' && !skip)
                {
                    if (i > 0 && name[i - 1] == ']' && i + 1 < name.Length && name[i + 1] == '[') { sb.Append(c); continue; }
                    skip = true;
                    continue;
                }
                if (!skip) sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        // Content of a game's own importer and processor: imported, processed, compiled.
        // Textures the processor builds (context.BuildAsset) are named as MonoGame names them: the
        // source file's name + "_0", "_1", ... in the directory of the asset that builds them.
        public static byte[] Bake(string source, MgcbItem item, ContentBuildLogger logger, string temp, string contentDir,
                                  Action<object, Dictionary<string, string>> applyParameters, Baker baker, List<BakedAsset> assets)
        {
            var root = Path.Combine(temp, "out");
            var assetDir = Path.GetDirectoryName(item.AssetName.Replace('\\', '/')) ?? "";
            var nested = new Dictionary<string, int>(StringComparer.Ordinal);
            var importerType = FindImporter(item.Importer) ?? throw new NotSupportedException("importer " + item.Importer);
            var processorType = FindProcessor(item.Processor) ?? throw new NotSupportedException("processor " + item.Processor);
            var importer = (IContentImporter)Activator.CreateInstance(importerType);
            var processor = (IContentProcessor)Activator.CreateInstance(processorType);
            applyParameters(processor, item.Parameters);
            var imported = importer.Import(source, new ImporterContext(logger, temp));
            var context = new ProcessorContext(logger, temp, source, new OpaqueDataDictionary())
            {
                OutputRoot = root,
                NestedTexture = (file, parameters) =>
                {
                    var stem = Path.GetFileNameWithoutExtension(file);
                    nested.TryGetValue(stem, out int n);
                    nested[stem] = n + 1;
                    var name = (assetDir.Length > 0 ? assetDir + "/" : "") + stem + "_" + n;
                    var image = Program.ProcessTextureFile(file, parameters, logger, temp);
                    assets.Add(new BakedAsset { Name = name, Type = 1, Data = baker.BakeTexture(image, name) });
                    return name;
                },
            };
            var processed = processor.Process(imported, context);
            return CompileXnb(processed, root, Path.Combine(root, assetDir));
        }
    }
}
