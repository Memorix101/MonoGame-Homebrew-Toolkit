// System.IO.TextWriter and StreamWriter (subset): UTF-8 without a BOM by default, as .NET;
// NewLine is Environment.NewLine. Numbers are formatted like their ToString().

using System.Text;

namespace System.IO
{
    public abstract class TextWriter : IDisposable
    {
        public virtual string NewLine { get; set; } = Environment.NewLine;
        public abstract Encoding Encoding { get; }

        public abstract void Write(char value);

        public virtual void Write(string value)
        {
            if (value == null) return;
            for (int i = 0; i < value.Length; i++) Write(value[i]);
        }

        public virtual void Write(char[] buffer)
        {
            if (buffer != null) Write(buffer, 0, buffer.Length);
        }

        public virtual void Write(char[] buffer, int index, int count)
        {
            for (int i = 0; i < count; i++) Write(buffer[index + i]);
        }

        public virtual void Write(bool value) { Write(value ? "True" : "False"); }
        public virtual void Write(int value) { Write(value.ToString()); }
        public virtual void Write(uint value) { Write(value.ToString()); }
        public virtual void Write(long value) { Write(value.ToString()); }
        public virtual void Write(ulong value) { Write(value.ToString()); }
        public virtual void Write(float value) { Write(value.ToString()); }
        public virtual void Write(double value) { Write(value.ToString()); }
        public virtual void Write(object value) { if (value != null) Write(value.ToString()); }
        public virtual void Write(string format, object arg0) { Write(string.Format(format, arg0)); }
        public virtual void Write(string format, object arg0, object arg1) { Write(string.Format(format, arg0, arg1)); }
        public virtual void Write(string format, params object[] arg) { Write(string.Format(format, arg)); }

        public virtual void WriteLine() { Write(NewLine); }
        public virtual void WriteLine(string value) { Write(value); Write(NewLine); }
        public virtual void WriteLine(char value) { Write(value); Write(NewLine); }
        public virtual void WriteLine(char[] buffer) { Write(buffer); Write(NewLine); }
        public virtual void WriteLine(bool value) { Write(value); Write(NewLine); }
        public virtual void WriteLine(int value) { Write(value); Write(NewLine); }
        public virtual void WriteLine(uint value) { Write(value); Write(NewLine); }
        public virtual void WriteLine(long value) { Write(value); Write(NewLine); }
        public virtual void WriteLine(ulong value) { Write(value); Write(NewLine); }
        public virtual void WriteLine(float value) { Write(value); Write(NewLine); }
        public virtual void WriteLine(double value) { Write(value); Write(NewLine); }
        public virtual void WriteLine(object value) { Write(value); Write(NewLine); }
        public virtual void WriteLine(string format, object arg0) { WriteLine(string.Format(format, arg0)); }
        public virtual void WriteLine(string format, object arg0, object arg1) { WriteLine(string.Format(format, arg0, arg1)); }
        public virtual void WriteLine(string format, params object[] arg) { WriteLine(string.Format(format, arg)); }

        public virtual void Flush() { }
        public virtual void Close() { Dispose(true); }
        public void Dispose() { Dispose(true); }
        protected virtual void Dispose(bool disposing) { }
    }

    public class StreamWriter : TextWriter
    {
        private readonly Stream _stream;
        private readonly Encoding _encoding;
        private readonly bool _leaveOpen;
        private readonly StringBuilder _pending = new StringBuilder();
        private bool _closed;

        public StreamWriter(Stream stream) : this(stream, Encoding.UTF8, false) { }
        public StreamWriter(Stream stream, Encoding encoding) : this(stream, encoding, false) { }
        public StreamWriter(Stream stream, Encoding encoding, int bufferSize) : this(stream, encoding, false) { }
        public StreamWriter(Stream stream, Encoding encoding, int bufferSize, bool leaveOpen) : this(stream, encoding, leaveOpen) { }

        private StreamWriter(Stream stream, Encoding encoding, bool leaveOpen)
        {
            if (stream == null) ThrowHelper.ArgumentNull();
            if (!stream.CanWrite) throw new ArgumentException("Stream was not writable.");
            _stream = stream;
            _encoding = encoding ?? Encoding.UTF8;
            _leaveOpen = leaveOpen;
        }

        public StreamWriter(string path) : this(path, false) { }

        public StreamWriter(string path, bool append)
            : this(new FileStream(path, append ? FileMode.Append : FileMode.Create, FileAccess.Write), Encoding.UTF8, false) { }

        public StreamWriter(string path, bool append, Encoding encoding)
            : this(new FileStream(path, append ? FileMode.Append : FileMode.Create, FileAccess.Write), encoding, false) { }

        public bool AutoFlush { get; set; }
        public Stream BaseStream { get { return _stream; } }
        public override Encoding Encoding { get { return _encoding; } }

        public override void Write(char value)
        {
            _pending.Append(value);
            if (AutoFlush) Flush();
        }

        public override void Write(string value)
        {
            if (value == null) return;
            _pending.Append(value);
            if (AutoFlush) Flush();
        }

        public override void Flush()
        {
            if (_closed) return;
            if (_pending.Length > 0)
            {
                byte[] bytes = _encoding.GetBytes(_pending.ToString());
                _stream.Write(bytes, 0, bytes.Length);
                _pending.Clear();
            }
            _stream.Flush();
        }

        protected override void Dispose(bool disposing)
        {
            if (_closed) return;
            Flush();
            _closed = true;
            if (!_leaveOpen) _stream.Close();
        }
    }
}
