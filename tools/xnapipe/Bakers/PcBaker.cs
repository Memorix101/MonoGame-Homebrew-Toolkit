// PC: little-endian, textures as RGBA8 in their own size (raylib takes any size). Sound
// effects as 16-bit PCM in the rate SoundEffectProcessor gives, songs as the Ogg Vorbis file
// SongProcessor writes for DesktopGL (raylib streams it, as MonoGame does).

namespace Mgrt.Pipeline
{
    internal sealed class PcBaker : Baker
    {
        public override byte PlatformId => 1;
        public override string Name => "pc";

        // No limit on the PC; --max-texture-size sets one to test paged textures there.
        public int MaxSize;
        protected override int MaxTextureSize => MaxSize;

        protected override byte[] BakeSingle(Image image, int width, int height)
        {
            var w = NewWriter();
            TextureHeader(w, image.Width, image.Height, image.Width, image.Height, width, height, 1, image.Premultiplied);
            w.Bytes(image.Rgba);
            return w.ToArray();
        }

        public override bool SongNeedsPcm => false;
        public override bool SongNeedsVorbis => true;

        public override byte[] BakeSound(Audio audio, string assetName) => AudioAsset(audio, AudioPcm16, PcmBytes(audio.Pcm));

        public override byte[] BakeSong(Audio audio, string assetName) => AudioAsset(audio, AudioVorbis, audio.Vorbis);
    }
}
