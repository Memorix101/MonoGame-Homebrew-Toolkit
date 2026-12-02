using System;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content.Pipeline;
using Microsoft.Xna.Framework.Content.Pipeline.Graphics;
using Microsoft.Xna.Framework.Content.Pipeline.Serialization.Compiler;

namespace LevelPipeline
{
    // A game's own content pipeline extension, the usual pattern: a text level file is
    // imported, processed (its tile sheet built as a texture of its own, referenced) and written
    // with a writer that names the game's reader (LevelGame.LevelReader).
    public class LevelSource
    {
        public string File;
        public string[] Lines;
    }

    [ContentImporter(".lvl", DisplayName = "Level Importer", DefaultProcessor = "LevelProcessor")]
    public class LevelImporter : ContentImporter<LevelSource>
    {
        public override LevelSource Import(string filename, ContentImporterContext context)
        {
            return new LevelSource { File = filename, Lines = System.IO.File.ReadAllLines(filename) };
        }
    }

    public class LevelContent
    {
        public string Name;
        public int Width, Height;
        public int[] Tiles;
        public Vector2 Origin;
        public Color Tint;
        public ExternalReference<TextureContent> Sheet;
    }

    [ContentProcessor(DisplayName = "Level Processor")]
    public class LevelProcessor : ContentProcessor<LevelSource, LevelContent>
    {
        public override LevelContent Process(LevelSource input, ContentProcessorContext context)
        {
            // line 0: name; line 1: sheet file; line 2: origin x y; line 3: tint r g b; then rows
            var level = new LevelContent { Name = input.Lines[0].Trim() };
            var sheet = Path.Combine(Path.GetDirectoryName(input.File), input.Lines[1].Trim());
            level.Sheet = context.BuildAsset<TextureContent, TextureContent>(new ExternalReference<TextureContent>(sheet), "TextureProcessor");
            var origin = input.Lines[2].Split(' ');
            level.Origin = new Vector2(float.Parse(origin[0]), float.Parse(origin[1]));
            var tint = input.Lines[3].Split(' ');
            level.Tint = new Color(int.Parse(tint[0]), int.Parse(tint[1]), int.Parse(tint[2]));
            level.Height = input.Lines.Length - 4;
            level.Width = input.Lines[4].Length;
            level.Tiles = new int[level.Width * level.Height];
            for (int y = 0; y < level.Height; y++)
                for (int x = 0; x < level.Width; x++)
                    level.Tiles[y * level.Width + x] = input.Lines[4 + y][x] == '.' ? -1 : input.Lines[4 + y][x] - '0';
            return level;
        }
    }

    [ContentTypeWriter]
    public class LevelWriter : ContentTypeWriter<LevelContent>
    {
        protected override void Write(ContentWriter output, LevelContent value)
        {
            output.Write(value.Name);
            output.Write(value.Width);
            output.Write(value.Height);
            output.WriteObject(value.Tiles);
            output.Write(value.Origin);
            output.Write(value.Tint);
            output.WriteExternalReference(value.Sheet);
        }

        public override string GetRuntimeReader(TargetPlatform targetPlatform)
        {
            return "LevelGame.LevelReader, LevelGame";
        }

        public override string GetRuntimeType(TargetPlatform targetPlatform)
        {
            return "LevelGame.Level, LevelGame";
        }
    }
}
