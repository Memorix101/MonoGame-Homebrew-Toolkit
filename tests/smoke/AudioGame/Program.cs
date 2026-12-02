using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace AudioGame
{
    // Sound the game makes itself. A DynamicSoundEffectInstance plays a tone, generated in
    // BufferNeeded in buffers of 1/20 s; up/down change the pitch of the tone (its frequency,
    // not the instance's Pitch), left/right pan it. A (Space) plays a chime, a SoundEffect
    // built from PCM at start; B (P) pauses and resumes the tone; Start (Escape) quits.
    // The screen shows the tone: its colour is the frequency, its brightness the pending
    // buffers. Prints the buffer counts once a second.
    public class Game1 : Game
    {
        private const int Rate = 22050;
        private const int BufferFrames = Rate / 20;

        private readonly GraphicsDeviceManager graphics;
        private DynamicSoundEffectInstance tone;
        private SoundEffect chime;
        private readonly byte[] buffer = new byte[BufferFrames * 4];
        private double phase, frequency = 330.0;
        private float pan;
        private int submitted, frames;
        private GamePadState lastPad;
        private KeyboardState lastKeys;

        public Game1()
        {
            graphics = new GraphicsDeviceManager(this);
            graphics.PreferredBackBufferWidth = 640;
            graphics.PreferredBackBufferHeight = 480;
        }

        protected override void LoadContent()
        {
            // The chime: two decaying sines, mono 16-bit.
            var pcm = new byte[Rate / 2 * 2];
            for (int i = 0; i < pcm.Length / 2; i++)
            {
                double t = (double)i / Rate;
                double v = (Math.Sin(2 * Math.PI * 880 * t) + 0.5 * Math.Sin(2 * Math.PI * 1320 * t)) * Math.Exp(-6 * t) * 0.4;
                short s = (short)(v * short.MaxValue);
                pcm[2 * i] = (byte)s;
                pcm[2 * i + 1] = (byte)(s >> 8);
            }
            chime = new SoundEffect(pcm, Rate, AudioChannels.Mono);
            Console.WriteLine("audio: chime " + ((int)chime.Duration.TotalMilliseconds).ToString() + " ms");

            tone = new DynamicSoundEffectInstance(Rate, AudioChannels.Stereo);
            tone.BufferNeeded += (sender, args) => Submit();
            tone.Volume = 0.5f;
            Submit();
            Submit();
            tone.Play();
        }

        // A sine at `frequency`, stereo, with the phase carried over so buffers join smoothly.
        private void Submit()
        {
            double step = 2 * Math.PI * frequency / Rate;
            for (int i = 0; i < BufferFrames; i++)
            {
                short s = (short)(Math.Sin(phase) * 0.3 * short.MaxValue);
                phase += step;
                for (int c = 0; c < 2; c++)
                {
                    buffer[4 * i + 2 * c] = (byte)s;
                    buffer[4 * i + 2 * c + 1] = (byte)(s >> 8);
                }
            }
            if (phase > 2 * Math.PI) phase %= 2 * Math.PI;
            tone.SubmitBuffer(buffer);
            submitted++;
        }

        private static bool Pressed(bool now, bool before) { return now && !before; }

        protected override void Update(GameTime gameTime)
        {
            var pad = GamePad.GetState(PlayerIndex.One);
            var keys = Keyboard.GetState();
            if (pad.IsButtonDown(Buttons.Start) || keys.IsKeyDown(Keys.Escape)) Exit();

            if (pad.IsButtonDown(Buttons.DPadUp) || keys.IsKeyDown(Keys.Up)) frequency = Math.Min(frequency * 1.02, 1760.0);
            if (pad.IsButtonDown(Buttons.DPadDown) || keys.IsKeyDown(Keys.Down)) frequency = Math.Max(frequency / 1.02, 110.0);
            if (pad.IsButtonDown(Buttons.DPadLeft) || keys.IsKeyDown(Keys.Left)) pan = Math.Max(pan - 0.05f, -1f);
            if (pad.IsButtonDown(Buttons.DPadRight) || keys.IsKeyDown(Keys.Right)) pan = Math.Min(pan + 0.05f, 1f);
            tone.Pan = pan;

            if (Pressed(pad.IsButtonDown(Buttons.A), lastPad.IsButtonDown(Buttons.A)) || Pressed(keys.IsKeyDown(Keys.Space), lastKeys.IsKeyDown(Keys.Space)))
                chime.Play();
            if (Pressed(pad.IsButtonDown(Buttons.B), lastPad.IsButtonDown(Buttons.B)) || Pressed(keys.IsKeyDown(Keys.P), lastKeys.IsKeyDown(Keys.P)))
            {
                if (tone.State == SoundState.Playing) tone.Pause(); else tone.Resume();
            }
            lastPad = pad;
            lastKeys = keys;

            frames++;
            if (frames % 60 == 0)
                Console.WriteLine("audio: frame " + frames.ToString() + " submitted " + submitted.ToString() + " pending " + tone.PendingBufferCount.ToString() + " " + tone.State);
            base.Update(gameTime);
        }

        protected override void Draw(GameTime gameTime)
        {
            float hue = (float)((frequency - 110.0) / (1760.0 - 110.0));
            float light = 0.4f + 0.2f * tone.PendingBufferCount;
            GraphicsDevice.Clear(new Color(hue * light, 0.3f * light, (1f - hue) * light));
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
