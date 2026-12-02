// BasicEffect, DirectionalLight, techniques and passes (MonoGame 3.5 API).
//
// EffectPass.Apply computes the shader parameters as MonoGame's BasicEffect.OnApply and
// EffectHelpers do and hands them to the core (runtime/core/mgrt_3d.c), which runs BasicEffect's
// vertex lighting on the CPU; the platforms rasterize. Custom effects (.fx) are not supported.

using System;

namespace Microsoft.Xna.Framework.Graphics
{
    public interface IEffectMatrices
    {
        Matrix Projection { get; set; }
        Matrix View { get; set; }
        Matrix World { get; set; }
    }

    public interface IEffectLights
    {
        Vector3 AmbientLightColor { get; set; }
        DirectionalLight DirectionalLight0 { get; }
        DirectionalLight DirectionalLight1 { get; }
        DirectionalLight DirectionalLight2 { get; }
        bool LightingEnabled { get; set; }
        void EnableDefaultLighting();
    }

    public interface IEffectFog
    {
        Vector3 FogColor { get; set; }
        bool FogEnabled { get; set; }
        float FogStart { get; set; }
        float FogEnd { get; set; }
    }

    // MonoGame keeps the colours of a disabled light and sends zero to the shader.
    public sealed class DirectionalLight
    {
        // Direction and colours zero, as in MonoGame (the shader parameters' defaults).
        internal DirectionalLight() { }

        internal DirectionalLight(DirectionalLight cloneSource)
        {
            Direction = cloneSource.Direction;
            DiffuseColor = cloneSource.DiffuseColor;
            SpecularColor = cloneSource.SpecularColor;
            Enabled = cloneSource.Enabled;
        }

        public Vector3 Direction { get; set; }
        public Vector3 DiffuseColor { get; set; }
        public Vector3 SpecularColor { get; set; }
        public bool Enabled { get; set; }
    }

    public sealed class EffectPass
    {
        private readonly Effect _effect;

        internal EffectPass(Effect effect, string name)
        {
            _effect = effect;
            Name = name;
        }

        public string Name { get; private set; }

        public void Apply()
        {
            _effect.MgrtApply();
        }
    }

    public sealed class EffectPassCollection
    {
        private readonly EffectPass[] _passes;

        internal EffectPassCollection(EffectPass[] passes) { _passes = passes; }

        public int Count { get { return _passes.Length; } }
        public EffectPass this[int index] { get { return _passes[index]; } }

        public EffectPass this[string name]
        {
            get
            {
                for (int i = 0; i < _passes.Length; i++) if (_passes[i].Name == name) return _passes[i];
                return null;
            }
        }

        public Enumerator GetEnumerator() { return new Enumerator(_passes); }

        public struct Enumerator
        {
            private readonly EffectPass[] _passes;
            private int _index;

            internal Enumerator(EffectPass[] passes) { _passes = passes; _index = -1; }

            public EffectPass Current { get { return _passes[_index]; } }
            public bool MoveNext() { return ++_index < _passes.Length; }
        }
    }

    public sealed class EffectTechnique
    {
        internal EffectTechnique(string name, EffectPassCollection passes)
        {
            Name = name;
            Passes = passes;
        }

        public string Name { get; private set; }
        public EffectPassCollection Passes { get; private set; }
    }

    public sealed class EffectTechniqueCollection
    {
        private readonly EffectTechnique[] _techniques;

        internal EffectTechniqueCollection(EffectTechnique[] techniques) { _techniques = techniques; }

        public int Count { get { return _techniques.Length; } }
        public EffectTechnique this[int index] { get { return _techniques[index]; } }

        public EffectTechnique this[string name]
        {
            get
            {
                for (int i = 0; i < _techniques.Length; i++) if (_techniques[i].Name == name) return _techniques[i];
                return null;
            }
        }
    }

    public class BasicEffect : Effect, IEffectMatrices, IEffectLights, IEffectFog
    {
        private readonly float[] _block = new float[BlockSize];   // see mgrt_3d.c FX_*
        private DirectionalLight _light0, _light1, _light2;

        public BasicEffect(GraphicsDevice device)
        {
            if (device == null) throw new ArgumentNullException("device");
            GraphicsDevice = device;
            World = Matrix.Identity;
            View = Matrix.Identity;
            Projection = Matrix.Identity;
            DiffuseColor = Vector3.One;
            Alpha = 1.0f;
            FogEnd = 1.0f;
            _light0 = new DirectionalLight();
            _light1 = new DirectionalLight();
            _light2 = new DirectionalLight();
            // as MonoGame's constructor
            _light0.Enabled = true;
            SpecularColor = Vector3.One;
            SpecularPower = 16;
            InitTechniques();
        }

        protected BasicEffect(BasicEffect cloneSource)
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
            VertexColorEnabled = cloneSource.VertexColorEnabled;
            TextureEnabled = cloneSource.TextureEnabled;
            Texture = cloneSource.Texture;
            LightingEnabled = cloneSource.LightingEnabled;
            PreferPerPixelLighting = cloneSource.PreferPerPixelLighting;
            AmbientLightColor = cloneSource.AmbientLightColor;
            FogEnabled = cloneSource.FogEnabled;
            FogColor = cloneSource.FogColor;
            FogStart = cloneSource.FogStart;
            FogEnd = cloneSource.FogEnd;
            _light0 = new DirectionalLight(cloneSource._light0);
            _light1 = new DirectionalLight(cloneSource._light1);
            _light2 = new DirectionalLight(cloneSource._light2);
            InitTechniques();
        }

        private void InitTechniques()
        {
            var technique = new EffectTechnique("BasicEffect",
                new EffectPassCollection(new[] { new EffectPass(this, "Pass") }));
            Techniques = new EffectTechniqueCollection(new[] { technique });
            CurrentTechnique = technique;
        }

        public override Effect Clone() { return new BasicEffect(this); }

        public Matrix World { get; set; }
        public Matrix View { get; set; }
        public Matrix Projection { get; set; }
        public Vector3 DiffuseColor { get; set; }
        public Vector3 EmissiveColor { get; set; }
        public Vector3 SpecularColor { get; set; }
        public float SpecularPower { get; set; }
        public float Alpha { get; set; }
        public bool VertexColorEnabled { get; set; }
        public bool TextureEnabled { get; set; }
        public Texture2D Texture { get; set; }
        public bool LightingEnabled { get; set; }
        // Lighting is per vertex on the CPU; per-pixel lighting is not available.
        public bool PreferPerPixelLighting { get; set; }
        public Vector3 AmbientLightColor { get; set; }
        public bool FogEnabled { get; set; }
        public Vector3 FogColor { get; set; }
        public float FogStart { get; set; }
        public float FogEnd { get; set; }
        public DirectionalLight DirectionalLight0 { get { return _light0; } }
        public DirectionalLight DirectionalLight1 { get { return _light1; } }
        public DirectionalLight DirectionalLight2 { get { return _light2; } }

        // MonoGame's EffectHelpers.EnableDefaultLighting (the XNA "standard rig").
        public void EnableDefaultLighting()
        {
            LightingEnabled = true;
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

        // The effect block of mgrt_3d.c (FX_SIZE); 90..94 is the alpha test (AlphaTestEffect),
        // 95 the second texture (DualTextureEffect), 96..101 the environment map, 102..133 View
        // and Projection (BasicEffect, flag 128: for platforms that transform and light in
        // hardware).
        internal const int BlockSize = 134;

        internal static void Put(float[] b, int at, Matrix m)
        {
            b[at] = m.M11; b[at + 1] = m.M12; b[at + 2] = m.M13; b[at + 3] = m.M14;
            b[at + 4] = m.M21; b[at + 5] = m.M22; b[at + 6] = m.M23; b[at + 7] = m.M24;
            b[at + 8] = m.M31; b[at + 9] = m.M32; b[at + 10] = m.M33; b[at + 11] = m.M34;
            b[at + 12] = m.M41; b[at + 13] = m.M42; b[at + 14] = m.M43; b[at + 15] = m.M44;
        }

        internal static void Put(float[] b, int at, Vector3 v)
        {
            b[at] = v.X; b[at + 1] = v.Y; b[at + 2] = v.Z;
        }

        // EffectHelpers.SetFogVector
        internal static void PutFog(float[] b, Matrix worldView, float fogStart, float fogEnd)
        {
            if (fogStart == fogEnd)
            {
                b[56] = 0; b[57] = 0; b[58] = 0; b[59] = 1;
            }
            else
            {
                float scale = 1f / (fogStart - fogEnd);
                b[56] = worldView.M13 * scale;
                b[57] = worldView.M23 * scale;
                b[58] = worldView.M33 * scale;
                b[59] = (worldView.M43 + fogStart) * scale;
            }
        }

        internal static void PutLight(float[] b, int index, DirectionalLight light)
        {
            Put(b, 63 + index * 3, light.Direction);
            Put(b, 72 + index * 3, light.Enabled ? light.DiffuseColor : Vector3.Zero);
            Put(b, 81 + index * 3, light.Enabled ? light.SpecularColor : Vector3.Zero);
        }

        internal override void MgrtApply()
        {
            var b = _block;
            Matrix worldView = World * View;
            Put(b, 0, worldView * Projection);
            Put(b, 16, World);
            Matrix worldInverse = Matrix.Invert(World);
            // upper 3x3 of the transposed inverse
            b[32] = worldInverse.M11; b[33] = worldInverse.M21; b[34] = worldInverse.M31;
            b[35] = worldInverse.M12; b[36] = worldInverse.M22; b[37] = worldInverse.M32;
            b[38] = worldInverse.M13; b[39] = worldInverse.M23; b[40] = worldInverse.M33;
            Put(b, 41, Matrix.Invert(View).Translation);

            if (LightingEnabled)
            {
                Put(b, 44, DiffuseColor * Alpha);
                Put(b, 48, (EmissiveColor + AmbientLightColor * DiffuseColor) * Alpha);
            }
            else
            {
                Put(b, 44, (DiffuseColor + EmissiveColor) * Alpha);
                Put(b, 48, Vector3.Zero);
            }
            b[47] = Alpha;
            Put(b, 51, SpecularColor);
            b[54] = SpecularPower;

            bool textured = TextureEnabled && Texture != null;
            int flags = (LightingEnabled ? 1 : 0) | (VertexColorEnabled ? 2 : 0) | (textured ? 4 : 0) | 128;
            Put(b, 102, View);
            Put(b, 118, Projection);
            if (FogEnabled)
            {
                PutFog(b, worldView, FogStart, FogEnd);
                flags |= 8;
            }
            b[55] = flags;
            Put(b, 60, FogColor);
            PutLight(b, 0, _light0);
            PutLight(b, 1, _light1);
            PutLight(b, 2, _light2);
            Native.mgrt_3d_effect(b, textured ? Texture.handle : -1);
        }
    }

    public sealed class SamplerStateCollection
    {
        private readonly SamplerState[] _states = new SamplerState[16];

        public SamplerState this[int index]
        {
            get { return _states[index] ?? SamplerState.LinearWrap; }
            set { _states[index] = value; }
        }
    }
}
