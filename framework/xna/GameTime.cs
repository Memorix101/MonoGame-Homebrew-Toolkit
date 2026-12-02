// Microsoft.Xna.Framework.GameTime (MonoGame 3.5 API).

using System;

namespace Microsoft.Xna.Framework
{
    public class GameTime
    {
        public GameTime() { }

        public GameTime(TimeSpan totalGameTime, TimeSpan elapsedGameTime)
        {
            TotalGameTime = totalGameTime;
            ElapsedGameTime = elapsedGameTime;
        }

        public GameTime(TimeSpan totalRealTime, TimeSpan elapsedRealTime, bool isRunningSlowly)
            : this(totalRealTime, elapsedRealTime)
        {
            IsRunningSlowly = isRunningSlowly;
        }

        public TimeSpan TotalGameTime { get; set; }
        public TimeSpan ElapsedGameTime { get; set; }
        public bool IsRunningSlowly { get; set; }
    }
}
