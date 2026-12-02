using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace HelloGame
{
    // Clears the screen; A / Space turns it red, the left stick or the arrow keys tint it,
    // Start / Escape quits. Prints input changes to the console.
    public class Game1 : Game
    {
        private readonly GraphicsDeviceManager graphics;
        private Color clearColor = Color.CornflowerBlue;
        private Buttons lastButtons;
        private int frames;

        public Game1()
        {
            graphics = new GraphicsDeviceManager(this);
            graphics.PreferredBackBufferWidth = 640;
            graphics.PreferredBackBufferHeight = 480;
        }

        protected override void Initialize()
        {
            Console.WriteLine("hello: initialize");
            // Added in reverse order: Update must still run them by UpdateOrder.
            Components.Add(new Ticker(this, "second", 2));
            Components.Add(new Ticker(this, "first", 1));
            base.Initialize();
        }

        protected override void Update(GameTime gameTime)
        {
            GamePadState pad = GamePad.GetState(PlayerIndex.One);
            KeyboardState keys = Keyboard.GetState();

            if (pad.IsButtonDown(Buttons.Start) || keys.IsKeyDown(Keys.Escape))
                Exit();

            Buttons now = 0;
            foreach (Buttons b in new[] { Buttons.A, Buttons.B, Buttons.X, Buttons.Y, Buttons.Start, Buttons.DPadUp,
                                          Buttons.DPadDown, Buttons.DPadLeft, Buttons.DPadRight, Buttons.LeftThumbstickLeft,
                                          Buttons.LeftThumbstickRight, Buttons.LeftThumbstickUp, Buttons.LeftThumbstickDown })
                if (pad.IsButtonDown(b)) now |= b;
            if (now != lastButtons)
            {
                Console.WriteLine("hello: pad buttons " + ((int)now).ToString());
                lastButtons = now;
            }

            float tint = pad.ThumbSticks.Left.X;
            if (keys.IsKeyDown(Keys.Left)) tint = -1f;
            if (keys.IsKeyDown(Keys.Right)) tint = 1f;

            if (pad.IsButtonDown(Buttons.A) || keys.IsKeyDown(Keys.Space))
                clearColor = Color.Red;
            else
                clearColor = new Color(100 + (int)(tint * 100f), 149, 237);

            frames++;
            if (frames == 60)
                Console.WriteLine("hello: 60 frames, total " + ((int)gameTime.TotalGameTime.TotalMilliseconds).ToString() + " ms");
            base.Update(gameTime);
        }

        protected override void Draw(GameTime gameTime)
        {
            GraphicsDevice.Clear(clearColor);
            base.Draw(gameTime);
        }
    }

    // A component that reports its first update, to check the order of components.
    public class Ticker : GameComponent
    {
        private readonly string name;
        private bool reported;

        public Ticker(Game game, string name, int order) : base(game)
        {
            this.name = name;
            UpdateOrder = order;
        }

        public override void Initialize()
        {
            Console.WriteLine("hello: component " + name + " initialize");
            base.Initialize();
        }

        public override void Update(GameTime gameTime)
        {
            if (!reported)
            {
                Console.WriteLine("hello: component " + name + " update");
                reported = true;
            }
        }
    }

    public static class Program
    {
        [STAThread]
        static void Main()
        {
            using (var game = new Game1())
                game.Run();
        }
    }
}
