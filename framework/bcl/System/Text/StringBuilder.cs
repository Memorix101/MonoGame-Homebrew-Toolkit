// System.Text.StringBuilder for the MonoGame Homebrew Toolkit (.NET 8 API, subset).
//
// A char buffer that grows by doubling (.NET uses a chain of chunks; observable behaviour is
// the same). Numbers are appended with their ToString(), as in .NET with the invariant
// culture. AppendLine ends lines with "\n" (Environment.NewLine on Linux and the consoles).
// Not yet: AppendFormat, Replace, Insert of other types than string, chunk enumeration.

namespace System.Text
{
    public sealed class StringBuilder
    {
        private const int DefaultCapacity = 16;

        private char[] _chars;
        private int _length;

        public StringBuilder() : this(DefaultCapacity) { }

        public StringBuilder(int capacity)
        {
            if (capacity < 0) ThrowHelper.ArgumentOutOfRange();
            _chars = new char[capacity > 0 ? capacity : DefaultCapacity];
        }

        public StringBuilder(string value) : this(value, DefaultCapacity) { }

        public StringBuilder(string value, int capacity)
        {
            if (capacity < 0) ThrowHelper.ArgumentOutOfRange();
            int length = value != null ? value.Length : 0;
            _chars = new char[length > capacity ? length : (capacity > 0 ? capacity : DefaultCapacity)];
            if (value != null) Append(value);
        }

        public int Length
        {
            get { return _length; }
            set
            {
                if (value < 0) ThrowHelper.ArgumentOutOfRange();
                EnsureCapacity(value);
                for (int i = _length; i < value; i++) _chars[i] = '\0';
                _length = value;
            }
        }

        public int Capacity
        {
            get { return _chars.Length; }
            set
            {
                if (value < _length) ThrowHelper.ArgumentOutOfRange();
                if (value != _chars.Length) Resize(value);
            }
        }

        public int MaxCapacity { get { return int.MaxValue; } }

        // .NET names this indexer "Chars" (StringBuilder.get_Chars / set_Chars).
        [System.Runtime.CompilerServices.IndexerName("Chars")]
        public char this[int index]
        {
            get
            {
                if ((uint)index >= (uint)_length) throw new IndexOutOfRangeException();
                return _chars[index];
            }
            set
            {
                if ((uint)index >= (uint)_length) ThrowHelper.ArgumentOutOfRange();
                _chars[index] = value;
            }
        }

        public int EnsureCapacity(int capacity)
        {
            if (capacity < 0) ThrowHelper.ArgumentOutOfRange();
            if (capacity > _chars.Length)
            {
                int bigger = _chars.Length * 2;
                Resize(bigger > capacity ? bigger : capacity);
            }
            return _chars.Length;
        }

        private void Resize(int capacity)
        {
            char[] chars = new char[capacity];
            for (int i = 0; i < _length; i++) chars[i] = _chars[i];
            _chars = chars;
        }

        public StringBuilder Append(string value)
        {
            if (value == null) return this;
            int n = value.Length;
            EnsureCapacity(_length + n);
            for (int i = 0; i < n; i++) _chars[_length + i] = value[i];
            _length += n;
            return this;
        }

        public StringBuilder Append(string value, int startIndex, int count)
        {
            if (value == null)
            {
                if (startIndex == 0 && count == 0) return this;
                ThrowHelper.ArgumentNull();
            }
            if (startIndex < 0 || count < 0 || startIndex > value.Length - count) ThrowHelper.ArgumentOutOfRange();
            EnsureCapacity(_length + count);
            for (int i = 0; i < count; i++) _chars[_length + i] = value[startIndex + i];
            _length += count;
            return this;
        }

        public StringBuilder Append(char value)
        {
            EnsureCapacity(_length + 1);
            _chars[_length++] = value;
            return this;
        }

        public StringBuilder Append(char value, int repeatCount)
        {
            if (repeatCount < 0) ThrowHelper.ArgumentOutOfRange();
            EnsureCapacity(_length + repeatCount);
            for (int i = 0; i < repeatCount; i++) _chars[_length++] = value;
            return this;
        }

        public StringBuilder Append(char[] value)
        {
            if (value == null) return this;
            return Append(value, 0, value.Length);
        }

        public StringBuilder Append(char[] value, int startIndex, int charCount)
        {
            if (value == null)
            {
                if (startIndex == 0 && charCount == 0) return this;
                ThrowHelper.ArgumentNull();
            }
            if (startIndex < 0 || charCount < 0 || startIndex > value.Length - charCount) ThrowHelper.ArgumentOutOfRange();
            EnsureCapacity(_length + charCount);
            for (int i = 0; i < charCount; i++) _chars[_length + i] = value[startIndex + i];
            _length += charCount;
            return this;
        }

        public StringBuilder Append(StringBuilder value)
        {
            if (value == null) return this;
            EnsureCapacity(_length + value._length);
            for (int i = 0; i < value._length; i++) _chars[_length + i] = value._chars[i];
            _length += value._length;
            return this;
        }

        public StringBuilder Append(object value) { return value == null ? this : Append(value.ToString()); }
        public StringBuilder Append(bool value) { return Append(value ? "True" : "False"); }
        public StringBuilder Append(byte value) { return Append(value.ToString()); }
        public StringBuilder Append(sbyte value) { return Append(value.ToString()); }
        public StringBuilder Append(short value) { return Append(value.ToString()); }
        public StringBuilder Append(ushort value) { return Append(value.ToString()); }
        public StringBuilder Append(int value) { return Append(value.ToString()); }
        public StringBuilder Append(uint value) { return Append(value.ToString()); }
        public StringBuilder Append(long value) { return Append(value.ToString()); }
        public StringBuilder Append(ulong value) { return Append(value.ToString()); }
        public StringBuilder Append(float value) { return Append(value.ToString()); }
        public StringBuilder Append(double value) { return Append(value.ToString()); }

        public StringBuilder AppendLine() { return Append('\n'); }
        public StringBuilder AppendLine(string value) { Append(value); return Append('\n'); }

        public StringBuilder Clear()
        {
            _length = 0;
            return this;
        }

        public StringBuilder Insert(int index, string value)
        {
            if ((uint)index > (uint)_length) ThrowHelper.ArgumentOutOfRange();
            if (value == null || value.Length == 0) return this;
            int n = value.Length;
            EnsureCapacity(_length + n);
            for (int i = _length - 1; i >= index; i--) _chars[i + n] = _chars[i];
            for (int i = 0; i < n; i++) _chars[index + i] = value[i];
            _length += n;
            return this;
        }

        public StringBuilder Insert(int index, char value) { return Insert(index, value.ToString()); }
        public StringBuilder Insert(int index, int value) { return Insert(index, value.ToString()); }

        public StringBuilder Remove(int startIndex, int length)
        {
            if (startIndex < 0 || length < 0 || startIndex > _length - length) ThrowHelper.ArgumentOutOfRange();
            for (int i = startIndex + length; i < _length; i++) _chars[i - length] = _chars[i];
            _length -= length;
            return this;
        }

        public void CopyTo(int sourceIndex, char[] destination, int destinationIndex, int count)
        {
            if (destination == null) ThrowHelper.ArgumentNull();
            if (sourceIndex < 0 || count < 0 || sourceIndex > _length - count || destinationIndex < 0 ||
                destinationIndex > destination.Length - count)
                ThrowHelper.ArgumentOutOfRange();
            for (int i = 0; i < count; i++) destination[destinationIndex + i] = _chars[sourceIndex + i];
        }

        public override string ToString() { return new string(_chars, 0, _length); }

        public string ToString(int startIndex, int length)
        {
            if (startIndex < 0 || length < 0 || startIndex > _length - length) ThrowHelper.ArgumentOutOfRange();
            return new string(_chars, startIndex, length);
        }
    }
}
