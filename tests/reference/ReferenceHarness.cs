// Reference harness: runs a game under real MonoGame (DesktopGL) with a fixed time step and
// saves the back buffer of frame N as a PNG, then exits. Used to produce the expected
// screenshots the translated game is compared with.
//
// Deterministic like the runtime's test mode: every frame is exactly one Update of
// TargetElapsedTime. MonoGame catches up with several Updates after a slow frame (a long
// LoadContent, a busy machine); the harness's Update, which runs in each update step (the
// game's base.Update), clears MonoGame's accumulated time so the catch-up loop stops.
//
//   MGRT_FRAMES=n MGRT_SCREENSHOT=file.png dotnet Game.dll

using System;
using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Mgrt.Reference
{
    public class ReferenceHarness : DrawableGameComponent
    {
        private readonly int frames;
        private readonly string screenshot;
        private int frame;
        private static readonly FieldInfo Accumulated =
            typeof(Game).GetField("_accumulatedElapsedTime", BindingFlags.Instance | BindingFlags.NonPublic);

        public ReferenceHarness(Game game) : base(game)
        {
            int.TryParse(Environment.GetEnvironmentVariable("MGRT_FRAMES"), out frames);
            screenshot = Environment.GetEnvironmentVariable("MGRT_SCREENSHOT");
            game.IsFixedTimeStep = true;
            DrawOrder = int.MaxValue;   // after everything the game draws
        }

        public override void Update(GameTime gameTime)
        {
            Accumulated.SetValue(Game, TimeSpan.Zero);
        }

        public override void Draw(GameTime gameTime)
        {
            frame++;
            if (frames > 0 && frame == frames)
            {
                if (screenshot != null)
                {
                    var pp = GraphicsDevice.PresentationParameters;
                    var data = new Color[pp.BackBufferWidth * pp.BackBufferHeight];
                    GraphicsDevice.GetBackBufferData(data);
                    // the screen shows no alpha (a pixel drawn opaque with alpha 0 is black, not see-through)
                    for (int i = 0; i < data.Length; i++) data[i].A = 255;
                    using (var tex = new Texture2D(GraphicsDevice, pp.BackBufferWidth, pp.BackBufferHeight))
                    using (var f = File.Create(screenshot))
                    {
                        tex.SetData(data);
                        tex.SaveAsPng(f, tex.Width, tex.Height);
                    }
                }
                Game.Exit();
            }
        }
    }
}
