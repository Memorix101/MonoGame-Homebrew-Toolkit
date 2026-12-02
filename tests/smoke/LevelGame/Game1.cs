using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace LevelGame
{
    // A level from a game's own importer, processor, writer and reader (make level): drawn tile
    // by tile from its sheet (4 tiles of 16x16 in a row), at its origin, tinted.
    public class Game1 : Game
    {
        private readonly GraphicsDeviceManager graphics;
        private SpriteBatch batch;
        private Level level;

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
            level = Content.Load<Level>("Levels/level1");
            Console.WriteLine("level: " + level.Name + " " + level.Width + "x" + level.Height + " sheet " + level.Sheet.Width + "x" + level.Sheet.Height);
        }

        protected override void Update(GameTime gameTime)
        {
            if (GamePad.GetState(PlayerIndex.One).IsButtonDown(Buttons.Start) || Keyboard.GetState().IsKeyDown(Keys.Escape)) Exit();
            base.Update(gameTime);
        }

        protected override void Draw(GameTime gameTime)
        {
            GraphicsDevice.Clear(Color.CornflowerBlue);
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, null, null);
            for (int y = 0; y < level.Height; y++)
                for (int x = 0; x < level.Width; x++)
                {
                    int tile = level.Tiles[y * level.Width + x];
                    if (tile < 0) continue;
                    batch.Draw(level.Sheet, new Rectangle((int)level.Origin.X + x * 32, (int)level.Origin.Y + y * 32, 32, 32),
                               new Rectangle(tile * 16, 0, 16, 16), level.Tint);
                }
            batch.End();
            base.Draw(gameTime);
        }
    }
}
