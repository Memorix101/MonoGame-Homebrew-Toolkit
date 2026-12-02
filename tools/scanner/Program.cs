// mgrtscan: API scanner of the MonoGame Homebrew Toolkit.
//
//   mgrtscan scan --targets targets.json --manifest <dir> --out <dir> [--root <repo root>]
//       Scans every game listed in targets.json and writes <name>.md, summary.md and scan.json.
//       Options: --manifest-assembly <dll> (repeatable): public API of an implementation assembly
//                --manifest-headers <dir>: functions declared in the IL2C runtime headers
//   mgrtscan manifest-from <assembly.dll> / manifest-from-headers <include dir>
//       Print what these options add to the manifest.
//
// targets.json: a list of
//   { "name": "...", "project": "x.csproj" | "sources": ["dir", ...],
//     "refs": ["lib.dll", ...],   // compiled against (MonoGame, Farseer, ...)
//     "il": ["lib.dll", ...] }     // translated with the game: scanned on the IL level
// Paths are relative to the repository root.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;
using Mono.Cecil;

namespace Mgrt.Scanner
{
    public static class Program
    {
        private sealed class Target
        {
            public string name { get; set; }
            public string project { get; set; }
            public List<string> sources { get; set; } = new List<string>();
            public List<string> refs { get; set; } = new List<string>();
            public List<string> il { get; set; } = new List<string>();
        }

        public static int Main(string[] args)
        {
            if (args.Length >= 2 && args[0] == "manifest-from")
            {
                foreach (var id in ManifestSources.FromAssembly(args[1])) Console.WriteLine(id);
                return 0;
            }
            if (args.Length >= 2 && args[0] == "manifest-from-headers")
            {
                foreach (var id in ManifestSources.FromIl2cHeaders(args[1])) Console.WriteLine(id);
                return 0;
            }
            if (args.Length >= 1 && args[0] == "scan")
                return Scan(args.Skip(1).ToArray());

            Console.Error.WriteLine("usage: mgrtscan scan --targets targets.json --manifest <dir> --out <dir> [--root <dir>]");
            Console.Error.WriteLine("       mgrtscan manifest-from <assembly.dll>");
            Console.Error.WriteLine("       mgrtscan manifest-from-headers <il2c include dir>");
            return 2;
        }

        private static int Scan(string[] args)
        {
            string targetsPath = null, manifestDir = null, outDir = null, root = Directory.GetCurrentDirectory();
            var manifestAssemblies = new List<string>();
            var manifestHeaders = new List<string>();
            for (int i = 0; i + 1 < args.Length; i += 2)
            {
                switch (args[i])
                {
                    case "--targets": targetsPath = args[i + 1]; break;
                    case "--manifest": manifestDir = args[i + 1]; break;
                    case "--out": outDir = args[i + 1]; break;
                    case "--root": root = args[i + 1]; break;
                    case "--manifest-assembly": manifestAssemblies.Add(args[i + 1]); break;
                    case "--manifest-headers": manifestHeaders.Add(args[i + 1]); break;
                }
            }
            if (targetsPath == null || manifestDir == null || outDir == null)
            {
                Console.Error.WriteLine("mgrtscan scan: --targets, --manifest and --out are required");
                return 2;
            }

            var manifest = new Manifest();
            foreach (var f in Directory.GetFiles(manifestDir, "*.txt").OrderBy(f => f)) manifest.Load(f);
            foreach (var a in manifestAssemblies) foreach (var id in ManifestSources.FromAssembly(a)) manifest.Add(id);
            foreach (var h in manifestHeaders) foreach (var id in ManifestSources.FromIl2cHeaders(h)) manifest.Add(id);

            var targets = JsonSerializer.Deserialize<List<Target>>(File.ReadAllText(targetsPath));
            var bclRefs = DotnetReferenceAssemblies();
            Directory.CreateDirectory(outDir);
            var results = new List<ScanResult>();

            foreach (var t in targets)
            {
                var r = new ScanResult { Name = t.name };
                var refs = t.refs.Select(p => Path.GetFullPath(Path.Combine(root, p))).ToList();
                var missingRefs = refs.Where(p => !File.Exists(p)).ToList();
                if (missingRefs.Count > 0)
                {
                    Console.Error.WriteLine($"mgrtscan: {t.name}: reference not found: {string.Join(", ", missingRefs)} (run games/fetch.sh?)");
                    return 1;
                }

                string baseDir;
                List<string> files;
                if (t.project != null)
                {
                    var proj = Path.GetFullPath(Path.Combine(root, t.project));
                    baseDir = Path.GetDirectoryName(proj);
                    files = ProjectSources(proj);
                }
                else
                {
                    baseDir = Path.GetFullPath(Path.Combine(root, t.sources[0]));
                    files = t.sources.SelectMany(d => Directory.GetFiles(Path.Combine(root, d), "*.cs", SearchOption.AllDirectories))
                                     .Select(Path.GetFullPath).OrderBy(f => f).ToList();
                }

                new SourceScanner(r, files, bclRefs.Concat(refs), baseDir).Run();

                if (t.il.Count > 0)
                {
                    var il = t.il.Select(p => Path.GetFullPath(Path.Combine(root, p))).ToList();
                    var names = il.Select(p => AssemblyDefinition.ReadAssembly(p).Name.Name).ToList();
                    var dirs = refs.Concat(il).Select(Path.GetDirectoryName).Distinct().ToList();
                    dirs.Add(Path.GetDirectoryName(bclRefs.First()));
                    // Roots: the members of the libraries that the game's own sources use.
                    var roots = r.Apis.Where(a => a.Area == ApiArea.ThirdParty).Select(a => a.Id).Distinct().ToList();
                    var scanner = new IlScanner(r, names, dirs);
                    scanner.ScanReachable(il, roots, out var reachable, out var total);
                    r.Notes.Add($"Libraries scanned on the IL level ({string.Join(", ", names)}): {reachable} of {total} methods reachable from the game.");
                }

                results.Add(r);
                Report.WriteGame(r, manifest, Path.Combine(outDir, t.name + ".md"));
                Console.WriteLine($"mgrtscan: {t.name}: {Report.Verdict(r, manifest)} " +
                                  $"({r.Apis.Select(a => a.Id).Distinct().Count()} external APIs, {r.CompileErrors.Count} compile errors)");
            }

            Report.WriteSummary(results, manifest, Path.Combine(outDir, "summary.md"));
            Report.WriteJson(results, Path.Combine(outDir, "scan.json"));
            Console.WriteLine($"mgrtscan: reports in {outDir}");
            return 0;
        }

        // <Compile Include> items of an old-style project; all .cs files below an SDK-style one.
        private static List<string> ProjectSources(string projectPath)
        {
            var dir = Path.GetDirectoryName(projectPath);
            var doc = XDocument.Load(projectPath);
            var items = doc.Descendants().Where(e => e.Name.LocalName == "Compile")
                .Select(e => (string)e.Attribute("Include")).Where(i => i != null)
                .Select(i => Path.GetFullPath(Path.Combine(dir, i.Replace('\\', '/'))))
                .ToList();
            if (items.Count > 0) return items;
            return Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains("/obj/") && !f.Contains("/bin/")).OrderBy(f => f).ToList();
        }

        // The .NET 8 reference assemblies (Microsoft.NETCore.App.Ref), including the mscorlib /
        // netstandard facades so libraries built for .NET Framework resolve.
        private static List<string> DotnetReferenceAssemblies()
        {
            var runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location);   // shared/Microsoft.NETCore.App/8.0.x
            var dotnetRoot = Path.GetFullPath(Path.Combine(runtimeDir, "..", "..", ".."));
            var packs = Path.Combine(dotnetRoot, "packs", "Microsoft.NETCore.App.Ref");
            var refDir = Directory.Exists(packs)
                ? Directory.GetDirectories(packs).Where(d => Path.GetFileName(d).StartsWith("8."))
                    .OrderBy(d => Version.Parse(Path.GetFileName(d).Split('-')[0])).Select(d => Path.Combine(d, "ref", "net8.0"))
                    .LastOrDefault(Directory.Exists)
                : null;
            if (refDir == null) refDir = runtimeDir;   // fall back to the implementation assemblies
            return Directory.GetFiles(refDir, "*.dll").OrderBy(f => f).ToList();
        }

    }
}
