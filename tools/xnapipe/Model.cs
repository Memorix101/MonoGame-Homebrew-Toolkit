// Models (docs/package-format.md, type 6): MonoGame's importer (FbxImporter reads .fbx, .obj,
// .x, ... through Assimp) and ModelProcessor with the parameters of Content.mgcb, written as
// bones, vertex and index buffers and meshes with BasicEffect materials. Textures the
// materials name are built by MonoGame's MaterialProcessor through the processor context and
// stored as texture assets of their own ("<model>_0", ...), shared between models.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Xna.Framework.Content.Pipeline;
using Microsoft.Xna.Framework.Content.Pipeline.Graphics;
using Microsoft.Xna.Framework.Content.Pipeline.Processors;

namespace Mgrt.Pipeline
{
    internal static class ModelBaker
    {
        // textures built for materials: source file + processor parameters -> asset name
        private static readonly Dictionary<string, string> builtTextures = new Dictionary<string, string>(StringComparer.Ordinal);

        private static bool preloaded;

        // Assimp's libassimp.so needs libminizip.so.1 (Ubuntu: libminizip1t64). When the system
        // has none, `make minizip` puts one next to xnapipe.dll; loaded here first, it satisfies
        // libassimp's dependency.
        private static void PreloadMinizip()
        {
            if (preloaded || !OperatingSystem.IsLinux()) return;
            preloaded = true;
            if (System.Runtime.InteropServices.NativeLibrary.TryLoad("libminizip.so.1", out _)) return;
            var local = Path.Combine(AppContext.BaseDirectory, "libminizip.so.1");
            if (File.Exists(local)) System.Runtime.InteropServices.NativeLibrary.Load(local);
        }

        public static byte[] Bake(string source, MgcbItem item, ContentBuildLogger logger, string temp, Baker baker,
                                  List<BakedAsset> assets, Action<object, Dictionary<string, string>> applyParameters)
        {
            PreloadMinizip();
            var importer = CreateImporter(item.Importer);
            var node = (NodeContent)importer.Import(source, new ImporterContext(logger, temp));
            // ModelProcessor or a game's processor derived from it (SkinnedModelProcessor, ...)
            var processor = item.Processor == "ModelProcessor" ? new ModelProcessor()
                : (ModelProcessor)Activator.CreateInstance(Custom.FindProcessor(item.Processor));
            applyParameters(processor, item.Parameters);

            int nested = 0;
            var context = new ProcessorContext(logger, temp, source, new OpaqueDataDictionary())
            {
                NestedTexture = (file, parameters) =>
                {
                    var key = Path.GetFullPath(file) + "|" + string.Join(";", parameters.Select(p => p.Key + "=" + p.Value));
                    if (builtTextures.TryGetValue(key, out var existing)) return existing;
                    var name = item.AssetName + "_" + nested++;
                    var image = Program.ProcessTextureFile(file, parameters, logger, temp);
                    assets.Add(new BakedAsset { Name = name, Type = 1, Data = baker.BakeTexture(image, name) });
                    builtTextures[key] = name;
                    return name;
                },
            };
            var model = processor.Process(node, context);
            return Write(model, baker.BigEndian, context, Path.GetDirectoryName(Path.GetFullPath(source)));
        }

        private static IContentImporter CreateImporter(string name)
        {
            switch (name)
            {
                case "FbxImporter": return new FbxImporter();
                case "XImporter": return new XImporter();
                case "OpenAssetImporter": return new OpenAssetImporter();
                default: throw new NotSupportedException("model importer " + name);
            }
        }

        private static void Str(Writer w, string s)
        {
            var bytes = Encoding.UTF8.GetBytes(s ?? "");
            w.U32((uint)bytes.Length);
            w.Bytes(bytes);
            w.Align4();
        }

        private static void Mat(Writer w, Microsoft.Xna.Framework.Matrix m)
        {
            w.F32(m.M11); w.F32(m.M12); w.F32(m.M13); w.F32(m.M14);
            w.F32(m.M21); w.F32(m.M22); w.F32(m.M23); w.F32(m.M24);
            w.F32(m.M31); w.F32(m.M32); w.F32(m.M33); w.F32(m.M34);
            w.F32(m.M41); w.F32(m.M42); w.F32(m.M43); w.F32(m.M44);
        }

        private static void Vec(Writer w, Microsoft.Xna.Framework.Vector3 v) { w.F32(v.X); w.F32(v.Y); w.F32(v.Z); }

        private static byte[] Write(ModelContent model, bool bigEndian, ProcessorContext context, string rootDirectory)
        {
            var w = new Writer(bigEndian);
            w.U32(2);   // version

            w.U32((uint)model.Bones.Count);
            foreach (var bone in model.Bones)
            {
                Str(w, bone.Name);
                w.U32(bone.Parent != null ? (uint)bone.Parent.Index : 0xFFFFFFFFu);
                Mat(w, bone.Transform);
            }
            w.U32(model.Root != null ? (uint)model.Root.Index : 0u);

            var vertexBuffers = new List<VertexBufferContent>();
            var indexBuffers = new List<IndexCollection>();
            foreach (var mesh in model.Meshes)
                foreach (var part in mesh.MeshParts)
                {
                    if (!vertexBuffers.Contains(part.VertexBuffer)) vertexBuffers.Add(part.VertexBuffer);
                    if (!indexBuffers.Contains(part.IndexBuffer)) indexBuffers.Add(part.IndexBuffer);
                }

            w.U32((uint)vertexBuffers.Count);
            foreach (var vb in vertexBuffers)
            {
                var declaration = vb.VertexDeclaration;
                int stride = declaration.VertexStride ?? declaration.VertexElements.Sum(e => SizeOf(e.VertexElementFormat));
                var data = vb.VertexData;
                w.U32((uint)(data.Length / stride));
                w.U32((uint)stride);
                w.U32((uint)declaration.VertexElements.Count);
                foreach (var e in declaration.VertexElements)
                {
                    w.U32((uint)e.Offset);
                    w.U32((uint)e.VertexElementFormat);
                    w.U32((uint)e.VertexElementUsage);
                    w.U32((uint)e.UsageIndex);
                }
                w.Bytes(bigEndian ? Swapped(data, stride, declaration) : data);
                w.Align4();
            }

            w.U32((uint)indexBuffers.Count);
            foreach (var ib in indexBuffers)
            {
                bool wide = ib.Any(i => i > 0xFFFF);
                w.U32((uint)ib.Count);
                w.U32(wide ? 1u : 0u);
                foreach (var i in ib)
                {
                    if (wide) w.U32((uint)i);
                    else w.U16(i);
                }
                w.Align4();
            }

            w.U32((uint)model.Meshes.Count);
            foreach (var mesh in model.Meshes)
            {
                Str(w, mesh.Name);
                w.U32(mesh.ParentBone != null ? (uint)mesh.ParentBone.Index : 0xFFFFFFFFu);
                Vec(w, mesh.BoundingSphere.Center);
                w.F32(mesh.BoundingSphere.Radius);
                w.U32((uint)mesh.MeshParts.Count);
                foreach (var part in mesh.MeshParts)
                {
                    w.U32((uint)vertexBuffers.IndexOf(part.VertexBuffer));
                    w.U32((uint)indexBuffers.IndexOf(part.IndexBuffer));
                    w.U32((uint)part.VertexOffset);
                    w.U32((uint)part.NumVertices);
                    w.U32((uint)part.StartIndex);
                    w.U32((uint)part.PrimitiveCount);
                    // BasicEffect / SkinnedEffect values, with the defaults MonoGame's effect writers use
                    var basic = part.Material as BasicMaterialContent;
                    var skinned = part.Material as SkinnedMaterialContent;
                    if (part.Material != null && basic == null && skinned == null)
                        context.Logger.LogWarning(null, null, "mesh {0}: material {1} is drawn with BasicEffect", mesh.Name, part.Material.GetType().Name);
                    w.U32(skinned != null ? 2u : basic != null ? 1u : 0u);
                    Vec(w, (skinned != null ? skinned.DiffuseColor : basic?.DiffuseColor) ?? Microsoft.Xna.Framework.Vector3.One);
                    w.F32((skinned != null ? skinned.Alpha : basic?.Alpha) ?? 1f);
                    Vec(w, (skinned != null ? skinned.EmissiveColor : basic?.EmissiveColor) ?? Microsoft.Xna.Framework.Vector3.Zero);
                    Vec(w, (skinned != null ? skinned.SpecularColor : basic?.SpecularColor) ?? Microsoft.Xna.Framework.Vector3.One);
                    w.F32((skinned != null ? skinned.SpecularPower : basic?.SpecularPower) ?? 16f);
                    w.U32(basic?.VertexColorEnabled == true ? 1u : 0u);
                    var texture = skinned != null ? skinned.Texture : basic?.Texture;
                    Str(w, texture != null ? context.TextureAssetName(texture.Filename) : "");
                    if (skinned != null) w.U32((uint)(skinned.WeightsPerVertex ?? 4));
                }
            }
            // version 2: the model's Tag (SkinningData, ...) as an XNB, or nothing
            if (model.Tag != null)
            {
                var xnb = Custom.CompileXnb(model.Tag, rootDirectory);
                w.U32((uint)xnb.Length);
                w.Bytes(xnb);
                w.Align4();
            }
            else
            {
                w.U32(0);
            }
            return w.ToArray();
        }

        // Vertex data (little-endian, as the content pipeline makes it) in big-endian order: each
        // element's values turned round, floats and the packed Color and Byte4 as 4 bytes, shorts
        // and halves as 2, as the game's own structs are in memory there.
        private static byte[] Swapped(byte[] data, int stride, VertexDeclarationContent declaration)
        {
            var o = (byte[])data.Clone();
            for (int v = 0; v + stride <= o.Length; v += stride)
                foreach (var e in declaration.VertexElements)
                {
                    int size = SizeOf(e.VertexElementFormat), unit;
                    switch (e.VertexElementFormat)
                    {
                        case Microsoft.Xna.Framework.Graphics.VertexElementFormat.Short2:
                        case Microsoft.Xna.Framework.Graphics.VertexElementFormat.Short4:
                        case Microsoft.Xna.Framework.Graphics.VertexElementFormat.NormalizedShort2:
                        case Microsoft.Xna.Framework.Graphics.VertexElementFormat.NormalizedShort4:
                        case Microsoft.Xna.Framework.Graphics.VertexElementFormat.HalfVector2:
                        case Microsoft.Xna.Framework.Graphics.VertexElementFormat.HalfVector4:
                            unit = 2; break;
                        default:
                            unit = 4; break;
                    }
                    for (int at = v + e.Offset; at + unit <= v + e.Offset + size; at += unit)
                        Array.Reverse(o, at, unit);
                }
            return o;
        }

        private static int SizeOf(Microsoft.Xna.Framework.Graphics.VertexElementFormat format)
        {
            switch (format)
            {
                case Microsoft.Xna.Framework.Graphics.VertexElementFormat.Single: return 4;
                case Microsoft.Xna.Framework.Graphics.VertexElementFormat.Vector2: return 8;
                case Microsoft.Xna.Framework.Graphics.VertexElementFormat.Vector3: return 12;
                case Microsoft.Xna.Framework.Graphics.VertexElementFormat.Vector4: return 16;
                case Microsoft.Xna.Framework.Graphics.VertexElementFormat.Short4:
                case Microsoft.Xna.Framework.Graphics.VertexElementFormat.NormalizedShort4:
                case Microsoft.Xna.Framework.Graphics.VertexElementFormat.HalfVector4: return 8;
                default: return 4;
            }
        }
    }
}
