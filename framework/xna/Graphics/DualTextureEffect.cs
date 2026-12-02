// DualTextureEffect (MonoGame 3.5 API): two textures, the second (a light map, say) over the
// first with its own texture coordinates (TextureCoordinate, usage index 1), as MonoGame's
// pixel shader: color = tex1; color.rgb *= 2; color *= tex2 * diffuse; then fog. Unlit;
// optional vertex colour. Both textures use SamplerStates[0]. On the Dreamcast the second
// texture is a second pass over the first (blend 2 * source * destination at equal depth):
// fog then applies before the second texture, and a translucent first pass blends with what
// is behind before the second texture modulates it.

using System;

namespace Microsoft.Xna.Framework.Graphics
{
    public class DualTextureEffect : Effect, IEffectMatrices, IEffectFog
    {
        private readonly float[] _block = new float[BasicEffect.BlockSize];

        public DualTextureEffect(GraphicsDevice device)
        {
            if (device == null) throw new ArgumentNullException("device");
            GraphicsDevice = device;
            World = Matrix.Identity;
            View = Matrix.Identity;
            Projection = Matrix.Identity;
            DiffuseColor = Vector3.One;
            Alpha = 1.0f;
            FogEnd = 1.0f;
            InitTechniques();
        }

        protected DualTextureEffect(DualTextureEffect cloneSource)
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
            Texture2 = cloneSource.Texture2;
            VertexColorEnabled = cloneSource.VertexColorEnabled;
            InitTechniques();
        }

        private void InitTechniques()
        {
            var technique = new EffectTechnique("DualTextureEffect",
                new EffectPassCollection(new[] { new EffectPass(this, "Pass") }));
            Techniques = new EffectTechniqueCollection(new[] { technique });
            CurrentTechnique = technique;
        }

        public override Effect Clone() { return new DualTextureEffect(this); }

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
        public Texture2D Texture2 { get; set; }
        public bool VertexColorEnabled { get; set; }

        internal override void MgrtApply()
        {
            var b = _block;
            Matrix worldView = World * View;
            BasicEffect.Put(b, 0, worldView * Projection);
            BasicEffect.Put(b, 44, DiffuseColor * Alpha);
            b[47] = Alpha;
            bool textured = Texture != null, dual = Texture2 != null;
            // 16: the second texture
            int flags = (VertexColorEnabled ? 2 : 0) | (textured ? 4 : 0) | (dual ? 16 : 0);
            if (FogEnabled)
            {
                BasicEffect.PutFog(b, worldView, FogStart, FogEnd);
                flags |= 8;
            }
            b[55] = flags;
            BasicEffect.Put(b, 60, FogColor);
            b[95] = dual ? Texture2.handle : -1;
            Native.mgrt_3d_effect(b, textured ? Texture.handle : -1);
        }
    }
}
