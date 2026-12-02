// Microsoft.Xna.Framework.Graphics.GraphicsDevice (MonoGame 3.5 API, subset).

using System;

namespace Microsoft.Xna.Framework.Graphics
{
    public class GraphicsDevice
    {
        internal GraphicsDevice(int backBufferWidth, int backBufferHeight)
        {
            Viewport = new Viewport(0, 0, backBufferWidth, backBufferHeight);
            _presentationParameters.BackBufferWidth = backBufferWidth;
            _presentationParameters.BackBufferHeight = backBufferHeight;
            ScissorRectangle = new Rectangle(0, 0, backBufferWidth, backBufferHeight);
            InitStates();
        }

        internal void MgrtBackBuffer(int width, int height)
        {
            PresentationParameters.BackBufferWidth = width;
            PresentationParameters.BackBufferHeight = height;
            Viewport = new Viewport(0, 0, width, height);
        }

        private readonly PresentationParameters _presentationParameters = new PresentationParameters();
        public PresentationParameters PresentationParameters { get { return _presentationParameters; } }

        private Viewport _viewport;

        // The runtime's SpriteBatch draws relative to the viewport and clips to it, as
        // MonoGame does when the batch is drawn.
        public Viewport Viewport
        {
            get { return _viewport; }
            set
            {
                _viewport = value;
                Native.mgrt_core_viewport(value.X, value.Y, value.Width, value.Height);
            }
        }

        public void Clear(Color color) { Native.mgrt_core_clear(color.PackedValue); }

        // --- render targets (MonoGame's ApplyRenderTargets) -----------------------------------

        // What MonoGame (DesktopGL) fills a target with when it is set and its usage is
        // DiscardContents: opaque black, for render targets and for the back buffer (checked
        // against MonoGame 3.8 in tests/smoke/TargetGame).
        private static readonly Color DiscardColor = Color.Black;
        private RenderTarget2D _renderTarget;

        public void SetRenderTarget(RenderTarget2D renderTarget)
        {
            if (renderTarget == _renderTarget) return;
            _renderTarget = renderTarget;
            Native.mgrt_core_set_target(renderTarget != null ? renderTarget.handle : -1);
            bool clear;
            if (renderTarget == null)
            {
                Viewport = new Viewport(0, 0, PresentationParameters.BackBufferWidth, PresentationParameters.BackBufferHeight);
                clear = PresentationParameters.RenderTargetUsage == RenderTargetUsage.DiscardContents;
            }
            else
            {
                Viewport = new Viewport(0, 0, renderTarget.Width, renderTarget.Height);
                clear = renderTarget.RenderTargetUsage == RenderTargetUsage.DiscardContents;
            }
            if (clear) Clear(DiscardColor);
        }

        // Only the first target is used (multiple render targets: not on the consoles).
        public void SetRenderTargets(params RenderTargetBinding[] renderTargets)
        {
            if (renderTargets == null || renderTargets.Length == 0) { SetRenderTarget(null); return; }
            if (renderTargets.Length > 1) throw new NotSupportedException("SetRenderTargets: one render target at a time");
            SetRenderTarget((RenderTarget2D)renderTargets[0].RenderTarget);
        }

        public RenderTargetBinding[] GetRenderTargets()
        {
            if (_renderTarget == null) return new RenderTargetBinding[0];
            return new RenderTargetBinding[] { _renderTarget };
        }

        public int RenderTargetCount { get { return _renderTarget != null ? 1 : 0; } }

        // Used where RasterizerState.ScissorTestEnable is set (SpriteBatch, 3D draws).
        public Rectangle ScissorRectangle { get; set; }

        internal void MgrtApplyScissor(RasterizerState state)
        {
            var r = ScissorRectangle;
            Native.mgrt_core_scissor(state != null && state.ScissorTestEnable ? 1 : 0, r.X, r.Y, r.Width, r.Height);
        }

        public void Present() { Native.mgrt_core_present(); }

        // Render states of the 3D draw calls (MonoGame's defaults). SpriteBatch sets them as
        // MonoGame's does (depth off, AlphaBlend, ...): 3D after a SpriteBatch must set them back.
        public BlendState BlendState { get; set; }
        public DepthStencilState DepthStencilState { get; set; }
        public RasterizerState RasterizerState { get; set; }
        private readonly SamplerStateCollection _samplerStates = new SamplerStateCollection();
        public SamplerStateCollection SamplerStates { get { return _samplerStates; } }

        private void InitStates()
        {
            BlendState = BlendState.Opaque;
            DepthStencilState = DepthStencilState.Default;
            RasterizerState = RasterizerState.CullCounterClockwise;
        }

        private VertexBuffer _vertexBuffer;
        private int _vertexBufferOffset;
        public IndexBuffer Indices { get; set; }

        public void SetVertexBuffer(VertexBuffer vertexBuffer) { SetVertexBuffer(vertexBuffer, 0); }

        public void SetVertexBuffer(VertexBuffer vertexBuffer, int vertexOffset)
        {
            _vertexBuffer = vertexBuffer;
            _vertexBufferOffset = vertexOffset;
        }

        private static int VertexCountOf(PrimitiveType primitiveType, int primitiveCount)
        {
            switch (primitiveType)
            {
                case PrimitiveType.LineList: return primitiveCount * 2;
                case PrimitiveType.LineStrip: return primitiveCount + 1;
                case PrimitiveType.TriangleList: return primitiveCount * 3;
                default: return primitiveCount + 2;
            }
        }

        private void Draw(PrimitiveType primitiveType, Array vertices, int vertexOffset, int vertexCount,
                          Array indices, int indexOffset, int primitiveCount, VertexDeclaration declaration)
        {
            if (primitiveCount <= 0) return;
            var blend = BlendState ?? BlendState.Opaque;
            var depth = DepthStencilState ?? DepthStencilState.Default;
            var raster = RasterizerState ?? RasterizerState.CullCounterClockwise;
            var sampler = _samplerStates[0];
            Native.mgrt_3d_state(blend.MgrtBlend, sampler.MgrtLinear ? 1 : 0, sampler.MgrtWrap ? 1 : 0, depth.MgrtDepth, (int)raster.CullMode);
            var sampler1 = _samplerStates[1];   // DualTextureEffect's second texture
            Native.mgrt_3d_sampler2(sampler1.MgrtLinear ? 1 : 0, sampler1.MgrtWrap ? 1 : 0);
            MgrtApplyScissor(raster);
            int result = Native.mgrt_3d_draw((int)primitiveType, vertices, vertexOffset, vertexCount, indices, indexOffset, primitiveCount, declaration.MgrtLayout);
            if (result == -1) throw new ArgumentOutOfRangeException("primitiveCount", "the vertices or indices do not hold that many primitives");
            if (result == -2) throw new InvalidOperationException("out of memory drawing primitives");
        }

        private static VertexDeclaration DeclarationOf<T>() where T : struct, IVertexType
        {
            return default(T).VertexDeclaration;
        }

        public void DrawUserPrimitives<T>(PrimitiveType primitiveType, T[] vertexData, int vertexOffset, int primitiveCount)
            where T : struct, IVertexType
        {
            DrawUserPrimitives(primitiveType, vertexData, vertexOffset, primitiveCount, DeclarationOf<T>());
        }

        public void DrawUserPrimitives<T>(PrimitiveType primitiveType, T[] vertexData, int vertexOffset, int primitiveCount,
                                          VertexDeclaration vertexDeclaration) where T : struct
        {
            if (vertexData == null) throw new ArgumentNullException("vertexData");
            Draw(primitiveType, vertexData, vertexOffset, VertexCountOf(primitiveType, primitiveCount), null, 0, primitiveCount, vertexDeclaration);
        }

        public void DrawUserIndexedPrimitives<T>(PrimitiveType primitiveType, T[] vertexData, int vertexOffset, int numVertices,
                                                 short[] indexData, int indexOffset, int primitiveCount) where T : struct, IVertexType
        {
            DrawUserIndexedPrimitives(primitiveType, vertexData, vertexOffset, numVertices, indexData, indexOffset, primitiveCount, DeclarationOf<T>());
        }

        public void DrawUserIndexedPrimitives<T>(PrimitiveType primitiveType, T[] vertexData, int vertexOffset, int numVertices,
                                                 short[] indexData, int indexOffset, int primitiveCount, VertexDeclaration vertexDeclaration) where T : struct
        {
            if (vertexData == null) throw new ArgumentNullException("vertexData");
            if (indexData == null) throw new ArgumentNullException("indexData");
            Draw(primitiveType, vertexData, vertexOffset, numVertices, indexData, indexOffset, primitiveCount, vertexDeclaration);
        }

        public void DrawUserIndexedPrimitives<T>(PrimitiveType primitiveType, T[] vertexData, int vertexOffset, int numVertices,
                                                 int[] indexData, int indexOffset, int primitiveCount) where T : struct, IVertexType
        {
            DrawUserIndexedPrimitives(primitiveType, vertexData, vertexOffset, numVertices, indexData, indexOffset, primitiveCount, DeclarationOf<T>());
        }

        public void DrawUserIndexedPrimitives<T>(PrimitiveType primitiveType, T[] vertexData, int vertexOffset, int numVertices,
                                                 int[] indexData, int indexOffset, int primitiveCount, VertexDeclaration vertexDeclaration) where T : struct
        {
            if (vertexData == null) throw new ArgumentNullException("vertexData");
            if (indexData == null) throw new ArgumentNullException("indexData");
            Draw(primitiveType, vertexData, vertexOffset, numVertices, indexData, indexOffset, primitiveCount, vertexDeclaration);
        }

        public void DrawPrimitives(PrimitiveType primitiveType, int vertexStart, int primitiveCount)
        {
            if (_vertexBuffer == null) throw new InvalidOperationException("Vertex buffer must be set before calling DrawPrimitives.");
            if (_vertexBuffer.MgrtData == null) return;
            Draw(primitiveType, _vertexBuffer.MgrtData, _vertexBufferOffset + vertexStart, VertexCountOf(primitiveType, primitiveCount),
                 null, 0, primitiveCount, _vertexBuffer.VertexDeclaration);
        }

        public void DrawIndexedPrimitives(PrimitiveType primitiveType, int baseVertex, int minVertexIndex, int numVertices,
                                          int startIndex, int primitiveCount)
        {
            DrawIndexedPrimitives(primitiveType, baseVertex, startIndex, primitiveCount);
        }

        public void DrawIndexedPrimitives(PrimitiveType primitiveType, int baseVertex, int startIndex, int primitiveCount)
        {
            if (_vertexBuffer == null) throw new InvalidOperationException("Vertex buffer must be set before calling DrawIndexedPrimitives.");
            if (Indices == null) throw new InvalidOperationException("An index buffer must be set before calling DrawIndexedPrimitives.");
            if (_vertexBuffer.MgrtData == null) return;
            int first = _vertexBufferOffset + baseVertex;
            Draw(primitiveType, _vertexBuffer.MgrtData, first, _vertexBuffer.VertexCount - first,
                 Indices.MgrtData, startIndex, primitiveCount, _vertexBuffer.VertexDeclaration);
        }
    }

    public class PresentationParameters
    {
        public int BackBufferWidth { get; set; }
        public int BackBufferHeight { get; set; }
        public SurfaceFormat BackBufferFormat { get { return SurfaceFormat.Color; } }
        public RenderTargetUsage RenderTargetUsage { get; set; }   // DiscardContents, as MonoGame
        public bool IsFullScreen { get; set; }
        public int MultiSampleCount { get; set; }
        public Rectangle Bounds { get { return new Rectangle(0, 0, BackBufferWidth, BackBufferHeight); } }
    }

    public struct Viewport
    {
        public Viewport(int x, int y, int width, int height)
        {
            X = x; Y = y; Width = width; Height = height;
            MinDepth = 0f; MaxDepth = 1f;
        }

        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public float MinDepth { get; set; }
        public float MaxDepth { get; set; }
        public float AspectRatio { get { return Height != 0 ? (float)Width / Height : 0f; } }

        public Rectangle Bounds
        {
            get { return new Rectangle(X, Y, Width, Height); }
            set { X = value.X; Y = value.Y; Width = value.Width; Height = value.Height; }
        }

        public Rectangle TitleSafeArea { get { return new Rectangle(X, Y, Width, Height); } }
    }
}
