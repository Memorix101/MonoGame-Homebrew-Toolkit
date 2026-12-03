// xnapipe: content pipeline of the MonoGame Homebrew Toolkit.
//
//   xnapipe --platform pc|dreamcast --content <dir with Content.mgcb> --out <package.xpk>
//           [--assets <file>] [--files <file>]
//
// --files: further files the game opens (File, TitleContainer), "path;name" per line (made by
// tools/gameproj --files-out): stored as raw assets under that name.
//
// --assets: the names the game loads (written by mgrtlink --assets); other built assets are
// left out. "*" in the file keeps all. Copied files (/copy) are always kept: the game opens
// them with TitleContainer, not ContentManager.
//
// Runs MonoGame's importers and processors (MonoGame.Framework.Content.Pipeline) for every
// asset of Content.mgcb with the parameters given there, hands the results to the baker of
// the platform and writes one package (docs/package-format.md). No XNB is written.
// Supported: textures (TextureImporter + TextureProcessor), fonts (FontDescriptionImporter +
// FontDescriptionProcessor), sound effects and songs (Wav/Mp3/Ogg/WmaImporter +
// SoundEffectProcessor / SongProcessor), models (FbxImporter/XImporter/OpenAssetImporter +
// ModelProcessor, Model.cs) and copied files.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content.Pipeline;
using Microsoft.Xna.Framework.Content.Pipeline.Graphics;
using Microsoft.Xna.Framework.Content.Pipeline.Processors;

namespace Mgrt.Pipeline
{
    internal sealed class BakedAsset
    {
        public string Name;
        public byte Type;   // 1 texture, 2 font, 3 sound, 4 song, 5 raw, 6 model
        public byte[] Data;
    }

    public static class Program
    {
        public static int Main(string[] args)
        {
            string platform = null, contentDir = null, output = null, assetsFile = null, filesFile = null, readersOut = null;
            int pageSize = 0, maxTexture = 0;
            bool textures16 = false;
            for (int i = 0; i + 1 < args.Length; i += 2)
            {
                switch (args[i])
                {
                    case "--platform": platform = args[i + 1]; break;
                    case "--content": contentDir = args[i + 1]; break;
                    case "--out": output = args[i + 1]; break;
                    case "--assets": assetsFile = args[i + 1]; break;
                    case "--files": filesFile = args[i + 1]; break;
                    case "--reference": Custom.LoadReference(args[i + 1]); break;
                    case "--readers-out": readersOut = args[i + 1]; break;
                    case "--page-size": pageSize = int.Parse(args[i + 1]); break;
                    case "--max-texture-size": maxTexture = int.Parse(args[i + 1]); break;
                    case "--textures16": textures16 = args[i + 1] == "1"; break;   // PSP, Xbox: 16-bit textures
                }
            }
            if (platform == null || contentDir == null || output == null)
            {
                Console.Error.WriteLine("usage: xnapipe --platform pc|dreamcast|psp|wii|xbox [--textures16 1] --content <dir with Content.mgcb> --out <package.xpk>");
                return 2;
            }

            var baker = Baker.For(platform);
            if (pageSize > 0) baker.PageSize = pageSize;
            if (maxTexture > 0 && baker is PcBaker pc) pc.MaxSize = maxTexture;
            if (baker is PspBaker psp) psp.Sixteen = textures16;
            if (baker is XboxBaker xbox) xbox.Sixteen = textures16;
            var logger = new Logger();
            var temp = Path.Combine(Path.GetTempPath(), "xnapipe-" + Environment.ProcessId);
            Directory.CreateDirectory(temp);
            var assets = new List<BakedAsset>();
            var skipped = new List<string>();
            int errors = 0;

            HashSet<string> wanted = null;
            if (assetsFile != null)
            {
                var lines = File.ReadAllLines(assetsFile).Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
                if (!lines.Any(l => l.StartsWith("*")))
                    wanted = new HashSet<string>(lines.Select(NormalizeName));
            }
            var unused = new List<string>();

            foreach (var item in Mgcb.Read(Path.Combine(contentDir, "Content.mgcb")))
            {
                var source = Path.Combine(contentDir, item.SourcePath);
                // XACT projects are kept: the game opens their files by path, not with Content.Load
                if (wanted != null && !item.Copy && item.Importer != "XactImporter" && !wanted.Contains(NormalizeName(item.AssetName)))
                {
                    unused.Add(item.AssetName);
                    continue;
                }
                try
                {
                    if (item.Copy)
                    {
                        assets.Add(new BakedAsset { Name = item.AssetName, Type = 5, Data = File.ReadAllBytes(source) });
                    }
                    else if (item.Importer == "XactImporter")
                    {
                        Xact.Bake(source, item, logger, temp, baker, assets, ApplyParameters);
                    }
                    else if (item.Importer == "TextureImporter" && item.Processor == "TextureProcessor" && IsCube(source, item, logger, temp, out var cube))
                    {
                        assets.Add(new BakedAsset { Name = item.AssetName, Type = 8, Data = cube });
                    }
                    else if (item.Importer == "TextureImporter" && item.Processor == "TextureProcessor")
                    {
                        var image = ProcessTexture(source, item, logger, temp);
                        assets.Add(new BakedAsset { Name = item.AssetName, Type = 1, Data = baker.BakeTexture(image, item.AssetName) });
                    }
                    else if (item.Importer == "FontDescriptionImporter" && item.Processor == "FontDescriptionProcessor")
                    {
                        assets.Add(new BakedAsset { Name = item.AssetName, Type = 2, Data = BakeFont(source, item, logger, temp, baker) });
                    }
                    else if (Custom.IsModelProcessor(item.Processor))
                    {
                        assets.Add(new BakedAsset { Name = item.AssetName, Type = 6, Data = ModelBaker.Bake(source, item, logger, temp, baker, assets, ApplyParameters) });
                    }
                    else if (Audio.IsAudioImporter(item.Importer) && item.Processor == "SoundEffectProcessor")
                    {
                        var audio = Audio.ProcessSound(item, source, logger, temp, ApplyParameters);
                        assets.Add(new BakedAsset { Name = item.AssetName, Type = 3, Data = baker.BakeSound(audio, item.AssetName) });
                    }
                    else if (Audio.IsAudioImporter(item.Importer) && item.Processor == "SongProcessor")
                    {
                        var audio = Audio.ProcessSong(item, source, logger, temp, ApplyParameters, baker.SongNeedsPcm, baker.SongNeedsVorbis);
                        assets.Add(new BakedAsset { Name = item.AssetName, Type = 4, Data = baker.BakeSong(audio, item.AssetName) });
                    }
                    else if (Custom.FindProcessor(item.Processor) != null && Custom.FindImporter(item.Importer) != null)
                    {
                        // a game's own importer/processor, or a MonoGame one without a baker here: as XNB
                        assets.Add(new BakedAsset { Name = item.AssetName, Type = 7, Data = Custom.Bake(source, item, logger, temp, contentDir, ApplyParameters, baker, assets) });
                    }
                    else
                    {
                        skipped.Add($"{item.SourcePath} ({item.Importer} + {item.Processor})");
                    }
                }
                catch (Exception ex)
                {
                    errors++;
                    Console.Error.WriteLine($"xnapipe: error: {item.SourcePath}: {ex.Message}");
                }
            }

            if (filesFile != null)
            {
                foreach (var line in File.ReadAllLines(filesFile))
                {
                    var semicolon = line.IndexOf(';');
                    if (semicolon <= 0) continue;
                    var path = line.Substring(0, semicolon);
                    var name = line.Substring(semicolon + 1).Replace('\\', '/');
                    if (assets.Any(a => NormalizeName(a.Name) == NormalizeName(name))) continue;
                    assets.Add(new BakedAsset { Name = name, Type = 5, Data = File.ReadAllBytes(path) });
                }
            }

            try { Directory.Delete(temp, true); } catch (IOException) { }
            if (errors > 0) return 1;

            var bytes = WritePackage(baker, assets);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            File.WriteAllBytes(output, bytes);
            if (readersOut != null)
            {
                // the readers the package's XNBs need, for mgrtlink --readers (rewritten only when
                // they change: the C of the game depends on it, the same for every platform)
                var text = string.Concat(Custom.ReaderNames.Select(n => n + "\n"));
                if (!File.Exists(readersOut) || File.ReadAllText(readersOut) != text) File.WriteAllText(readersOut, text);
            }
            Console.WriteLine($"xnapipe: {output}: {assets.Count} assets for {baker.Name}, {bytes.Length / 1024} KB");
            foreach (var s in skipped) Console.WriteLine("xnapipe: not supported yet, left out: " + s);
            if (unused.Count > 0) Console.WriteLine("xnapipe: not loaded by the game, left out: " + string.Join(", ", unused));
            return 0;
        }

        // As the runtime compares asset names: case-insensitive, '\' as '/', no "./".
        private static string NormalizeName(string name)
        {
            name = name.Replace('\\', '/').ToLowerInvariant();
            while (name.StartsWith("./")) name = name.Substring(2);
            return name;
        }

        // A texture a model material names (parameters from MaterialProcessor).
        internal static Image ProcessTextureFile(string source, OpaqueDataDictionary parameters, ContentBuildLogger logger, string temp)
        {
            var content = new TextureImporter().Import(source, new ImporterContext(logger, temp));
            var processor = new TextureProcessor();
            foreach (var p in parameters)
            {
                var property = typeof(TextureProcessor).GetProperty(p.Key);
                if (property == null || !property.CanWrite || p.Value == null) continue;
                var value = p.Value;
                if (!property.PropertyType.IsInstanceOfType(value))
                    value = TypeDescriptor.GetConverter(property.PropertyType).ConvertFrom(null, System.Globalization.CultureInfo.InvariantCulture, value.ToString());
                property.SetValue(processor, value);
            }
            // DXT would be decoded again: keep the colours
            processor.TextureFormat = TextureProcessorOutputFormat.Color;
            var result = (TextureContent)processor.Process(content, new ProcessorContext(logger, temp, source, new OpaqueDataDictionary()));
            result.ConvertBitmapType(typeof(PixelBitmapContent<Color>));
            var bitmap = (PixelBitmapContent<Color>)result.Faces[0][0];
            return new Image { Width = bitmap.Width, Height = bitmap.Height, Rgba = bitmap.GetPixelData(), Premultiplied = processor.PremultiplyAlpha };
        }

        // A cube map (a DDS with six faces): asset type 8, u32 size, then the six faces as RGBA8,
        // top row first, in XNA's face order. The core keeps cubes as RGBA (runtime/core/mgrt_cube.c).
        private static bool IsCube(string source, MgcbItem item, ContentBuildLogger logger, string temp, out byte[] data)
        {
            data = null;
            if (!source.EndsWith(".dds", StringComparison.OrdinalIgnoreCase)) return false;
            var content = new TextureImporter().Import(source, new ImporterContext(logger, temp));
            if (!(content is TextureCubeContent)) return false;
            var processor = new TextureProcessor();
            ApplyParameters(processor, item.Parameters);
            var result = (TextureContent)processor.Process(content, new ProcessorContext(logger, temp, source, new OpaqueDataDictionary()));
            result.ConvertBitmapType(typeof(PixelBitmapContent<Color>));
            int size = result.Faces[0][0].Width;
            var bytes = new List<byte>(BitConverter.GetBytes((uint)size));
            for (int f = 0; f < 6; f++)
                bytes.AddRange(((PixelBitmapContent<Color>)result.Faces[f][0]).GetPixelData());
            data = bytes.ToArray();
            return true;
        }

        private static Image ProcessTexture(string source, MgcbItem item, ContentBuildLogger logger, string temp)
        {
            var content = new TextureImporter().Import(source, new ImporterContext(logger, temp));
            var processor = new TextureProcessor();
            ApplyParameters(processor, item.Parameters);
            var parameters = new OpaqueDataDictionary();
            var result = (TextureContent)processor.Process(content, new ProcessorContext(logger, temp, source, parameters));
            result.ConvertBitmapType(typeof(PixelBitmapContent<Color>));
            var bitmap = (PixelBitmapContent<Color>)result.Faces[0][0];
            return new Image
            {
                Width = bitmap.Width,
                Height = bitmap.Height,
                Rgba = bitmap.GetPixelData(),
                Premultiplied = processor.PremultiplyAlpha,
            };
        }

        // A SpriteFont (docs/package-format.md, type 2): glyph table, then the atlas as a texture.
        private static byte[] BakeFont(string source, MgcbItem item, ContentBuildLogger logger, string temp, Baker baker)
        {
            var description = new FontDescriptionImporter().Import(source, new ImporterContext(logger, temp));
            FindFontFile(description, source, temp);
            var processor = new FontDescriptionProcessor();
            ApplyParameters(processor, item.Parameters);
            // The processor's TextureFormat is kept: with "Compressed" MonoGame stores the atlas as
            // DXT, and decoding it back to colours here gives the same pixels (artifacts included)
            // the game shows under MonoGame. The baker then picks the platform's format.
            var font = processor.Process(description, new ProcessorContext(logger, temp, source, new OpaqueDataDictionary()));

            var face = font.Texture.Faces[0][0];
            byte[] rgba;
            if (face is Dxt3BitmapContent)
            {
                rgba = Dxt.DecodeDxt3(face.GetPixelData(), face.Width, face.Height);
            }
            else
            {
                font.Texture.ConvertBitmapType(typeof(PixelBitmapContent<Color>));
                face = font.Texture.Faces[0][0];
                rgba = face.GetPixelData();
            }
            var atlas = baker.BakeTexture(new Image
            {
                Width = face.Width,
                Height = face.Height,
                Rgba = rgba,
                Premultiplied = processor.PremultiplyAlpha,
            }, item.AssetName + " (atlas)");

            var count = font.CharacterMap.Count;
            var order = Enumerable.Range(0, count).OrderBy(i => font.CharacterMap[i]).ToArray();
            var w = new Writer(baker.BigEndian);
            const int headerSize = 24, glyphSize = 48;
            var textureOffset = headerSize + count * glyphSize;
            w.U32((uint)font.VerticalLineSpacing);
            w.F32(font.HorizontalSpacing);
            w.U32(font.DefaultCharacter.HasValue ? font.DefaultCharacter.Value : 0xFFFFFFFFu);
            w.U32((uint)count);
            w.U32((uint)textureOffset);
            w.U32((uint)atlas.Length);
            foreach (var i in order)
            {
                var b = font.Glyphs[i];
                var c = font.Cropping[i];
                var k = font.Kerning[i];
                w.U32(font.CharacterMap[i]);
                w.U32((uint)b.X); w.U32((uint)b.Y); w.U32((uint)b.Width); w.U32((uint)b.Height);
                w.U32((uint)c.X); w.U32((uint)c.Y); w.U32((uint)c.Width); w.U32((uint)c.Height);
                w.F32(k.X); w.F32(k.Y); w.F32(k.Z);
            }
            w.Bytes(atlas);
            return w.ToArray();
        }

        // MonoGame looks for "<FontName>.ttf" next to the .spritefont with the case of the file
        // system; games made on Windows ship "70sPixel.TTF". Like Windows, match without regard
        // to case: a copy with the expected name goes to the temp directory.
        private static void FindFontFile(FontDescription description, string source, string temp)
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(source));
            var name = description.FontName;
            if (string.IsNullOrEmpty(name) || Path.IsPathRooted(name)) return;
            foreach (var ext in new[] { ".ttf", ".otf", ".ttc" })
                if (File.Exists(Path.Combine(dir, name + ext))) return;
            var match = Directory.GetFiles(dir).FirstOrDefault(f =>
                string.Equals(Path.GetFileNameWithoutExtension(f), name, StringComparison.OrdinalIgnoreCase) &&
                new[] { ".ttf", ".otf", ".ttc" }.Contains(Path.GetExtension(f).ToLowerInvariant()));
            if (match == null) return;
            var copy = Path.Combine(temp, "fonts", name + Path.GetExtension(match).ToLowerInvariant());
            Directory.CreateDirectory(Path.GetDirectoryName(copy));
            File.Copy(match, copy, true);
            description.FontName = Path.Combine(Path.GetDirectoryName(copy), name);
        }

        // Sets processor properties from "/processorParam:Name=Value" with their type
        // converters, as MGCB does.
        private static void ApplyParameters(object processor, Dictionary<string, string> parameters)
        {
            foreach (var p in parameters)
            {
                var prop = processor.GetType().GetProperty(p.Key);
                if (prop == null || !prop.CanWrite)
                {
                    Console.WriteLine($"xnapipe: warning: {processor.GetType().Name} has no parameter {p.Key}");
                    continue;
                }
                object value;
                if (prop.PropertyType == typeof(Color))
                {
                    var c = p.Value.Split(',').Select(s => int.Parse(s.Trim())).ToArray();
                    value = new Color(c[0], c[1], c[2], c.Length > 3 ? c[3] : 255);
                }
                else
                {
                    value = TypeDescriptor.GetConverter(prop.PropertyType).ConvertFromInvariantString(p.Value);
                }
                prop.SetValue(processor, value);
            }
        }

        private static byte[] WritePackage(Baker baker, List<BakedAsset> assets)
        {
            var w = new Writer(baker.BigEndian);
            // header (patched below)
            w.Bytes(Encoding.ASCII.GetBytes("XPKG"));
            w.U8(baker.PlatformId);
            w.U8((byte)(baker.BigEndian ? 1 : 0));
            w.U16(1);
            w.U32(0);           // file size
            w.U32(0); w.U32(0); // assets
            w.U32(0); w.U32(0); // strings
            w.U32(0);           // reserved

            // strings
            var strings = new MemoryStream();
            strings.WriteByte(0);
            var nameOffsets = new List<uint>();
            foreach (var a in assets)
            {
                nameOffsets.Add((uint)strings.Position);
                var b = Encoding.UTF8.GetBytes(a.Name);
                strings.Write(b, 0, b.Length);
                strings.WriteByte(0);
            }

            // asset table
            w.Align4();
            var tableOffset = w.Position;
            foreach (var a in assets) { w.U32(0); w.U32(0); w.U32(0); w.U32(0); }

            w.Align4();
            var stringsOffset = w.Position;
            w.Bytes(strings.ToArray());

            for (int i = 0; i < assets.Count; i++)
            {
                w.Align4();
                var at = tableOffset + i * 16;
                w.PatchU32(at, nameOffsets[i]);
                w.PatchU32(at + 4, assets[i].Type);   // type in the first byte (little-endian) ...
                w.PatchU32(at + 8, (uint)w.Position);
                w.PatchU32(at + 12, (uint)assets[i].Data.Length);
                w.Bytes(assets[i].Data);
            }
            w.Align4();

            w.PatchU32(8, (uint)w.Position);
            w.PatchU32(12, (uint)tableOffset);
            w.PatchU32(16, (uint)assets.Count);
            w.PatchU32(20, (uint)stringsOffset);
            w.PatchU32(24, (uint)strings.Length);
            var bytes = w.ToArray();
            // ... u8 type followed by 3 pad bytes: write the byte directly, independent of byte order.
            for (int i = 0; i < assets.Count; i++)
            {
                var at = (int)tableOffset + i * 16 + 4;
                bytes[at] = assets[i].Type; bytes[at + 1] = 0; bytes[at + 2] = 0; bytes[at + 3] = 0;
            }
            return bytes;
        }
    }
}
