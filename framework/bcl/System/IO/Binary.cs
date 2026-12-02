// System.IO.BinaryWriter and BinaryReader: little-endian, strings with a 7-bit encoded length
// prefix and UTF-8 bytes, chars as UTF-8, as .NET writes and reads them.

using System.Text;

namespace System.IO
{
    public class BinaryWriter : IDisposable
    {
        protected Stream OutStream;
        private readonly Encoding _encoding;
        private readonly bool _leaveOpen;
        private readonly byte[] _buffer = new byte[8];

        protected BinaryWriter() { _encoding = Encoding.UTF8; }
        public BinaryWriter(Stream output) : this(output, Encoding.UTF8, false) { }
        public BinaryWriter(Stream output, Encoding encoding) : this(output, encoding, false) { }

        public BinaryWriter(Stream output, Encoding encoding, bool leaveOpen)
        {
            if (output == null || encoding == null) ThrowHelper.ArgumentNull();
            if (!output.CanWrite) throw new ArgumentException("Stream was not writable.");
            OutStream = output;
            _encoding = encoding;
            _leaveOpen = leaveOpen;
        }

        public virtual Stream BaseStream { get { Flush(); return OutStream; } }

        public virtual void Flush() { OutStream.Flush(); }
        public virtual long Seek(int offset, SeekOrigin origin) { return OutStream.Seek(offset, origin); }

        public virtual void Write(bool value) { OutStream.WriteByte((byte)(value ? 1 : 0)); }
        public virtual void Write(byte value) { OutStream.WriteByte(value); }
        public virtual void Write(sbyte value) { OutStream.WriteByte((byte)value); }
        public virtual void Write(byte[] buffer) { if (buffer == null) ThrowHelper.ArgumentNull(); OutStream.Write(buffer, 0, buffer.Length); }
        public virtual void Write(byte[] buffer, int index, int count) { OutStream.Write(buffer, index, count); }

        public virtual void Write(char ch)
        {
            byte[] bytes = _encoding.GetBytes(new string(ch, 1));
            OutStream.Write(bytes, 0, bytes.Length);
        }

        public virtual void Write(char[] chars)
        {
            if (chars == null) ThrowHelper.ArgumentNull();
            byte[] bytes = _encoding.GetBytes(new string(chars));
            OutStream.Write(bytes, 0, bytes.Length);
        }

        private void Little(ulong value, int count)
        {
            for (int i = 0; i < count; i++) _buffer[i] = (byte)(value >> (8 * i));
            OutStream.Write(_buffer, 0, count);
        }

        public virtual void Write(short value) { Little((ulong)(ushort)value, 2); }
        public virtual void Write(ushort value) { Little(value, 2); }
        public virtual void Write(int value) { Little((ulong)(uint)value, 4); }
        public virtual void Write(uint value) { Little(value, 4); }
        public virtual void Write(long value) { Little((ulong)value, 8); }
        public virtual void Write(ulong value) { Little(value, 8); }
        public virtual void Write(float value) { Write(BitConverter.SingleToInt32Bits(value)); }
        public virtual void Write(double value) { Write(BitConverter.DoubleToInt64Bits(value)); }

        public virtual void Write(string value)
        {
            if (value == null) ThrowHelper.ArgumentNull();
            byte[] bytes = _encoding.GetBytes(value);
            Write7BitEncodedInt(bytes.Length);
            OutStream.Write(bytes, 0, bytes.Length);
        }

        public void Write7BitEncodedInt(int value)
        {
            uint v = (uint)value;
            while (v >= 0x80)
            {
                OutStream.WriteByte((byte)(v | 0x80));
                v >>= 7;
            }
            OutStream.WriteByte((byte)v);
        }

        public virtual void Close() { Dispose(true); }
        public void Dispose() { Dispose(true); }

        protected virtual void Dispose(bool disposing)
        {
            if (OutStream == null) return;
            if (_leaveOpen) OutStream.Flush();
            else OutStream.Close();
        }
    }

    public class BinaryReader : IDisposable
    {
        private Stream _stream;
        private readonly Encoding _encoding;
        private readonly bool _leaveOpen;
        private readonly byte[] _buffer = new byte[8];

        public BinaryReader(Stream input) : this(input, Encoding.UTF8, false) { }
        public BinaryReader(Stream input, Encoding encoding) : this(input, encoding, false) { }

        public BinaryReader(Stream input, Encoding encoding, bool leaveOpen)
        {
            if (input == null || encoding == null) ThrowHelper.ArgumentNull();
            if (!input.CanRead) throw new ArgumentException("Stream was not readable.");
            _stream = input;
            _encoding = encoding;
            _leaveOpen = leaveOpen;
        }

        public virtual Stream BaseStream { get { return _stream; } }

        private void Fill(int count)
        {
            int read = 0;
            while (read < count)
            {
                int n = _stream.Read(_buffer, read, count - read);
                if (n <= 0) throw new EndOfStreamException();
                read += n;
            }
        }

        private ulong Little(int count)
        {
            Fill(count);
            ulong v = 0;
            for (int i = 0; i < count; i++) v |= (ulong)_buffer[i] << (8 * i);
            return v;
        }

        public virtual int Read() { return PeekOrRead(true); }
        public virtual int PeekChar() { return PeekOrRead(false); }

        private int PeekOrRead(bool advance)
        {
            if (!_stream.CanSeek && !advance) return -1;
            long start = _stream.CanSeek ? _stream.Position : 0;
            int b = _stream.ReadByte();
            if (b < 0) return -1;
            int c = b, extra = 0;
            if (b >= 0xF0) { c = b & 0x07; extra = 3; }
            else if (b >= 0xE0) { c = b & 0x0F; extra = 2; }
            else if (b >= 0xC0) { c = b & 0x1F; extra = 1; }
            for (int i = 0; i < extra; i++)
            {
                int n = _stream.ReadByte();
                if (n < 0) break;
                c = (c << 6) | (n & 0x3F);
            }
            if (!advance) _stream.Position = start;
            return c > 0xFFFF ? 0xFFFD : c;
        }

        public virtual int Read(byte[] buffer, int index, int count) { return _stream.Read(buffer, index, count); }

        public virtual bool ReadBoolean() { Fill(1); return _buffer[0] != 0; }
        public virtual byte ReadByte() { int b = _stream.ReadByte(); if (b < 0) throw new EndOfStreamException(); return (byte)b; }
        public virtual sbyte ReadSByte() { return (sbyte)ReadByte(); }

        public virtual char ReadChar()
        {
            int c = Read();
            if (c < 0) throw new EndOfStreamException();
            return (char)c;
        }

        public virtual char[] ReadChars(int count)
        {
            var chars = new char[count];
            int n = 0;
            for (; n < count; n++)
            {
                int c = Read();
                if (c < 0) break;
                chars[n] = (char)c;
            }
            if (n == count) return chars;
            var shorter = new char[n];
            Array.Copy(chars, shorter, n);
            return shorter;
        }

        public virtual byte[] ReadBytes(int count)
        {
            var bytes = new byte[count];
            int read = 0;
            while (read < count)
            {
                int n = _stream.Read(bytes, read, count - read);
                if (n <= 0) break;
                read += n;
            }
            if (read == count) return bytes;
            var shorter = new byte[read];
            Array.Copy(bytes, shorter, read);
            return shorter;
        }

        public virtual short ReadInt16() { return (short)Little(2); }
        public virtual ushort ReadUInt16() { return (ushort)Little(2); }
        public virtual int ReadInt32() { return (int)Little(4); }
        public virtual uint ReadUInt32() { return (uint)Little(4); }
        public virtual long ReadInt64() { return (long)Little(8); }
        public virtual ulong ReadUInt64() { return Little(8); }
        public virtual float ReadSingle() { return BitConverter.Int32BitsToSingle(ReadInt32()); }
        public virtual double ReadDouble() { return BitConverter.Int64BitsToDouble(ReadInt64()); }

        public int Read7BitEncodedInt()
        {
            int value = 0, shift = 0;
            while (true)
            {
                if (shift == 35) throw new FormatException("Too many bytes in what should have been a 7-bit encoded integer.");
                byte b = ReadByte();
                value |= (b & 0x7F) << shift;
                shift += 7;
                if ((b & 0x80) == 0) return value;
            }
        }

        public virtual string ReadString()
        {
            int length = Read7BitEncodedInt();
            if (length < 0) throw new IOException("BinaryReader encountered an invalid string length.");
            if (length == 0) return "";
            byte[] bytes = ReadBytes(length);
            if (bytes.Length != length) throw new EndOfStreamException();
            return _encoding.GetString(bytes, 0, length);
        }

        public virtual void Close() { Dispose(true); }
        public void Dispose() { Dispose(true); }

        protected virtual void Dispose(bool disposing)
        {
            if (_stream == null) return;
            if (!_leaveOpen) _stream.Close();
            _stream = null;
        }
    }
}
