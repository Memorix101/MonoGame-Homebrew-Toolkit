using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace LevelGame
{
    public class Level
    {
        public string Name;
        public int Width, Height;
        public int[] Tiles;
        public Vector2 Origin;
        public Color Tint;
        public Texture2D Sheet;
    }

    // The game's own reader, named by the pipeline's LevelWriter.
    public class LevelReader : ContentTypeReader<Level>
    {
        protected override Level Read(ContentReader input, Level existingInstance)
        {
            var level = new Level();
            level.Name = input.ReadString();
            level.Width = input.ReadInt32();
            level.Height = input.ReadInt32();
            level.Tiles = input.ReadObject<int[]>();
            level.Origin = input.ReadVector2();
            level.Tint = input.ReadColor();
            level.Sheet = input.ReadExternalReference<Texture2D>();
            return level;
        }
    }
}
