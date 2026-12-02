// Render state objects (MonoGame 3.5 API, the predefined instances). The runtime maps them
// to its platform states (mgrt_platform.h); custom states map to the closest predefined one.

using System;

namespace Microsoft.Xna.Framework.Graphics
{
    public class BlendState : GraphicsResource
    {
        internal readonly int MgrtBlend;   // MGRT_BLEND_* of mgrt_platform.h

        private BlendState(string name, int xrBlend) { Name = name; MgrtBlend = xrBlend; }
        public BlendState() { MgrtBlend = 1; }

        public static readonly BlendState Opaque = new BlendState("BlendState.Opaque", 0);
        public static readonly BlendState AlphaBlend = new BlendState("BlendState.AlphaBlend", 1);
        public static readonly BlendState Additive = new BlendState("BlendState.Additive", 2);
        public static readonly BlendState NonPremultiplied = new BlendState("BlendState.NonPremultiplied", 3);
    }

    public enum TextureFilter { Linear, Point, Anisotropic, LinearMipPoint, PointMipLinear, MinLinearMagPointMipLinear, MinLinearMagPointMipPoint, MinPointMagLinearMipLinear, MinPointMagLinearMipPoint }
    public enum TextureAddressMode { Wrap, Clamp, Mirror }

    public class SamplerState : GraphicsResource
    {
        public TextureFilter Filter { get; set; }
        public TextureAddressMode AddressU { get; set; }
        public TextureAddressMode AddressV { get; set; }
        public TextureAddressMode AddressW { get; set; }

        public SamplerState() { Filter = TextureFilter.Linear; AddressU = AddressV = AddressW = TextureAddressMode.Wrap; }

        private SamplerState(string name, TextureFilter filter, TextureAddressMode address)
        {
            Name = name; Filter = filter; AddressU = AddressV = AddressW = address;
        }

        internal bool MgrtLinear { get { return Filter != TextureFilter.Point && Filter != TextureFilter.PointMipLinear; } }
        internal bool MgrtWrap { get { return AddressU == TextureAddressMode.Wrap; } }

        public static readonly SamplerState AnisotropicClamp = new SamplerState("SamplerState.AnisotropicClamp", TextureFilter.Anisotropic, TextureAddressMode.Clamp);
        public static readonly SamplerState AnisotropicWrap = new SamplerState("SamplerState.AnisotropicWrap", TextureFilter.Anisotropic, TextureAddressMode.Wrap);
        public static readonly SamplerState LinearClamp = new SamplerState("SamplerState.LinearClamp", TextureFilter.Linear, TextureAddressMode.Clamp);
        public static readonly SamplerState LinearWrap = new SamplerState("SamplerState.LinearWrap", TextureFilter.Linear, TextureAddressMode.Wrap);
        public static readonly SamplerState PointClamp = new SamplerState("SamplerState.PointClamp", TextureFilter.Point, TextureAddressMode.Clamp);
        public static readonly SamplerState PointWrap = new SamplerState("SamplerState.PointWrap", TextureFilter.Point, TextureAddressMode.Wrap);
    }

    public enum CompareFunction { Always, Never, Less, LessEqual, Equal, GreaterEqual, Greater, NotEqual }

    // Depth test is always LessEqual; stencil is not supported.
    public class DepthStencilState : GraphicsResource
    {
        public DepthStencilState()
        {
            DepthBufferEnable = true;
            DepthBufferWriteEnable = true;
            DepthBufferFunction = CompareFunction.LessEqual;
        }

        public bool DepthBufferEnable { get; set; }
        public bool DepthBufferWriteEnable { get; set; }
        public CompareFunction DepthBufferFunction { get; set; }
        public bool StencilEnable { get; set; }

        internal int MgrtDepth { get { return !DepthBufferEnable ? 0 : DepthBufferWriteEnable ? 2 : 1; } }

        public static readonly DepthStencilState Default = new DepthStencilState { Name = "DepthStencilState.Default" };
        public static readonly DepthStencilState DepthRead = new DepthStencilState { Name = "DepthStencilState.DepthRead", DepthBufferWriteEnable = false };
        public static readonly DepthStencilState None = new DepthStencilState { Name = "DepthStencilState.None", DepthBufferEnable = false, DepthBufferWriteEnable = false };
    }

    public enum FillMode { Solid, WireFrame }

    public enum CullMode { None, CullClockwiseFace, CullCounterClockwiseFace }

    public class RasterizerState : GraphicsResource
    {
        public RasterizerState() { CullMode = CullMode.CullCounterClockwiseFace; }

        public CullMode CullMode { get; set; }
        public FillMode FillMode { get; set; }
        public bool ScissorTestEnable { get; set; }
        public bool MultiSampleAntiAlias { get; set; }
        public float DepthBias { get; set; }
        public float SlopeScaleDepthBias { get; set; }
        public static readonly RasterizerState CullClockwise = new RasterizerState { Name = "RasterizerState.CullClockwise", CullMode = CullMode.CullClockwiseFace };
        public static readonly RasterizerState CullCounterClockwise = new RasterizerState { Name = "RasterizerState.CullCounterClockwise", CullMode = CullMode.CullCounterClockwiseFace };
        public static readonly RasterizerState CullNone = new RasterizerState { Name = "RasterizerState.CullNone", CullMode = CullMode.None };
    }

    // Custom effects are not supported (fixed function hardware); SpriteBatch ignores them.
    // BasicEffect (Effects.cs) is the one effect, mapped to fixed function.
    public class Effect : GraphicsResource
    {
        internal Effect() { }

        public EffectTechnique CurrentTechnique { get; set; }
        public EffectTechniqueCollection Techniques { get; internal set; }

        public virtual Effect Clone() { throw new NotSupportedException("Effect.Clone"); }

        // EffectPass.Apply
        internal virtual void MgrtApply() { }
    }
}
