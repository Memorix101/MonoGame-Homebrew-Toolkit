// EnvironmentMapEffect (MonoGame 3.5 API): a texture, BasicEffect's lighting without specular
// (EnvironmentMapEffect's own ComputeLights), and a cube map reflected per vertex: the pixel is
// lerp(texture * diffuse, envmap * alpha, amount), amount = EnvironmentMapAmount times the
// fresnel term pow(1 - |dot(eye, normal)|, FresnelFactor) (FresnelFactor 0: off), plus
// EnvironmentMapSpecular * envmap.a, then fog. PC: a cube map in the pixel shader, as MonoGame.
// Dreamcast: a sphere map made from the cube, as a second pass (an approximation: coordinates
// per vertex, no EnvironmentMapSpecular, fog before the environment).

using System;

namespace Microsoft.Xna.Framework.Graphics
{
    public class EnvironmentMapEffect : Effect, IEffectMatrices, IEffectLights, IEffectFog
    {
        private readonly float[] _block = new float[BasicEffect.BlockSize];
        private DirectionalLight _light0, _light1, _light2;

        public EnvironmentMapEffect(GraphicsDevice device)
        {
            if (device == null) throw new ArgumentNullException("device");
            GraphicsDevice = device;
            World = Matrix.Identity;
            View = Matrix.Identity;
            Projection = Matrix.Identity;
            DiffuseColor = Vector3.One;
            Alpha = 1.0f;
            FogEnd = 1.0f;
            EnvironmentMapAmount = 1.0f;
            EnvironmentMapSpecular = Vector3.Zero;
            FresnelFactor = 1.0f;
            _light0 = new DirectionalLight();
            _light1 = new DirectionalLight();
            _light2 = new DirectionalLight();
            _light0.Enabled = true;
            InitTechniques();
        }

        protected EnvironmentMapEffect(EnvironmentMapEffect cloneSource)
        {
            GraphicsDevice = cloneSource.GraphicsDevice;
            World = cloneSource.World;
            View = cloneSource.View;
            Projection = cloneSource.Projection;
            DiffuseColor = cloneSource.DiffuseColor;
            EmissiveColor = cloneSource.EmissiveColor;
            Alpha = cloneSource.Alpha;
            AmbientLightColor = cloneSource.AmbientLightColor;
            FogEnabled = cloneSource.FogEnabled;
            FogColor = cloneSource.FogColor;
            FogStart = cloneSource.FogStart;
            FogEnd = cloneSource.FogEnd;
            Texture = cloneSource.Texture;
            EnvironmentMap = cloneSource.EnvironmentMap;
            EnvironmentMapAmount = cloneSource.EnvironmentMapAmount;
            EnvironmentMapSpecular = cloneSource.EnvironmentMapSpecular;
            FresnelFactor = cloneSource.FresnelFactor;
            _light0 = new DirectionalLight(cloneSource._light0);
            _light1 = new DirectionalLight(cloneSource._light1);
            _light2 = new DirectionalLight(cloneSource._light2);
            InitTechniques();
        }

        private void InitTechniques()
        {
            var technique = new EffectTechnique("EnvironmentMapEffect",
                new EffectPassCollection(new[] { new EffectPass(this, "Pass") }));
            Techniques = new EffectTechniqueCollection(new[] { technique });
            CurrentTechnique = technique;
        }

        public override Effect Clone() { return new EnvironmentMapEffect(this); }

        public Matrix World { get; set; }
        public Matrix View { get; set; }
        public Matrix Projection { get; set; }
        public Vector3 DiffuseColor { get; set; }
        public Vector3 EmissiveColor { get; set; }
        public float Alpha { get; set; }
        public Vector3 AmbientLightColor { get; set; }
        public bool FogEnabled { get; set; }
        public Vector3 FogColor { get; set; }
        public float FogStart { get; set; }
        public float FogEnd { get; set; }
        public Texture2D Texture { get; set; }
        public TextureCube EnvironmentMap { get; set; }
        public float EnvironmentMapAmount { get; set; }
        public Vector3 EnvironmentMapSpecular { get; set; }
        public float FresnelFactor { get; set; }
        public DirectionalLight DirectionalLight0 { get { return _light0; } }
        public DirectionalLight DirectionalLight1 { get { return _light1; } }
        public DirectionalLight DirectionalLight2 { get { return _light2; } }

        // EnvironmentMapEffect always lights.
        bool IEffectLights.LightingEnabled
        {
            get { return true; }
            set { if (!value) throw new NotSupportedException("EnvironmentMapEffect does not support setting LightingEnabled to false."); }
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

        private static void PutDiffuseLight(float[] b, int index, DirectionalLight light)
        {
            BasicEffect.Put(b, 63 + index * 3, light.Direction);
            BasicEffect.Put(b, 72 + index * 3, light.Enabled ? light.DiffuseColor : Vector3.Zero);
            BasicEffect.Put(b, 81 + index * 3, Vector3.Zero);   // no specular lighting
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
            BasicEffect.Put(b, 51, Vector3.Zero);
            b[54] = 1;
            bool textured = Texture != null;
            int flags = 1 | (textured ? 4 : 0) | (EnvironmentMap != null ? 64 : 0);
            if (FogEnabled)
            {
                BasicEffect.PutFog(b, worldView, FogStart, FogEnd);
                flags |= 8;
            }
            b[55] = flags;
            BasicEffect.Put(b, 60, FogColor);
            PutDiffuseLight(b, 0, _light0);
            PutDiffuseLight(b, 1, _light1);
            PutDiffuseLight(b, 2, _light2);
            b[96] = EnvironmentMapAmount;
            b[97] = FresnelFactor != 0 ? FresnelFactor : -1;   // MonoGame skips fresnel at 0
            BasicEffect.Put(b, 98, EnvironmentMapSpecular);
            b[101] = EnvironmentMap != null ? EnvironmentMap.handle : -1;
            Native.mgrt_3d_effect(b, textured ? Texture.handle : -1);
        }
    }
}
