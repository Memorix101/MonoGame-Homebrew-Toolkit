using System;

namespace SpriteGame
{
    // Entry point of the reference build (real MonoGame): the game plus the reference harness.
    public static class ReferenceProgram
    {
        [STAThread]
        static void Main()
        {
            using (var game = new Game1())
            {
                game.Components.Add(new Mgrt.Reference.ReferenceHarness(game));
                game.Run();
            }
        }
    }
}
