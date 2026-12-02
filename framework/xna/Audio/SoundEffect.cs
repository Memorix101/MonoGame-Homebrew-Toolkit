// Microsoft.Xna.Framework.Audio (MonoGame 3.5 API, subset): SoundEffect, SoundEffectInstance,
// SoundState, AudioChannels.
//
// The samples live on the platform (runtime/core/mgrt_audio.c, mgrt_platform.h); the framework
// keeps the handles. As in MonoGame, Play() is fire-and-forget on a free voice and returns
// false when none is free; volumes are multiplied by SoundEffect.MasterVolume when a sound
// starts or its volume is set.
//
// SoundEffect(byte[], ...) and FromStream (WAV, 8 or 16 bit PCM) hand the samples to the
// platform in its format; DynamicSoundEffectInstance streams (DynamicSoundEffectInstance.cs);
// Apply3D sets volume and pan from listener and emitter (no doppler). On the Dreamcast pause stops the voice and Resume starts it from the beginning, and
// volume/pitch/pan changes take effect at the next Play (see runtime/platform/dreamcast).

using System;

namespace Microsoft.Xna.Framework.Audio
{
    public enum SoundState
    {
        Playing = 0,
        Paused = 1,
        Stopped = 2,
    }

    public enum AudioChannels
    {
        Mono = 1,
        Stereo = 2,
    }

    public sealed class SoundEffect : IDisposable
    {
        private static float _masterVolume = 1.0f;

        internal readonly int handle;   // -2: no sound hardware (plays nothing)
        private readonly TimeSpan _duration;
        private bool _isDisposed;

        internal SoundEffect(int handle, int durationMs)
        {
            this.handle = handle;
            _duration = TimeSpan.FromMilliseconds(durationMs);
        }

        // 16-bit PCM, channels interleaved, little-endian (MonoGame's rules for the arguments).
        public SoundEffect(byte[] buffer, int sampleRate, AudioChannels channels)
            : this(buffer, 0, buffer != null ? buffer.Length : 0, sampleRate, channels, 0, 0) { }

        public SoundEffect(byte[] buffer, int offset, int count, int sampleRate, AudioChannels channels, int loopStart, int loopLength)
        {
            Check(buffer, offset, count, sampleRate, channels);
            int durationMs;
            handle = Native.mgrt_sound_create(buffer, offset, count, sampleRate, (int)channels, loopStart, loopLength, out durationMs);
            if (handle == -1) throw new InvalidOperationException("SoundEffect: the sound could not be created");
            _duration = GetSampleDuration(count, sampleRate, channels);
        }

        private static void Check(byte[] buffer, int offset, int count, int sampleRate, AudioChannels channels)
        {
            if (buffer == null) throw new ArgumentException("Ensure that the buffer length is non-zero and meets the block alignment requirements for the audio format.", "buffer");
            if (sampleRate < 8000 || sampleRate > 48000) throw new ArgumentOutOfRangeException("sampleRate");
            if (channels != AudioChannels.Mono && channels != AudioChannels.Stereo) throw new ArgumentOutOfRangeException("channels");
            if (offset < 0 || count < 0 || offset + count > buffer.Length) throw new ArgumentException("Ensure that the buffer offset and count are within the buffer.");
            if (count == 0 || count % (2 * (int)channels) != 0) throw new ArgumentException("Ensure that the buffer length is non-zero and meets the block alignment requirements for the audio format.");
        }

        // MonoGame's formulas: the byte rate in float, truncated, not rounded to whole frames.
        public static TimeSpan GetSampleDuration(int sizeInBytes, int sampleRate, AudioChannels channels)
        {
            if (sizeInBytes < 0) throw new ArgumentException("Buffer size cannot be negative.", "sizeInBytes");
            if (sampleRate < 8000 || sampleRate > 48000) throw new ArgumentOutOfRangeException("sampleRate");
            if (channels != AudioChannels.Mono && channels != AudioChannels.Stereo) throw new ArgumentOutOfRangeException("channels");
            if (sizeInBytes == 0) return TimeSpan.Zero;
            float seconds = sizeInBytes / (sampleRate * (int)channels * 16f / 8f);
            return TimeSpan.FromTicks((long)((double)seconds * TimeSpan.TicksPerSecond));
        }

        public static int GetSampleSizeInBytes(TimeSpan duration, int sampleRate, AudioChannels channels)
        {
            if (duration < TimeSpan.Zero || duration > TimeSpan.FromMilliseconds(0x7FFFFFF)) throw new ArgumentOutOfRangeException("duration");
            if (sampleRate < 8000 || sampleRate > 48000) throw new ArgumentOutOfRangeException("sampleRate");
            if (channels != AudioChannels.Mono && channels != AudioChannels.Stereo) throw new ArgumentOutOfRangeException("channels");
            double sizeInBytes = duration.TotalSeconds * (sampleRate * (int)channels * 16f / 8f);
            return (int)sizeInBytes;
        }

        // A RIFF WAVE file of 8 or 16 bit PCM (8 bit is converted to 16).
        public static SoundEffect FromStream(System.IO.Stream stream)
        {
            if (stream == null) throw new ArgumentNullException("stream");
            var reader = new System.IO.BinaryReader(stream);
            if (new string(reader.ReadChars(4)) != "RIFF") throw new ArgumentException("Ensure that the specified stream contains valid PCM mono or stereo wave data.");
            reader.ReadInt32();
            if (new string(reader.ReadChars(4)) != "WAVE") throw new ArgumentException("Ensure that the specified stream contains valid PCM mono or stereo wave data.");
            int format = -1, channels = 0, rate = 0, bits = 0;
            byte[] data = null;
            while (data == null)
            {
                string id = new string(reader.ReadChars(4));
                int size = reader.ReadInt32();
                if (id == "fmt ")
                {
                    format = reader.ReadInt16();
                    channels = reader.ReadInt16();
                    rate = reader.ReadInt32();
                    reader.ReadInt32();
                    reader.ReadInt16();
                    bits = reader.ReadInt16();
                    if (size > 16) reader.ReadBytes(size - 16);
                }
                else if (id == "data") data = reader.ReadBytes(size);
                else reader.ReadBytes(size + (size & 1));
            }
            if (format != 1 || (bits != 8 && bits != 16) || channels < 1 || channels > 2)
                throw new ArgumentException("Ensure that the specified stream contains valid PCM mono or stereo wave data.");
            if (bits == 8)
            {
                var wide = new byte[data.Length * 2];
                for (int i = 0; i < data.Length; i++)
                {
                    int v = (data[i] - 128) << 8;
                    wide[i * 2] = (byte)v;
                    wide[i * 2 + 1] = (byte)(v >> 8);
                }
                data = wide;
            }
            int whole = data.Length - data.Length % (2 * channels);
            return new SoundEffect(data, 0, whole, rate, (AudioChannels)channels, 0, 0);
        }

        public TimeSpan Duration { get { return _duration; } }
        public string Name { get; set; }
        public bool IsDisposed { get { return _isDisposed; } }

        public static float MasterVolume
        {
            get { return _masterVolume; }
            set
            {
                if (value < 0.0f || value > 1.0f)
                    throw new ArgumentOutOfRangeException();
                _masterVolume = value;
            }
        }

        public static float DistanceScale { get; set; } = 1f;
        public static float DopplerScale { get; set; } = 1f;
        public static float SpeedOfSound { get; set; } = 343.5f;

        public SoundEffectInstance CreateInstance()
        {
            if (_isDisposed) throw new ObjectDisposedException("SoundEffect");
            return new SoundEffectInstance(this);
        }

        public bool Play()
        {
            return Play(1.0f, 0.0f, 0.0f);
        }

        public bool Play(float volume, float pitch, float pan)
        {
            if (_isDisposed) throw new ObjectDisposedException("SoundEffect");
            if (handle == -2) return true;   // no sound hardware: as if it played
            return Native.mgrt_sound_play(handle, volume * _masterVolume, pitch, pan, 0) >= 0;
        }

        public void Dispose()
        {
            if (_isDisposed) return;
            Native.mgrt_sound_unload(handle);
            _isDisposed = true;
        }
    }

    public class SoundEffectInstance : IDisposable
    {
        private readonly SoundEffect _effect;
        private int _voice = -1;
        private bool _paused;
        private bool _isLooped;
        private float _volume = 1.0f, _pitch, _pan;
        private bool _isDisposed;

        internal SoundEffectInstance(SoundEffect effect)
        {
            _effect = effect;
        }

        // Volume, pitch and pan to the platform (the dynamic instance sends them to its stream).
        internal virtual void ApplyVoice(float volume, float pitch, float pan)
        {
            Native.mgrt_voice_set(_voice, volume, pitch, pan);
        }

        private void Apply() { ApplyVoice(_volume * SoundEffect.MasterVolume, _pitch, _pan); }

        // 3D: volume falls off beyond SoundEffect.DistanceScale (1 / distance, as XNA's default
        // curve), pan follows the emitter's side of the listener. No doppler.
        public void Apply3D(AudioListener listener, AudioEmitter emitter)
        {
            if (listener == null) throw new ArgumentNullException("listener");
            if (emitter == null) throw new ArgumentNullException("emitter");
            Vector3 offset = emitter.Position - listener.Position;
            float distance = offset.Length();
            float scale = SoundEffect.DistanceScale > 0 ? SoundEffect.DistanceScale : 1f;
            float gain = distance <= scale ? 1f : scale / distance;
            Vector3 right = Vector3.Cross(listener.Forward, listener.Up);
            float side = 0f;
            if (distance > 0.0001f && right.LengthSquared() > 0f)
                side = Vector3.Dot(offset / distance, Vector3.Normalize(right));
            _pan3d = MathHelper.Clamp(side, -1f, 1f);
            _gain3d = gain;
            _pan = _pan3d;
            ApplyVoice(_volume * _gain3d * SoundEffect.MasterVolume, _pitch, _pan);
        }

        public void Apply3D(AudioListener[] listeners, AudioEmitter emitter)
        {
            if (listeners == null || listeners.Length == 0) throw new ArgumentNullException("listeners");
            Apply3D(listeners[0], emitter);
        }

        private float _gain3d = 1f, _pan3d;

        public bool IsDisposed { get { return _isDisposed; } }

        public virtual bool IsLooped
        {
            get { return _isLooped; }
            set { _isLooped = value; }
        }

        public float Volume
        {
            get { return _volume; }
            set
            {
                if (value < 0.0f || value > 1.0f) throw new ArgumentOutOfRangeException();
                _volume = value;
                Apply();
            }
        }

        public float Pitch
        {
            get { return _pitch; }
            set
            {
                if (value < -1.0f || value > 1.0f) throw new ArgumentOutOfRangeException();
                _pitch = value;
                Apply();
            }
        }

        public float Pan
        {
            get { return _pan; }
            set
            {
                if (value < -1.0f || value > 1.0f) throw new ArgumentOutOfRangeException();
                _pan = value;
                Apply();
            }
        }

        // Without sound hardware (the effect's handle is negative) an instance plays silently for
        // the sound's duration (scaled by the pitch), forever when looped, so a game sees the
        // same states as with sound.
        private bool _silent;
        private long _silentFrom, _silentPlayed;   // microseconds

        private long SilentLength
        {
            get
            {
                double us = _effect.Duration.Ticks / 10.0 / Math.Pow(2.0, _pitch);
                return (long)us;
            }
        }

        private SoundState SilentState()
        {
            if (_isLooped) return _paused ? SoundState.Paused : SoundState.Playing;
            long played = _silentPlayed + (_paused ? 0 : Native.mgrt_core_time_us() - _silentFrom);
            if (played >= SilentLength)
            {
                _silent = false;
                _paused = false;
                return SoundState.Stopped;
            }
            return _paused ? SoundState.Paused : SoundState.Playing;
        }

        public virtual SoundState State
        {
            get
            {
                if (_silent) return SilentState();
                if (_voice < 0 || Native.mgrt_voice_active(_voice) == 0)
                {
                    _voice = -1;
                    _paused = false;
                    return SoundState.Stopped;
                }
                return _paused ? SoundState.Paused : SoundState.Playing;
            }
        }

        public virtual void Play()
        {
            if (_isDisposed) throw new ObjectDisposedException("SoundEffectInstance");
            var state = State;
            if (state == SoundState.Playing) return;
            if (state == SoundState.Paused)
            {
                Resume();
                return;
            }
            if (_effect.handle < 0)
            {
                _silent = true;
                _silentFrom = Native.mgrt_core_time_us();
                _silentPlayed = 0;
                _paused = false;
                return;
            }
            _voice = Native.mgrt_sound_play(_effect.handle, _volume * _gain3d * SoundEffect.MasterVolume, _pitch, _pan, _isLooped ? 1 : 0);
            _paused = false;
        }

        public virtual void Pause()
        {
            if (State != SoundState.Playing) return;
            if (_silent) _silentPlayed += Native.mgrt_core_time_us() - _silentFrom;
            else Native.mgrt_voice_pause(_voice, 1);
            _paused = true;
        }

        public virtual void Resume()
        {
            var state = State;
            if (state == SoundState.Stopped)
            {
                Play();
                return;
            }
            if (state == SoundState.Paused)
            {
                if (_silent) _silentFrom = Native.mgrt_core_time_us();
                else Native.mgrt_voice_pause(_voice, 0);
                _paused = false;
            }
        }

        public virtual void Stop()
        {
            _silent = false;
            Native.mgrt_voice_stop(_voice);
            _voice = -1;
            _paused = false;
        }

        public virtual void Stop(bool immediate)
        {
            Stop();
        }

        public void Dispose()
        {
            if (_isDisposed) return;
            Stop();
            DisposeVoice();
            _isDisposed = true;
        }

        internal virtual void DisposeVoice() { }
    }

    public class AudioListener
    {
        public AudioListener()
        {
            Forward = Vector3.Forward;
            Up = Vector3.Up;
        }

        public Vector3 Forward { get; set; }
        public Vector3 Position { get; set; }
        public Vector3 Up { get; set; }
        public Vector3 Velocity { get; set; }
    }

    public class AudioEmitter
    {
        public AudioEmitter()
        {
            DopplerScale = 1f;
            Forward = Vector3.Forward;
            Up = Vector3.Up;
        }

        public float DopplerScale { get; set; }
        public Vector3 Forward { get; set; }
        public Vector3 Position { get; set; }
        public Vector3 Up { get; set; }
        public Vector3 Velocity { get; set; }
    }
}
