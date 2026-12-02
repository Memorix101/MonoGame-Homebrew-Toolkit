// Entry point of reference builds of unchanged games (tools/gameproj): creates the game's
// Game class (the one class in the game's assembly that derives from Game), adds the
// reference harness and runs it, as the game's own Program would.

using System;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;

namespace Mgrt.Reference
{
    public static class ReferenceMain
    {
        [STAThread]
        public static void Main()
        {
            var gameType = Assembly.GetExecutingAssembly().GetTypes()
                .Single(t => typeof(Game).IsAssignableFrom(t) && !t.IsAbstract);
            using (var game = (Game)Activator.CreateInstance(gameType, true))
            {
                game.Components.Add(new ReferenceHarness(game));
                game.Run();
            }
        }
    }
}
