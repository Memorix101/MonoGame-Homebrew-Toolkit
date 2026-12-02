// Microsoft.Xna.Framework.Media (MonoGame 3.5 API, subset): Song, SongCollection, MediaQueue,
// MediaPlayer, MediaState.
//
// One song plays at a time, streamed by the platform from the song's asset (Ogg Vorbis on
// the PC, ADPCM on the Dreamcast). MediaPlayer is polled once per Update, as MonoGame does
// through FrameworkDispatcher.Update: a song that ended sets the state to Stopped and raises
// MediaStateChanged. Play(SongCollection) queues several songs (MediaPlayer.Queue): a song
// that ends moves to the next (a random one with IsShuffled); after the last the queue starts
// over with IsRepeating or stops, as MonoGame 3.5 does. A queue of one song with IsRepeating
// loops in the platform, without a gap. Not yet: Song.FromUri, visualization.

using System;
using System.Collections;
using System.Collections.Generic;

namespace Microsoft.Xna.Framework.Media
{
    public enum MediaState
    {
        Stopped = 0,
        Playing = 1,
        Paused = 2,
    }

    public sealed class Song : IEquatable<Song>, IDisposable
    {
        internal readonly int handle;
        private readonly TimeSpan _duration;
        private bool _isDisposed;

        internal Song(int handle, int durationMs, string name)
        {
            this.handle = handle;
            _duration = TimeSpan.FromMilliseconds(durationMs);
            Name = name;
        }

        public string Name { get; private set; }
        public TimeSpan Duration { get { return _duration; } }
        public bool IsDisposed { get { return _isDisposed; } }
        public int PlayCount { get; internal set; }
        public bool IsProtected { get { return false; } }
        public bool IsRated { get { return false; } }
        public int Rating { get { return 0; } }
        public int TrackNumber { get { return 0; } }

        public bool Equals(Song song)
        {
            return ((object)song != null) && (Name == song.Name);
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as Song);
        }

        public override int GetHashCode()
        {
            return Name != null ? Name.GetHashCode() : 0;
        }

        public void Dispose()
        {
            if (_isDisposed) return;
            if (MediaPlayer.activeSong == this) MediaPlayer.Stop();
            Native.mgrt_song_unload(handle);
            _isDisposed = true;
        }
    }

    public sealed class SongCollection : ICollection<Song>, IEnumerable<Song>, IEnumerable, IDisposable
    {
        private readonly List<Song> innerlist = new List<Song>();
        private bool isReadOnly;

        // MonoGame has no public constructor: collections come from the media library.
        internal SongCollection() { }

        public int Count { get { return innerlist.Count; } }
        public bool IsReadOnly { get { return isReadOnly; } }
        public Song this[int index] { get { return innerlist[index]; } }

        public void Add(Song item)
        {
            if (item == null) throw new ArgumentNullException();
            if (innerlist.Count == 0) { innerlist.Add(item); return; }
            for (int i = 0; i < innerlist.Count; i++)
            {
                if (item.TrackNumber < innerlist[i].TrackNumber) { innerlist.Insert(i, item); return; }
            }
            innerlist.Add(item);
        }

        public SongCollection Clone()
        {
            var sc = new SongCollection();
            foreach (var song in innerlist) sc.Add(song);
            return sc;
        }

        public void Clear() { innerlist.Clear(); }
        public bool Contains(Song item) { return innerlist.Contains(item); }
        public void CopyTo(Song[] array, int arrayIndex) { innerlist.CopyTo(array, arrayIndex); }
        public int IndexOf(Song item) { return innerlist.IndexOf(item); }
        public bool Remove(Song item) { return innerlist.Remove(item); }
        public IEnumerator<Song> GetEnumerator() { return innerlist.GetEnumerator(); }
        IEnumerator IEnumerable.GetEnumerator() { return innerlist.GetEnumerator(); }
        public void Dispose() { }
    }

    public sealed class MediaQueue
    {
        private readonly List<Song> songs = new List<Song>();
        private int _activeSongIndex = -1;
        private Random random;

        public Song ActiveSong
        {
            get { return (songs.Count == 0 || _activeSongIndex < 0) ? null : songs[_activeSongIndex]; }
        }

        public int ActiveSongIndex
        {
            get { return _activeSongIndex; }
            set { _activeSongIndex = value; }
        }

        public int Count { get { return songs.Count; } }

        public Song this[int index] { get { return songs[index]; } }

        internal Song GetNextSong(int direction, bool shuffle)
        {
            if (shuffle)
            {
                if (random == null) random = new Random();
                _activeSongIndex = random.Next(songs.Count);
            }
            else
            {
                _activeSongIndex = MathHelper.Clamp(_activeSongIndex + direction, 0, songs.Count - 1);
            }
            return songs[_activeSongIndex];
        }

        internal void Clear()
        {
            songs.Clear();
            _activeSongIndex = -1;
        }

        internal void Add(Song song) { songs.Add(song); }
    }

    public static class MediaPlayer
    {
        internal static Song activeSong;
        private static readonly MediaQueue _queue = new MediaQueue();
        private static int _numSongsInQueuePlayed;
        private static MediaState _state = MediaState.Stopped;
        private static bool _isRepeating;
        private static bool _isMuted;
        private static float _volume = 1.0f;

        public static event EventHandler<EventArgs> ActiveSongChanged;
        public static event EventHandler<EventArgs> MediaStateChanged;

        public static bool GameHasControl { get { return true; } }
        public static bool IsShuffled { get; set; }
        public static bool IsVisualizationEnabled { get { return false; } }

        public static MediaQueue Queue { get { return _queue; } }

        public static bool IsRepeating
        {
            get { return _isRepeating; }
            set
            {
                _isRepeating = value;
                Native.mgrt_song_repeat(PlatformRepeat() ? 1 : 0);
            }
        }

        // The platform loops the song itself only when the queue has nothing else to play.
        private static bool PlatformRepeat() { return _isRepeating && _queue.Count <= 1; }

        public static bool IsMuted
        {
            get { return _isMuted; }
            set
            {
                _isMuted = value;
                Native.mgrt_song_volume(_isMuted ? 0.0f : _volume);
            }
        }

        public static float Volume
        {
            get { return _volume; }
            set
            {
                var volume = MathHelper.Clamp(value, 0.0f, 1.0f);
                _volume = volume;
                Native.mgrt_song_volume(_isMuted ? 0.0f : _volume);
            }
        }

        public static MediaState State { get { return _state; } }

        public static TimeSpan PlayPosition
        {
            get { return activeSong != null ? TimeSpan.FromMilliseconds(Native.mgrt_song_position_ms()) : TimeSpan.Zero; }
        }

        public static void Play(Song song)
        {
            if (song == null) throw new ArgumentNullException("song", "This method does not accept null for this parameter.");
            var previous = activeSong;
            _queue.Clear();
            _numSongsInQueuePlayed = 0;
            _queue.Add(song);
            _queue.ActiveSongIndex = 0;
            PlaySong(song);
            if (previous != song) RaiseActiveSongChanged();
        }

        public static void Play(SongCollection collection) { Play(collection, 0); }

        public static void Play(SongCollection collection, int index)
        {
            if (collection == null) throw new ArgumentNullException("collection", "This method does not accept null for this parameter.");
            if (collection.Count == 0) throw new ArgumentException("This method does not accept an empty collection.", "collection");
            if (index < 0 || index >= collection.Count) throw new ArgumentOutOfRangeException("index");
            var previous = activeSong;
            _queue.Clear();
            _numSongsInQueuePlayed = 0;
            foreach (var song in collection) _queue.Add(song);
            _queue.ActiveSongIndex = index;
            PlaySong(_queue.ActiveSong);
            if (previous != activeSong) RaiseActiveSongChanged();
        }

        public static void MoveNext() { NextSong(1); }

        public static void MovePrevious() { NextSong(-1); }

        private static void NextSong(int direction)
        {
            Stop();
            if (_queue.Count == 0) return;
            if (_isRepeating && _queue.ActiveSongIndex >= _queue.Count - 1)
            {
                _queue.ActiveSongIndex = 0;
                direction = 0;
            }
            var next = _queue.GetNextSong(direction, IsShuffled);
            if (next != null) PlaySong(next);
            RaiseActiveSongChanged();
        }

        private static void PlaySong(Song song)
        {
            activeSong = song;
            Native.mgrt_song_volume(_isMuted ? 0.0f : _volume);
            // Without sound hardware the song "plays" silently, as far as the game can tell.
            _silent = Native.mgrt_song_play(song.handle, PlatformRepeat() ? 1 : 0) == 0;
            song.PlayCount++;
            SetState(MediaState.Playing);
        }

        private static void RaiseActiveSongChanged()
        {
            var handler = ActiveSongChanged;
            if (handler != null) handler(null, EventArgs.Empty);
        }

        // A song of the queue ended (MonoGame's OnSongFinishedPlaying).
        private static void OnSongFinished()
        {
            _numSongsInQueuePlayed++;
            if (_numSongsInQueuePlayed >= _queue.Count)
            {
                _numSongsInQueuePlayed = 0;
                if (!_isRepeating)
                {
                    Stop();
                    RaiseActiveSongChanged();
                    return;
                }
            }
            MoveNext();
        }

        public static void Pause()
        {
            if (_state != MediaState.Playing || activeSong == null) return;
            Native.mgrt_song_pause(1);
            SetState(MediaState.Paused);
        }

        public static void Resume()
        {
            if (_state != MediaState.Paused || activeSong == null) return;
            Native.mgrt_song_pause(0);
            SetState(MediaState.Playing);
        }

        public static void Stop()
        {
            if (activeSong == null) return;
            Native.mgrt_song_stop();
            SetState(MediaState.Stopped);
        }

        private static void SetState(MediaState state)
        {
            if (_state == state) return;
            _state = state;
            var handler = MediaStateChanged;
            if (handler != null) handler(null, EventArgs.Empty);
        }

        private static bool _silent;

        // FrameworkDispatcher.Update: notices a song that ended.
        internal static void Poll()
        {
            if (_state == MediaState.Playing && activeSong != null && !_silent && Native.mgrt_song_active() == 0)
                OnSongFinished();
        }
    }
}
