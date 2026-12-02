// Microsoft.Xna.Framework.GraphicsDeviceManager (MonoGame 3.5 API, milestone 3 subset).
// The back buffer size is the game's coordinate space; the runtime's scaling layer maps it
// to the platform's screen (later milestone).

using System;
using Microsoft.Xna.Framework.Graphics;

namespace Microsoft.Xna.Framework
{
    public interface IGraphicsDeviceManager
    {
        bool BeginDraw();
        void CreateDevice();
        void EndDraw();
    }
}

namespace Microsoft.Xna.Framework.Graphics
{
    public interface IGraphicsDeviceService
    {
        GraphicsDevice GraphicsDevice { get; }
        event EventHandler<EventArgs> DeviceCreated;
        event EventHandler<EventArgs> DeviceDisposing;
        event EventHandler<EventArgs> DeviceReset;
        event EventHandler<EventArgs> DeviceResetting;
    }
}

namespace Microsoft.Xna.Framework
{
    public class GraphicsDeviceManager : IGraphicsDeviceService, IGraphicsDeviceManager
    {
        public static readonly int DefaultBackBufferWidth = 800;
        public static readonly int DefaultBackBufferHeight = 480;

        private readonly Game game;

        public GraphicsDeviceManager(Game game)
        {
            this.game = game;
            game.graphicsDeviceManager = this;
            PreferredBackBufferWidth = DefaultBackBufferWidth;
            PreferredBackBufferHeight = DefaultBackBufferHeight;
            // as MonoGame: the ContentManager finds the device through the services (models)
            game.Services.AddService(typeof(IGraphicsDeviceService), this);
            game.Services.AddService(typeof(IGraphicsDeviceManager), this);
        }

        public event EventHandler<EventArgs> DeviceCreated;
        public event EventHandler<EventArgs> DeviceDisposing;
        public event EventHandler<EventArgs> DeviceReset;
        public event EventHandler<EventArgs> DeviceResetting;

        bool IGraphicsDeviceManager.BeginDraw() { return true; }
        void IGraphicsDeviceManager.EndDraw() { }
        void IGraphicsDeviceManager.CreateDevice() { CreateDevice(); }

        public GraphicsDevice GraphicsDevice { get; private set; }
        public int PreferredBackBufferWidth { get; set; }
        public int PreferredBackBufferHeight { get; set; }
        public bool IsFullScreen { get; set; }
        public bool SynchronizeWithVerticalRetrace { get; set; }
        public bool PreferMultiSampling { get; set; }

        // A new back buffer size takes effect at once (MonoGame resets the viewport to it).
        public void ApplyChanges()
        {
            if (GraphicsDevice == null) return;
            var viewport = GraphicsDevice.Viewport;
            if (viewport.Width == PreferredBackBufferWidth && viewport.Height == PreferredBackBufferHeight && viewport.X == 0 && viewport.Y == 0)
                return;
            if (DeviceResetting != null) DeviceResetting(this, EventArgs.Empty);
            Native.mgrt_core_resize(PreferredBackBufferWidth, PreferredBackBufferHeight);
            GraphicsDevice.MgrtBackBuffer(PreferredBackBufferWidth, PreferredBackBufferHeight);
            if (DeviceReset != null) DeviceReset(this, EventArgs.Empty);
        }

        public void ToggleFullScreen() { IsFullScreen = !IsFullScreen; }

        internal void CreateDevice()
        {
            if (GraphicsDevice == null)
            {
                GraphicsDevice = new GraphicsDevice(PreferredBackBufferWidth, PreferredBackBufferHeight);
                if (DeviceCreated != null) DeviceCreated(this, EventArgs.Empty);
            }
        }
    }
}
