// System.Diagnostics.Stopwatch for the MonoGame Homebrew Toolkit (.NET 8 API). Ticks of the
// runtime's monotonic microsecond clock (mgrt_bcl_timestamp_us): Frequency is 1 000 000,
// IsHighResolution true. Elapsed converts to TimeSpan ticks (100 ns) as .NET does.

using System.Runtime.InteropServices;

namespace System.Diagnostics
{
    public class Stopwatch
    {
        public static readonly long Frequency = 1000000;
        public static readonly bool IsHighResolution = true;

        [DllImport("__Internal")]
        private static extern long mgrt_bcl_timestamp_us();

        private long _elapsed;
        private long _startTimeStamp;
        private bool _isRunning;

        public static Stopwatch StartNew()
        {
            var s = new Stopwatch();
            s.Start();
            return s;
        }

        public static long GetTimestamp() { return mgrt_bcl_timestamp_us(); }

        public bool IsRunning { get { return _isRunning; } }

        public void Start()
        {
            if (!_isRunning)
            {
                _startTimeStamp = GetTimestamp();
                _isRunning = true;
            }
        }

        public void Stop()
        {
            if (_isRunning)
            {
                _elapsed += GetTimestamp() - _startTimeStamp;
                _isRunning = false;
                if (_elapsed < 0) _elapsed = 0;
            }
        }

        public void Reset()
        {
            _elapsed = 0;
            _isRunning = false;
            _startTimeStamp = 0;
        }

        public void Restart()
        {
            _elapsed = 0;
            _startTimeStamp = GetTimestamp();
            _isRunning = true;
        }

        private long RawElapsedTicks
        {
            get
            {
                long elapsed = _elapsed;
                if (_isRunning) elapsed += GetTimestamp() - _startTimeStamp;
                return elapsed;
            }
        }

        public long ElapsedTicks { get { return RawElapsedTicks; } }
        public long ElapsedMilliseconds { get { return RawElapsedTicks / 1000; } }
        public TimeSpan Elapsed { get { return new TimeSpan(RawElapsedTicks * (TimeSpan.TicksPerSecond / Frequency)); } }
    }
}
