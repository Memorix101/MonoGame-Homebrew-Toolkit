// Microsoft.Xna.Framework.Graphics.TextureCube (MonoGame 3.5 API, SurfaceFormat.Color): six
// square faces, kept by the core (runtime/core/mgrt_cube.c). The PC samples them as a cube map;
// the Dreamcast gets a sphere map made from them (EnvironmentMapEffect).

using System;

namespace Microsoft.Xna.Framework.Graphics
{
    public enum CubeMapFace
    {
        PositiveX = 0,
        NegativeX = 1,
        PositiveY = 2,
        NegativeY = 3,
        PositiveZ = 4,
        NegativeZ = 5,
    }

    public class TextureCube : Texture
    {
        internal readonly int handle;

        public TextureCube(GraphicsDevice graphicsDevice, int size, bool mipMap, SurfaceFormat format)
        {
            if (graphicsDevice == null) throw new ArgumentNullException("graphicsDevice");
            if (size <= 0) throw new ArgumentOutOfRangeException("size");
            if (format != SurfaceFormat.Color) throw new NotSupportedException("TextureCube: only SurfaceFormat.Color");
            GraphicsDevice = graphicsDevice;
            Size = size;
            handle = Native.mgrt_cube_create(size);
            if (handle < 0) throw new InvalidOperationException("TextureCube: no room for a cube of size " + size);
        }

        public int Size { get; private set; }

        public void SetData<T>(CubeMapFace cubeMapFace, T[] data) where T : struct
        {
            if (data == null) throw new ArgumentNullException("data");
            SetData(cubeMapFace, 0, null, data, 0, data.Length);
        }

        public void SetData<T>(CubeMapFace cubeMapFace, T[] data, int startIndex, int elementCount) where T : struct
        {
            SetData(cubeMapFace, 0, null, data, startIndex, elementCount);
        }

        // 4 bytes per pixel (Color, uint), as SurfaceFormat.Color.
        public void SetData<T>(CubeMapFace cubeMapFace, int level, Rectangle? rect, T[] data, int startIndex, int elementCount) where T : struct
        {
            Transfer(cubeMapFace, level, rect, data, startIndex, elementCount, true);
        }

        public void GetData<T>(CubeMapFace cubeMapFace, T[] data) where T : struct
        {
            if (data == null) throw new ArgumentNullException("data");
            GetData(cubeMapFace, 0, null, data, 0, data.Length);
        }

        public void GetData<T>(CubeMapFace cubeMapFace, T[] data, int startIndex, int elementCount) where T : struct
        {
            GetData(cubeMapFace, 0, null, data, startIndex, elementCount);
        }

        public void GetData<T>(CubeMapFace cubeMapFace, int level, Rectangle? rect, T[] data, int startIndex, int elementCount) where T : struct
        {
            Transfer(cubeMapFace, level, rect, data, startIndex, elementCount, false);
        }

        private void Transfer<T>(CubeMapFace face, int level, Rectangle? rect, T[] data, int startIndex, int elementCount, bool set) where T : struct
        {
            if (data == null) throw new ArgumentNullException("data");
            if (level != 0) throw new ArgumentOutOfRangeException("level", "TextureCube has one level");
            var r = rect ?? new Rectangle(0, 0, Size, Size);
            if (elementCount != r.Width * r.Height)
                throw new ArgumentException("The data passed has a length of " + elementCount + " but " + (r.Width * r.Height) + " pixels have been requested.");
            if (Native.mgrt_cube_data(handle, (int)face, r.X, r.Y, r.Width, r.Height, data, startIndex, set ? 1 : 0) != 0)
                throw new ArgumentException("TextureCube data out of range");
        }

        protected override void Dispose(bool disposing)
        {
            Native.mgrt_cube_free(handle);
        }
    }
}
