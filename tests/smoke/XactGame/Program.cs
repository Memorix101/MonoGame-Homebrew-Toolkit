using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Input;

namespace XactGame
{
    // XACT with the Spacewar sample's project (built by xnapipe from SpaceWar.xap): cues with
    // random variations, a looping music cue, category volume, pause and resume, stop, variables.
    // Prints the cue states at fixed frames; the screen shows the music's state (green playing,
    // yellow paused, grey stopped).
    public class Game1 : Game
    {
        private readonly GraphicsDeviceManager graphics;
        private AudioEngine engine;
        private WaveBank waves;
        private SoundBank sounds;
        private Cue music, fire;
        private int frame;

        public Game1()
        {
            graphics = new GraphicsDeviceManager(this);
            graphics.PreferredBackBufferWidth = 640;
            graphics.PreferredBackBufferHeight = 480;
        }

        protected override void LoadContent()
        {
            engine = new AudioEngine("Content\\Audio\\SpaceWar.xgs");
            waves = new WaveBank(engine, "Content\\Audio\\spacewar.xwb");
            sounds = new SoundBank(engine, "Content\\Audio\\spacewar.xsb");
            music = sounds.GetCue("title_music");
            Console.WriteLine("xact: music " + music.Name + " prepared " + music.IsPrepared + " playing " + music.IsPlaying);
            music.Play();
            fire = sounds.GetCue("tx0_fire");
            fire.Play();
            sounds.PlayCue("menu_select");
            Console.WriteLine("xact: category " + engine.GetCategory("Music").Name + ", global SpeedOfSound " + engine.GetGlobalVariable("SpeedOfSound"));
            try { sounds.GetCue("no_such_cue"); } catch (ArgumentException) { Console.WriteLine("xact: unknown cue: ArgumentException"); }
            try { fire.Play(); } catch (InvalidOperationException) { Console.WriteLine("xact: play twice: InvalidOperationException"); }
        }

        protected override void Update(GameTime gameTime)
        {
            if (GamePad.GetState(PlayerIndex.One).IsButtonDown(Buttons.Start) || Keyboard.GetState().IsKeyDown(Keys.Escape)) Exit();
            engine.Update();
            frame++;
            if (frame == 30) engine.GetCategory("Music").SetVolume(0.5f);
            if (frame == 40) { engine.GetCategory("Music").Pause(); }
            if (frame == 50) Console.WriteLine("xact: frame 50 music playing " + music.IsPlaying + " (category paused)");
            if (frame == 60) engine.GetCategory("Music").Resume();
            if (frame == 70) { music.Pause(); Console.WriteLine("xact: frame 70 music paused " + music.IsPaused); }
            if (frame == 80) { music.Resume(); Console.WriteLine("xact: frame 80 music paused " + music.IsPaused + " playing " + music.IsPlaying); }
            if (frame == 100) for (int i = 0; i < 5; i++) sounds.PlayCue("pdp3_fire");
            if (frame == 120) { music.Stop(AudioStopOptions.Immediate); Console.WriteLine("xact: frame 120 music stopped " + music.IsStopped + " playing " + music.IsPlaying); }
            if (frame == 130) engine.GetCategory("Weapons").Stop(AudioStopOptions.Immediate);
            if (frame == 140) Console.WriteLine("xact: frame 140 fire stopped " + fire.IsStopped);
            base.Update(gameTime);
        }

        protected override void Draw(GameTime gameTime)
        {
            GraphicsDevice.Clear(music.IsPaused ? Color.Gold : music.IsPlaying ? Color.SeaGreen : Color.Gray);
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
