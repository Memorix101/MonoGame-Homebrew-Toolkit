using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace EnvMap3D
{
    // EnvironmentMapEffect against MonoGame (make envmap3d): three spheres reflecting a cube map
    // made with TextureCube.SetData (each face its own colours, with a gradient and a grid).
    // Left: the defaults (fresnel 1, amount 1). Middle: no fresnel, amount 0.5,
    // EnvironmentMapSpecular. Right: fog, and a cube map from the content pipeline (sky.dds,
    // make_sky.py). Default lighting, a light grey checker texture.
    public class Game1 : Game
    {
        private readonly GraphicsDeviceManager graphics;
        private EnvironmentMapEffect effect;
        private TextureCube cube, sky;
        private Texture2D checker;
        private VertexPositionNormalTexture[] vertices;
        private short[] indices;

        public Game1()
        {
            graphics = new GraphicsDeviceManager(this);
            graphics.PreferredBackBufferWidth = 800;
            graphics.PreferredBackBufferHeight = 480;
            Content.RootDirectory = "Content";
        }

        protected override void LoadContent()
        {
            sky = Content.Load<TextureCube>("sky");
            const int size = 32;
            cube = new TextureCube(GraphicsDevice, size, false, SurfaceFormat.Color);
            var bases = new[] { new Color(220, 60, 60), new Color(60, 200, 200), new Color(80, 200, 80),
                                new Color(200, 80, 200), new Color(70, 90, 230), new Color(230, 200, 60) };
            var face = new Color[size * size];
            for (int f = 0; f < 6; f++)
            {
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float k = 0.5f + 0.5f * y / (size - 1);
                        var c = bases[f];
                        bool grid = x % 8 == 0 || y % 8 == 0;
                        face[y * size + x] = grid ? Color.White : new Color((int)(c.R * k), (int)(c.G * k), (int)(c.B * k));
                    }
                cube.SetData((CubeMapFace)f, face);
            }
            var pixels = new Color[4 * 4];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = ((i % 4) + (i / 4)) % 2 == 0 ? new Color(230, 230, 230) : new Color(170, 170, 170);
            checker = new Texture2D(GraphicsDevice, 4, 4);
            checker.SetData(pixels);

            // a UV sphere of radius 1
            const int rings = 16, segments = 24;
            vertices = new VertexPositionNormalTexture[(rings + 1) * (segments + 1)];
            for (int r = 0; r <= rings; r++)
                for (int s = 0; s <= segments; s++)
                {
                    float theta = MathHelper.Pi * r / rings, phi = MathHelper.TwoPi * s / segments;
                    var n = new Vector3((float)(Math.Sin(theta) * Math.Cos(phi)), (float)Math.Cos(theta), (float)(Math.Sin(theta) * Math.Sin(phi)));
                    vertices[r * (segments + 1) + s] = new VertexPositionNormalTexture(n, n, new Vector2((float)s / segments * 4, (float)r / rings * 2));
                }
            indices = new short[rings * segments * 6];
            int k2 = 0;
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < segments; s++)
                {
                    short a = (short)(r * (segments + 1) + s), b = (short)(a + segments + 1);
                    indices[k2++] = a; indices[k2++] = (short)(a + 1); indices[k2++] = b;
                    indices[k2++] = (short)(a + 1); indices[k2++] = (short)(b + 1); indices[k2++] = b;
                }

            effect = new EnvironmentMapEffect(GraphicsDevice);
            effect.EnableDefaultLighting();
            effect.Texture = checker;
            effect.EnvironmentMap = cube;
            effect.View = Matrix.CreateLookAt(new Vector3(0, 0.8f, 6), Vector3.Zero, Vector3.Up);
            effect.Projection = Matrix.CreatePerspectiveFieldOfView(MathHelper.PiOver4, 800f / 480f, 0.5f, 50f);
            effect.FogColor = new Vector3(0.39f, 0.58f, 0.93f);
            effect.FogStart = 5.0f;
            effect.FogEnd = 7.5f;
        }

        protected override void Update(GameTime gameTime)
        {
            if (GamePad.GetState(PlayerIndex.One).IsButtonDown(Buttons.Start) || Keyboard.GetState().IsKeyDown(Keys.Escape)) Exit();
            base.Update(gameTime);
        }

        private void DrawSphere(float x)
        {
            effect.World = Matrix.CreateRotationY(0.3f) * Matrix.CreateTranslation(x, 0, 0);
            foreach (var pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                GraphicsDevice.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, vertices, 0, vertices.Length, indices, 0, indices.Length / 3);
            }
        }

        protected override void Draw(GameTime gameTime)
        {
            GraphicsDevice.Clear(Color.CornflowerBlue);
            GraphicsDevice.BlendState = BlendState.Opaque;
            GraphicsDevice.DepthStencilState = DepthStencilState.Default;
            GraphicsDevice.RasterizerState = RasterizerState.CullNone;
            GraphicsDevice.SamplerStates[0] = SamplerState.PointWrap;

            effect.FresnelFactor = 1; effect.EnvironmentMapAmount = 1; effect.EnvironmentMapSpecular = Vector3.Zero; effect.FogEnabled = false;
            DrawSphere(-2.4f);
            effect.FresnelFactor = 0; effect.EnvironmentMapAmount = 0.5f; effect.EnvironmentMapSpecular = new Vector3(0.3f, 0.3f, 0.2f);
            DrawSphere(0);
            effect.FresnelFactor = 1; effect.EnvironmentMapAmount = 1; effect.EnvironmentMapSpecular = Vector3.Zero; effect.FogEnabled = true;
            effect.EnvironmentMap = sky;
            DrawSphere(2.4f);
            effect.EnvironmentMap = cube;
            base.Draw(gameTime);
        }
    }
}
