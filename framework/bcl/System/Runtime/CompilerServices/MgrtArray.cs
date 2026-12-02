// Multidimensional arrays for the MonoGame Homebrew Toolkit. IL2C only has vectors (T[]), so mgrtlink
// (MdArrays.cs) rewrites every T[,] / T[,,] of the game into MgrtArray2<T> / MgrtArray3<T>: the
// CLR's array methods (.ctor, Get, Set, Address) and the System.Array members used on them
// (Length, Rank, GetLength, GetUpperBound, GetLowerBound) map to the members here. Elements
// are stored row-major in one vector, as the CLR does; the exceptions are the CLR's
// (OverflowException for a negative length, IndexOutOfRangeException for a bad index or
// dimension).

namespace System.Runtime.CompilerServices
{
    public sealed class MgrtArray2<T>
    {
        private readonly T[] _data;
        private readonly int _length0;
        private readonly int _length1;

        public MgrtArray2(int length0, int length1)
        {
            if (length0 < 0 || length1 < 0) throw new OverflowException("Arithmetic operation resulted in an overflow.");
            _length0 = length0;
            _length1 = length1;
            _data = new T[length0 * length1];
        }

        private int Index(int i0, int i1)
        {
            if ((uint)i0 >= (uint)_length0 || (uint)i1 >= (uint)_length1) throw new IndexOutOfRangeException();
            return (i0) * _length1 + i1;
        }

        public T Get(int i0, int i1) { return _data[Index(i0, i1)]; }
        public void Set(int i0, int i1, T value) { _data[Index(i0, i1)] = value; }
        public ref T Address(int i0, int i1) { return ref _data[Index(i0, i1)]; }

        public int Length { get { return _data.Length; } }
        public long LongLength { get { return _data.Length; } }
        public int Rank { get { return 2; } }

        public int GetLength(int dimension)
        {
            if (dimension == 0) return _length0;
            if (dimension == 1) return _length1;
            throw new IndexOutOfRangeException();
        }

        public int GetUpperBound(int dimension) { return GetLength(dimension) - 1; }
        public int GetLowerBound(int dimension) { GetLength(dimension); return 0; }
        public long GetLongLength(int dimension) { return GetLength(dimension); }
    }

    public sealed class MgrtArray3<T>
    {
        private readonly T[] _data;
        private readonly int _length0;
        private readonly int _length1;
        private readonly int _length2;

        public MgrtArray3(int length0, int length1, int length2)
        {
            if (length0 < 0 || length1 < 0 || length2 < 0) throw new OverflowException("Arithmetic operation resulted in an overflow.");
            _length0 = length0;
            _length1 = length1;
            _length2 = length2;
            _data = new T[length0 * length1 * length2];
        }

        private int Index(int i0, int i1, int i2)
        {
            if ((uint)i0 >= (uint)_length0 || (uint)i1 >= (uint)_length1 || (uint)i2 >= (uint)_length2) throw new IndexOutOfRangeException();
            return ((i0) * _length1 + i1) * _length2 + i2;
        }

        public T Get(int i0, int i1, int i2) { return _data[Index(i0, i1, i2)]; }
        public void Set(int i0, int i1, int i2, T value) { _data[Index(i0, i1, i2)] = value; }
        public ref T Address(int i0, int i1, int i2) { return ref _data[Index(i0, i1, i2)]; }

        public int Length { get { return _data.Length; } }
        public long LongLength { get { return _data.Length; } }
        public int Rank { get { return 3; } }

        public int GetLength(int dimension)
        {
            if (dimension == 0) return _length0;
            if (dimension == 1) return _length1;
            if (dimension == 2) return _length2;
            throw new IndexOutOfRangeException();
        }

        public int GetUpperBound(int dimension) { return GetLength(dimension) - 1; }
        public int GetLowerBound(int dimension) { GetLength(dimension); return 0; }
        public long GetLongLength(int dimension) { return GetLength(dimension); }
    }
}
