// XACT (XNA 4.0 / MonoGame 3.5 API): AudioEngine, WaveBank, SoundBank, Cue, AudioCategory.
//
// xnapipe reads the game's XACT project (.xap, tools/xnapipe/Xact.cs) into the files the game
// opens: the .xgs holds the whole project, the .xwb/.xsb name their bank, and each wave is a
// sound asset. Playback goes through SoundEffectInstance:
//   volume  sound + track + the event's volume variation + RPC curves, in hundredths of a dB,
//           times the category's (its own volume, SetVolume, its parents')
//   pitch   sound + the event's pitch variation + RPC curves, in cents (SoundEffect: octaves)
//   cues    pick one of their sounds, events one of their waves, by the variation type
//           (ordered, ordered from a random start, random, random without repeating; shuffle and
//           interactive are taken as random without repeating)
//   loops   loop count 255 plays forever, n plays n + 1 times
// Variables (cue and global) and RPC curves for volume and pitch work; other RPC properties,
// events other than Play Wave, timestamps, instance limits, fades and DSP effects are not
// done. AudioEngine.Update advances the cues, as in XNA.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Microsoft.Xna.Framework.Audio
{
    public enum AudioStopOptions { AsAuthored = 0, Immediate = 1 }

    internal sealed class XactCategory
    {
        public string Name;
        public int Parent;
        public int Volume;               // hundredths of a dB
        public float UserVolume = 1f;    // AudioCategory.SetVolume
        public bool Paused;
    }

    internal sealed class XactVariable
    {
        public string Name;
        public float Initial, Min, Max;
        public bool Global;
    }

    internal sealed class XactCurve
    {
        public int Property;             // 0 volume, 1 pitch
        public string Variable;
        public float[] X, Y;

        public float Evaluate(float x)
        {
            if (X.Length == 0) return 0;
            if (x <= X[0]) return Y[0];
            for (int i = 1; i < X.Length; i++)
                if (x <= X[i])
                {
                    float t = X[i] == X[i - 1] ? 1f : (x - X[i - 1]) / (X[i] - X[i - 1]);
                    return Y[i - 1] + (Y[i] - Y[i - 1]) * t;
                }
            return Y[Y.Length - 1];
        }
    }

    internal sealed class XactEvent
    {
        public int LoopCount;
        public bool PitchVariation, VolumeVariation;
        public int PitchMin, PitchMax, VolumeMin, VolumeMax;
        public int VariationType;
        public int[] Bank, Wave, Weight;
        public int Last = -1;
    }

    internal sealed class XactTrack
    {
        public int Volume;
        public XactEvent[] Events;
    }

    internal sealed class XactSound
    {
        public string Name;
        public int Volume, Pitch, Category;
        public int[] Rpcs;
        public XactTrack[] Tracks;
    }

    internal sealed class XactCueData
    {
        public string Name;
        public int VariationType;
        public int[] Sound, Weight;
        public int Last = -1;
    }

    internal sealed class XactSoundBankData
    {
        public string Name;
        public XactSound[] Sounds;
        public XactCueData[] Cues;
    }

    public class AudioEngine : IDisposable
    {
        public const int ContentVersion = 46;

        internal readonly List<XactCategory> categories = new List<XactCategory>();
        internal readonly List<XactVariable> variables = new List<XactVariable>();
        internal readonly List<XactCurve[]> rpcs = new List<XactCurve[]>();
        internal readonly List<string> waveBankNames = new List<string>();
        internal readonly List<string[]> waveAssets = new List<string[]>();
        internal readonly List<SoundEffect[]> waves = new List<SoundEffect[]>();
        internal readonly List<XactSoundBankData> soundBanks = new List<XactSoundBankData>();
        internal readonly List<Cue> active = new List<Cue>();
        internal readonly Random random = new Random();
        private readonly float[] globals;

        public AudioEngine(string settingsFile) : this(settingsFile, TimeSpan.Zero, "") { }

        public AudioEngine(string settingsFile, TimeSpan lookAheadTime, string rendererId)
        {
            if (string.IsNullOrEmpty(settingsFile)) throw new ArgumentNullException("settingsFile");
            using (var stream = TitleContainer.OpenStream(settingsFile))
            {
                var r = new BinaryReader(stream, Encoding.UTF8);
                if (Encoding.ASCII.GetString(r.ReadBytes(7)) != "MGXACT1")
                    throw new ArgumentException("Not an XACT project built by xnapipe: " + settingsFile);
                int n = r.ReadInt32();
                for (int i = 0; i < n; i++)
                    categories.Add(new XactCategory { Name = r.ReadString(), Parent = r.ReadInt32(), Volume = r.ReadInt32() });
                n = r.ReadInt32();
                for (int i = 0; i < n; i++)
                    variables.Add(new XactVariable { Name = r.ReadString(), Initial = r.ReadSingle(), Min = r.ReadSingle(), Max = r.ReadSingle(), Global = r.ReadBoolean() });
                n = r.ReadInt32();
                for (int i = 0; i < n; i++)
                {
                    r.ReadString();
                    var curves = new XactCurve[r.ReadInt32()];
                    for (int c = 0; c < curves.Length; c++)
                    {
                        var curve = new XactCurve { Property = r.ReadInt32(), Variable = r.ReadString() };
                        int points = r.ReadInt32();
                        curve.X = new float[points];
                        curve.Y = new float[points];
                        for (int p = 0; p < points; p++) { curve.X[p] = r.ReadSingle(); curve.Y[p] = r.ReadSingle(); }
                        curves[c] = curve;
                    }
                    rpcs.Add(curves);
                }
                n = r.ReadInt32();
                for (int i = 0; i < n; i++)
                {
                    waveBankNames.Add(r.ReadString());
                    var assets = new string[r.ReadInt32()];
                    for (int k = 0; k < assets.Length; k++) assets[k] = r.ReadString();
                    waveAssets.Add(assets);
                    waves.Add(new SoundEffect[assets.Length]);
                }
                n = r.ReadInt32();
                for (int i = 0; i < n; i++) soundBanks.Add(ReadSoundBank(r));
            }
            globals = new float[variables.Count];
            for (int i = 0; i < variables.Count; i++) globals[i] = variables[i].Initial;
        }

        private static XactSoundBankData ReadSoundBank(BinaryReader r)
        {
            var bank = new XactSoundBankData { Name = r.ReadString() };
            bank.Sounds = new XactSound[r.ReadInt32()];
            for (int s = 0; s < bank.Sounds.Length; s++)
            {
                var sound = new XactSound { Name = r.ReadString(), Volume = r.ReadInt32(), Pitch = r.ReadInt32(), Category = r.ReadInt32() };
                sound.Rpcs = new int[r.ReadInt32()];
                for (int k = 0; k < sound.Rpcs.Length; k++) sound.Rpcs[k] = r.ReadInt32();
                sound.Tracks = new XactTrack[r.ReadInt32()];
                for (int t = 0; t < sound.Tracks.Length; t++)
                {
                    var track = new XactTrack { Volume = r.ReadInt32() };
                    track.Events = new XactEvent[r.ReadInt32()];
                    for (int e = 0; e < track.Events.Length; e++)
                    {
                        var ev = new XactEvent { LoopCount = r.ReadInt32() };
                        ev.PitchVariation = r.ReadBoolean(); ev.PitchMin = r.ReadInt32(); ev.PitchMax = r.ReadInt32();
                        ev.VolumeVariation = r.ReadBoolean(); ev.VolumeMin = r.ReadInt32(); ev.VolumeMax = r.ReadInt32();
                        ev.VariationType = r.ReadInt32();
                        int entries = r.ReadInt32();
                        ev.Bank = new int[entries]; ev.Wave = new int[entries]; ev.Weight = new int[entries];
                        for (int k = 0; k < entries; k++) { ev.Bank[k] = r.ReadInt32(); ev.Wave[k] = r.ReadInt32(); ev.Weight[k] = r.ReadInt32(); }
                        track.Events[e] = ev;
                    }
                    sound.Tracks[t] = track;
                }
                bank.Sounds[s] = sound;
            }
            bank.Cues = new XactCueData[r.ReadInt32()];
            for (int c = 0; c < bank.Cues.Length; c++)
            {
                var cue = new XactCueData { Name = r.ReadString(), VariationType = r.ReadInt32() };
                int entries = r.ReadInt32();
                cue.Sound = new int[entries]; cue.Weight = new int[entries];
                for (int k = 0; k < entries; k++)
                {
                    cue.Sound[k] = r.ReadInt32();
                    int min = r.ReadInt32(), max = r.ReadInt32();
                    cue.Weight[k] = Math.Max(1, max - min);
                }
                bank.Cues[c] = cue;
            }
            return bank;
        }

        public bool IsDisposed { get; private set; }

        public void Update()
        {
            for (int i = active.Count - 1; i >= 0; i--)
            {
                active[i].Advance();
                if (active[i].IsStopped || active[i].IsDisposed) active.RemoveAt(i);
            }
        }

        public AudioCategory GetCategory(string name)
        {
            for (int i = 0; i < categories.Count; i++)
                if (categories[i].Name == name) return new AudioCategory(this, i);
            throw new InvalidOperationException("Invalid category name: " + name);
        }

        internal int VariableIndex(string name)
        {
            for (int i = 0; i < variables.Count; i++) if (variables[i].Name == name) return i;
            return -1;
        }

        public float GetGlobalVariable(string name)
        {
            int i = VariableIndex(name);
            if (i < 0 || !variables[i].Global) throw new IndexOutOfRangeException("Invalid variable name: " + name);
            return globals[i];
        }

        public void SetGlobalVariable(string name, float value)
        {
            int i = VariableIndex(name);
            if (i < 0 || !variables[i].Global) throw new IndexOutOfRangeException("Invalid variable name: " + name);
            globals[i] = Math.Max(variables[i].Min, Math.Min(variables[i].Max, value));
        }

        internal float Global(int index) { return globals[index]; }

        // linear gain of a category: its volume and SetVolume, times its parents'
        internal float CategoryGain(int index)
        {
            float gain = 1f;
            for (int guard = 0; index >= 0 && guard < 32; guard++)
            {
                var c = categories[index];
                gain *= (float)Math.Pow(10.0, c.Volume / 2000.0) * c.UserVolume;
                index = c.Parent;
            }
            return gain;
        }

        internal bool CategoryPaused(int index)
        {
            for (int guard = 0; index >= 0 && guard < 32; guard++)
            {
                if (categories[index].Paused) return true;
                index = categories[index].Parent;
            }
            return false;
        }

        internal bool InCategory(int index, int category)
        {
            for (int guard = 0; index >= 0 && guard < 32; guard++)
            {
                if (index == category) return true;
                index = categories[index].Parent;
            }
            return false;
        }

        internal SoundEffect Wave(int bank, int index)
        {
            if (bank < 0 || bank >= waves.Count || index < 0 || index >= waves[bank].Length) return null;
            if (waves[bank][index] == null)
            {
                int asset = Native.mgrt_content_find(waveAssets[bank][index]);
                if (asset < 0) return null;
                int durationMs;
                int sound = Native.mgrt_sound_load(asset, out durationMs);
                if (sound == -1) return null;
                waves[bank][index] = new SoundEffect(sound, durationMs);
            }
            return waves[bank][index];
        }

        // one of `count` entries by `weights` and the XACT variation type, remembering `last`
        internal int Choose(int count, int[] weights, int type, ref int last)
        {
            if (count <= 0) return -1;
            if (count == 1) { last = 0; return 0; }
            if (type == 0 || (type == 1 && last >= 0)) { last = (last + 1) % count; return last; }
            int pick;
            for (int attempt = 0; ; attempt++)
            {
                int total = 0;
                for (int i = 0; i < count; i++) total += Math.Max(1, weights[i]);
                int x = random.Next(total);
                pick = 0;
                while (x >= Math.Max(1, weights[pick])) { x -= Math.Max(1, weights[pick]); pick++; }
                if (type == 2 || type == 1 || pick != last || attempt > 8) break;
            }
            last = pick;
            return pick;
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            foreach (var cue in active.ToArray()) cue.Stop(AudioStopOptions.Immediate);
            active.Clear();
            IsDisposed = true;
        }
    }

    public class WaveBank : IDisposable
    {
        internal readonly AudioEngine engine;
        internal readonly int index;

        public WaveBank(AudioEngine audioEngine, string nonStreamingWaveBankFilename)
        {
            if (audioEngine == null) throw new ArgumentNullException("audioEngine");
            engine = audioEngine;
            index = engine.waveBankNames.IndexOf(Xact.BankName(nonStreamingWaveBankFilename, "MGXWB1"));
            if (index < 0) throw new ArgumentException("Wave bank not in the AudioEngine's project: " + nonStreamingWaveBankFilename);
        }

        // Streaming wave banks are loaded like the others.
        public WaveBank(AudioEngine audioEngine, string streamingWaveBankFilename, int offset, short packetsize)
            : this(audioEngine, streamingWaveBankFilename) { }

        public bool IsPrepared { get { return true; } }
        public bool IsInUse { get { return engine.active.Count > 0; } }
        public bool IsDisposed { get; private set; }
        public void Dispose() { IsDisposed = true; }
    }

    public class SoundBank : IDisposable
    {
        internal readonly AudioEngine engine;
        internal readonly XactSoundBankData data;

        public SoundBank(AudioEngine audioEngine, string filename)
        {
            if (audioEngine == null) throw new ArgumentNullException("audioEngine");
            engine = audioEngine;
            string name = Xact.BankName(filename, "MGXSB1");
            foreach (var bank in engine.soundBanks) if (bank.Name == name) data = bank;
            if (data == null) throw new ArgumentException("Sound bank not in the AudioEngine's project: " + filename);
        }

        public bool IsInUse { get { return engine.active.Count > 0; } }
        public bool IsDisposed { get; private set; }

        public Cue GetCue(string name)
        {
            foreach (var cue in data.Cues)
                if (cue.Name == name) return new Cue(engine, data, cue);
            throw new ArgumentException("Invalid cue name: " + name);
        }

        public void PlayCue(string name) { GetCue(name).Play(); }

        public void PlayCue(string name, AudioListener listener, AudioEmitter emitter)
        {
            var cue = GetCue(name);
            cue.Apply3D(listener, emitter);
            cue.Play();
        }

        public void Dispose() { IsDisposed = true; }
    }

    public class Cue : IDisposable
    {
        private sealed class Voice
        {
            public SoundEffectInstance Instance;
            public XactEvent Event;
            public int LoopsLeft;
            public int Volume, Pitch;      // the track's and the event's variations
        }

        private readonly AudioEngine engine;
        private readonly XactSoundBankData bank;
        private readonly XactCueData data;
        private readonly float[] values;
        private readonly List<Voice> voices = new List<Voice>();
        private XactSound sound;
        private bool played, stopped, paused;
        private AudioListener listener;
        private AudioEmitter emitter;

        internal Cue(AudioEngine engine, XactSoundBankData bank, XactCueData data)
        {
            this.engine = engine;
            this.bank = bank;
            this.data = data;
            values = new float[engine.variables.Count];
            for (int i = 0; i < values.Length; i++) values[i] = engine.variables[i].Initial;
        }

        public string Name { get { return data.Name; } }
        public bool IsCreated { get { return !played; } }
        public bool IsPrepared { get { return !played; } }
        public bool IsPreparing { get { return false; } }
        public bool IsPlaying { get { return played && !stopped; } }
        public bool IsPaused { get { return paused && !stopped; } }
        public bool IsStopped { get { return stopped; } }
        public bool IsStopping { get { return false; } }
        public bool IsDisposed { get; private set; }

        public void Play()
        {
            if (played) throw new InvalidOperationException("The cue has been played already.");
            played = true;
            int pick = engine.Choose(data.Sound.Length, data.Weight, data.VariationType, ref data.Last);
            sound = pick >= 0 && data.Sound[pick] >= 0 && data.Sound[pick] < bank.Sounds.Length ? bank.Sounds[data.Sound[pick]] : null;
            if (sound == null) { stopped = true; return; }
            foreach (var track in sound.Tracks)
                foreach (var ev in track.Events)
                {
                    var voice = new Voice { Event = ev, LoopsLeft = ev.LoopCount == 255 ? 0 : ev.LoopCount };
                    voice.Volume = track.Volume + (ev.VolumeVariation ? engine.random.Next(ev.VolumeMin, ev.VolumeMax + 1) : 0);
                    voice.Pitch = ev.PitchVariation ? engine.random.Next(ev.PitchMin, ev.PitchMax + 1) : 0;
                    if (Start(voice)) voices.Add(voice);
                }
            if (voices.Count == 0) { stopped = true; return; }
            engine.active.Add(this);
        }

        private bool Start(Voice voice)
        {
            var ev = voice.Event;
            int pick = engine.Choose(ev.Wave.Length, ev.Weight, ev.VariationType, ref ev.Last);
            var wave = pick >= 0 ? engine.Wave(ev.Bank[pick], ev.Wave[pick]) : null;
            if (wave == null) return false;
            voice.Instance = wave.CreateInstance();
            voice.Instance.IsLooped = ev.LoopCount == 255;
            Apply(voice);
            voice.Instance.Play();
            return true;
        }

        private float Variable(string name)
        {
            int i = engine.VariableIndex(name);
            if (i < 0) return 0;
            return engine.variables[i].Global ? engine.Global(i) : values[i];
        }

        private void Apply(Voice voice)
        {
            float db = sound.Volume + voice.Volume, cents = sound.Pitch + voice.Pitch;
            foreach (int r in sound.Rpcs)
                foreach (var curve in engine.rpcs[r])
                {
                    if (curve.Property == 0) db += curve.Evaluate(Variable(curve.Variable));
                    else if (curve.Property == 1) cents += curve.Evaluate(Variable(curve.Variable));
                }
            float gain = (float)Math.Pow(10.0, db / 2000.0) * engine.CategoryGain(sound.Category);
            voice.Instance.Volume = MathHelper.Clamp(gain, 0f, 1f);
            voice.Instance.Pitch = MathHelper.Clamp(cents / 1200f, -1f, 1f);
            if (listener != null && emitter != null) voice.Instance.Apply3D(listener, emitter);
        }

        // AudioEngine.Update
        internal void Advance()
        {
            if (stopped || sound == null) return;
            bool categoryPaused = engine.CategoryPaused(sound.Category);
            bool any = false;
            foreach (var voice in voices)
            {
                if (voice.Instance == null) continue;
                if (voice.Instance.State == SoundState.Stopped && !paused && !categoryPaused)
                {
                    if (voice.LoopsLeft > 0) { voice.LoopsLeft--; voice.Instance.Play(); }
                    else { voice.Instance = null; continue; }
                }
                if ((paused || categoryPaused) && voice.Instance.State == SoundState.Playing) voice.Instance.Pause();
                else if (!paused && !categoryPaused && voice.Instance.State == SoundState.Paused) voice.Instance.Resume();
                Apply(voice);
                any = true;
            }
            if (!any) stopped = true;
        }

        internal bool InCategory(int category) { return sound != null && engine.InCategory(sound.Category, category); }

        public void Pause()
        {
            if (!IsPlaying) return;
            paused = true;
            foreach (var voice in voices) if (voice.Instance != null) voice.Instance.Pause();
        }

        public void Resume()
        {
            if (!paused) return;
            paused = false;
            foreach (var voice in voices) if (voice.Instance != null) voice.Instance.Resume();
        }

        public void Stop(AudioStopOptions options)
        {
            foreach (var voice in voices) if (voice.Instance != null) { voice.Instance.Stop(); voice.Instance = null; }
            if (played) stopped = true;
        }

        public void SetVariable(string name, float value)
        {
            int i = engine.VariableIndex(name);
            if (i < 0) throw new IndexOutOfRangeException("Invalid variable name: " + name);
            if (engine.variables[i].Global) engine.SetGlobalVariable(name, value);
            else values[i] = Math.Max(engine.variables[i].Min, Math.Min(engine.variables[i].Max, value));
        }

        public float GetVariable(string name)
        {
            int i = engine.VariableIndex(name);
            if (i < 0) throw new IndexOutOfRangeException("Invalid variable name: " + name);
            return engine.variables[i].Global ? engine.Global(i) : values[i];
        }

        public void Apply3D(AudioListener listener, AudioEmitter emitter)
        {
            this.listener = listener;
            this.emitter = emitter;
            foreach (var voice in voices) if (voice.Instance != null) voice.Instance.Apply3D(listener, emitter);
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            Stop(AudioStopOptions.Immediate);
            IsDisposed = true;
        }
    }

    public struct AudioCategory : IEquatable<AudioCategory>
    {
        private readonly AudioEngine engine;
        private readonly int index;

        internal AudioCategory(AudioEngine engine, int index) { this.engine = engine; this.index = index; }

        public string Name { get { return engine.categories[index].Name; } }

        // volume: an amplitude factor (1: as authored)
        public void SetVolume(float volume)
        {
            if (volume < 0) throw new ArgumentException("The volume must be positive.");
            engine.categories[index].UserVolume = volume;
        }

        public void Pause() { engine.categories[index].Paused = true; }
        public void Resume() { engine.categories[index].Paused = false; }

        public void Stop(AudioStopOptions options)
        {
            foreach (var cue in engine.active.ToArray())
                if (cue.InCategory(index)) cue.Stop(options);
        }

        public bool Equals(AudioCategory other) { return engine == other.engine && index == other.index; }
        public override bool Equals(object obj) { return obj is AudioCategory && Equals((AudioCategory)obj); }
        public override int GetHashCode() { return index; }
        public override string ToString() { return Name; }
        public static bool operator ==(AudioCategory a, AudioCategory b) { return a.Equals(b); }
        public static bool operator !=(AudioCategory a, AudioCategory b) { return !a.Equals(b); }
    }

    internal static class Xact
    {
        // the bank name in an .xwb/.xsb made by xnapipe
        public static string BankName(string path, string magic)
        {
            using (var stream = TitleContainer.OpenStream(path))
            {
                var r = new BinaryReader(stream, Encoding.UTF8);
                if (Encoding.ASCII.GetString(r.ReadBytes(magic.Length)) != magic)
                    throw new ArgumentException("Not an XACT bank built by xnapipe: " + path);
                return r.ReadString();
            }
        }
    }
}
