// System.Runtime.CompilerServices.DefaultInterpolatedStringHandler: what C# 10+ compiles
// $"..." into (AppendLiteral / AppendFormatted / ToStringAndClear), over a StringBuilder.
// Formats and alignments go through string.Format, which formats boxed primitives like .NET
// (IL2C fix 55), so $"{x:0.00,8}" gives what .NET gives. The span overloads are left out (no
// spans in the runtime; the compiler only picks them for span arguments).

using System.Text;

namespace System.Runtime.CompilerServices
{
    public struct DefaultInterpolatedStringHandler
    {
        private StringBuilder _builder;

        public DefaultInterpolatedStringHandler(int literalLength, int formattedCount)
        {
            _builder = new StringBuilder(literalLength + formattedCount * 11);
        }

        public DefaultInterpolatedStringHandler(int literalLength, int formattedCount, IFormatProvider provider)
            : this(literalLength, formattedCount) { }

        private StringBuilder Builder
        {
            get
            {
                if (_builder == null) _builder = new StringBuilder();
                return _builder;
            }
        }

        public void AppendLiteral(string value) { Builder.Append(value); }

        public void AppendFormatted<T>(T value)
        {
            if (value != null) Builder.Append(value.ToString());
        }

        public void AppendFormatted<T>(T value, string format)
        {
            if (format == null) AppendFormatted(value);
            else Builder.Append(string.Format("{0:" + format + "}", value));
        }

        public void AppendFormatted<T>(T value, int alignment)
        {
            Builder.Append(string.Format("{0," + alignment.ToString() + "}", value));
        }

        public void AppendFormatted<T>(T value, int alignment, string format)
        {
            if (format == null) AppendFormatted(value, alignment);
            else Builder.Append(string.Format("{0," + alignment.ToString() + ":" + format + "}", value));
        }

        public void AppendFormatted(string value) { Builder.Append(value); }

        public void AppendFormatted(string value, int alignment = 0, string format = null)
        {
            if (alignment == 0 && format == null) Builder.Append(value);
            else AppendFormatted<string>(value, alignment, format);
        }

        public void AppendFormatted(object value, int alignment = 0, string format = null)
        {
            if (alignment == 0 && format == null) { if (value != null) Builder.Append(value.ToString()); }
            else if (format == null) AppendFormatted<object>(value, alignment);
            else AppendFormatted<object>(value, alignment, format);
        }

        public string ToStringAndClear()
        {
            string result = _builder != null ? _builder.ToString() : "";
            _builder = null;
            return result;
        }

        public override string ToString() { return _builder != null ? _builder.ToString() : ""; }
    }
}
