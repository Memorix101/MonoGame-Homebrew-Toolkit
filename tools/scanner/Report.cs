// Markdown and JSON reports: one per game and an aggregated summary over all games.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Mgrt.Scanner
{
    internal static class Report
    {
        private const int MaxLocations = 3;

        public static string Verdict(ScanResult r, Manifest manifest)
        {
            var blocked = r.Features.Where(f => f.Blocking).Select(f => f.Feature).Distinct().OrderBy(f => f).ToList();
            if (blocked.Count > 0) return "blocked (" + string.Join(", ", blocked) + ")";
            var missing = Missing(r, manifest).Count();
            return missing == 0 ? "runs" : $"runs after {missing} missing APIs";
        }

        private static IEnumerable<IGrouping<string, ApiUse>> Missing(ScanResult r, Manifest manifest, ApiArea? area = null) =>
            r.Apis.Where(a => a.Area != ApiArea.ThirdParty && (area == null || a.Area == area) && !manifest.Supports(a.Id))
                  .GroupBy(a => a.Id).OrderBy(g => g.Key);

        public static void WriteGame(ScanResult r, Manifest manifest, string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"# API scan: {r.Name}");
            sb.AppendLine();
            sb.AppendLine($"Verdict: **{Verdict(r, manifest)}**");
            sb.AppendLine();
            sb.AppendLine($"Sources: {r.Sources.Count} files, {r.SourceLines} lines. " +
                          $"Distinct external APIs: {r.Apis.Select(a => a.Id).Distinct().Count()} " +
                          $"(XNA {Distinct(r, ApiArea.Xna)}, BCL {Distinct(r, ApiArea.Bcl)}, third party {Distinct(r, ApiArea.ThirdParty)}).");
            sb.AppendLine();
            foreach (var n in r.Notes) { sb.AppendLine(n); sb.AppendLine(); }

            if (r.CompileErrors.Count > 0)
            {
                sb.AppendLine($"## Compile errors ({r.CompileErrors.Count})");
                sb.AppendLine();
                sb.AppendLine("Symbols at these places could not be resolved and are missing from the scan.");
                sb.AppendLine();
                foreach (var e in r.CompileErrors.Take(15)) sb.AppendLine("- `" + e + "`");
                if (r.CompileErrors.Count > 15) sb.AppendLine($"- ... {r.CompileErrors.Count - 15} more");
                sb.AppendLine();
            }

            WriteFeatures(sb, r, true, "Blocked features");
            WriteFeatures(sb, r, false, "Translator work (not blocking)");
            WriteMissing(sb, r, manifest, ApiArea.Xna, "Missing XNA APIs");
            WriteMissing(sb, r, manifest, ApiArea.Bcl, "Missing BCL APIs");

            var supported = r.Apis.Where(a => a.Area != ApiArea.ThirdParty && manifest.Supports(a.Id)).Select(a => a.Id).Distinct().OrderBy(x => x).ToList();
            sb.AppendLine($"## Supported APIs ({supported.Count})");
            sb.AppendLine();
            foreach (var id in supported) sb.AppendLine("- `" + id + "`");
            sb.AppendLine();

            File.WriteAllText(path, sb.ToString());
        }

        private static int Distinct(ScanResult r, ApiArea area) => r.Apis.Where(a => a.Area == area).Select(a => a.Id).Distinct().Count();

        private static void WriteFeatures(StringBuilder sb, ScanResult r, bool blocking, string title)
        {
            var groups = r.Features.Where(f => f.Blocking == blocking).GroupBy(f => f.Feature).OrderBy(g => g.Key).ToList();
            if (groups.Count == 0) return;
            sb.AppendLine($"## {title}");
            sb.AppendLine();
            sb.AppendLine("| Feature | Uses | Where |");
            sb.AppendLine("|---|---|---|");
            foreach (var g in groups)
                sb.AppendLine($"| {g.Key} | {g.Count()} | {Locations(g.Select(f => f.Location))} |");
            sb.AppendLine();
        }

        private static void WriteMissing(StringBuilder sb, ScanResult r, Manifest manifest, ApiArea area, string title)
        {
            var groups = Missing(r, manifest, area).ToList();
            sb.AppendLine($"## {title} ({groups.Count})");
            sb.AppendLine();
            if (groups.Count == 0) { sb.AppendLine("None."); sb.AppendLine(); return; }
            sb.AppendLine("| API | Uses | Where |");
            sb.AppendLine("|---|---|---|");
            foreach (var g in groups)
                sb.AppendLine($"| `{g.Key}` | {g.Count()} | {Locations(g.Select(a => a.Location))} |");
            sb.AppendLine();
        }

        private static string Locations(IEnumerable<string> locs)
        {
            var list = locs.Distinct().ToList();
            var s = string.Join(", ", list.Take(MaxLocations).Select(l => "`" + l.Replace("|", "\\|") + "`"));
            return list.Count > MaxLocations ? s + $", +{list.Count - MaxLocations}" : s;
        }

        public static void WriteSummary(List<ScanResult> results, Manifest manifest, string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# API scan summary");
            sb.AppendLine();
            sb.AppendLine($"Manifest: {manifest.Count} entries.");
            sb.AppendLine();
            sb.AppendLine("| Game | Lines | Verdict | Missing XNA | Missing BCL | Compile errors |");
            sb.AppendLine("|---|---|---|---|---|---|");
            foreach (var r in results)
                sb.AppendLine($"| [{r.Name}]({r.Name}.md) | {r.SourceLines} | {Verdict(r, manifest)} | " +
                              $"{Missing(r, manifest, ApiArea.Xna).Count()} | {Missing(r, manifest, ApiArea.Bcl).Count()} | {r.CompileErrors.Count} |");
            sb.AppendLine();

            // What to implement next: missing APIs ordered by how many games need them.
            var all = results
                .SelectMany(r => r.Apis.Where(a => a.Area != ApiArea.ThirdParty && !manifest.Supports(a.Id)).Select(a => (r.Name, a)))
                .GroupBy(x => x.a.Id)
                .Select(g => new
                {
                    Id = g.Key,
                    Area = g.First().a.Area,
                    Games = g.Select(x => x.Name).Distinct().OrderBy(n => n).ToList(),
                    Uses = g.Count(),
                })
                .OrderByDescending(x => x.Games.Count).ThenBy(x => x.Area).ThenByDescending(x => x.Uses).ThenBy(x => x.Id)
                .ToList();

            foreach (var area in new[] { ApiArea.Xna, ApiArea.Bcl })
            {
                var list = all.Where(x => x.Area == area).ToList();
                sb.AppendLine($"## Missing {(area == ApiArea.Xna ? "XNA" : "BCL")} APIs over all games ({list.Count})");
                sb.AppendLine();
                sb.AppendLine("| API | Games | Uses |");
                sb.AppendLine("|---|---|---|");
                foreach (var x in list)
                    sb.AppendLine($"| `{x.Id}` | {x.Games.Count} ({string.Join(", ", x.Games)}) | {x.Uses} |");
                sb.AppendLine();
            }

            var features = results.SelectMany(r => r.Features.Select(f => (r.Name, f)))
                .GroupBy(x => x.f.Feature)
                .Select(g => new { Feature = g.Key, Blocking = g.First().f.Blocking, Games = g.Select(x => x.Name).Distinct().ToList(), Uses = g.Count() })
                .OrderByDescending(x => x.Blocking).ThenByDescending(x => x.Games.Count).ToList();
            sb.AppendLine("## Features over all games");
            sb.AppendLine();
            sb.AppendLine("| Feature | Blocking | Games | Uses |");
            sb.AppendLine("|---|---|---|---|");
            foreach (var f in features)
                sb.AppendLine($"| {f.Feature} | {(f.Blocking ? "yes" : "no")} | {string.Join(", ", f.Games)} | {f.Uses} |");
            sb.AppendLine();

            File.WriteAllText(path, sb.ToString());
        }

        public static void WriteJson(List<ScanResult> results, string path)
        {
            var data = results.Select(r => new
            {
                r.Name,
                r.SourceLines,
                Apis = r.Apis.Select(a => new { a.Id, Area = a.Area.ToString(), a.Location }),
                Features = r.Features.Select(f => new { f.Feature, f.Blocking, f.Location }),
                r.CompileErrors,
            });
            File.WriteAllText(path, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
        }
    }
}
