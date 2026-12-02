// Model, ModelBone, ModelMesh, ModelMeshPart and their collections (MonoGame 3.5 API), and the
// reader of the content package's model asset (docs/package-format.md, type 6, written by
// tools/xnapipe/Model.cs from MonoGame's ModelProcessor). Every mesh part gets a BasicEffect
// with the material's values, as MonoGame's BasicEffectReader sets them.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;

namespace Microsoft.Xna.Framework.Graphics
{
    public sealed class ModelBone
    {
        private readonly List<ModelBone> _children = new List<ModelBone>();
        private readonly List<ModelMesh> _meshes = new List<ModelMesh>();

        internal ModelBone()
        {
            Children = new ModelBoneCollection(_children);
        }

        public string Name { get; set; }
        public int Index { get; set; }
        public ModelBone Parent { get; set; }
        public ModelBoneCollection Children { get; private set; }
        public List<ModelMesh> Meshes { get { return _meshes; } }
        public Matrix Transform { get; set; }
        public Matrix ModelTransform { get; set; }

        internal void AddChild(ModelBone bone) { _children.Add(bone); }
        internal void AddMesh(ModelMesh mesh) { _meshes.Add(mesh); }
    }

    public class ModelBoneCollection : ReadOnlyCollection<ModelBone>
    {
        public ModelBoneCollection(IList<ModelBone> list) : base(list) { }

        public ModelBone this[string boneName]
        {
            get
            {
                ModelBone bone;
                if (!TryGetValue(boneName, out bone)) throw new KeyNotFoundException();
                return bone;
            }
        }

        public bool TryGetValue(string boneName, out ModelBone value)
        {
            for (int i = 0; i < Count; i++)
                if (this[i].Name == boneName) { value = this[i]; return true; }
            value = null;
            return false;
        }
    }

    public sealed class ModelMeshPart
    {
        private Effect _effect;

        internal ModelMesh parent;

        public Effect Effect
        {
            get { return _effect; }
            set
            {
                if (value == _effect) return;
                if (_effect != null)
                {
                    // as MonoGame: the old effect leaves the mesh's list when no part uses it
                    bool used = false;
                    foreach (var part in parent.MeshParts)
                        if (part != this && part._effect == _effect) used = true;
                    if (!used) parent.Effects.Remove(_effect);
                }
                parent.Effects.Add(value);
                _effect = value;
            }
        }

        public IndexBuffer IndexBuffer { get; set; }
        public int NumVertices { get; set; }
        public int PrimitiveCount { get; set; }
        public int StartIndex { get; set; }
        public object Tag { get; set; }
        public VertexBuffer VertexBuffer { get; set; }
        public int VertexOffset { get; set; }
    }

    public sealed class ModelMeshPartCollection : ReadOnlyCollection<ModelMeshPart>
    {
        public ModelMeshPartCollection(IList<ModelMeshPart> list) : base(list) { }
    }

    public sealed class ModelEffectCollection : ReadOnlyCollection<Effect>
    {
        private readonly List<Effect> _effects;

        internal ModelEffectCollection(List<Effect> list) : base(list) { _effects = list; }

        internal void Add(Effect item) { _effects.Add(item); }
        internal void Remove(Effect item) { _effects.Remove(item); }
    }

    public sealed class ModelMesh
    {
        private readonly GraphicsDevice graphicsDevice;

        public ModelMesh(GraphicsDevice graphicsDevice, List<ModelMeshPart> parts)
        {
            this.graphicsDevice = graphicsDevice;
            MeshParts = new ModelMeshPartCollection(parts);
            Effects = new ModelEffectCollection(new List<Effect>());
            for (int i = 0; i < parts.Count; i++) parts[i].parent = this;
        }

        public BoundingSphere BoundingSphere { get; set; }
        public ModelEffectCollection Effects { get; internal set; }
        public ModelMeshPartCollection MeshParts { get; set; }
        public string Name { get; set; }
        public ModelBone ParentBone { get; set; }
        public object Tag { get; set; }

        public void Draw()
        {
            for (int i = 0; i < MeshParts.Count; i++)
            {
                var part = MeshParts[i];
                var effect = part.Effect;
                if (part.PrimitiveCount > 0 && effect != null)
                {
                    graphicsDevice.SetVertexBuffer(part.VertexBuffer);
                    graphicsDevice.Indices = part.IndexBuffer;
                    var passes = effect.CurrentTechnique.Passes;
                    for (int j = 0; j < passes.Count; j++)
                    {
                        passes[j].Apply();
                        // Not in MonoGame: a mesh entirely outside the view is skipped (the
                        // runtime transforms and lights vertices on the CPU; same picture).
                        if (j == 0 && effect is BasicEffect)
                        {
                            var sphere = BoundingSphere;
                            if (Native.mgrt_3d_sphere_visible(sphere.Center.X, sphere.Center.Y, sphere.Center.Z, sphere.Radius) == 0)
                                break;
                        }
                        graphicsDevice.DrawIndexedPrimitives(PrimitiveType.TriangleList, part.VertexOffset, part.StartIndex, part.PrimitiveCount);
                    }
                }
            }
        }
    }

    public sealed class ModelMeshCollection : ReadOnlyCollection<ModelMesh>
    {
        public ModelMeshCollection(IList<ModelMesh> list) : base(list) { }

        public ModelMesh this[string meshName]
        {
            get
            {
                ModelMesh mesh;
                if (!TryGetValue(meshName, out mesh)) throw new KeyNotFoundException();
                return mesh;
            }
        }

        public bool TryGetValue(string meshName, out ModelMesh value)
        {
            for (int i = 0; i < Count; i++)
                if (this[i].Name == meshName) { value = this[i]; return true; }
            value = null;
            return false;
        }
    }

    public sealed class Model
    {
        private Matrix[] _sharedDrawBoneMatrices;

        public Model(GraphicsDevice graphicsDevice, List<ModelBone> bones, List<ModelMesh> meshes)
        {
            if (graphicsDevice == null) throw new ArgumentNullException("graphicsDevice");
            Bones = new ModelBoneCollection(bones);
            Meshes = new ModelMeshCollection(meshes);
        }

        public ModelBoneCollection Bones { get; private set; }
        public ModelMeshCollection Meshes { get; private set; }
        public ModelBone Root { get; set; }
        public object Tag { get; set; }

        public void Draw(Matrix world, Matrix view, Matrix projection)
        {
            int boneCount = Bones.Count;
            if (_sharedDrawBoneMatrices == null || _sharedDrawBoneMatrices.Length < boneCount)
                _sharedDrawBoneMatrices = new Matrix[boneCount];
            CopyAbsoluteBoneTransformsTo(_sharedDrawBoneMatrices);
            for (int i = 0; i < Meshes.Count; i++)
            {
                var mesh = Meshes[i];
                var parentBone = mesh.ParentBone;
                for (int j = 0; j < mesh.Effects.Count; j++)
                {
                    var matrices = mesh.Effects[j] as IEffectMatrices;
                    if (matrices == null) throw new InvalidOperationException("The effect of a model mesh does not implement IEffectMatrices");
                    matrices.World = (parentBone != null ? _sharedDrawBoneMatrices[parentBone.Index] : Matrix.Identity) * world;
                    matrices.View = view;
                    matrices.Projection = projection;
                }
                mesh.Draw();
            }
        }

        public void CopyAbsoluteBoneTransformsTo(Matrix[] destinationBoneTransforms)
        {
            if (destinationBoneTransforms == null) throw new ArgumentNullException("destinationBoneTransforms");
            if (destinationBoneTransforms.Length < Bones.Count) throw new ArgumentOutOfRangeException("destinationBoneTransforms");
            for (int i = 0; i < Bones.Count; i++)
            {
                var bone = Bones[i];
                if (bone.Parent == null) destinationBoneTransforms[i] = bone.Transform;
                else destinationBoneTransforms[i] = bone.Transform * destinationBoneTransforms[bone.Parent.Index];
            }
        }

        public void CopyBoneTransformsFrom(Matrix[] sourceBoneTransforms)
        {
            if (sourceBoneTransforms == null) throw new ArgumentNullException("sourceBoneTransforms");
            if (sourceBoneTransforms.Length < Bones.Count) throw new ArgumentOutOfRangeException("sourceBoneTransforms");
            for (int i = 0; i < Bones.Count; i++) Bones[i].Transform = sourceBoneTransforms[i];
        }

        public void CopyBoneTransformsTo(Matrix[] destinationBoneTransforms)
        {
            if (destinationBoneTransforms == null) throw new ArgumentNullException("destinationBoneTransforms");
            if (destinationBoneTransforms.Length < Bones.Count) throw new ArgumentOutOfRangeException("destinationBoneTransforms");
            for (int i = 0; i < Bones.Count; i++) destinationBoneTransforms[i] = Bones[i].Transform;
        }

        // --- the package's model asset -------------------------------------------------------

        private sealed class Reader
        {
            private readonly byte[] _data;
            private readonly float[] _float = new float[1];
            private readonly int[] _int = new int[1];
            public int Position;

            public Reader(byte[] data) { _data = data; }

            // the model asset is in the platform's byte order (as the package; xnapipe's Model.cs)
            public int I32()
            {
                Native.mgrt_copy_strided(_data, Position, 4, _int, 0, 4, 4, 1);
                Position += 4;
                return _int[0];
            }

            public float F32()
            {
                Native.mgrt_copy_strided(_data, Position, 4, _float, 0, 4, 4, 1);
                Position += 4;
                return _float[0];
            }

            public Vector3 Vec3() { float x = F32(), y = F32(); return new Vector3(x, y, F32()); }

            public Matrix Mat()
            {
                var m = new Matrix();
                m.M11 = F32(); m.M12 = F32(); m.M13 = F32(); m.M14 = F32();
                m.M21 = F32(); m.M22 = F32(); m.M23 = F32(); m.M24 = F32();
                m.M31 = F32(); m.M32 = F32(); m.M33 = F32(); m.M34 = F32();
                m.M41 = F32(); m.M42 = F32(); m.M43 = F32(); m.M44 = F32();
                return m;
            }

            public string Str()
            {
                int n = I32();
                string s = Encoding.UTF8.GetString(_data, Position, n);
                Position += (n + 3) & ~3;
                return s;
            }

            public void Copy(Array to, int bytes)
            {
                Native.mgrt_copy_strided(_data, Position, bytes, to, 0, bytes, bytes, 1);
                Position += (bytes + 3) & ~3;
            }
        }

        // `loadTexture` loads a texture asset by name (through the ContentManager, shared).
        // `readTag` reads the model's Tag, an XNB (version 2 assets).
        internal static Model MgrtRead(byte[] data, GraphicsDevice device, Func<string, Texture2D> loadTexture, Func<byte[], object> readTag)
        {
            var r = new Reader(data);
            int version = r.I32();
            if (version != 1 && version != 2) throw new NotSupportedException("model asset version");

            int boneCount = r.I32();
            var bones = new List<ModelBone>(boneCount);
            var parents = new int[boneCount];
            for (int i = 0; i < boneCount; i++)
            {
                var bone = new ModelBone { Name = r.Str(), Index = i };
                parents[i] = r.I32();
                bone.Transform = r.Mat();
                bones.Add(bone);
            }
            for (int i = 0; i < boneCount; i++)
            {
                if (parents[i] < 0) continue;
                bones[i].Parent = bones[parents[i]];
                bones[parents[i]].AddChild(bones[i]);
            }
            int root = r.I32();

            int vbCount = r.I32();
            var vertexBuffers = new VertexBuffer[vbCount];
            for (int i = 0; i < vbCount; i++)
            {
                int vertexCount = r.I32(), stride = r.I32(), elementCount = r.I32();
                var elements = new VertexElement[elementCount];
                for (int e = 0; e < elementCount; e++)
                {
                    int offset = r.I32(), format = r.I32(), usage = r.I32(), usageIndex = r.I32();
                    elements[e] = new VertexElement(offset, (VertexElementFormat)format, (VertexElementUsage)usage, usageIndex);
                }
                var vb = new VertexBuffer(device, new VertexDeclaration(stride, elements), vertexCount, BufferUsage.WriteOnly);
                r.Copy(vb.MgrtData, vertexCount * stride);
                vertexBuffers[i] = vb;
            }

            int ibCount = r.I32();
            var indexBuffers = new IndexBuffer[ibCount];
            for (int i = 0; i < ibCount; i++)
            {
                int count = r.I32();
                bool wide = r.I32() != 0;
                var ib = new IndexBuffer(device, wide ? IndexElementSize.ThirtyTwoBits : IndexElementSize.SixteenBits, count, BufferUsage.WriteOnly);
                r.Copy(ib.MgrtData, count * (wide ? 4 : 2));
                indexBuffers[i] = ib;
            }

            int meshCount = r.I32();
            var meshes = new List<ModelMesh>(meshCount);
            for (int i = 0; i < meshCount; i++)
            {
                string name = r.Str();
                int parentBone = r.I32();
                var sphere = new BoundingSphere(r.Vec3(), r.F32());
                int partCount = r.I32();
                var parts = new List<ModelMeshPart>(partCount);
                var effects = new List<Effect>(partCount);
                for (int p = 0; p < partCount; p++)
                {
                    var part = new ModelMeshPart
                    {
                        VertexBuffer = vertexBuffers[r.I32()],
                        IndexBuffer = indexBuffers[r.I32()],
                        VertexOffset = r.I32(),
                        NumVertices = r.I32(),
                        StartIndex = r.I32(),
                        PrimitiveCount = r.I32(),
                    };
                    // material kind: 1 BasicEffect, 2 SkinnedEffect, 0 other (drawn as BasicEffect)
                    int kind = r.I32();
                    Vector3 diffuse = r.Vec3();
                    float alpha = r.F32();
                    Vector3 emissive = r.Vec3(), specular = r.Vec3();
                    float power = r.F32();
                    bool vertexColor = r.I32() != 0;
                    string texture = r.Str();
                    if (kind == 2)
                    {
                        var skinned = new SkinnedEffect(device);
                        skinned.DiffuseColor = diffuse;
                        skinned.Alpha = alpha;
                        skinned.EmissiveColor = emissive;
                        skinned.SpecularColor = specular;
                        skinned.SpecularPower = power;
                        skinned.WeightsPerVertex = r.I32();
                        if (texture.Length > 0) skinned.Texture = loadTexture(texture);
                        effects.Add(skinned);
                    }
                    else
                    {
                        var effect = new BasicEffect(device);
                        effect.DiffuseColor = diffuse;
                        effect.Alpha = alpha;
                        effect.EmissiveColor = emissive;
                        effect.SpecularColor = specular;
                        effect.SpecularPower = power;
                        effect.VertexColorEnabled = vertexColor;
                        if (texture.Length > 0)
                        {
                            effect.Texture = loadTexture(texture);
                            effect.TextureEnabled = true;
                        }
                        effects.Add(effect);
                    }
                    parts.Add(part);
                }
                var mesh = new ModelMesh(device, parts)
                {
                    Name = name,
                    BoundingSphere = sphere,
                    ParentBone = parentBone >= 0 ? bones[parentBone] : null,
                };
                for (int p = 0; p < partCount; p++) parts[p].Effect = effects[p];
                if (mesh.ParentBone != null) mesh.ParentBone.AddMesh(mesh);
                meshes.Add(mesh);
            }

            var model = new Model(device, bones, meshes);
            model.Root = boneCount > 0 ? bones[root] : null;
            if (version >= 2)
            {
                int tagSize = r.I32();
                if (tagSize > 0)
                {
                    var tag = new byte[tagSize];
                    r.Copy(tag, tagSize);
                    model.Tag = readTag(tag);
                }
            }
            return model;
        }
    }
}
