// PSP: little-endian. Textures as RGBA8 (the GU's GU_PSM_8888 has the bytes in that order), or
// with --textures16 in the 16-bit formats (Texture16; the runtime swaps red and blue into the
// GU's order): half the memory, and the GU reads them faster, for 5 or 4 bits per colour,
// stored sides a power of two from 8 (the GU's limit, and the 16-byte x 8-row blocks the
// runtime swizzles into) to 512, the image top left and its last column and row repeated into
// the padding (no fringe when filtered); larger images are paged. Sound effects and songs as
// interleaved 16-bit PCM: the runtime mixes them itself (runtime/platform/mgrt_mixer.c); a song
// longer than SongPcmMax bytes as PCM is kept as the Ogg Vorbis file SongProcessor writes and
// decoded while it plays (minutes of PCM would not fit into the PSP's memory; short songs stay
// PCM, which costs the CPU nothing).

using System;

namespace Mgrt.Pipeline
{
    internal sealed class PspBaker : Baker
    {
        private const int MaxSize = 512, MinSize = 8;

        public bool Sixteen;   // --textures16

        public override byte PlatformId => 3;
        public override string Name => "psp";
        protected override int MaxTextureSize => MaxSize;

        protected override byte[] BakeSingle(Image image, int width, int height)
        {
            int sw = NextPowerOfTwo(image.Width, MinSize), sh = NextPowerOfTwo(image.Height, MinSize);
            var w = NewWriter();
            var px = image.Rgba;
            if (Sixteen)
            {
                byte format = Texture16.ChooseFormat(px);
                TextureHeader(w, sw, sh, image.Width, image.Height, width, height, format, image.Premultiplied);
                for (int y = 0; y < sh; y++)
                {
                    int sy = Math.Min(y, image.Height - 1) * image.Width;
                    for (int x = 0; x < sw; x++)
                    {
                        int i = (sy + Math.Min(x, image.Width - 1)) * 4;
                        w.U16(Texture16.Pack(format, px[i], px[i + 1], px[i + 2], px[i + 3], image.Premultiplied));
                    }
                }
                return w.ToArray();
            }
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

        private const int SongPcmMax = 4 * 1024 * 1024;

        public override bool SongNeedsPcm => true;
        public override bool SongNeedsVorbis => true;

        public override byte[] BakeSound(Audio audio, string assetName) => AudioAsset(audio, AudioPcm16, PcmBytes(audio.Pcm));

        public override byte[] BakeSong(Audio audio, string assetName)
        {
            if (audio.Pcm.Length * 2 <= SongPcmMax || audio.Vorbis == null) return AudioAsset(audio, AudioPcm16, PcmBytes(audio.Pcm));
            Console.WriteLine($"xnapipe: {assetName}: song as Ogg Vorbis ({audio.Vorbis.Length / 1024} KB; {audio.Pcm.Length * 2 / 1048576} MB as PCM)");
            return AudioAsset(audio, AudioVorbis, audio.Vorbis);
        }
    }
}
