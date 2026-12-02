using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Effects3D
{
    // The built-in effects besides BasicEffect, compared with MonoGame (make effects3d).
    // Top two rows: AlphaTestEffect with each CompareFunction against 128 on a texture whose
    // alpha rises from left to right (0..252 in steps of 4), point sampled. Bottom left: a red
    // quad behind an alpha-tested one, seen through the discarded pixels (they write no
    // depth). Bottom middle: vertex colours and fog. Bottom right: ReferenceAlpha 0 and 255.
    // Below the fog quad: DualTextureEffect, a checker times a grey ramp light map (128 is
    // neutral) with its own texture coordinates; the second also with vertex colours and fog.
    // A vertex with two sets of texture coordinates (DualTextureEffect).
    public struct VertexDual
    {
        public Vector3 Position;
        public Color Color;
        public Vector2 Uv;
        public Vector2 Uv2;

        public static readonly VertexDeclaration Declaration = new VertexDeclaration(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Color, VertexElementUsage.Color, 0),
            new VertexElement(16, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(24, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 1));

        public VertexDual(float x, float y, float z, Color c, float u, float v, float u2, float v2)
        {
            Position = new Vector3(x, y, z);
            Color = c;
            Uv = new Vector2(u, v);
            Uv2 = new Vector2(u2, v2);
        }
    }

    public class Game1 : Game
    {
        private readonly GraphicsDeviceManager graphics;
        private Texture2D ramp, white, checker, lightMap;
        private AlphaTestEffect alphaTest;
        private DualTextureEffect dual;
        private readonly VertexDual[] dualQuad = new VertexDual[6];
        private BasicEffect basic;
        private VertexPositionColorTexture[] quad = new VertexPositionColorTexture[6];

        public Game1()
        {
            graphics = new GraphicsDeviceManager(this);
            graphics.PreferredBackBufferWidth = 800;
            graphics.PreferredBackBufferHeight = 480;
        }

        protected override void LoadContent()
        {
            // 64x16: alpha = 4 * x; colour bands by row so the texture is visible
            var pixels = new Color[64 * 16];
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 64; x++)
                    pixels[y * 64 + x] = new Color(y < 8 ? 255 : 40, 200, y < 8 ? 40 : 255, x * 4);
            ramp = new Texture2D(GraphicsDevice, 64, 16);
            ramp.SetData(pixels);
            white = new Texture2D(GraphicsDevice, 1, 1);
            white.SetData(new[] { Color.White });

            var check = new Color[8 * 8];
            for (int i = 0; i < check.Length; i++)
                check[i] = ((i % 8) / 2 + (i / 8) / 2) % 2 == 0 ? new Color(200, 120, 60) : new Color(60, 120, 200);
            checker = new Texture2D(GraphicsDevice, 8, 8);
            checker.SetData(check);
            var map = new Color[16];
            for (int i = 0; i < 16; i++) map[i] = new Color(i * 16, i * 16, i * 16);
            lightMap = new Texture2D(GraphicsDevice, 16, 1);
            lightMap.SetData(map);
            dual = new DualTextureEffect(GraphicsDevice);
            dual.Texture = checker;
            dual.Texture2 = lightMap;

            alphaTest = new AlphaTestEffect(GraphicsDevice);
            alphaTest.View = Matrix.Identity;
            // pixels: x 0..800, y 0..480, z 0 (near) .. 1 (far)
            alphaTest.Projection = Matrix.CreateOrthographicOffCenter(0, 800, 480, 0, 0, 1);
            basic = new BasicEffect(GraphicsDevice);
            basic.Projection = alphaTest.Projection;
            dual.Projection = alphaTest.Projection;
            basic.TextureEnabled = true;
            basic.Texture = white;
        }

        private void SetQuad(float x, float y, float w, float h, float z, Color c0, Color c1)
        {
            var a = new VertexPositionColorTexture(new Vector3(x, y, -z), c0, new Vector2(0, 0));
            var b = new VertexPositionColorTexture(new Vector3(x + w, y, -z), c1, new Vector2(1, 0));
            var c = new VertexPositionColorTexture(new Vector3(x + w, y + h, -z), c1, new Vector2(1, 1));
            var d = new VertexPositionColorTexture(new Vector3(x, y + h, -z), c0, new Vector2(0, 1));
            quad[0] = a; quad[1] = b; quad[2] = c;
            quad[3] = a; quad[4] = c; quad[5] = d;
        }

        private void SetDualQuad(float x, float y, float w, float h, float z, Color c0, Color c1)
        {
            var a = new VertexDual(x, y, -z, c0, 0, 0, 0, 0.5f);
            var b = new VertexDual(x + w, y, -z, c1, 1, 0, 1, 0.5f);
            var c = new VertexDual(x + w, y + h, -z, c1, 1, 1, 1, 0.5f);
            var d = new VertexDual(x, y + h, -z, c0, 0, 1, 0, 0.5f);
            dualQuad[0] = a; dualQuad[1] = b; dualQuad[2] = c;
            dualQuad[3] = a; dualQuad[4] = c; dualQuad[5] = d;
        }

        private void DrawDual()
        {
            foreach (var pass in dual.CurrentTechnique.Passes)
            {
                pass.Apply();
                GraphicsDevice.DrawUserPrimitives(PrimitiveType.TriangleList, dualQuad, 0, 2, VertexDual.Declaration);
            }
        }

        private void Draw(Effect effect)
        {
            foreach (var pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                GraphicsDevice.DrawUserPrimitives(PrimitiveType.TriangleList, quad, 0, 2);
            }
        }

        protected override void Update(GameTime gameTime)
        {
            if (GamePad.GetState(PlayerIndex.One).IsButtonDown(Buttons.Start) || Keyboard.GetState().IsKeyDown(Keys.Escape)) Exit();
            base.Update(gameTime);
        }

        protected override void Draw(GameTime gameTime)
        {
            GraphicsDevice.Clear(Color.CornflowerBlue);
            GraphicsDevice.BlendState = BlendState.Opaque;
            GraphicsDevice.DepthStencilState = DepthStencilState.Default;
            GraphicsDevice.RasterizerState = RasterizerState.CullNone;
            GraphicsDevice.SamplerStates[0] = SamplerState.PointClamp;

            alphaTest.Texture = ramp;
            alphaTest.ReferenceAlpha = 128;
            var functions = new[] {
                CompareFunction.Always, CompareFunction.Never, CompareFunction.Less, CompareFunction.LessEqual,
                CompareFunction.Equal, CompareFunction.GreaterEqual, CompareFunction.Greater, CompareFunction.NotEqual };
            for (int i = 0; i < functions.Length; i++)
            {
                alphaTest.AlphaFunction = functions[i];
                SetQuad(20 + (i % 4) * 192, 20 + (i / 4) * 110, 176, 90, 0.5f, Color.White, Color.White);
                Draw(alphaTest);
            }

            // depth through discarded pixels: the alpha-tested quad first, in front
            alphaTest.AlphaFunction = CompareFunction.Greater;
            SetQuad(20, 260, 240, 90, 0.2f, Color.White, Color.White);
            Draw(alphaTest);
            basic.DiffuseColor = new Vector3(0.9f, 0.1f, 0.1f);
            SetQuad(60, 280, 160, 160, 0.6f, Color.White, Color.White);
            Draw(basic);

            // vertex colour and fog (fog by depth: 0.3 .. 0.9 of the way)
            alphaTest.VertexColorEnabled = true;
            alphaTest.FogEnabled = true;
            alphaTest.FogColor = new Vector3(0.2f, 0.2f, 0.2f);
            alphaTest.FogStart = 0.0f;
            alphaTest.FogEnd = 1.0f;
            SetQuad(290, 260, 240, 90, 0.7f, Color.Yellow, Color.Magenta);
            Draw(alphaTest);
            alphaTest.FogEnabled = false;
            alphaTest.VertexColorEnabled = false;

            // the ends of ReferenceAlpha
            alphaTest.AlphaFunction = CompareFunction.GreaterEqual;
            alphaTest.ReferenceAlpha = 0;
            SetQuad(560, 260, 220, 60, 0.5f, Color.White, Color.White);
            Draw(alphaTest);
            alphaTest.ReferenceAlpha = 255;
            alphaTest.AlphaFunction = CompareFunction.Less;
            alphaTest.DiffuseColor = new Vector3(0.5f, 0.5f, 1f);
            SetQuad(560, 340, 220, 60, 0.5f, Color.White, Color.White);
            Draw(alphaTest);
            alphaTest.DiffuseColor = Vector3.One;

            // DualTextureEffect: the light map runs left to right, the checker top to bottom
            SetDualQuad(290, 370, 110, 90, 0.5f, Color.White, Color.White);
            DrawDual();
            dual.VertexColorEnabled = true;
            dual.FogEnabled = true;
            dual.FogColor = new Vector3(0.2f, 0.2f, 0.2f);
            dual.FogStart = 0.0f;
            dual.FogEnd = 1.0f;
            SetDualQuad(420, 370, 110, 90, 0.4f, Color.LightGreen, Color.White);
            DrawDual();
            dual.VertexColorEnabled = false;
            dual.FogEnabled = false;

            base.Draw(gameTime);
        }
    }
}
