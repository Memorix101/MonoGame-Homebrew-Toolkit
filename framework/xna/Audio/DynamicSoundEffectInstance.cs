// Microsoft.Xna.Framework.Audio.DynamicSoundEffectInstance (MonoGame 3.5 API): sound the game
// makes or streams itself. SubmitBuffer queues 16-bit PCM; the platform plays the queue in
// order (silence when it runs dry). PendingBufferCount counts the buffers not yet played.
// BufferNeeded as MonoGame: a need is counted at Play and whenever a buffer finished, if
// fewer than three are pending then; FrameworkDispatcher.Update raises one event per need, at
// most three. Without sound hardware the runtime plays the buffers silently, in real time.

using System;
using System.Collections.Generic;

namespace Microsoft.Xna.Framework.Audio
{
    public sealed class DynamicSoundEffectInstance : SoundEffectInstance
    {
        private const int TargetPendingBufferCount = 3;
        private static readonly List<DynamicSoundEffectInstance> playing = new List<DynamicSoundEffectInstance>();

        private readonly int _sampleRate;
        private readonly AudioChannels _channels;
        private int _stream;          // -1 after Dispose
        private int _lastPending;     // the pending count after the last update or submit
        private int _buffersNeeded;
        private SoundState _state = SoundState.Stopped;

        public DynamicSoundEffectInstance(int sampleRate, AudioChannels channels) : base(null)
        {
            if (sampleRate < 8000 || sampleRate > 48000) throw new ArgumentOutOfRangeException("sampleRate");
            if (channels != AudioChannels.Mono && channels != AudioChannels.Stereo) throw new ArgumentOutOfRangeException("channels");
            _sampleRate = sampleRate;
            _channels = channels;
            _stream = Native.mgrt_stream_open(sampleRate, (int)channels);
            if (_stream == -1) throw new InstancePlayLimitException();
        }

        public event EventHandler<EventArgs> BufferNeeded;

        public override bool IsLooped
        {
            get { return false; }
            set { if (value) throw new InvalidOperationException("Looping is not supported by DynamicSoundEffectInstance."); }
        }

        public int PendingBufferCount
        {
            get
            {
                if (IsDisposed) throw new ObjectDisposedException("DynamicSoundEffectInstance");
                return Native.mgrt_stream_pending(_stream);
            }
        }

        public override SoundState State { get { return _state; } }

        public TimeSpan GetSampleDuration(int sizeInBytes) { return SoundEffect.GetSampleDuration(sizeInBytes, _sampleRate, _channels); }

        public int GetSampleSizeInBytes(TimeSpan duration) { return SoundEffect.GetSampleSizeInBytes(duration, _sampleRate, _channels); }

        public void SubmitBuffer(byte[] buffer)
        {
            if (buffer == null) throw new ArgumentNullException("buffer");
            SubmitBuffer(buffer, 0, buffer.Length);
        }

        public void SubmitBuffer(byte[] buffer, int offset, int count)
        {
            if (IsDisposed) throw new ObjectDisposedException("DynamicSoundEffectInstance");
            if (buffer == null || buffer.Length == 0) throw new ArgumentException("Buffer may not be null or empty.");
            if (count <= 0 || count % (2 * (int)_channels) != 0) throw new ArgumentException("Number of bytes must be a multiple of the sample size.");
            if (offset < 0 || offset + count > buffer.Length) throw new ArgumentException("Ensure that the buffer offset and count are within the buffer.");
            if (Native.mgrt_stream_submit(_stream, buffer, offset, count) != 0)
                throw new InvalidOperationException("Too many buffers are queued.");
            _lastPending++;
        }

        private void CheckBufferCount(int pending)
        {
            if (pending < TargetPendingBufferCount && _state == SoundState.Playing) _buffersNeeded++;
        }

        public override void Play()
        {
            if (IsDisposed) throw new ObjectDisposedException("DynamicSoundEffectInstance");
            if (_state == SoundState.Playing) return;
            if (_state == SoundState.Paused) { Resume(); return; }
            Native.mgrt_stream_play(_stream);
            _state = SoundState.Playing;
            CheckBufferCount(PendingBufferCount);
            if (!playing.Contains(this)) playing.Add(this);
        }

        public override void Pause()
        {
            if (_state != SoundState.Playing) return;
            Native.mgrt_stream_pause(_stream, 1);
            _state = SoundState.Paused;
        }

        public override void Resume()
        {
            if (_state == SoundState.Stopped) { Play(); return; }
            if (_state != SoundState.Paused) return;
            Native.mgrt_stream_pause(_stream, 0);
            _state = SoundState.Playing;
        }

        public override void Stop()
        {
            Native.mgrt_stream_stop(_stream);
            _lastPending = 0;
            _buffersNeeded = 0;
            _state = SoundState.Stopped;
            playing.Remove(this);
        }

        public override void Stop(bool immediate) { Stop(); }

        internal override void ApplyVoice(float volume, float pitch, float pan)
        {
            Native.mgrt_stream_set(_stream, volume, pitch, pan);
        }

        internal override void DisposeVoice()
        {
            Native.mgrt_stream_close(_stream);
            _stream = -1;
        }

        // FrameworkDispatcher.Update
        internal static void UpdatePlaying()
        {
            for (int i = playing.Count - 1; i >= 0; i--)
            {
                var instance = playing[i];
                if (instance.IsDisposed || instance._state == SoundState.Stopped) { playing.RemoveAt(i); continue; }
                int pending = instance.PendingBufferCount;
                for (int left = instance._lastPending; left > pending; left--) instance.CheckBufferCount(left - 1);
                instance._lastPending = pending;

                var handler = instance.BufferNeeded;
                int events = instance._buffersNeeded < 3 ? instance._buffersNeeded : 3;
                instance._buffersNeeded = 0;
                for (int k = 0; k < events && handler != null; k++) handler(instance, EventArgs.Empty);
            }
        }
    }

    public sealed class InstancePlayLimitException : ExternalException
    {
        public InstancePlayLimitException() : base("No more sound instances can be played at once.") { }
    }

    public class ExternalException : Exception
    {
        public ExternalException() { }
        public ExternalException(string message) : base(message) { }
    }
}
