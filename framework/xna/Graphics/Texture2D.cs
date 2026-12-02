// Microsoft.Xna.Framework.Graphics.Texture2D and its base classes (MonoGame 3.5 API, subset).
// Pixels live on the platform; the framework keeps the core's handle and the size the game sees.

using System;

namespace Microsoft.Xna.Framework.Graphics
{
    public abstract class GraphicsResource : IDisposable
    {
        public string Name { get; set; }
        public object Tag { get; set; }
        public bool IsDisposed { get; private set; }
        public GraphicsDevice GraphicsDevice { get; internal set; }

        public void Dispose()
        {
            if (IsDisposed) return;
            Dispose(true);
            IsDisposed = true;
        }

        protected virtual void Dispose(bool disposing) { }
    }

    public abstract class Texture : GraphicsResource
    {
        public SurfaceFormat Format { get { return SurfaceFormat.Color; } }
        public int LevelCount { get { return 1; } }
    }

    public class Texture2D : Texture
    {
        internal readonly int handle;
        private static int nextSortingKey;
        internal readonly int SortingKey = ++nextSortingKey;

        private readonly bool ownsHandle;

        internal Texture2D(int handle, int width, int height) : this(handle, width, height, true) { }

        // ownsHandle false: the texture belongs to another asset (a font atlas).
        internal Texture2D(int handle, int width, int height, bool ownsHandle)
        {
            this.handle = handle;
            this.ownsHandle = ownsHandle;
            Width = width;
            Height = height;
        }

        public Texture2D(GraphicsDevice graphicsDevice, int width, int height)
            : this(graphicsDevice, width, height, false, SurfaceFormat.Color) { }

        // Only SurfaceFormat.Color; mipmaps are ignored (the platforms filter one level).
        public Texture2D(GraphicsDevice graphicsDevice, int width, int height, bool mipmap, SurfaceFormat format)
        {
            if (graphicsDevice == null) throw new ArgumentNullException("graphicsDevice");
            if (width <= 0) throw new ArgumentOutOfRangeException("width");
            if (height <= 0) throw new ArgumentOutOfRangeException("height");
            if (format != SurfaceFormat.Color) throw new NotSupportedException("Texture2D: only SurfaceFormat.Color");
            handle = Native.mgrt_texture_create(width, height);
            if (handle < 0) throw new InvalidOperationException("Texture2D: the platform cannot create a texture of this size");
            ownsHandle = true;
            GraphicsDevice = graphicsDevice;
            Width = width;
            Height = height;
        }

        public void SetData<T>(T[] data) where T : struct
        {
            if (data == null) throw new ArgumentNullException("data");
            SetData(0, null, data, 0, data.Length);
        }

        public void SetData<T>(T[] data, int startIndex, int elementCount) where T : struct
        {
            SetData(0, null, data, startIndex, elementCount);
        }

        // The data is 4 bytes per pixel (Color, uint, or 4 bytes each), as SurfaceFormat.Color.
        public void SetData<T>(int level, Rectangle? rect, T[] data, int startIndex, int elementCount) where T : struct
        {
            if (data == null) throw new ArgumentNullException("data");
            if (level != 0) throw new ArgumentException("level");
            var r = rect ?? Bounds;
            int result = Native.mgrt_texture_set_data(handle, r.X, r.Y, r.Width, r.Height, data, startIndex, elementCount);
            if (result == -2) throw new InvalidOperationException("SetData on a texture loaded from content");
            if (result == -3) throw new InvalidOperationException("Texture2D.SetData: the platform cannot upload the texture");
            if (result != 0) throw new ArgumentException("The data passed has a length of " + elementCount + " but " + r.Width * r.Height + " pixels are needed.");
        }

        public void GetData<T>(T[] data) where T : struct
        {
            if (data == null) throw new ArgumentNullException("data");
            GetData(0, null, data, 0, data.Length);
        }

        public void GetData<T>(T[] data, int startIndex, int elementCount) where T : struct
        {
            GetData(0, null, data, startIndex, elementCount);
        }

        public void GetData<T>(int level, Rectangle? rect, T[] data, int startIndex, int elementCount) where T : struct
        {
            if (data == null) throw new ArgumentNullException("data");
            if (level != 0) throw new ArgumentException("level");
            var r = rect ?? Bounds;
            int result = Native.mgrt_texture_get_data(handle, r.X, r.Y, r.Width, r.Height, data, startIndex, elementCount);
            if (result == -2) throw new NotSupportedException("GetData on a paged texture");
            if (result != 0) throw new ArgumentException("The data passed has a length of " + elementCount + " but " + r.Width * r.Height + " pixels are needed.");
        }

        public int Width { get; private set; }
        public int Height { get; private set; }
        public Rectangle Bounds { get { return new Rectangle(0, 0, Width, Height); } }

        protected override void Dispose(bool disposing)
        {
            if (ownsHandle) Native.mgrt_texture_unload(handle);
        }
    }

    public enum RenderTargetUsage { DiscardContents, PreserveContents, PlatformContents }

    public enum DepthFormat { None, Depth16, Depth24, Depth24Stencil8 }

    // A texture the GraphicsDevice draws into (SetRenderTarget). SurfaceFormat.Color only; the
    // platform gives it a depth buffer for 3D. GetData reads its pixels back.
    public class RenderTarget2D : Texture2D
    {
        public RenderTarget2D(GraphicsDevice graphicsDevice, int width, int height)
            : this(graphicsDevice, width, height, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.DiscardContents) { }

        public RenderTarget2D(GraphicsDevice graphicsDevice, int width, int height, bool mipMap,
                              SurfaceFormat preferredFormat, DepthFormat preferredDepthFormat)
            : this(graphicsDevice, width, height, mipMap, preferredFormat, preferredDepthFormat, 0, RenderTargetUsage.DiscardContents) { }

        public RenderTarget2D(GraphicsDevice graphicsDevice, int width, int height, bool mipMap,
                              SurfaceFormat preferredFormat, DepthFormat preferredDepthFormat,
                              int preferredMultiSampleCount, RenderTargetUsage usage)
            : base(Create(graphicsDevice, width, height), width, height)
        {
            GraphicsDevice = graphicsDevice;
            DepthStencilFormat = preferredDepthFormat;
            MultiSampleCount = 0;
            RenderTargetUsage = usage;
        }

        private static int Create(GraphicsDevice graphicsDevice, int width, int height)
        {
            if (graphicsDevice == null) throw new ArgumentNullException("graphicsDevice");
            if (width <= 0) throw new ArgumentOutOfRangeException("width");
            if (height <= 0) throw new ArgumentOutOfRangeException("height");
            int handle = Native.mgrt_texture_create_target(width, height);
            if (handle < 0) throw new InvalidOperationException("RenderTarget2D: the platform cannot create a render target of this size");
            return handle;
        }

        public DepthFormat DepthStencilFormat { get; private set; }
        public int MultiSampleCount { get; private set; }
        public RenderTargetUsage RenderTargetUsage { get; private set; }
        public bool IsContentLost { get { return false; } }
    }

    public struct RenderTargetBinding
    {
        private readonly Texture _renderTarget;
        private readonly int _arraySlice;

        public RenderTargetBinding(RenderTarget2D renderTarget)
        {
            if (renderTarget == null) throw new ArgumentNullException("renderTarget");
            _renderTarget = renderTarget;
            _arraySlice = 0;
        }

        public Texture RenderTarget { get { return _renderTarget; } }
        public int ArraySlice { get { return _arraySlice; } }

        public static implicit operator RenderTargetBinding(RenderTarget2D renderTarget)
        {
            return new RenderTargetBinding(renderTarget);
        }
    }

    public enum SurfaceFormat
    {
        Color = 0, Bgr565 = 1, Bgra5551 = 2, Bgra4444 = 3, Dxt1 = 4, Dxt3 = 5, Dxt5 = 6, Alpha8 = 12,
    }
}
