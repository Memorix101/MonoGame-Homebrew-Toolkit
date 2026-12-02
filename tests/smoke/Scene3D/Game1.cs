using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Scene3D
{
    // A fixed 3D scene drawn with BasicEffect, so screenshots can be compared with real
    // MonoGame: a lit, textured cube from vertex and index buffers, intersecting cubes (depth),
    // vertex colours, a triangle strip, lines, fog, a culled triangle and SpriteBatch text on top.
    public class Game1 : Game
    {
        private readonly GraphicsDeviceManager graphics;
        private SpriteBatch batch;
        private SpriteFont font;
        private Texture2D quads, checker;
        private BasicEffect lit, colored;
        private VertexBuffer cubeVertices;
        private IndexBuffer cubeIndices;
        private VertexPositionColor[] grid, strip, culled;
        private VertexPositionNormalTexture[] floor;
        private int frame;

        public Game1()
        {
            graphics = new GraphicsDeviceManager(this);
            graphics.PreferredBackBufferWidth = 800;
            graphics.PreferredBackBufferHeight = 480;
            Content.RootDirectory = "Content";
        }

        protected override void LoadContent()
        {
            batch = new SpriteBatch(GraphicsDevice);
            font = Content.Load<SpriteFont>("font");
            quads = Content.Load<Texture2D>("quads");
            // opaque 8x8 checker made at run time (the content texture has an alpha-0 border,
            // which MonoGame's GL backend shows through even with BlendState.Opaque)
            checker = new Texture2D(GraphicsDevice, 8, 8);
            var cells = new Color[64];
            for (int i = 0; i < 64; i++)
                cells[i] = ((i % 8) + (i / 8)) % 2 == 0 ? new Color(230, 200, 60) : new Color(40, 60, 160);
            checker.SetData(cells);

            // cube: 6 faces x 4 vertices, outward normals, counter-clockwise when seen from outside
            var v = new VertexPositionNormalTexture[24];
            var idx = new short[36];
            Vector3[] normals = { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ };
            for (int f = 0; f < 6; f++)
            {
                Vector3 n = normals[f];
                Vector3 side1 = new Vector3(n.Y, n.Z, n.X);
                Vector3 side2 = Vector3.Cross(n, side1);
                v[f * 4 + 0] = new VertexPositionNormalTexture((n - side1 - side2) * 0.5f, n, new Vector2(0, 1));
                v[f * 4 + 1] = new VertexPositionNormalTexture((n - side1 + side2) * 0.5f, n, new Vector2(0, 0));
                v[f * 4 + 2] = new VertexPositionNormalTexture((n + side1 + side2) * 0.5f, n, new Vector2(1, 0));
                v[f * 4 + 3] = new VertexPositionNormalTexture((n + side1 - side2) * 0.5f, n, new Vector2(1, 1));
                idx[f * 6 + 0] = (short)(f * 4); idx[f * 6 + 1] = (short)(f * 4 + 1); idx[f * 6 + 2] = (short)(f * 4 + 2);
                idx[f * 6 + 3] = (short)(f * 4); idx[f * 6 + 4] = (short)(f * 4 + 2); idx[f * 6 + 5] = (short)(f * 4 + 3);
            }
            cubeVertices = new VertexBuffer(GraphicsDevice, typeof(VertexPositionNormalTexture), v.Length, BufferUsage.WriteOnly);
            cubeVertices.SetData(v);
            cubeIndices = new IndexBuffer(GraphicsDevice, IndexElementSize.SixteenBits, idx.Length, BufferUsage.WriteOnly);
            cubeIndices.SetData(idx);

            grid = new VertexPositionColor[44];
            for (int i = 0; i <= 10; i++)
            {
                float t = -5 + i;
                grid[i * 4 + 0] = new VertexPositionColor(new Vector3(t, -1, -5), Color.Gray);
                grid[i * 4 + 1] = new VertexPositionColor(new Vector3(t, -1, 5), Color.Gray);
                grid[i * 4 + 2] = new VertexPositionColor(new Vector3(-5, -1, t), Color.DarkGray);
                grid[i * 4 + 3] = new VertexPositionColor(new Vector3(5, -1, t), Color.DarkGray);
            }
            strip = new[]
            {
                new VertexPositionColor(new Vector3(1.5f, 0, 0), Color.Red),
                new VertexPositionColor(new Vector3(1.5f, 1, 0), Color.Yellow),
                new VertexPositionColor(new Vector3(2.5f, 0, 0), Color.Lime),
                new VertexPositionColor(new Vector3(2.5f, 1, 0), Color.Cyan),
                new VertexPositionColor(new Vector3(3.5f, 0, 0), Color.Blue),
                new VertexPositionColor(new Vector3(3.5f, 1, 0), Color.Magenta),
            };
            // one triangle facing the camera (clockwise on screen: drawn), one facing away (culled)
            culled = new[]
            {
                new VertexPositionColor(new Vector3(-3.5f, 1.2f, 0), Color.White),
                new VertexPositionColor(new Vector3(-3.0f, 2.0f, 0), Color.White),
                new VertexPositionColor(new Vector3(-2.5f, 1.2f, 0), Color.White),
                new VertexPositionColor(new Vector3(3.5f, 1.2f, 0), Color.Orange),
                new VertexPositionColor(new Vector3(3.0f, 2.0f, 0), Color.Orange),
                new VertexPositionColor(new Vector3(2.5f, 1.2f, 0), Color.Orange),
            };
            floor = new[]
            {
                new VertexPositionNormalTexture(new Vector3(-6, -1.01f, -30), Vector3.Up, Vector2.Zero),
                new VertexPositionNormalTexture(new Vector3(6, -1.01f, -30), Vector3.Up, Vector2.Zero),
                new VertexPositionNormalTexture(new Vector3(-6, -1.01f, 5), Vector3.Up, Vector2.Zero),
                new VertexPositionNormalTexture(new Vector3(6, -1.01f, 5), Vector3.Up, Vector2.Zero),
            };

            lit = new BasicEffect(GraphicsDevice);
            Console.WriteLine("scene3d: light0 " + lit.DirectionalLight0.Enabled + " " + lit.DirectionalLight0.Direction +
                              " " + lit.DirectionalLight0.DiffuseColor + " " + lit.DirectionalLight0.SpecularColor +
                              " light1 " + lit.DirectionalLight1.Enabled + " " + lit.DirectionalLight1.Direction +
                              " " + lit.DirectionalLight1.DiffuseColor + " specular " + lit.SpecularColor + " " + lit.SpecularPower +
                              " fog " + lit.FogStart + ".." + lit.FogEnd);
            lit.EnableDefaultLighting();
            colored = new BasicEffect(GraphicsDevice) { VertexColorEnabled = true };
        }

        protected override void Update(GameTime gameTime)
        {
            if (Keyboard.GetState().IsKeyDown(Keys.Escape) || GamePad.GetState(PlayerIndex.One).IsButtonDown(Buttons.Back))
                Exit();
            frame++;
            base.Update(gameTime);
        }

        protected override void Draw(GameTime gameTime)
        {
            GraphicsDevice.Clear(Color.CornflowerBlue);
            GraphicsDevice.DepthStencilState = DepthStencilState.Default;
            GraphicsDevice.BlendState = BlendState.Opaque;
            GraphicsDevice.RasterizerState = RasterizerState.CullCounterClockwise;
            GraphicsDevice.SamplerStates[0] = SamplerState.LinearWrap;

            var view = Matrix.CreateLookAt(new Vector3(0, 2.5f, 7), new Vector3(0, 0, 0), Vector3.Up);
            var projection = Matrix.CreatePerspectiveFieldOfView(MathHelper.PiOver4, GraphicsDevice.Viewport.AspectRatio, 0.5f, 60f);
            float angle = frame * 0.03f;

            // floor with fog, lit without texture
            lit.View = view;
            lit.Projection = projection;
            lit.World = Matrix.Identity;
            lit.TextureEnabled = false;
            lit.DiffuseColor = new Vector3(0.3f, 0.6f, 0.3f);
            lit.FogEnabled = true;
            lit.FogColor = Color.CornflowerBlue.ToVector3();
            lit.FogStart = 5;
            lit.FogEnd = 25;
            lit.CurrentTechnique.Passes[0].Apply();
            GraphicsDevice.DrawUserPrimitives(PrimitiveType.TriangleStrip, floor, 0, 2);
            lit.FogEnabled = false;

            // grid lines over the floor
            colored.View = view;
            colored.Projection = projection;
            colored.World = Matrix.Identity;
            colored.CurrentTechnique.Passes[0].Apply();
            GraphicsDevice.DrawUserPrimitives(PrimitiveType.LineList, grid, 0, grid.Length / 2);

            // textured, lit cube from buffers, and a second one intersecting it
            GraphicsDevice.SetVertexBuffer(cubeVertices);
            GraphicsDevice.Indices = cubeIndices;
            lit.TextureEnabled = true;
            lit.Texture = checker;
            lit.DiffuseColor = Vector3.One;
            lit.World = Matrix.CreateRotationY(angle) * Matrix.CreateRotationX(0.4f) * Matrix.CreateScale(1.6f) * Matrix.CreateTranslation(-1.2f, 0.2f, 0);
            foreach (EffectPass pass in lit.CurrentTechnique.Passes)
            {
                pass.Apply();
                GraphicsDevice.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, 24, 0, 12);
            }
            lit.TextureEnabled = false;
            lit.DiffuseColor = new Vector3(0.9f, 0.3f, 0.2f);
            lit.World = Matrix.CreateRotationZ(0.5f) * Matrix.CreateTranslation(-0.4f, 0.1f, 0.3f);
            lit.CurrentTechnique.Passes[0].Apply();
            GraphicsDevice.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, 24, 0, 12);

            // vertex colours: a strip and two triangles of which one is culled
            colored.World = Matrix.CreateRotationY(-0.3f);
            colored.CurrentTechnique.Passes[0].Apply();
            GraphicsDevice.DrawUserPrimitives(PrimitiveType.TriangleStrip, strip, 0, 4);
            colored.World = Matrix.Identity;
            colored.CurrentTechnique.Passes[0].Apply();
            GraphicsDevice.DrawUserPrimitives(PrimitiveType.TriangleList, culled, 0, 2);

            // translucent quad in front (alpha blend, depth read)
            GraphicsDevice.BlendState = BlendState.AlphaBlend;
            GraphicsDevice.DepthStencilState = DepthStencilState.DepthRead;
            colored.Alpha = 0.5f;
            colored.World = Matrix.CreateTranslation(0.5f, -0.5f, 1.5f);
            colored.CurrentTechnique.Passes[0].Apply();
            GraphicsDevice.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, strip, 0, 4, new short[] { 0, 1, 2, 2, 1, 3 }, 0, 2);
            colored.Alpha = 1f;

            batch.Begin();
            batch.DrawString(font, "BasicEffect: lighting, texture, vertex colours, fog, depth", new Vector2(10, 10), Color.White);
            batch.End();

            base.Draw(gameTime);
        }
    }
}
