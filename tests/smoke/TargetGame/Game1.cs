using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace TargetGame
{
    // Render targets (2D and 3D into textures, drawn scaled, rotated and as a source rectangle),
    // the scissor rectangle, Clear inside a viewport and GetData of a render target, in fixed
    // places of an 800x480 back buffer, compared with real MonoGame.
    public class Game1 : Game
    {
        private readonly GraphicsDeviceManager graphics;
        private SpriteBatch batch;
        private Texture2D quads;
        private SpriteFont font;
        private RenderTarget2D small, scene, plain;
        private BasicEffect effect;
        private VertexPositionColor[] triangle;
        private string readBack = "";
        private static readonly RasterizerState Scissor = new RasterizerState { CullMode = CullMode.None, ScissorTestEnable = true };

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
            quads = Content.Load<Texture2D>("quads");
            font = Content.Load<SpriteFont>("font");
            small = new RenderTarget2D(GraphicsDevice, 160, 120);
            scene = new RenderTarget2D(GraphicsDevice, 128, 128, false, SurfaceFormat.Color, DepthFormat.Depth24);
            plain = new RenderTarget2D(GraphicsDevice, 64, 64);
            effect = new BasicEffect(GraphicsDevice) { VertexColorEnabled = true };
            triangle = new[]
            {
                new VertexPositionColor(new Vector3(-1, -1, 0), Color.Red),
                new VertexPositionColor(new Vector3(0, 1, 0), Color.Lime),
                new VertexPositionColor(new Vector3(1, -1, 0), Color.Blue),
            };
        }

        protected override void Update(GameTime gameTime)
        {
            if (Keyboard.GetState().IsKeyDown(Keys.Escape) || GamePad.GetState(PlayerIndex.One).IsButtonDown(Buttons.Back))
                Exit();
            base.Update(gameTime);
        }

        protected override void Draw(GameTime gameTime)
        {
            // 0. the back buffer first: does its content survive the render targets?
            GraphicsDevice.Clear(Color.CornflowerBlue);
            batch.Begin();
            batch.Draw(quads, new Vector2(700, 380), Color.White);
            batch.End();

            // 1. 2D into a render target
            GraphicsDevice.SetRenderTarget(small);
            GraphicsDevice.Clear(Color.DarkGreen);
            batch.Begin();
            batch.Draw(quads, new Vector2(8, 8), Color.White);
            batch.Draw(quads, new Rectangle(80, 40, 64, 64), Color.Yellow);
            batch.DrawString(font, "target", new Vector2(4, 90), Color.White);
            batch.End();

            // 2. 3D with depth into another target
            GraphicsDevice.SetRenderTarget(scene);
            GraphicsDevice.Clear(Color.Black);
            GraphicsDevice.DepthStencilState = DepthStencilState.Default;
            GraphicsDevice.RasterizerState = RasterizerState.CullNone;
            GraphicsDevice.BlendState = BlendState.Opaque;
            effect.View = Matrix.CreateLookAt(new Vector3(0, 0, 3), Vector3.Zero, Vector3.Up);
            effect.Projection = Matrix.CreatePerspectiveFieldOfView(MathHelper.PiOver4, 1f, 0.5f, 10f);
            effect.World = Matrix.CreateRotationZ(0.3f);
            effect.CurrentTechnique.Passes[0].Apply();
            GraphicsDevice.DrawUserPrimitives(PrimitiveType.TriangleList, triangle, 0, 1);

            // a target drawn into without Clear (MonoGame fills it at SetRenderTarget: DiscardContents)
            GraphicsDevice.SetRenderTarget(plain);
            batch.Begin();
            batch.Draw(quads, new Vector2(16, 16), null, Color.White, 0f, Vector2.Zero, 0.5f, SpriteEffects.None, 0f);
            batch.End();

            // read back a pixel of the 2D target (the yellow-tinted quad's area)
            {
                var pixels = new Color[4];
                small.GetData(0, new Rectangle(90, 50, 2, 2), pixels, 0, 4);
                if (readBack.Length == 0) Console.WriteLine("targets: read back " + pixels[0].ToString());
                readBack = pixels[0].ToString();
            }

            // 3. the back buffer
            GraphicsDevice.SetRenderTarget(null);   // no Clear: see 0.
            batch.Begin(SpriteSortMode.Deferred, null, SamplerState.PointClamp);
            batch.Draw(small, new Vector2(10, 10), Color.White);                                                  // as is
            batch.Draw(small, new Rectangle(180, 10, 320, 240), Color.White);                                     // scaled 2x
            batch.Draw(small, new Vector2(600, 90), null, Color.White, 0.4f, new Vector2(80, 60), 1f, SpriteEffects.None, 0f); // rotated
            batch.Draw(small, new Vector2(10, 140), new Rectangle(0, 0, 80, 60), Color.White);                    // source rectangle
            batch.Draw(scene, new Vector2(520, 200), Color.White);                                                // the 3D target
            batch.Draw(plain, new Vector2(680, 200), Color.White);                                                // never cleared
            batch.End();

            // 4. scissor: a large sprite cut to a rectangle
            GraphicsDevice.ScissorRectangle = new Rectangle(40, 300, 120, 60);
            batch.Begin(SpriteSortMode.Deferred, null, null, null, Scissor);
            batch.Draw(quads, new Rectangle(0, 260, 240, 160), Color.White);
            batch.End();

            // 5. Clear inside a viewport
            var full = GraphicsDevice.Viewport;
            GraphicsDevice.Viewport = new Viewport(260, 300, 100, 80);
            GraphicsDevice.Clear(Color.Red);
            batch.Begin();
            batch.Draw(quads, new Vector2(10, 10), Color.White);   // relative to the viewport
            batch.End();
            GraphicsDevice.Viewport = full;

            batch.Begin();
            batch.DrawString(font, "read back: " + readBack, new Vector2(400, 440), Color.White);
            batch.End();
            base.Draw(gameTime);
        }
    }
}
