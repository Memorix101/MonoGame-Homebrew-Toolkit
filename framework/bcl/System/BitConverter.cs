// System.BitConverter: little-endian (the PC and the Dreamcast). The float and double bit
// patterns come from the runtime (MgrtNumbers.c, IL2C fix 61).

using System.Runtime.InteropServices;

namespace System
{
    public static class BitConverter
    {
        [DllImport("__Internal")] private static extern int mgrt_single_bits(float value);
        [DllImport("__Internal")] private static extern float mgrt_bits_single(int bits);
        [DllImport("__Internal")] private static extern long mgrt_double_bits(double value);
        [DllImport("__Internal")] private static extern double mgrt_bits_double(long bits);

        public static readonly bool IsLittleEndian = true;

        public static int SingleToInt32Bits(float value) { return mgrt_single_bits(value); }
        public static float Int32BitsToSingle(int value) { return mgrt_bits_single(value); }
        public static long DoubleToInt64Bits(double value) { return mgrt_double_bits(value); }
        public static double Int64BitsToDouble(long value) { return mgrt_bits_double(value); }

        private static byte[] Bytes(ulong value, int count)
        {
            var b = new byte[count];
            for (int i = 0; i < count; i++) b[i] = (byte)(value >> (8 * i));
            return b;
        }

        private static ulong Value(byte[] value, int startIndex, int count)
        {
            if (value == null) ThrowHelper.ArgumentNull();
            if (startIndex < 0 || startIndex + count > value.Length) throw new ArgumentOutOfRangeException("startIndex");
            ulong v = 0;
            for (int i = 0; i < count; i++) v |= (ulong)value[startIndex + i] << (8 * i);
            return v;
        }

        public static byte[] GetBytes(bool value) { return new byte[] { (byte)(value ? 1 : 0) }; }
        public static byte[] GetBytes(char value) { return Bytes(value, 2); }
        public static byte[] GetBytes(short value) { return Bytes((ushort)value, 2); }
        public static byte[] GetBytes(ushort value) { return Bytes(value, 2); }
        public static byte[] GetBytes(int value) { return Bytes((uint)value, 4); }
        public static byte[] GetBytes(uint value) { return Bytes(value, 4); }
        public static byte[] GetBytes(long value) { return Bytes((ulong)value, 8); }
        public static byte[] GetBytes(ulong value) { return Bytes(value, 8); }
        public static byte[] GetBytes(float value) { return Bytes((uint)SingleToInt32Bits(value), 4); }
        public static byte[] GetBytes(double value) { return Bytes((ulong)DoubleToInt64Bits(value), 8); }

        public static bool ToBoolean(byte[] value, int startIndex) { return Value(value, startIndex, 1) != 0; }
        public static char ToChar(byte[] value, int startIndex) { return (char)Value(value, startIndex, 2); }
        public static short ToInt16(byte[] value, int startIndex) { return (short)Value(value, startIndex, 2); }
        public static ushort ToUInt16(byte[] value, int startIndex) { return (ushort)Value(value, startIndex, 2); }
        public static int ToInt32(byte[] value, int startIndex) { return (int)Value(value, startIndex, 4); }
        public static uint ToUInt32(byte[] value, int startIndex) { return (uint)Value(value, startIndex, 4); }
        public static long ToInt64(byte[] value, int startIndex) { return (long)Value(value, startIndex, 8); }
        public static ulong ToUInt64(byte[] value, int startIndex) { return Value(value, startIndex, 8); }
        public static float ToSingle(byte[] value, int startIndex) { return Int32BitsToSingle(ToInt32(value, startIndex)); }
        public static double ToDouble(byte[] value, int startIndex) { return Int64BitsToDouble(ToInt64(value, startIndex)); }

        public static string ToString(byte[] value)
        {
            if (value == null) ThrowHelper.ArgumentNull();
            return ToString(value, 0, value.Length);
        }

        public static string ToString(byte[] value, int startIndex, int length)
        {
            const string hex = "0123456789ABCDEF";
            var chars = new char[length > 0 ? length * 3 - 1 : 0];
            for (int i = 0; i < length; i++)
            {
                byte b = value[startIndex + i];
                chars[i * 3] = hex[b >> 4];
                chars[i * 3 + 1] = hex[b & 15];
                if (i < length - 1) chars[i * 3 + 2] = '-';
            }
            return new string(chars);
        }
    }
}
