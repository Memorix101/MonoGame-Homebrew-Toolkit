// SkinnedEffect (MonoGame 3.5 API): BasicEffect's vertex lighting (always on) and texture on
// vertices moved by up to 72 bones. Each vertex has BlendIndices (Byte4) and BlendWeight
// (Vector4); WeightsPerVertex (1, 2 or 4) of them are used, as MonoGame's Skin(): the bone
// matrices as 4x3 (their last column is ignored), weighted and summed, move position and
// normal before World. The core skins on the CPU (runtime/core/mgrt_3d.c); the bones go over
// with each Apply. Per-pixel lighting is accepted and lights per vertex, as with BasicEffect.

using System;

namespace Microsoft.Xna.Framework.Graphics
{
    public class SkinnedEffect : Effect, IEffectMatrices, IEffectLights, IEffectFog
    {
        public const int MaxBones = 72;

        private readonly float[] _block = new float[BasicEffect.BlockSize];
        private readonly float[] _bones = new float[MaxBones * 12];
        private readonly Matrix[] _boneTransforms = new Matrix[MaxBones];
        private DirectionalLight _light0, _light1, _light2;
        private int _weightsPerVertex = 4;

        public SkinnedEffect(GraphicsDevice device)
        {
            if (device == null) throw new ArgumentNullException("device");
            GraphicsDevice = device;
            World = Matrix.Identity;
            View = Matrix.Identity;
            Projection = Matrix.Identity;
            DiffuseColor = Vector3.One;
            SpecularColor = Vector3.One;
            SpecularPower = 16;
            Alpha = 1.0f;
            FogEnd = 1.0f;
            _light0 = new DirectionalLight();
            _light1 = new DirectionalLight();
            _light2 = new DirectionalLight();
            _light0.Enabled = true;
            for (int i = 0; i < MaxBones; i++) _boneTransforms[i] = Matrix.Identity;
            InitTechniques();
        }

        protected SkinnedEffect(SkinnedEffect cloneSource)
        {
            GraphicsDevice = cloneSource.GraphicsDevice;
            World = cloneSource.World;
            View = cloneSource.View;
            Projection = cloneSource.Projection;
            DiffuseColor = cloneSource.DiffuseColor;
            EmissiveColor = cloneSource.EmissiveColor;
            SpecularColor = cloneSource.SpecularColor;
            SpecularPower = cloneSource.SpecularPower;
            Alpha = cloneSource.Alpha;
            Texture = cloneSource.Texture;
            PreferPerPixelLighting = cloneSource.PreferPerPixelLighting;
            AmbientLightColor = cloneSource.AmbientLightColor;
            FogEnabled = cloneSource.FogEnabled;
            FogColor = cloneSource.FogColor;
            FogStart = cloneSource.FogStart;
            FogEnd = cloneSource.FogEnd;
            _light0 = new DirectionalLight(cloneSource._light0);
            _light1 = new DirectionalLight(cloneSource._light1);
            _light2 = new DirectionalLight(cloneSource._light2);
            _weightsPerVertex = cloneSource._weightsPerVertex;
            Array.Copy(cloneSource._boneTransforms, _boneTransforms, MaxBones);
            InitTechniques();
        }

        private void InitTechniques()
        {
            var technique = new EffectTechnique("SkinnedEffect",
                new EffectPassCollection(new[] { new EffectPass(this, "Pass") }));
            Techniques = new EffectTechniqueCollection(new[] { technique });
            CurrentTechnique = technique;
        }

        public override Effect Clone() { return new SkinnedEffect(this); }

        public Matrix World { get; set; }
        public Matrix View { get; set; }
        public Matrix Projection { get; set; }
        public Vector3 DiffuseColor { get; set; }
        public Vector3 EmissiveColor { get; set; }
        public Vector3 SpecularColor { get; set; }
        public float SpecularPower { get; set; }
        public float Alpha { get; set; }
        public Texture2D Texture { get; set; }
        public bool PreferPerPixelLighting { get; set; }
        public Vector3 AmbientLightColor { get; set; }
        public bool FogEnabled { get; set; }
        public Vector3 FogColor { get; set; }
        public float FogStart { get; set; }
        public float FogEnd { get; set; }
        public DirectionalLight DirectionalLight0 { get { return _light0; } }
        public DirectionalLight DirectionalLight1 { get { return _light1; } }
        public DirectionalLight DirectionalLight2 { get { return _light2; } }

        // SkinnedEffect always lights.
        bool IEffectLights.LightingEnabled
        {
            get { return true; }
            set { if (!value) throw new NotSupportedException("SkinnedEffect does not support setting LightingEnabled to false."); }
        }

        public int WeightsPerVertex
        {
            get { return _weightsPerVertex; }
            set
            {
                if (value != 1 && value != 2 && value != 4) throw new ArgumentOutOfRangeException("value");
                _weightsPerVertex = value;
            }
        }

        public void SetBoneTransforms(Matrix[] boneTransforms)
        {
            if (boneTransforms == null || boneTransforms.Length == 0) throw new ArgumentNullException("boneTransforms");
            if (boneTransforms.Length > MaxBones) throw new ArgumentException();
            Array.Copy(boneTransforms, _boneTransforms, boneTransforms.Length);
        }

        public Matrix[] GetBoneTransforms(int count)
        {
            if (count <= 0 || count > MaxBones) throw new ArgumentOutOfRangeException("count");
            var bones = new Matrix[count];
            Array.Copy(_boneTransforms, bones, count);
            return bones;
        }

        // MonoGame's EffectHelpers.EnableDefaultLighting
        public void EnableDefaultLighting()
        {
            AmbientLightColor = new Vector3(0.05333332f, 0.09882354f, 0.1819608f);
            _light0.Direction = new Vector3(-0.5265408f, -0.5735765f, -0.6275069f);
            _light0.DiffuseColor = new Vector3(1, 0.9607844f, 0.8078432f);
            _light0.SpecularColor = new Vector3(1, 0.9607844f, 0.8078432f);
            _light0.Enabled = true;
            _light1.Direction = new Vector3(0.7198464f, 0.3420201f, 0.6040227f);
            _light1.DiffuseColor = new Vector3(0.9647059f, 0.7607844f, 0.4078432f);
            _light1.SpecularColor = Vector3.Zero;
            _light1.Enabled = true;
            _light2.Direction = new Vector3(0.4545195f, -0.7660444f, 0.4545195f);
            _light2.DiffuseColor = new Vector3(0.3231373f, 0.3607844f, 0.3937255f);
            _light2.SpecularColor = new Vector3(0.3231373f, 0.3607844f, 0.3937255f);
            _light2.Enabled = true;
        }

        internal override void MgrtApply()
        {
            var b = _block;
            Matrix worldView = World * View;
            BasicEffect.Put(b, 0, worldView * Projection);
            BasicEffect.Put(b, 16, World);
            Matrix worldInverse = Matrix.Invert(World);
            b[32] = worldInverse.M11; b[33] = worldInverse.M21; b[34] = worldInverse.M31;
            b[35] = worldInverse.M12; b[36] = worldInverse.M22; b[37] = worldInverse.M32;
            b[38] = worldInverse.M13; b[39] = worldInverse.M23; b[40] = worldInverse.M33;
            BasicEffect.Put(b, 41, Matrix.Invert(View).Translation);
            BasicEffect.Put(b, 44, DiffuseColor * Alpha);
            BasicEffect.Put(b, 48, (EmissiveColor + AmbientLightColor * DiffuseColor) * Alpha);
            b[47] = Alpha;
            BasicEffect.Put(b, 51, SpecularColor);
            b[54] = SpecularPower;
            bool textured = Texture != null;
            // 1 lighting, 4 texture, 32 skinned
            int flags = 1 | (textured ? 4 : 0) | 32;
            if (FogEnabled)
            {
                BasicEffect.PutFog(b, worldView, FogStart, FogEnd);
                flags |= 8;
            }
            b[55] = flags;
            BasicEffect.Put(b, 60, FogColor);
            BasicEffect.PutLight(b, 0, _light0);
            BasicEffect.PutLight(b, 1, _light1);
            BasicEffect.PutLight(b, 2, _light2);

            // the bones as 4x3, rows first (M11 M12 M13, M21 ..., M41 M42 M43)
            var bones = _bones;
            for (int i = 0; i < MaxBones; i++)
            {
                Matrix m = _boneTransforms[i];
                int at = i * 12;
                bones[at] = m.M11; bones[at + 1] = m.M12; bones[at + 2] = m.M13;
                bones[at + 3] = m.M21; bones[at + 4] = m.M22; bones[at + 5] = m.M23;
                bones[at + 6] = m.M31; bones[at + 7] = m.M32; bones[at + 8] = m.M33;
                bones[at + 9] = m.M41; bones[at + 10] = m.M42; bones[at + 11] = m.M43;
            }
            Native.mgrt_3d_bones(bones, _weightsPerVertex);
            Native.mgrt_3d_effect(b, textured ? Texture.handle : -1);
        }
    }
}
