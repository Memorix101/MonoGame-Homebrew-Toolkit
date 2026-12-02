// Wii: big-endian (the package's values and the PCM samples in the CPU's order). Textures as
// RGBA8, rows from the top, as on the PSP: the runtime rearranges them into GX's 4x4 tiles when
// it loads them (runtime/platform/wii/wii_gx.c), and the core reads them back as they are
// (GetData). Stored sides a power of two (GX repeats only those) from 4 (one tile) to 1024 (its
// limit), the image top left and its last column and row repeated into the padding; larger
// images are paged. Sound effects as interleaved 16-bit PCM, mixed by the runtime
// (runtime/platform/wii/wii_audio.c); songs as the Ogg Vorbis file SongProcessor writes (as on
// the PC), decoded while they play: minutes of PCM would not fit into the console's memory.

using System;

namespace Mgrt.Pipeline
{
    internal sealed class WiiBaker : Baker
    {
        private const int MaxSize = 1024, MinSize = 4;

        public override byte PlatformId => 4;
        public override string Name => "wii";
        public override bool BigEndian => true;
        protected override int MaxTextureSize => MaxSize;

        protected override byte[] BakeSingle(Image image, int width, int height)
        {
            int sw = NextPowerOfTwo(image.Width, MinSize), sh = NextPowerOfTwo(image.Height, MinSize);
            var w = NewWriter();
            var px = image.Rgba;
            TextureHeader(w, sw, sh, image.Width, image.Height, width, height, 1, image.Premultiplied);
            var row = new byte[sw * 4];
            for (int y = 0; y < sh; y++)
            {
                int sy = Math.Min(y, image.Height - 1) * image.Width;
                for (int x = 0; x < sw; x++)
                    Buffer.BlockCopy(px, (sy + Math.Min(x, image.Width - 1)) * 4, row, x * 4, 4);
                w.Bytes(row);
            }
            return w.ToArray();
        }

        public override bool SongNeedsPcm => false;
        public override bool SongNeedsVorbis => true;

        public override byte[] BakeSound(Audio audio, string assetName) => AudioAsset(audio, AudioPcm16, PcmBytes(audio.Pcm));

        public override byte[] BakeSong(Audio audio, string assetName) => AudioAsset(audio, AudioVorbis, audio.Vorbis);
    }
}
