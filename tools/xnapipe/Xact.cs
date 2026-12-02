// XACT projects (.xap, XactImporter + XactProcessor in an XNA content project). MonoGame 3.8 has
// no XACT build, and the XNA samples ship only the project and its .wav files, so the project is
// read here:
//
//   <dir>/<name>.xgs   raw file: the project for the runtime (format below), opened by the game
//                      with new AudioEngine("Content/<dir>/<name>.xgs") as XNA's file
//   <dir>/<name>.xwb   raw file: "MGXWB1" + the wave bank's name (new WaveBank(engine, path))
//   <dir>/<name>.xsb   raw file: "MGXSB1" + the sound bank's name (new SoundBank(engine, path))
//   <dir>/<bank>.xwb#<i>  each wave as a sound asset (type 3, MonoGame's WavImporter +
//                      SoundEffectProcessor, then the platform's baker)
//
// The file names are those of the banks' "Windows File" entries, in the project's directory,
// where XNA's XactProcessor put them. The runtime (framework/xna/Audio/Xact.cs) reads the .xgs
// with BinaryReader: strings are 7-bit length + UTF-8; volumes in hundredths of a dB, pitches
// in cents, as XACT stores them.
//
//   "MGXACT1"
//   i32 categories: string name, i32 parent (-1), i32 volume
//   i32 variables:  string name, f32 initial, f32 min, f32 max, bool global
//   i32 rpcs:       string name, i32 curves: i32 property (0 volume, 1 pitch, other: ignored),
//                   string variable, i32 points: f32 x, f32 y
//   i32 wave banks: string name, i32 waves: string asset
//   i32 sound banks: string name,
//       i32 sounds: string name, i32 volume, i32 pitch, i32 category, i32 rpcs: i32 rpc,
//           i32 tracks: i32 volume, i32 events (Play Wave): i32 loop count (255: forever),
//               bool pitch variation, i32 min, i32 max, bool volume variation, i32 min, i32 max,
//               i32 variation type, i32 entries: i32 wave bank, i32 wave, i32 weight
//       i32 cues: string name, i32 variation type, i32 entries: i32 sound, i32 weight min, i32 weight max

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Xna.Framework.Content.Pipeline;

namespace Mgrt.Pipeline
{
    internal static class Xact
    {
        private sealed class Node
        {
            public string Kind;
            public readonly List<KeyValuePair<string, string>> Props = new List<KeyValuePair<string, string>>();
            public readonly List<Node> Children = new List<Node>();

            public string Get(string key, string fallback = null)
            {
                foreach (var p in Props) if (p.Key == key) return p.Value;
                return fallback;
            }

            public int Int(string key, int fallback = 0) => int.TryParse(Get(key), out var v) ? v : fallback;
            public float Float(string key, float fallback = 0) =>
                float.TryParse(Get(key), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;
            public IEnumerable<Node> All(string kind) => Children.Where(c => c.Kind == kind);
            public Node One(string kind) => Children.FirstOrDefault(c => c.Kind == kind);
        }

        private static Node Parse(string path)
        {
            var root = new Node { Kind = "" };
            var stack = new Stack<Node>();
            stack.Push(root);
            string pending = null;
            foreach (var raw in File.ReadAllLines(path))
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;
                if (line == "{")
                {
                    var node = new Node { Kind = pending ?? "" };
                    stack.Peek().Children.Add(node);
                    stack.Push(node);
                    pending = null;
                }
                else if (line == "}")
                {
                    if (stack.Count > 1) stack.Pop();
                }
                else if (line.EndsWith(";") && line.Contains(" = "))
                {
                    int eq = line.IndexOf(" = ", StringComparison.Ordinal);
                    stack.Peek().Props.Add(new KeyValuePair<string, string>(line.Substring(0, eq), line.Substring(eq + 3, line.Length - eq - 4)));
                }
                else if (line.EndsWith(";") && line.Contains("="))
                {
                    int eq = line.IndexOf('=');
                    stack.Peek().Props.Add(new KeyValuePair<string, string>(line.Substring(0, eq).Trim(), line.Substring(eq + 1, line.Length - eq - 2).Trim()));
                }
                else
                {
                    pending = line;
                }
            }
            return root;
        }

        private static string FileName(Node bank, string fallback)
        {
            var file = bank.Get("Windows File");
            if (string.IsNullOrEmpty(file)) return fallback;
            return Path.GetFileName(file.Replace('\\', '/'));
        }

        public static void Bake(string source, MgcbItem item, ContentBuildLogger logger, string temp, Baker baker,
                                List<BakedAsset> assets, Action<object, Dictionary<string, string>> applyParameters)
        {
            var project = Parse(source);
            var xapDir = Path.GetDirectoryName(Path.GetFullPath(source));
            var assetDir = Path.GetDirectoryName(item.AssetName.Replace('\\', '/')) ?? "";
            string Asset(string name) => assetDir.Length > 0 ? assetDir + "/" + name : name;

            var settings = project.One("Global Settings") ?? new Node { Kind = "Global Settings" };
            var categories = settings.All("Category").ToList();
            var variables = settings.All("Variable").ToList();
            var rpcs = settings.All("RPC").ToList();
            var waveBanks = project.All("Wave Bank").ToList();
            var soundBanks = project.All("Sound Bank").ToList();

            var ms = new MemoryStream();
            var w = new BinaryWriter(ms, Encoding.UTF8);
            w.Write(Encoding.ASCII.GetBytes("MGXACT1"));

            w.Write(categories.Count);
            foreach (var c in categories)
            {
                w.Write(c.Get("Name", ""));
                var parent = c.One("Category Entry")?.Get("Name");
                w.Write(parent != null ? categories.FindIndex(x => x.Get("Name") == parent) : -1);
                w.Write(c.Int("Volume"));
            }

            w.Write(variables.Count);
            foreach (var v in variables)
            {
                w.Write(v.Get("Name", ""));
                w.Write(v.Float("Initial Value"));
                w.Write(v.Float("Min", float.MinValue));
                w.Write(v.Float("Max", float.MaxValue));
                w.Write(v.Int("Global", 1) != 0);
            }

            w.Write(rpcs.Count);
            foreach (var r in rpcs)
            {
                w.Write(r.Get("Name", ""));
                var curves = r.All("RPC Curve").ToList();
                w.Write(curves.Count);
                foreach (var curve in curves)
                {
                    w.Write(curve.Int("Property"));
                    w.Write(curve.One("Variable Entry")?.Get("Name") ?? "");
                    var points = curve.All("RPC Point").ToList();
                    w.Write(points.Count);
                    foreach (var p in points) { w.Write(p.Float("X")); w.Write(p.Float("Y")); }
                }
            }

            // wave banks: each wave as a sound asset
            w.Write(waveBanks.Count);
            foreach (var bank in waveBanks)
            {
                var bankFile = FileName(bank, bank.Get("Name", "Wave Bank") + ".xwb");
                var waves = bank.All("Wave").ToList();
                w.Write(bank.Get("Name", ""));
                w.Write(waves.Count);
                for (int i = 0; i < waves.Count; i++)
                {
                    var wavePath = ResolveIgnoringCase(xapDir, waves[i].Get("File", "").Replace('\\', '/'));
                    var name = Asset(bankFile) + "#" + i;
                    var waveItem = new MgcbItem { SourcePath = wavePath, Importer = "WavImporter", Processor = "SoundEffectProcessor" };
                    var audio = Audio.ProcessSound(waveItem, wavePath, logger, temp, applyParameters);
                    assets.Add(new BakedAsset { Name = name, Type = 3, Data = baker.BakeSound(audio, name) });
                    w.Write(name);
                }
                assets.Add(new BakedAsset { Name = Asset(bankFile), Type = 5, Data = Marker("MGXWB1", bank.Get("Name", "")) });
            }

            w.Write(soundBanks.Count);
            foreach (var bank in soundBanks)
            {
                w.Write(bank.Get("Name", ""));
                var sounds = bank.All("Sound").ToList();
                w.Write(sounds.Count);
                foreach (var s in sounds)
                {
                    w.Write(s.Get("Name", ""));
                    w.Write(s.Int("Volume"));
                    w.Write(s.Int("Pitch"));
                    var category = s.One("Category Entry")?.Get("Name");
                    w.Write(category != null ? categories.FindIndex(x => x.Get("Name") == category) : -1);
                    var rpcEntries = s.All("RPC Entry").Select(e => rpcs.FindIndex(x => x.Get("Name") == e.Get("RPC Name"))).Where(i => i >= 0).ToList();
                    w.Write(rpcEntries.Count);
                    foreach (var r in rpcEntries) w.Write(r);
                    var tracks = s.All("Track").ToList();
                    w.Write(tracks.Count);
                    foreach (var t in tracks)
                    {
                        w.Write(t.Int("Volume"));
                        var events = t.All("Play Wave Event").ToList();
                        w.Write(events.Count);
                        foreach (var e in events)
                        {
                            w.Write(e.Int("Loop Count"));
                            var pitch = e.One("Pitch Variation");
                            w.Write(pitch != null);
                            w.Write(pitch?.Int("Min") ?? 0);
                            w.Write(pitch?.Int("Max") ?? 0);
                            var volume = e.One("Volume Variation");
                            w.Write(volume != null);
                            w.Write(volume?.Int("Min") ?? 0);
                            w.Write(volume?.Int("Max") ?? 0);
                            w.Write(e.One("Variation")?.Int("Variation Type") ?? 0);
                            var entries = e.All("Wave Entry").ToList();
                            w.Write(entries.Count);
                            foreach (var we in entries)
                            {
                                w.Write(waveBanks.FindIndex(b => b.Get("Name") == we.Get("Bank Name")));
                                w.Write(we.Int("Entry Index"));
                                w.Write(we.Int("Weight", 255));
                            }
                        }
                    }
                }
                var cues = bank.All("Cue").ToList();
                w.Write(cues.Count);
                foreach (var c in cues)
                {
                    w.Write(c.Get("Name", ""));
                    w.Write(c.One("Variation")?.Int("Variation Type") ?? 0);
                    var entries = c.All("Sound Entry").ToList();
                    w.Write(entries.Count);
                    foreach (var se in entries)
                    {
                        w.Write(se.Int("Index"));
                        w.Write(se.Int("Weight Min"));
                        w.Write(se.Int("Weight Max", 255));
                    }
                }
                assets.Add(new BakedAsset { Name = Asset(FileName(bank, bank.Get("Name", "Sound Bank") + ".xsb")), Type = 5, Data = Marker("MGXSB1", bank.Get("Name", "")) });
            }
            w.Flush();
            assets.Add(new BakedAsset { Name = Asset(FileName(settings, Path.GetFileNameWithoutExtension(source) + ".xgs")), Type = 5, Data = ms.ToArray() });
        }

        // XACT projects come from Windows: "waves\weapons\x.wav" may be "Waves/weapons/x.wav" here.
        private static string ResolveIgnoringCase(string dir, string relative)
        {
            var path = dir;
            foreach (var part in relative.Split('/'))
            {
                if (part.Length == 0 || part == ".") continue;
                if (part == "..") { path = Path.GetDirectoryName(path); continue; }
                var exact = Path.Combine(path, part);
                if (File.Exists(exact) || Directory.Exists(exact)) { path = exact; continue; }
                var match = Directory.Exists(path)
                    ? Directory.EnumerateFileSystemEntries(path).FirstOrDefault(e => string.Equals(Path.GetFileName(e), part, StringComparison.OrdinalIgnoreCase))
                    : null;
                path = match ?? exact;
            }
            return path;
        }

        private static byte[] Marker(string magic, string bankName)
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms, Encoding.UTF8);
            w.Write(Encoding.ASCII.GetBytes(magic));
            w.Write(bankName);
            w.Flush();
            return ms.ToArray();
        }
    }
}
