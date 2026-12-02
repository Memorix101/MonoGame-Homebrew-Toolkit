using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using SkinnedModel;

namespace SkinnedModelGame
{
    // A model built by XNA's SkinnedModelProcessor (a game's own processor, loaded by the content
    // pipeline) and animated with the sample's AnimationPlayer from the SkinningData in its Tag:
    // what XNA's SkinningSample does with dude.fbx, with a model MonoGame 3.8 can import. The
    // clip runs at the fixed time step, so frame n always shows the same pose.
    public class Game1 : Game
    {
        private readonly GraphicsDeviceManager graphics;
        private Model model;
        private AnimationPlayer player;

        public Game1()
        {
            graphics = new GraphicsDeviceManager(this);
            graphics.PreferredBackBufferWidth = 800;
            graphics.PreferredBackBufferHeight = 480;
            Content.RootDirectory = "Content";
        }

        protected override void LoadContent()
        {
            model = Content.Load<Model>("column");
            var skinning = model.Tag as SkinningData;
            if (skinning == null) throw new InvalidOperationException("This model does not contain a SkinningData tag.");
            player = new AnimationPlayer(skinning);
            player.StartClip(skinning.AnimationClips["Take 001"]);
            Console.WriteLine("skinnedmodel: " + skinning.BindPose.Count + " bones, clip " +
                              (int)skinning.AnimationClips["Take 001"].Duration.TotalMilliseconds + " ms, " +
                              skinning.AnimationClips["Take 001"].Keyframes.Count + " keyframes");
        }

        protected override void Update(GameTime gameTime)
        {
            if (GamePad.GetState(PlayerIndex.One).IsButtonDown(Buttons.Start) || Keyboard.GetState().IsKeyDown(Keys.Escape)) Exit();
            player.Update(gameTime.ElapsedGameTime, true, Matrix.Identity);
            base.Update(gameTime);
        }

        protected override void Draw(GameTime gameTime)
        {
            GraphicsDevice.Clear(Color.CornflowerBlue);
            Matrix[] bones = player.GetSkinTransforms();
            Matrix view = Matrix.CreateLookAt(new Vector3(0, 20, 60), new Vector3(0, 14, 0), Vector3.Up);
            Matrix projection = Matrix.CreatePerspectiveFieldOfView(MathHelper.PiOver4, GraphicsDevice.Viewport.AspectRatio, 1, 1000);
            foreach (ModelMesh mesh in model.Meshes)
            {
                foreach (SkinnedEffect effect in mesh.Effects)
                {
                    effect.SetBoneTransforms(bones);
                    effect.View = view;
                    effect.Projection = projection;
                    effect.EnableDefaultLighting();
                    effect.SpecularColor = new Vector3(0.25f);
                    effect.SpecularPower = 16;
                }
                mesh.Draw();
            }
            base.Draw(gameTime);
        }
    }
}
