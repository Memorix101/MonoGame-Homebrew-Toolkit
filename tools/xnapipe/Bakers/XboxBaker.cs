// Xbox: little-endian. Textures as RGBA8, or with --textures16 in the 16-bit formats
// (Texture16, which are the NV2A's), rows from the top: the runtime hands them to
// nxdk-gles11 (runtime/platform/xbox/xbox_gl.c), which swizzles them for the NV2A. Stored sides
// a power of two (only those repeat) from 4 to 1024, the image top left and its last column and
// row repeated into the padding (no fringe when filtered); larger images are paged. Sound
// effects as interleaved 16-bit PCM, mixed by the runtime (runtime/platform/mgrt_mixer.c);
// songs as the Ogg Vorbis file SongProcessor writes, decoded while they play.

using System;

namespace Mgrt.Pipeline
{
    internal sealed class XboxBaker : Baker
    {
        private const int MaxSize = 1024, MinSize = 4;

        public bool Sixteen;   // --textures16

        public override byte PlatformId => 5;
        public override string Name => "xbox";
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

        public override bool SongNeedsPcm => false;
        public override bool SongNeedsVorbis => true;

        public override byte[] BakeSound(Audio audio, string assetName) => AudioAsset(audio, AudioPcm16, PcmBytes(audio.Pcm));

        public override byte[] BakeSong(Audio audio, string assetName) => AudioAsset(audio, AudioVorbis, audio.Vorbis);
    }
}
