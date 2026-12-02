// System.IO.Stream, MemoryStream and SeekOrigin for the MonoGame Homebrew Toolkit (.NET 8 API,
// subset). Stream has .NET's members and defaults (ReadByte/WriteByte through Read/Write,
// Close calls Dispose, CopyTo with an 81920-byte buffer); no async, no timeouts.

namespace System.IO
{
    public enum SeekOrigin
    {
        Begin = 0,
        Current = 1,
        End = 2,
    }

    public abstract class Stream : IDisposable
    {
        public static readonly Stream Null = new MemoryStream(new byte[0], false);

        public abstract bool CanRead { get; }
        public abstract bool CanSeek { get; }
        public abstract bool CanWrite { get; }
        public virtual bool CanTimeout { get { return false; } }
        public abstract long Length { get; }
        public abstract long Position { get; set; }

        public abstract void Flush();
        public abstract int Read(byte[] buffer, int offset, int count);
        public abstract long Seek(long offset, SeekOrigin origin);
        public abstract void SetLength(long value);
        public abstract void Write(byte[] buffer, int offset, int count);

        public virtual int ReadByte()
        {
            byte[] one = new byte[1];
            return Read(one, 0, 1) == 0 ? -1 : one[0];
        }

        public virtual void WriteByte(byte value)
        {
            byte[] one = new byte[1];
            one[0] = value;
            Write(one, 0, 1);
        }

        public void CopyTo(Stream destination)
        {
            CopyTo(destination, 81920);
        }

        public virtual void CopyTo(Stream destination, int bufferSize)
        {
            if (destination == null) ThrowHelper.ArgumentNull();
            byte[] buffer = new byte[bufferSize];
            int read;
            while ((read = Read(buffer, 0, buffer.Length)) != 0)
                destination.Write(buffer, 0, read);
        }

        public virtual void Close()
        {
            Dispose(true);
        }

        public void Dispose()
        {
            Close();
        }

        protected virtual void Dispose(bool disposing) { }
    }

    public class MemoryStream : Stream
    {
        private byte[] _buffer;
        private readonly int _origin;
        private int _position;
        private int _length;
        private int _capacity;
        private readonly bool _expandable;
        private bool _writable;
        private bool _isOpen;

        public MemoryStream() : this(0) { }

        public MemoryStream(int capacity)
        {
            if (capacity < 0) ThrowHelper.ArgumentOutOfRange();
            _buffer = new byte[capacity];
            _capacity = capacity;
            _expandable = true;
            _writable = true;
            _isOpen = true;
        }

        public MemoryStream(byte[] buffer) : this(buffer, true) { }

        public MemoryStream(byte[] buffer, bool writable)
        {
            if (buffer == null) ThrowHelper.ArgumentNull();
            _buffer = buffer;
            _length = _capacity = buffer.Length;
            _writable = writable;
            _isOpen = true;
        }

        public MemoryStream(byte[] buffer, int index, int count) : this(buffer, index, count, true) { }

        public MemoryStream(byte[] buffer, int index, int count, bool writable)
        {
            if (buffer == null) ThrowHelper.ArgumentNull();
            if (index < 0 || count < 0 || buffer.Length - index < count) ThrowHelper.ArgumentOutOfRange();
            _buffer = buffer;
            _origin = _position = index;
            _length = _capacity = index + count;
            _writable = writable;
            _isOpen = true;
        }

        public override bool CanRead { get { return _isOpen; } }
        public override bool CanSeek { get { return _isOpen; } }
        public override bool CanWrite { get { return _writable; } }

        public virtual int Capacity
        {
            get { EnsureOpen(); return _capacity - _origin; }
            set
            {
                if (value < _length - _origin) ThrowHelper.ArgumentOutOfRange();
                EnsureOpen();
                if (!_expandable && value != Capacity) ThrowHelper.NotSupported();
                if (_expandable && value != _capacity)
                {
                    byte[] bigger = new byte[value];
                    for (int i = 0; i < _length; i++) bigger[i] = _buffer[i];
                    _buffer = bigger;
                    _capacity = value;
                }
            }
        }

        public override long Length { get { EnsureOpen(); return _length - _origin; } }

        public override long Position
        {
            get { EnsureOpen(); return _position - _origin; }
            set
            {
                if (value < 0 || value > int.MaxValue) ThrowHelper.ArgumentOutOfRange();
                EnsureOpen();
                _position = _origin + (int)value;
            }
        }

        private void EnsureOpen()
        {
            if (!_isOpen) throw new ObjectDisposedException(null, "Cannot access a closed Stream.");
        }

        public override void Flush() { }

        public virtual byte[] GetBuffer() { return _buffer; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (buffer == null) ThrowHelper.ArgumentNull();
            if (offset < 0 || count < 0 || buffer.Length - offset < count) ThrowHelper.ArgumentOutOfRange();
            EnsureOpen();
            int n = _length - _position;
            if (n > count) n = count;
            if (n <= 0) return 0;
            for (int i = 0; i < n; i++) buffer[offset + i] = _buffer[_position + i];
            _position += n;
            return n;
        }

        public override int ReadByte()
        {
            EnsureOpen();
            if (_position >= _length) return -1;
            return _buffer[_position++];
        }

        public override long Seek(long offset, SeekOrigin loc)
        {
            EnsureOpen();
            long target;
            switch (loc)
            {
                case SeekOrigin.Begin: target = _origin + offset; break;
                case SeekOrigin.Current: target = _position + offset; break;
                case SeekOrigin.End: target = _length + offset; break;
                default: ThrowHelper.Argument(); return 0;
            }
            if (target < _origin) throw new IOException("An attempt was made to move the position before the beginning of the stream.");
            _position = (int)target;
            return _position - _origin;
        }

        public override void SetLength(long value)
        {
            if (value < 0 || value > int.MaxValue) ThrowHelper.ArgumentOutOfRange();
            EnsureOpen();
            if (!_writable) ThrowHelper.NotSupported();
            int newLength = _origin + (int)value;
            EnsureCapacity(newLength);
            for (int i = _length; i < newLength; i++) _buffer[i] = 0;
            _length = newLength;
            if (_position > newLength) _position = newLength;
        }

        private void EnsureCapacity(int value)
        {
            if (value <= _capacity) return;
            if (!_expandable) ThrowHelper.NotSupported();
            int newCapacity = value < 256 ? 256 : value;
            if (newCapacity < _capacity * 2) newCapacity = _capacity * 2;
            Capacity = newCapacity;
        }

        public virtual byte[] ToArray()
        {
            int count = _length - _origin;
            byte[] copy = new byte[count];
            for (int i = 0; i < count; i++) copy[i] = _buffer[_origin + i];
            return copy;
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (buffer == null) ThrowHelper.ArgumentNull();
            if (offset < 0 || count < 0 || buffer.Length - offset < count) ThrowHelper.ArgumentOutOfRange();
            EnsureOpen();
            if (!_writable) ThrowHelper.NotSupported();
            int end = _position + count;
            if (end > _length)
            {
                EnsureCapacity(end);
                for (int i = _length; i < _position; i++) _buffer[i] = 0;
                _length = end;
            }
            for (int i = 0; i < count; i++) _buffer[_position + i] = buffer[offset + i];
            _position = end;
        }

        public override void WriteByte(byte value)
        {
            byte[] one = new byte[1];
            one[0] = value;
            Write(one, 0, 1);
        }

        protected override void Dispose(bool disposing)
        {
            _isOpen = false;
            _writable = false;
        }
    }
}
