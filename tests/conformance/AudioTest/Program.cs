using System;
using System.IO;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Media;

namespace AudioTest
{
    // The parts of the audio API whose results do not depend on timing or on the sound
    // hardware: sizes and durations, argument checks, instance states, buffer queues of
    // DynamicSoundEffectInstance before they play, SongCollection and the empty MediaQueue.
    // Compared with the same program on .NET with MonoGame 3.5 (make conformance-audio).
    public static class Program
    {
        static void Line(string s) { Console.WriteLine(s); }

        // (GetType().Name: reflection names are not translated yet)
        static string Kind(Exception e)
        {
            if (e is ArgumentOutOfRangeException) return "ArgumentOutOfRangeException";
            if (e is ArgumentNullException) return "ArgumentNullException";
            if (e is ArgumentException) return "ArgumentException";
            if (e is ObjectDisposedException) return "ObjectDisposedException";
            if (e is InvalidOperationException) return "InvalidOperationException";
            return "Exception";
        }

        static void Try(string what, Action a)
        {
            try { a(); Line(what + ": ok"); }
            catch (Exception e) { Line(what + ": " + Kind(e)); }
        }

        static byte[] Wave(int rate, int channels, int bits, int frames)
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            int block = channels * bits / 8;
            w.Write(new[] { 'R', 'I', 'F', 'F' });
            w.Write(36 + frames * block);
            w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
            w.Write(16);
            w.Write((short)1);
            w.Write((short)channels);
            w.Write(rate);
            w.Write(rate * block);
            w.Write((short)block);
            w.Write((short)bits);
            w.Write(new[] { 'd', 'a', 't', 'a' });
            w.Write(frames * block);
            for (int i = 0; i < frames * block; i++) w.Write((byte)(i * 7));
            w.Flush();
            return ms.ToArray();
        }

        public static int Main()
        {
            Line("duration 44100 stereo 176400: " + SoundEffect.GetSampleDuration(176400, 44100, AudioChannels.Stereo).Ticks);
            Line("duration 22050 mono 1000: " + SoundEffect.GetSampleDuration(1000, 22050, AudioChannels.Mono).Ticks);
            Line("duration 0: " + SoundEffect.GetSampleDuration(0, 48000, AudioChannels.Mono).Ticks);
            Line("size 1s 44100 stereo: " + SoundEffect.GetSampleSizeInBytes(TimeSpan.FromSeconds(1), 44100, AudioChannels.Stereo));
            Line("size 250ms 22050 mono: " + SoundEffect.GetSampleSizeInBytes(TimeSpan.FromMilliseconds(250), 22050, AudioChannels.Mono));
            Line("size 10ms 11025 stereo: " + SoundEffect.GetSampleSizeInBytes(TimeSpan.FromMilliseconds(10), 11025, AudioChannels.Stereo));
            Try("duration negative", () => SoundEffect.GetSampleDuration(-1, 44100, AudioChannels.Mono));
            Try("duration rate 4000", () => SoundEffect.GetSampleDuration(100, 4000, AudioChannels.Mono));
            Try("size rate 96000", () => SoundEffect.GetSampleSizeInBytes(TimeSpan.FromSeconds(1), 96000, AudioChannels.Mono));

            var pcm = new byte[22050 * 2];
            for (int i = 0; i < pcm.Length; i++) pcm[i] = (byte)(i * 13);
            var effect = new SoundEffect(pcm, 22050, AudioChannels.Mono);
            Line("effect duration: " + effect.Duration.Ticks);
            var part = new SoundEffect(pcm, 400, 8000, 22050, AudioChannels.Stereo, 0, 0);
            Line("part duration: " + part.Duration.Ticks);
            Try("effect null", () => new SoundEffect(null, 22050, AudioChannels.Mono));
            Try("effect odd count", () => new SoundEffect(pcm, 0, 3, 22050, AudioChannels.Mono, 0, 0));
            Try("effect past end", () => new SoundEffect(pcm, 100, pcm.Length, 22050, AudioChannels.Mono, 0, 0));

            var inst = effect.CreateInstance();
            Line("instance: " + inst.State + " " + inst.Volume + " " + inst.Pitch + " " + inst.Pan + " " + inst.IsLooped);
            inst.IsLooped = true;
            inst.Volume = 0.5f;
            inst.Pitch = -0.25f;
            inst.Pan = 1f;
            Line("instance set: " + inst.IsLooped + " " + inst.Volume + " " + inst.Pitch + " " + inst.Pan);
            Try("volume 2", () => inst.Volume = 2f);
            inst.Dispose();
            Line("instance disposed: " + inst.IsDisposed);

            var wav = SoundEffect.FromStream(new MemoryStream(Wave(11025, 2, 16, 5513)));
            Line("wave 16 bit duration: " + wav.Duration.Ticks);
            var wav8 = SoundEffect.FromStream(new MemoryStream(Wave(8000, 1, 8, 4000)));
            Line("wave 8 bit duration: " + wav8.Duration.Ticks);

            var dyn = new DynamicSoundEffectInstance(16000, AudioChannels.Stereo);
            Line("dynamic: " + dyn.State + " " + dyn.PendingBufferCount + " " + dyn.IsLooped);
            Line("dynamic duration 6400: " + dyn.GetSampleDuration(6400).Ticks);
            Line("dynamic size 100ms: " + dyn.GetSampleSizeInBytes(TimeSpan.FromMilliseconds(100)));
            var buf = new byte[6400];
            dyn.SubmitBuffer(buf);
            dyn.SubmitBuffer(buf, 0, 3200);
            Line("dynamic queued: " + dyn.PendingBufferCount);
            Try("dynamic odd", () => dyn.SubmitBuffer(buf, 0, 6));
            Try("dynamic empty", () => dyn.SubmitBuffer(new byte[0]));
            Try("dynamic loop", () => dyn.IsLooped = true);
            Try("dynamic rate", () => new DynamicSoundEffectInstance(100, AudioChannels.Mono));
            dyn.Dispose();
            Try("dynamic disposed", () => dyn.SubmitBuffer(buf));

            // BufferNeeded right after Play (no buffer can have finished yet).
            foreach (int primed in new[] { 0, 2, 3 })
            {
                var stream = new DynamicSoundEffectInstance(22050, AudioChannels.Mono);
                int events = 0;
                stream.BufferNeeded += (s, a) => events++;
                for (int i = 0; i < primed; i++) stream.SubmitBuffer(new byte[22050]);
                Microsoft.Xna.Framework.FrameworkDispatcher.Update();
                int beforePlay = events;
                stream.Play();
                int afterPlay = events;
                Microsoft.Xna.Framework.FrameworkDispatcher.Update();
                int first = events;
                Microsoft.Xna.Framework.FrameworkDispatcher.Update();
                Line("needed " + primed + ": " + beforePlay + " " + afterPlay + " " + first + " " + events + " " + stream.State + " " + stream.PendingBufferCount);
                stream.Pause();
                Microsoft.Xna.Framework.FrameworkDispatcher.Update();
                Line("paused " + primed + ": " + events + " " + stream.State + " " + stream.PendingBufferCount);
                stream.Stop();
                Line("stopped " + primed + ": " + stream.State + " " + stream.PendingBufferCount);
                stream.Dispose();
            }

            Line("queue: " + MediaPlayer.Queue.ActiveSongIndex + " " + (MediaPlayer.Queue.ActiveSong == null));
            Line("player: " + MediaPlayer.State + " " + MediaPlayer.IsRepeating + " " + MediaPlayer.IsShuffled + " " + MediaPlayer.Volume);
            return 0;
        }
    }
}
