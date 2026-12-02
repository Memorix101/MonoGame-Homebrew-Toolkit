// System.IO.TextReader and StreamReader for the MonoGame Homebrew Toolkit (.NET 8 API, subset).
//
// StreamReader reads UTF-8 (.NET's default) and, as with detectEncodingFromByteOrderMarks =
// true (the default), switches to UTF-16 LE/BE when the stream starts with their byte order
// mark; a UTF-8 BOM is skipped. Invalid UTF-8 becomes U+FFFD, as in .NET. ReadLine ends lines
// at "\n", "\r" and "\r\n". No Encoding parameter yet (System.Text.Encoding is not in the
// mini BCL).

using System.Text;

namespace System.IO
{
    public abstract class TextReader : IDisposable
    {
        public virtual int Peek() { return -1; }

        public virtual int Read() { return -1; }

        public virtual int Read(char[] buffer, int index, int count)
        {
            if (buffer == null) ThrowHelper.ArgumentNull();
            if (index < 0 || count < 0 || buffer.Length - index < count) ThrowHelper.ArgumentOutOfRange();
            int n = 0;
            for (; n < count; n++)
            {
                int c = Read();
                if (c == -1) break;
                buffer[index + n] = (char)c;
            }
            return n;
        }

        public virtual string ReadLine()
        {
            char[] line = new char[128];
            int length = 0;
            while (true)
            {
                int c = Read();
                if (c == -1)
                    return length > 0 ? new string(line, 0, length) : null;
                if (c == '\r' || c == '\n')
                {
                    if (c == '\r' && Peek() == '\n') Read();
                    return new string(line, 0, length);
                }
                if (length == line.Length)
                {
                    char[] bigger = new char[line.Length * 2];
                    for (int i = 0; i < length; i++) bigger[i] = line[i];
                    line = bigger;
                }
                line[length++] = (char)c;
            }
        }

        public virtual string ReadToEnd()
        {
            char[] text = new char[256];
            int length = 0;
            int c;
            while ((c = Read()) != -1)
            {
                if (length == text.Length)
                {
                    char[] bigger = new char[text.Length * 2];
                    for (int i = 0; i < length; i++) bigger[i] = text[i];
                    text = bigger;
                }
                text[length++] = (char)c;
            }
            return new string(text, 0, length);
        }

        public virtual void Close() { Dispose(true); }

        public void Dispose() { Dispose(true); }

        protected virtual void Dispose(bool disposing) { }
    }

    public class StreamReader : TextReader
    {
        private const int Utf8 = 0, Utf16LE = 1, Utf16BE = 2;

        private Stream _stream;
        private readonly bool _leaveOpen;
        private readonly bool _detect;
        private readonly byte[] _bytes = new byte[1024];
        private int _bytePos, _byteLen;
        private bool _started;
        private int _encoding = Utf8;
        private int _pending = -1;       // decoded char not consumed yet (Peek)
        private int _lowSurrogate = -1;  // second half of a 4-byte UTF-8 sequence

        public StreamReader(Stream stream) : this(stream, true, false) { }

        public StreamReader(Stream stream, bool detectEncodingFromByteOrderMarks)
            : this(stream, detectEncodingFromByteOrderMarks, false) { }

        private StreamReader(Stream stream, bool detect, bool leaveOpen)
        {
            if (stream == null) ThrowHelper.ArgumentNull();
            if (!stream.CanRead) throw new ArgumentException("Stream was not readable.");
            _stream = stream;
            _detect = detect;
            _leaveOpen = leaveOpen;
        }

        public virtual Stream BaseStream { get { return _stream; } }

        public bool EndOfStream
        {
            get { return Peek() == -1; }
        }

        // Makes at least `need` bytes available if the stream has them.
        private void Fill(int need)
        {
            if (_byteLen - _bytePos >= need) return;
            int left = _byteLen - _bytePos;
            for (int i = 0; i < left; i++) _bytes[i] = _bytes[_bytePos + i];
            _bytePos = 0;
            _byteLen = left;
            while (_byteLen < need)
            {
                int n = _stream.Read(_bytes, _byteLen, _bytes.Length - _byteLen);
                if (n <= 0) break;
                _byteLen += n;
            }
        }

        private int NextByte()
        {
            Fill(1);
            return _bytePos < _byteLen ? _bytes[_bytePos++] : -1;
        }

        private void Start()
        {
            _started = true;
            Fill(3);
            int n = _byteLen - _bytePos;
            if (n >= 3 && _bytes[_bytePos] == 0xEF && _bytes[_bytePos + 1] == 0xBB && _bytes[_bytePos + 2] == 0xBF)
                _bytePos += 3;
            else if (_detect && n >= 2 && _bytes[_bytePos] == 0xFF && _bytes[_bytePos + 1] == 0xFE)
            {
                _encoding = Utf16LE;
                _bytePos += 2;
            }
            else if (_detect && n >= 2 && _bytes[_bytePos] == 0xFE && _bytes[_bytePos + 1] == 0xFF)
            {
                _encoding = Utf16BE;
                _bytePos += 2;
            }
        }

        private int Decode()
        {
            if (_lowSurrogate >= 0)
            {
                int low = _lowSurrogate;
                _lowSurrogate = -1;
                return low;
            }
            if (!_started) Start();
            if (_encoding != Utf8)
            {
                int b0 = NextByte();
                if (b0 < 0) return -1;
                int b1 = NextByte();
                if (b1 < 0) return 0xFFFD;
                return _encoding == Utf16LE ? (b0 | (b1 << 8)) : ((b0 << 8) | b1);
            }
            int b = NextByte();
            if (b < 0x80) return b;   // ASCII or -1
            int extra, code;
            if ((b & 0xE0) == 0xC0) { extra = 1; code = b & 0x1F; }
            else if ((b & 0xF0) == 0xE0) { extra = 2; code = b & 0x0F; }
            else if ((b & 0xF8) == 0xF0) { extra = 3; code = b & 0x07; }
            else return 0xFFFD;
            Fill(extra);
            for (int i = 0; i < extra; i++)
            {
                if (_bytePos >= _byteLen || (_bytes[_bytePos] & 0xC0) != 0x80) return 0xFFFD;
                code = (code << 6) | (_bytes[_bytePos++] & 0x3F);
            }
            if (code > 0xFFFF)
            {
                code -= 0x10000;
                _lowSurrogate = 0xDC00 + (code & 0x3FF);
                return 0xD800 + (code >> 10);
            }
            return code;
        }

        public override int Peek()
        {
            if (_stream == null) throw new ObjectDisposedException(null, "Cannot read from a closed TextReader.");
            if (_pending == -1) _pending = Decode();
            return _pending;
        }

        public override int Read()
        {
            if (_stream == null) throw new ObjectDisposedException(null, "Cannot read from a closed TextReader.");
            if (_pending != -1)
            {
                int c = _pending;
                _pending = -1;
                return c;
            }
            return Decode();
        }

        public void DiscardBufferedData()
        {
            _bytePos = _byteLen = 0;
            _pending = -1;
            _lowSurrogate = -1;
        }

        protected override void Dispose(bool disposing)
        {
            if (_stream != null && !_leaveOpen) _stream.Close();
            _stream = null;
        }
    }
}
