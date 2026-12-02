using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Skinned3D
{
    // A skinned vertex: position, normal, texture coordinate, four bone indices and weights.
    public struct VertexSkinned
    {
        public Vector3 Position;
        public Vector3 Normal;
        public Vector2 Uv;
        public byte I0, I1, I2, I3;
        public Vector4 Weights;

        public static readonly VertexDeclaration Declaration = new VertexDeclaration(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Vector3, VertexElementUsage.Normal, 0),
            new VertexElement(24, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(32, VertexElementFormat.Byte4, VertexElementUsage.BlendIndices, 0),
            new VertexElement(36, VertexElementFormat.Vector4, VertexElementUsage.BlendWeight, 0));
    }

    // SkinnedEffect against MonoGame (make skinned3d). Four square columns, 3 units tall, with
    // two bones: the lower half follows bone 0 (a slow turn about Y), the upper half bone 1,
    // bent 40 degrees about Z at the middle. From left: blended weights with WeightsPerVertex
    // 4, the same with 2, rigid weights with 1, and blended with fog. Default lighting, a
    // checker texture.
    public class Game1 : Game
    {
        private const int Segments = 12;
        private readonly GraphicsDeviceManager graphics;
        private SkinnedEffect effect;
        private Texture2D checker;
        private VertexSkinned[] blended, rigid;
        private short[] indices;

        public Game1()
        {
            graphics = new GraphicsDeviceManager(this);
            graphics.PreferredBackBufferWidth = 800;
            graphics.PreferredBackBufferHeight = 480;
        }

        private static VertexSkinned[] Column(bool soft)
        {
            // four faces, each (Segments + 1) rows of two vertices
            var v = new VertexSkinned[4 * (Segments + 1) * 2];
            var corners = new[] { new Vector2(-0.3f, -0.3f), new Vector2(0.3f, -0.3f), new Vector2(0.3f, 0.3f), new Vector2(-0.3f, 0.3f) };
            int n = 0;
            for (int face = 0; face < 4; face++)
            {
                Vector2 a = corners[face], b = corners[(face + 1) % 4];
                var normal = Vector3.Normalize(new Vector3((a.X + b.X), 0, (a.Y + b.Y)));
                for (int s = 0; s <= Segments; s++)
                {
                    float y = 3f * s / Segments;
                    float w1 = soft ? MathHelper.Clamp(y - 1f, 0f, 1f) : (y > 1.5f ? 1f : 0f);
                    for (int k = 0; k < 2; k++)
                    {
                        Vector2 c = k == 0 ? a : b;
                        var vert = new VertexSkinned();
                        vert.Position = new Vector3(c.X, y, c.Y);
                        vert.Normal = normal;
                        vert.Uv = new Vector2(k, y / 3f * 2f);
                        // the bone with the larger weight first (what one weight per vertex uses)
                        bool upper = w1 > 0.5f;
                        vert.I0 = (byte)(upper ? 1 : 0);
                        vert.I1 = (byte)(upper ? 0 : 1);
                        vert.Weights = new Vector4(upper ? w1 : 1f - w1, upper ? 1f - w1 : w1, 0, 0);
                        v[n++] = vert;
                    }
                }
            }
            return v;
        }

        protected override void LoadContent()
        {
            var pixels = new Color[8 * 8];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = ((i % 8) / 2 + (i / 8) / 2) % 2 == 0 ? new Color(230, 200, 150) : new Color(90, 140, 220);
            checker = new Texture2D(GraphicsDevice, 8, 8);
            checker.SetData(pixels);

            blended = Column(true);
            rigid = Column(false);
            indices = new short[4 * Segments * 6];
            int n = 0;
            for (int face = 0; face < 4; face++)
                for (int s = 0; s < Segments; s++)
                {
                    short b = (short)(face * (Segments + 1) * 2 + s * 2);
                    indices[n++] = b; indices[n++] = (short)(b + 1); indices[n++] = (short)(b + 3);
                    indices[n++] = b; indices[n++] = (short)(b + 3); indices[n++] = (short)(b + 2);
                }

            effect = new SkinnedEffect(GraphicsDevice);
            effect.EnableDefaultLighting();
            effect.Texture = checker;
            effect.View = Matrix.CreateLookAt(new Vector3(0, 1.8f, 7.5f), new Vector3(0, 1.5f, 0), Vector3.Up);
            effect.Projection = Matrix.CreatePerspectiveFieldOfView(MathHelper.PiOver4, 800f / 480f, 0.5f, 50f);
            effect.FogColor = new Vector3(0.39f, 0.58f, 0.93f);
            effect.FogStart = 6.5f;
            effect.FogEnd = 9.5f;
            var bones = new Matrix[2];
            bones[0] = Matrix.CreateRotationY(0.4f);
            bones[1] = Matrix.CreateTranslation(0, -1.5f, 0) * Matrix.CreateRotationZ(MathHelper.ToRadians(40)) *
                       Matrix.CreateTranslation(0, 1.5f, 0) * bones[0];
            effect.SetBoneTransforms(bones);
        }

        protected override void Update(GameTime gameTime)
        {
            if (GamePad.GetState(PlayerIndex.One).IsButtonDown(Buttons.Start) || Keyboard.GetState().IsKeyDown(Keys.Escape)) Exit();
            base.Update(gameTime);
        }

        private void DrawColumn(VertexSkinned[] vertices, float x, int weights, bool fog)
        {
            effect.World = Matrix.CreateTranslation(x, 0, 0);
            effect.WeightsPerVertex = weights;
            effect.FogEnabled = fog;
            foreach (var pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                GraphicsDevice.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, vertices, 0, vertices.Length,
                    indices, 0, indices.Length / 3, VertexSkinned.Declaration);
            }
        }

        protected override void Draw(GameTime gameTime)
        {
            GraphicsDevice.Clear(Color.CornflowerBlue);
            GraphicsDevice.BlendState = BlendState.Opaque;
            GraphicsDevice.DepthStencilState = DepthStencilState.Default;
            GraphicsDevice.RasterizerState = RasterizerState.CullNone;
            GraphicsDevice.SamplerStates[0] = SamplerState.PointWrap;
            DrawColumn(blended, -3.3f, 4, false);
            DrawColumn(blended, -1.1f, 2, false);
            DrawColumn(rigid, 1.1f, 1, false);
            DrawColumn(blended, 3.3f, 4, true);
            base.Draw(gameTime);
        }
    }
}
