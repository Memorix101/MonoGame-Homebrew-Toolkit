// Vertex declarations, the built-in vertex types, vertex and index buffers (MonoGame 3.5 API).
//
// The core reads vertices as raw memory with the layout of the declaration (runtime/core/
// mgrt_3d.c): position (Vector3), colour (Color), texture coordinate 0 (Vector2) and normal
// (Vector3) are used, other elements are skipped. Buffers keep their data in managed arrays;
// the platforms have no vertex buffers of their own (the core transforms on the CPU).

using System;

namespace Microsoft.Xna.Framework.Graphics
{
    public enum PrimitiveType
    {
        TriangleList = 0,
        TriangleStrip = 1,
        LineList = 2,
        LineStrip = 3,
    }

    public enum VertexElementFormat
    {
        Single, Vector2, Vector3, Vector4, Color, Byte4, Short2, Short4, NormalizedShort2, NormalizedShort4, HalfVector2, HalfVector4,
    }

    public enum VertexElementUsage
    {
        Position, Color, TextureCoordinate, Normal, Binormal, Tangent, BlendIndices, BlendWeight, Depth, Fog, PointSize, Sample, TessellateFactor,
    }

    public enum BufferUsage { None, WriteOnly }

    public enum IndexElementSize { SixteenBits, ThirtyTwoBits }

    public enum SetDataOptions { None, Discard, NoOverwrite }

    public struct VertexElement
    {
        private int _offset;
        private VertexElementFormat _format;
        private VertexElementUsage _usage;
        private int _usageIndex;

        public VertexElement(int offset, VertexElementFormat elementFormat, VertexElementUsage elementUsage, int usageIndex)
        {
            _offset = offset;
            _format = elementFormat;
            _usage = elementUsage;
            _usageIndex = usageIndex;
        }

        public int Offset { get { return _offset; } set { _offset = value; } }
        public VertexElementFormat VertexElementFormat { get { return _format; } set { _format = value; } }
        public VertexElementUsage VertexElementUsage { get { return _usage; } set { _usage = value; } }
        public int UsageIndex { get { return _usageIndex; } set { _usageIndex = value; } }

        internal static int SizeOf(VertexElementFormat format)
        {
            switch (format)
            {
                case VertexElementFormat.Single: return 4;
                case VertexElementFormat.Vector2: return 8;
                case VertexElementFormat.Vector3: return 12;
                case VertexElementFormat.Vector4: return 16;
                case VertexElementFormat.Color: return 4;
                case VertexElementFormat.Byte4: return 4;
                case VertexElementFormat.Short2: return 4;
                case VertexElementFormat.Short4: return 8;
                case VertexElementFormat.NormalizedShort2: return 4;
                case VertexElementFormat.NormalizedShort4: return 8;
                case VertexElementFormat.HalfVector2: return 4;
                case VertexElementFormat.HalfVector4: return 8;
            }
            return 0;
        }
    }

    public class VertexDeclaration : GraphicsResource
    {
        private readonly VertexElement[] _elements;
        // stride, offsets of position, colour, texture coordinate 0, normal (-1: none) for the core
        internal readonly int[] MgrtLayout;

        public VertexDeclaration(params VertexElement[] elements) : this(StrideOf(elements), elements) { }

        public VertexDeclaration(int vertexStride, params VertexElement[] elements)
        {
            if (elements == null || elements.Length == 0) throw new ArgumentNullException("elements");
            _elements = CopyOf(elements);
            VertexStride = vertexStride;
            // stride, position, colour, texture coordinate, normal, texture coordinate 1
            // (DualTextureEffect's second set), blend indices (Byte4), blend weights (Vector4;
            // SkinnedEffect): offsets, -1 when absent
            MgrtLayout = new int[] { vertexStride, -1, -1, -1, -1, -1, -1, -1 };
            for (int i = 0; i < _elements.Length; i++)
            {
                var e = _elements[i];
                if (e.UsageIndex == 1 && e.VertexElementUsage == VertexElementUsage.TextureCoordinate && e.VertexElementFormat == VertexElementFormat.Vector2)
                    MgrtLayout[5] = e.Offset;
                if (e.UsageIndex != 0) continue;
                if (e.VertexElementUsage == VertexElementUsage.Position && e.VertexElementFormat == VertexElementFormat.Vector3) MgrtLayout[1] = e.Offset;
                else if (e.VertexElementUsage == VertexElementUsage.Color && e.VertexElementFormat == VertexElementFormat.Color) MgrtLayout[2] = e.Offset;
                else if (e.VertexElementUsage == VertexElementUsage.TextureCoordinate && e.VertexElementFormat == VertexElementFormat.Vector2) MgrtLayout[3] = e.Offset;
                else if (e.VertexElementUsage == VertexElementUsage.Normal && e.VertexElementFormat == VertexElementFormat.Vector3) MgrtLayout[4] = e.Offset;
                else if (e.VertexElementUsage == VertexElementUsage.BlendIndices && e.VertexElementFormat == VertexElementFormat.Byte4) MgrtLayout[6] = e.Offset;
                else if (e.VertexElementUsage == VertexElementUsage.BlendWeight && e.VertexElementFormat == VertexElementFormat.Vector4) MgrtLayout[7] = e.Offset;
            }
            if (MgrtLayout[1] < 0) throw new NotSupportedException("VertexDeclaration: the position must be a Vector3");
        }

        private static int StrideOf(VertexElement[] elements)
        {
            if (elements == null) throw new ArgumentNullException("elements");
            int stride = 0;
            for (int i = 0; i < elements.Length; i++)
                stride = Math.Max(stride, elements[i].Offset + VertexElement.SizeOf(elements[i].VertexElementFormat));
            return stride;
        }

        public int VertexStride { get; private set; }

        public VertexElement[] GetVertexElements() { return CopyOf(_elements); }

        private static VertexElement[] CopyOf(VertexElement[] elements)
        {
            var copy = new VertexElement[elements.Length];
            Array.Copy(elements, copy, elements.Length);
            return copy;
        }
    }

    public interface IVertexType
    {
        VertexDeclaration VertexDeclaration { get; }
    }

    public struct VertexPositionColor : IVertexType
    {
        public Vector3 Position;
        public Color Color;

        public static readonly VertexDeclaration VertexDeclaration = new VertexDeclaration(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Color, VertexElementUsage.Color, 0));

        public VertexPositionColor(Vector3 position, Color color)
        {
            Position = position;
            Color = color;
        }

        VertexDeclaration IVertexType.VertexDeclaration { get { return VertexDeclaration; } }
    }

    public struct VertexPositionTexture : IVertexType
    {
        public Vector3 Position;
        public Vector2 TextureCoordinate;

        public static readonly VertexDeclaration VertexDeclaration = new VertexDeclaration(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0));

        public VertexPositionTexture(Vector3 position, Vector2 textureCoordinate)
        {
            Position = position;
            TextureCoordinate = textureCoordinate;
        }

        VertexDeclaration IVertexType.VertexDeclaration { get { return VertexDeclaration; } }
    }

    public struct VertexPositionColorTexture : IVertexType
    {
        public Vector3 Position;
        public Color Color;
        public Vector2 TextureCoordinate;

        public static readonly VertexDeclaration VertexDeclaration = new VertexDeclaration(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Color, VertexElementUsage.Color, 0),
            new VertexElement(16, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0));

        public VertexPositionColorTexture(Vector3 position, Color color, Vector2 textureCoordinate)
        {
            Position = position;
            Color = color;
            TextureCoordinate = textureCoordinate;
        }

        VertexDeclaration IVertexType.VertexDeclaration { get { return VertexDeclaration; } }
    }

    public struct VertexPositionNormalTexture : IVertexType
    {
        public Vector3 Position;
        public Vector3 Normal;
        public Vector2 TextureCoordinate;

        public static readonly VertexDeclaration VertexDeclaration = new VertexDeclaration(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Vector3, VertexElementUsage.Normal, 0),
            new VertexElement(24, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0));

        public VertexPositionNormalTexture(Vector3 position, Vector3 normal, Vector2 textureCoordinate)
        {
            Position = position;
            Normal = normal;
            TextureCoordinate = textureCoordinate;
        }

        VertexDeclaration IVertexType.VertexDeclaration { get { return VertexDeclaration; } }
    }

    public class VertexBuffer : GraphicsResource
    {
        // VertexCount * VertexStride bytes; the core reads the vertices from it (any T[] works
        // for the core as long as its layout is the declaration's).
        internal byte[] MgrtData;

        public VertexBuffer(GraphicsDevice graphicsDevice, VertexDeclaration vertexDeclaration, int vertexCount, BufferUsage bufferUsage)
        {
            if (graphicsDevice == null) throw new ArgumentNullException("graphicsDevice");
            if (vertexDeclaration == null) throw new ArgumentNullException("vertexDeclaration");
            if (vertexCount <= 0) throw new ArgumentOutOfRangeException("vertexCount");
            GraphicsDevice = graphicsDevice;
            VertexDeclaration = vertexDeclaration;
            VertexCount = vertexCount;
            BufferUsage = bufferUsage;
            MgrtData = new byte[vertexCount * vertexDeclaration.VertexStride];
        }

        // The built-in vertex types only (no reflection to read a declaration from a type).
        public VertexBuffer(GraphicsDevice graphicsDevice, Type type, int vertexCount, BufferUsage bufferUsage)
            : this(graphicsDevice, DeclarationOf(type), vertexCount, bufferUsage) { }

        internal static VertexDeclaration DeclarationOf(Type type)
        {
            if (type == typeof(VertexPositionColor)) return VertexPositionColor.VertexDeclaration;
            if (type == typeof(VertexPositionTexture)) return VertexPositionTexture.VertexDeclaration;
            if (type == typeof(VertexPositionColorTexture)) return VertexPositionColorTexture.VertexDeclaration;
            if (type == typeof(VertexPositionNormalTexture)) return VertexPositionNormalTexture.VertexDeclaration;
            throw new NotSupportedException("VertexBuffer(Type): pass the VertexDeclaration for custom vertex types");
        }

        public VertexDeclaration VertexDeclaration { get; private set; }
        public int VertexCount { get; private set; }
        public BufferUsage BufferUsage { get; private set; }

        public void SetData<T>(T[] data) where T : struct
        {
            if (data == null) throw new ArgumentNullException("data");
            SetData(0, data, 0, data.Length, 0);
        }

        public void SetData<T>(T[] data, int startIndex, int elementCount) where T : struct
        {
            SetData(0, data, startIndex, elementCount, 0);
        }

        // As XNA: element i goes to offsetInBytes + i * vertexStride (0: the element size).
        public void SetData<T>(int offsetInBytes, T[] data, int startIndex, int elementCount, int vertexStride) where T : struct
        {
            if (data == null) throw new ArgumentNullException("data");
            int size = Native.mgrt_element_size(data);
            if (vertexStride == 0) vertexStride = size;
            if (vertexStride < size) throw new ArgumentOutOfRangeException("vertexStride", "The vertex stride must be at least the size of the data elements");
            if (startIndex < 0 || elementCount < 0 || startIndex + elementCount > data.Length)
                throw new ArgumentOutOfRangeException("elementCount");
            if (Native.mgrt_copy_strided(data, startIndex * size, size, MgrtData, offsetInBytes, vertexStride, size, elementCount) == 0)
                throw new ArgumentOutOfRangeException("elementCount", "The array is not the correct size for the amount of data requested");
        }

        public void GetData<T>(T[] data) where T : struct
        {
            if (data == null) throw new ArgumentNullException("data");
            GetData(0, data, 0, data.Length, 0);
        }

        public void GetData<T>(T[] data, int startIndex, int elementCount) where T : struct
        {
            GetData(0, data, startIndex, elementCount, 0);
        }

        public void GetData<T>(int offsetInBytes, T[] data, int startIndex, int elementCount, int vertexStride) where T : struct
        {
            if (data == null) throw new ArgumentNullException("data");
            int size = Native.mgrt_element_size(data);
            if (vertexStride == 0) vertexStride = size;
            if (vertexStride < size) throw new ArgumentOutOfRangeException("vertexStride", "The vertex stride must be at least the size of the data elements");
            if (startIndex < 0 || elementCount < 0 || startIndex + elementCount > data.Length)
                throw new ArgumentOutOfRangeException("elementCount");
            if (Native.mgrt_copy_strided(MgrtData, offsetInBytes, vertexStride, data, startIndex * size, size, size, elementCount) == 0)
                throw new ArgumentOutOfRangeException("elementCount", "The array is not the correct size for the amount of data requested");
        }
    }

    public class DynamicVertexBuffer : VertexBuffer
    {
        public DynamicVertexBuffer(GraphicsDevice graphicsDevice, VertexDeclaration vertexDeclaration, int vertexCount, BufferUsage bufferUsage)
            : base(graphicsDevice, vertexDeclaration, vertexCount, bufferUsage) { }

        public DynamicVertexBuffer(GraphicsDevice graphicsDevice, Type type, int vertexCount, BufferUsage bufferUsage)
            : base(graphicsDevice, type, vertexCount, bufferUsage) { }

        public bool IsContentLost { get { return false; } }

        public void SetData<T>(T[] data, int startIndex, int elementCount, SetDataOptions options) where T : struct
        {
            SetData(data, startIndex, elementCount);
        }

        public void SetData<T>(int offsetInBytes, T[] data, int startIndex, int elementCount, int vertexStride, SetDataOptions options) where T : struct
        {
            SetData(offsetInBytes, data, startIndex, elementCount, vertexStride);
        }
    }

    public class IndexBuffer : GraphicsResource
    {
        internal Array MgrtData;   // short[] or int[] of IndexCount elements

        public IndexBuffer(GraphicsDevice graphicsDevice, IndexElementSize indexElementSize, int indexCount, BufferUsage usage)
        {
            if (graphicsDevice == null) throw new ArgumentNullException("graphicsDevice");
            GraphicsDevice = graphicsDevice;
            IndexElementSize = indexElementSize;
            IndexCount = indexCount;
            BufferUsage = usage;
            if (indexElementSize == IndexElementSize.SixteenBits) MgrtData = new short[indexCount];
            else MgrtData = new int[indexCount];
        }

        public IndexBuffer(GraphicsDevice graphicsDevice, Type indexType, int indexCount, BufferUsage usage)
            : this(graphicsDevice, SizeOf(indexType), indexCount, usage) { }

        private static IndexElementSize SizeOf(Type indexType)
        {
            if (indexType == typeof(short) || indexType == typeof(ushort)) return IndexElementSize.SixteenBits;
            if (indexType == typeof(int) || indexType == typeof(uint)) return IndexElementSize.ThirtyTwoBits;
            throw new ArgumentOutOfRangeException("indexType");
        }

        public IndexElementSize IndexElementSize { get; private set; }
        public int IndexCount { get; private set; }
        public BufferUsage BufferUsage { get; private set; }

        public void SetData<T>(T[] data) where T : struct
        {
            if (data == null) throw new ArgumentNullException("data");
            SetData(0, data, 0, data.Length);
        }

        public void SetData<T>(T[] data, int startIndex, int elementCount) where T : struct
        {
            SetData(0, data, startIndex, elementCount);
        }

        // T is short/ushort for 16-bit buffers, int/uint for 32-bit ones (same bits).
        public void SetData<T>(int offsetInBytes, T[] data, int startIndex, int elementCount) where T : struct
        {
            if (data == null) throw new ArgumentNullException("data");
            int size = IndexElementSize == IndexElementSize.SixteenBits ? 2 : 4;
            int first = offsetInBytes / size;
            if (startIndex < 0 || elementCount < 0 || startIndex + elementCount > data.Length || first + elementCount > IndexCount)
                throw new ArgumentOutOfRangeException("elementCount");
            Native.mgrt_copy_elements(data, startIndex, MgrtData, first, elementCount);
        }

        public void GetData<T>(T[] data) where T : struct
        {
            if (data == null) throw new ArgumentNullException("data");
            Native.mgrt_copy_elements(MgrtData, 0, data, 0, Math.Min(data.Length, IndexCount));
        }
    }

    public class DynamicIndexBuffer : IndexBuffer
    {
        public DynamicIndexBuffer(GraphicsDevice graphicsDevice, IndexElementSize indexElementSize, int indexCount, BufferUsage usage)
            : base(graphicsDevice, indexElementSize, indexCount, usage) { }

        public DynamicIndexBuffer(GraphicsDevice graphicsDevice, Type indexType, int indexCount, BufferUsage usage)
            : base(graphicsDevice, indexType, indexCount, usage) { }

        public bool IsContentLost { get { return false; } }

        public void SetData<T>(T[] data, int startIndex, int elementCount, SetDataOptions options) where T : struct
        {
            SetData(data, startIndex, elementCount);
        }
    }
}
