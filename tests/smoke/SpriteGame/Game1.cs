using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace SpriteGame
{
    // Draws the same textures in every SpriteBatch variant, in fixed places of an 800x480 back
    // buffer, so screenshots can be compared with real MonoGame.
    public class Game1 : Game
    {
        private readonly GraphicsDeviceManager graphics;
        private SpriteBatch batch;
        private Texture2D quads, strip;
        private SpriteFont font;
        private Texture2D white, checker, copy;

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
            strip = Content.Load<Texture2D>("strip");
            font = Content.Load<SpriteFont>("font");
            // Textures made at run time: SetData (whole and a rectangle), GetData of a content texture.
            white = new Texture2D(GraphicsDevice, 1, 1);
            white.SetData(new[] { Color.White });
            checker = new Texture2D(GraphicsDevice, 4, 4);
            var cells = new Color[16];
            for (int i = 0; i < 16; i++) cells[i] = ((i % 4) + (i / 4)) % 2 == 0 ? Color.Black : Color.White;
            checker.SetData(cells);
            checker.SetData(0, new Rectangle(1, 1, 2, 2), new[] { Color.Red, Color.Lime, Color.Blue, Color.Yellow }, 0, 4);
            var pixels = new Color[16 * 16];
            quads.GetData(0, new Rectangle(8, 8, 16, 16), pixels, 0, pixels.Length);
            copy = new Texture2D(GraphicsDevice, 16, 16);
            copy.SetData(pixels);
            var raw = new uint[16];
            checker.GetData(raw);
            Console.WriteLine("sprites: checker " + raw[0].ToString("X8") + " " + raw[1].ToString("X8"));
            Console.WriteLine("sprites: loaded " + quads.Width.ToString() + "x" + quads.Height.ToString() + ", " +
                              strip.Width.ToString() + "x" + strip.Height.ToString());
        }

        protected override void Update(GameTime gameTime)
        {
            if (Keyboard.GetState().IsKeyDown(Keys.Escape) || GamePad.GetState(PlayerIndex.One).IsButtonDown(Buttons.Start))
                Exit();
            base.Update(gameTime);
        }

        protected override void Draw(GameTime gameTime)
        {
            GraphicsDevice.Clear(new Color(40, 40, 60));

            // 1. Deferred, default states
            batch.Begin();
            batch.Draw(quads, new Vector2(10, 10), Color.White);                                         // plain
            batch.Draw(quads, new Rectangle(90, 10, 128, 64), Color.White);                              // stretched
            batch.Draw(strip, new Vector2(230, 10), new Rectangle(8, 0, 16, 16), Color.White);          // source rect
            batch.Draw(quads, new Vector2(330, 42), null, Color.White, 0.6f, new Vector2(32, 32), 1f, SpriteEffects.None, 0f);   // rotation + origin
            batch.Draw(quads, new Vector2(400, 10), null, Color.White, 0f, Vector2.Zero, new Vector2(0.5f, 1.5f), SpriteEffects.None, 0f); // scale
            batch.Draw(quads, new Vector2(450, 10), null, Color.White, 0f, Vector2.Zero, 1f, SpriteEffects.FlipHorizontally, 0f);
            batch.Draw(quads, new Vector2(520, 10), null, Color.White, 0f, Vector2.Zero, 1f, SpriteEffects.FlipVertically, 0f);
            batch.Draw(quads, new Vector2(590, 10), Color.Red);                                          // tint
            batch.Draw(quads, new Vector2(660, 10), Color.White * 0.5f);                                 // translucent
            batch.Draw(quads, new Rectangle(730, 42, 64, 64), null, Color.White, -0.4f, new Vector2(32, 32), SpriteEffects.None, 0f);
            batch.End();

            // 2. Depth sorting: drawn in the wrong order, sorted back to front
            batch.Begin(SpriteSortMode.BackToFront, BlendState.AlphaBlend);
            batch.Draw(quads, new Vector2(30, 140), null, Color.Red, 0f, Vector2.Zero, 1f, SpriteEffects.None, 0.1f);
            batch.Draw(quads, new Vector2(50, 160), null, Color.Lime, 0f, Vector2.Zero, 1f, SpriteEffects.None, 0.9f);
            batch.Draw(quads, new Vector2(70, 180), null, Color.Blue, 0f, Vector2.Zero, 1f, SpriteEffects.None, 0.5f);
            batch.End();

            // 3. Transform matrix (a 2D camera) and point sampling
            var camera = Matrix.CreateTranslation(-32, -32, 0) * Matrix.CreateRotationZ(0.25f) *
                         Matrix.CreateScale(2f) * Matrix.CreateTranslation(300, 260, 0);
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, null, null, null, camera);
            batch.Draw(quads, Vector2.Zero, Color.White);
            batch.Draw(strip, new Vector2(70, 0), Color.White);
            batch.End();

            // 4. Additive and immediate
            batch.Begin(SpriteSortMode.Immediate, BlendState.Additive);
            batch.Draw(quads, new Vector2(480, 200), Color.White);
            batch.Draw(quads, new Vector2(510, 230), Color.White);
            batch.End();

            // 5. Source rectangles of a sprite sheet, scaled up with point sampling
            batch.Begin(SpriteSortMode.Deferred, null, SamplerState.PointClamp);
            for (int i = 0; i < 4; i++)
                batch.Draw(strip, new Vector2(600 + i * 40, 300), new Rectangle(i * 8, 0, 8, 16), Color.White, 0f, Vector2.Zero, 4f, SpriteEffects.None, 0f);
            batch.End();

            // 6. Text
            batch.Begin();
            batch.DrawString(font, "SpriteFont: Hello, MonoGame Homebrew Toolkit!", new Vector2(10, 380), Color.White);
            batch.DrawString(font, "two\nlines", new Vector2(10, 410), Color.Yellow);
            batch.DrawString(font, "scaled", new Vector2(120, 405), Color.Cyan, 0f, Vector2.Zero, 1.5f, SpriteEffects.None, 0f);
            var size = font.MeasureString("rotated");
            batch.DrawString(font, "rotated", new Vector2(320, 420), Color.Orange, 0.3f, size / 2, 1f, SpriteEffects.None, 0f);
            batch.DrawString(font, "flipped", new Vector2(420, 400), Color.Pink, 0f, Vector2.Zero, Vector2.One, SpriteEffects.FlipHorizontally, 0f);
            batch.DrawString(font, "size " + ((int)size.X).ToString() + "x" + ((int)size.Y).ToString() + " ~", new Vector2(560, 400), Color.LightGreen);
            batch.End();

            // 7. Textures created at run time
            batch.Begin(SpriteSortMode.Deferred, null, SamplerState.PointClamp);
            batch.Draw(white, new Rectangle(620, 120, 160, 4), Color.Orange);
            batch.Draw(checker, new Vector2(620, 132), null, Color.White, 0f, Vector2.Zero, 16f, SpriteEffects.None, 0f);
            batch.Draw(copy, new Vector2(700, 132), null, Color.White, 0f, Vector2.Zero, 4f, SpriteEffects.None, 0f);
            batch.End();

            base.Draw(gameTime);
        }
    }
}
