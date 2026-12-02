// AlphaTestEffect (MonoGame 3.5 API): unlit, textured, optional vertex colour and fog, and a
// per-pixel alpha test. OnApply as MonoGame's: the test becomes a vector (x, y, z, w) that the
// pixel shader evaluates as clip((a < x) ? z : w) for Less/LessEqual/Greater/GreaterEqual and
// clip((abs(a - x) < y) ? z : w) for Equal/NotEqual, with half a step (0.5/255) of slack.
// The platforms: PC in its pixel shader; Dreamcast with the PVR's punch-through list, which can
// only keep alpha >= a reference (Greater, GreaterEqual; one reference per frame), so Less,
// LessEqual, Equal and NotEqual are drawn without the test there.

using System;

namespace Microsoft.Xna.Framework.Graphics
{
    public class AlphaTestEffect : Effect, IEffectMatrices, IEffectFog
    {
        private readonly float[] _block = new float[BasicEffect.BlockSize];

        public AlphaTestEffect(GraphicsDevice device)
        {
            if (device == null) throw new ArgumentNullException("device");
            GraphicsDevice = device;
            World = Matrix.Identity;
            View = Matrix.Identity;
            Projection = Matrix.Identity;
            DiffuseColor = Vector3.One;
            Alpha = 1.0f;
            FogEnd = 1.0f;
            AlphaFunction = CompareFunction.Greater;
            InitTechniques();
        }

        protected AlphaTestEffect(AlphaTestEffect cloneSource)
        {
            GraphicsDevice = cloneSource.GraphicsDevice;
            World = cloneSource.World;
            View = cloneSource.View;
            Projection = cloneSource.Projection;
            DiffuseColor = cloneSource.DiffuseColor;
            Alpha = cloneSource.Alpha;
            FogEnabled = cloneSource.FogEnabled;
            FogColor = cloneSource.FogColor;
            FogStart = cloneSource.FogStart;
            FogEnd = cloneSource.FogEnd;
            Texture = cloneSource.Texture;
            VertexColorEnabled = cloneSource.VertexColorEnabled;
            AlphaFunction = cloneSource.AlphaFunction;
            ReferenceAlpha = cloneSource.ReferenceAlpha;
            InitTechniques();
        }

        private void InitTechniques()
        {
            var technique = new EffectTechnique("AlphaTestEffect",
                new EffectPassCollection(new[] { new EffectPass(this, "Pass") }));
            Techniques = new EffectTechniqueCollection(new[] { technique });
            CurrentTechnique = technique;
        }

        public override Effect Clone() { return new AlphaTestEffect(this); }

        public Matrix World { get; set; }
        public Matrix View { get; set; }
        public Matrix Projection { get; set; }
        public Vector3 DiffuseColor { get; set; }
        public float Alpha { get; set; }
        public bool FogEnabled { get; set; }
        public Vector3 FogColor { get; set; }
        public float FogStart { get; set; }
        public float FogEnd { get; set; }
        public Texture2D Texture { get; set; }
        public bool VertexColorEnabled { get; set; }
        public CompareFunction AlphaFunction { get; set; }
        public int ReferenceAlpha { get; set; }

        internal override void MgrtApply()
        {
            var b = _block;
            Matrix worldView = World * View;
            BasicEffect.Put(b, 0, worldView * Projection);
            BasicEffect.Put(b, 44, DiffuseColor * Alpha);
            b[47] = Alpha;
            bool textured = Texture != null;
            int flags = (VertexColorEnabled ? 2 : 0) | (textured ? 4 : 0);
            if (FogEnabled)
            {
                BasicEffect.PutFog(b, worldView, FogStart, FogEnd);
                flags |= 8;
            }
            b[55] = flags;
            BasicEffect.Put(b, 60, FogColor);

            // AlphaTestEffect.OnApply
            const float threshold = 0.5f / 255f;
            float reference = ReferenceAlpha / 255f;
            float x = 0, y = 0, z = 0, w = 0;
            int mode = 1;   // 1: (a < x) ? z : w, 2: (abs(a - x) < y) ? z : w
            switch (AlphaFunction)
            {
                case CompareFunction.Less: x = reference - threshold; z = 1; w = -1; break;
                case CompareFunction.LessEqual: x = reference + threshold; z = 1; w = -1; break;
                case CompareFunction.GreaterEqual: x = reference - threshold; z = -1; w = 1; break;
                case CompareFunction.Greater: x = reference + threshold; z = -1; w = 1; break;
                case CompareFunction.Equal: x = reference; y = threshold; z = 1; w = -1; mode = 2; break;
                case CompareFunction.NotEqual: x = reference; y = threshold; z = -1; w = 1; mode = 2; break;
                case CompareFunction.Never: z = -1; w = -1; break;
                default: z = 1; w = 1; break;   // Always
            }
            b[90] = x; b[91] = y; b[92] = z; b[93] = w;
            b[94] = mode;
            Native.mgrt_3d_effect(b, textured ? Texture.handle : -1);
        }
    }
}
