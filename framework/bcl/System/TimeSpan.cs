// System.TimeSpan for the MonoGame Homebrew Toolkit: a count of 100 ns ticks, as in .NET.
//
// Conversions follow .NET 8: FromSeconds/FromMilliseconds/... take the double, multiply by
// the ticks per unit and truncate toward zero (.NET Framework rounded to whole
// milliseconds; .NET Core 3.0 and later do not). Overflow checks are left out.

namespace System
{
    public struct TimeSpan : IComparable<TimeSpan>, IEquatable<TimeSpan>
    {
        public const long TicksPerMillisecond = 10000;
        public const long TicksPerSecond = TicksPerMillisecond * 1000;
        public const long TicksPerMinute = TicksPerSecond * 60;
        public const long TicksPerHour = TicksPerMinute * 60;
        public const long TicksPerDay = TicksPerHour * 24;

        public static readonly TimeSpan Zero = new TimeSpan(0);
        public static readonly TimeSpan MaxValue = new TimeSpan(long.MaxValue);
        public static readonly TimeSpan MinValue = new TimeSpan(long.MinValue);

        private readonly long _ticks;

        public TimeSpan(long ticks) { _ticks = ticks; }
        public TimeSpan(int hours, int minutes, int seconds)
        {
            _ticks = ((long)hours * 3600 + (long)minutes * 60 + seconds) * TicksPerSecond;
        }
        public TimeSpan(int days, int hours, int minutes, int seconds) : this(days, hours, minutes, seconds, 0) { }
        public TimeSpan(int days, int hours, int minutes, int seconds, int milliseconds)
        {
            _ticks = (((long)days * 86400 + (long)hours * 3600 + (long)minutes * 60 + seconds) * 1000 + milliseconds) * TicksPerMillisecond;
        }

        public long Ticks { get { return _ticks; } }
        public int Days { get { return (int)(_ticks / TicksPerDay); } }
        public int Hours { get { return (int)(_ticks / TicksPerHour % 24); } }
        public int Minutes { get { return (int)(_ticks / TicksPerMinute % 60); } }
        public int Seconds { get { return (int)(_ticks / TicksPerSecond % 60); } }
        public int Milliseconds { get { return (int)(_ticks / TicksPerMillisecond % 1000); } }

        public double TotalDays { get { return (double)_ticks / TicksPerDay; } }
        public double TotalHours { get { return (double)_ticks / TicksPerHour; } }
        public double TotalMinutes { get { return (double)_ticks / TicksPerMinute; } }
        public double TotalSeconds { get { return (double)_ticks / TicksPerSecond; } }
        public double TotalMilliseconds { get { return (double)_ticks / TicksPerMillisecond; } }

        public static TimeSpan FromTicks(long value) { return new TimeSpan(value); }
        public static TimeSpan FromDays(double value) { return Interval(value, TicksPerDay); }
        public static TimeSpan FromHours(double value) { return Interval(value, TicksPerHour); }
        public static TimeSpan FromMinutes(double value) { return Interval(value, TicksPerMinute); }
        public static TimeSpan FromSeconds(double value) { return Interval(value, TicksPerSecond); }
        public static TimeSpan FromMilliseconds(double value) { return Interval(value, TicksPerMillisecond); }

        private static TimeSpan Interval(double value, long scale)
        {
            return new TimeSpan((long)(value * scale));
        }

        public TimeSpan Add(TimeSpan ts) { return new TimeSpan(_ticks + ts._ticks); }
        public TimeSpan Subtract(TimeSpan ts) { return new TimeSpan(_ticks - ts._ticks); }
        public TimeSpan Negate() { return new TimeSpan(-_ticks); }
        public TimeSpan Duration() { return new TimeSpan(_ticks >= 0 ? _ticks : -_ticks); }

        public static TimeSpan operator +(TimeSpan t1, TimeSpan t2) { return new TimeSpan(t1._ticks + t2._ticks); }
        public static TimeSpan operator -(TimeSpan t1, TimeSpan t2) { return new TimeSpan(t1._ticks - t2._ticks); }
        public static TimeSpan operator -(TimeSpan t) { return new TimeSpan(-t._ticks); }
        public static TimeSpan operator +(TimeSpan t) { return t; }
        public static TimeSpan operator *(TimeSpan timeSpan, double factor) { return new TimeSpan((long)(timeSpan._ticks * factor)); }
        public static TimeSpan operator *(double factor, TimeSpan timeSpan) { return new TimeSpan((long)(timeSpan._ticks * factor)); }
        public static TimeSpan operator /(TimeSpan timeSpan, double divisor) { return new TimeSpan((long)(timeSpan._ticks / divisor)); }
        public static double operator /(TimeSpan t1, TimeSpan t2) { return (double)t1._ticks / t2._ticks; }

        public static bool operator ==(TimeSpan t1, TimeSpan t2) { return t1._ticks == t2._ticks; }
        public static bool operator !=(TimeSpan t1, TimeSpan t2) { return t1._ticks != t2._ticks; }
        public static bool operator <(TimeSpan t1, TimeSpan t2) { return t1._ticks < t2._ticks; }
        public static bool operator <=(TimeSpan t1, TimeSpan t2) { return t1._ticks <= t2._ticks; }
        public static bool operator >(TimeSpan t1, TimeSpan t2) { return t1._ticks > t2._ticks; }
        public static bool operator >=(TimeSpan t1, TimeSpan t2) { return t1._ticks >= t2._ticks; }

        public static int Compare(TimeSpan t1, TimeSpan t2)
        {
            return t1._ticks < t2._ticks ? -1 : (t1._ticks > t2._ticks ? 1 : 0);
        }

        public int CompareTo(TimeSpan value) { return Compare(this, value); }
        public bool Equals(TimeSpan obj) { return _ticks == obj._ticks; }
        public override bool Equals(object value) { return value is TimeSpan && ((TimeSpan)value)._ticks == _ticks; }
        public override int GetHashCode() { return (int)_ticks ^ (int)(_ticks >> 32); }
    }
}
