using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace InputGame
{
    // Mouse and pad features. Prints the mouse state whenever it changes, the first pad's
    // capabilities, and whether SetVibration works; A / left click rumbles while held. On a
    // 400x300 back buffer, so a bigger window (MGRT_WINDOW) checks that positions come back
    // in back buffer pixels. Draws a square under the mouse and, top left, a row of squares
    // (green yes, red no): pad connected, A, Back, right stick, left trigger, can vibrate, the
    // last SetVibration succeeded, a mouse button held.
    public class Game1 : Game
    {
        private readonly GraphicsDeviceManager graphics;
        private MouseState last;
        private Texture2D pixel;
        private SpriteBatch batch;
        private int frames;
        private bool rumbling, vibrated;
        private GamePadCapabilities caps;

        public Game1()
        {
            graphics = new GraphicsDeviceManager(this);
            graphics.PreferredBackBufferWidth = 400;
            graphics.PreferredBackBufferHeight = 300;
            IsMouseVisible = true;
        }

        protected override void LoadContent()
        {
            batch = new SpriteBatch(GraphicsDevice);
            pixel = new Texture2D(GraphicsDevice, 1, 1);
            pixel.SetData(new[] { Color.White });
            caps = GamePad.GetCapabilities(PlayerIndex.One);
            Console.WriteLine("input: pad " + caps.IsConnected + " " + caps.GamePadType + " A=" + caps.HasAButton +
                              " Back=" + caps.HasBackButton + " RightX=" + caps.HasRightXThumbStick +
                              " LT=" + caps.HasLeftTrigger + " rumble=" + caps.HasLeftVibrationMotor);
            Console.WriteLine("input: pads " + GamePad.MaximumGamePadCount + ", pad 7 " + GamePad.GetCapabilities(7).IsConnected);
        }

        protected override void Update(GameTime gameTime)
        {
            var pad = GamePad.GetState(PlayerIndex.One);
            var mouse = Mouse.GetState();
            if (pad.IsButtonDown(Buttons.Start) || Keyboard.GetState().IsKeyDown(Keys.Escape)) Exit();

            if (mouse != last)
            {
                Console.WriteLine("input: frame " + frames + " mouse " + mouse.X + "," + mouse.Y + " " + mouse.LeftButton +
                                  " " + mouse.RightButton + " " + mouse.MiddleButton + " wheel " + mouse.ScrollWheelValue);
                last = mouse;
            }
            if (frames == 30)
            {
                Mouse.SetPosition(123, 45);
                Console.WriteLine("input: SetPosition 123,45 -> " + Mouse.GetState().Position);
            }

            bool rumble = pad.IsButtonDown(Buttons.A) || mouse.LeftButton == ButtonState.Pressed;
            if (rumble != rumbling)
            {
                vibrated = GamePad.SetVibration(PlayerIndex.One, rumble ? 1f : 0f, rumble ? 0.25f : 0f);
                Console.WriteLine("input: frame " + frames + " vibration " + (rumble ? "on " : "off ") + vibrated);
                rumbling = rumble;
            }
            frames++;
            base.Update(gameTime);
        }

        protected override void Draw(GameTime gameTime)
        {
            GraphicsDevice.Clear(rumbling ? Color.DarkRed : Color.DarkSlateBlue);
            batch.Begin();
            bool[] flags = { caps.IsConnected, caps.HasAButton, caps.HasBackButton, caps.HasRightXThumbStick,
                             caps.HasLeftTrigger, caps.HasLeftVibrationMotor, vibrated,
                             last.LeftButton == ButtonState.Pressed || last.RightButton == ButtonState.Pressed };
            for (int i = 0; i < flags.Length; i++)
                batch.Draw(pixel, new Rectangle(8 + i * 14, 8, 10, 10), flags[i] ? Color.LimeGreen : Color.Red);
            batch.Draw(pixel, new Rectangle(last.X - 4, last.Y - 4, 9, 9), Color.Yellow);
            batch.End();
            base.Draw(gameTime);
        }
    }

    public static class Program
    {
        public static void Main()
        {
            using (var game = new Game1()) game.Run();
        }
    }
}
