// Microsoft.Xna.Framework.Content.ContentManager (MonoGame 3.5 API).
//
// Assets come from the content package of the platform (docs/package-format.md), baked by
// tools/xnapipe from the game's Content.mgcb. Asset names are relative to the content
// directory, so RootDirectory is kept but not prefixed. Loaded assets are cached by name
// until Unload, as in XNA.

using System;
using System.IO;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Graphics;

namespace Microsoft.Xna.Framework.Content
{
    public class ContentManager : IDisposable
    {
        private const int AssetTexture = 1;
        private const int AssetFont = 2;
        private const int AssetSound = 3;
        private const int AssetSong = 4;
        private const int AssetModel = 6;
        private const int AssetXnb = 7;
        private const int AssetCube = 8;  // u32 size, six RGBA8 faces   // an object as MonoGame's ContentCompiler writes it (ContentReader.cs)

        private readonly Dictionary<string, object> loadedAssets = new Dictionary<string, object>();
        private readonly List<IDisposable> disposableAssets = new List<IDisposable>();
        private readonly IServiceProvider serviceProvider;

        public ContentManager(IServiceProvider serviceProvider) : this(serviceProvider, "") { }

        public ContentManager(IServiceProvider serviceProvider, string rootDirectory)
        {
            if (serviceProvider == null) throw new ArgumentNullException("serviceProvider");
            this.serviceProvider = serviceProvider;
            RootDirectory = rootDirectory ?? "";
        }

        public string RootDirectory { get; set; }
        public IServiceProvider ServiceProvider { get { return serviceProvider; } }

        public virtual T Load<T>(string assetName)
        {
            if (string.IsNullOrEmpty(assetName)) throw new ArgumentNullException("assetName");
            object result;
            if (loadedAssets.TryGetValue(assetName, out result))
                return (T)result;
            result = ReadAsset(assetName);
            loadedAssets[assetName] = result;
            return (T)result;
        }

        protected object ReadAsset(string assetName)
        {
            int asset = Native.mgrt_content_find(assetName);
            if (asset < 0)
                throw new ContentLoadException("Could not load " + assetName + " asset as a non-content file!");
            switch (Native.mgrt_content_type(asset))
            {
                case AssetTexture:
                {
                    int width, height;
                    int handle = Native.mgrt_texture_load(asset, out width, out height);
                    if (handle < 0) throw new ContentLoadException("Could not load texture " + assetName);
                    var texture = new Texture2D(handle, width, height);
                    texture.Name = assetName;
                    disposableAssets.Add(texture);
                    return texture;
                }
                case AssetFont:
                    return LoadFont(asset, assetName);
                case AssetSound:
                {
                    int durationMs;
                    int sound = Native.mgrt_sound_load(asset, out durationMs);
                    if (sound == -1) throw new ContentLoadException("Could not load sound effect " + assetName);
                    var effect = new Audio.SoundEffect(sound, durationMs);
                    effect.Name = assetName;
                    disposableAssets.Add(effect);
                    return effect;
                }
                case AssetSong:
                {
                    int durationMs;
                    int song = Native.mgrt_song_load(asset, out durationMs);
                    if (song < 0) throw new ContentLoadException("Could not load song " + assetName);
                    var result = new Media.Song(song, durationMs, assetName);
                    disposableAssets.Add(result);
                    return result;
                }
                case AssetModel:
                {
                    var bytes = new byte[Native.mgrt_content_size(asset)];
                    Native.mgrt_content_copy(asset, bytes);
                    var service = serviceProvider.GetService(typeof(IGraphicsDeviceService)) as IGraphicsDeviceService;
                    if (service == null || service.GraphicsDevice == null)
                        throw new InvalidOperationException("No Graphics Device Service");
                    var model = Model.MgrtRead(bytes, service.GraphicsDevice, name => Load<Texture2D>(name),
                        xnb => new ContentReader(this, new MemoryStream(xnb), assetName).ReadAsset());
                    return model;
                }
                case AssetCube:
                {
                    var bytes = new byte[Native.mgrt_content_size(asset)];
                    Native.mgrt_content_copy(asset, bytes);
                    int size = bytes[0] | (bytes[1] << 8) | (bytes[2] << 16) | (bytes[3] << 24);
                    var service = serviceProvider.GetService(typeof(IGraphicsDeviceService)) as IGraphicsDeviceService;
                    var cube = new TextureCube(service != null ? service.GraphicsDevice : null, size, false, SurfaceFormat.Color);
                    cube.Name = assetName;
                    for (int f = 0; f < 6; f++)   // the pixels start after the 4-byte size: pixel 1
                        if (Native.mgrt_cube_data(cube.handle, f, 0, 0, size, size, bytes, 1 + f * size * size, 1) != 0)
                            throw new ContentLoadException("Bad cube map " + assetName);
                    disposableAssets.Add(cube);
                    return cube;
                }
                case AssetXnb:
                {
                    var bytes = new byte[Native.mgrt_content_size(asset)];
                    Native.mgrt_content_copy(asset, bytes);
                    return new ContentReader(this, new MemoryStream(bytes), assetName).ReadAsset();
                }
                default:
                    throw new ContentLoadException("Asset " + assetName + " has a type that cannot be loaded yet");
            }
        }

        private SpriteFont LoadFont(int asset, string assetName)
        {
            int lineSpacing, defaultChar, glyphCount;
            float spacing;
            int font = Native.mgrt_font_load(asset, out lineSpacing, out spacing, out defaultChar, out glyphCount);
            if (font < 0) throw new ContentLoadException("Could not load font " + assetName);

            int texHandle = Native.mgrt_font_texture(font);
            int texWidth, texHeight;
            Native.mgrt_texture_size(texHandle, out texWidth, out texHeight);
            var texture = new Texture2D(texHandle, texWidth, texHeight, false);

            var bounds = new List<Rectangle>(glyphCount);
            var cropping = new List<Rectangle>(glyphCount);
            var characters = new List<char>(glyphCount);
            var kerning = new List<Vector3>(glyphCount);
            for (int i = 0; i < glyphCount; i++)
            {
                int c, bx, by, bw, bh, cx, cy, cw, ch;
                float left, width, right;
                Native.mgrt_font_glyph(font, i, out c, out bx, out by, out bw, out bh, out cx, out cy, out cw, out ch, out left, out width, out right);
                characters.Add((char)c);
                bounds.Add(new Rectangle(bx, by, bw, bh));
                cropping.Add(new Rectangle(cx, cy, cw, ch));
                kerning.Add(new Vector3(left, width, right));
            }
            char? defaultCharacter = null;
            if (defaultChar >= 0) defaultCharacter = (char)defaultChar;
            fontHandles.Add(font);
            return new SpriteFont(texture, bounds, cropping, characters, lineSpacing, spacing, kerning, defaultCharacter);
        }

        private readonly List<int> fontHandles = new List<int>();

        public virtual void Unload()
        {
            for (int i = 0; i < disposableAssets.Count; i++) disposableAssets[i].Dispose();
            disposableAssets.Clear();
            for (int i = 0; i < fontHandles.Count; i++) Native.mgrt_font_unload(fontHandles[i]);
            fontHandles.Clear();
            loadedAssets.Clear();
        }

        public void Dispose()
        {
            Unload();
        }
    }

    public class ContentLoadException : Exception
    {
        public ContentLoadException() { }
        public ContentLoadException(string message) : base(message) { }
        public ContentLoadException(string message, Exception innerException) : base(message) { }
    }
}
