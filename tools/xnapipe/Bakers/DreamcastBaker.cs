// Dreamcast: little-endian. Textures as in the Godot Retro Runtime's dreamcast_baker.gd:
// 16-bit PVR formats (Texture16: RGB565, ARGB1555 or ARGB4444 by the image's alpha), padded to power-of-two sizes from 8 to
// 1024 by repeating the last row and column, stored row by row (not twiddled yet; only the
// used rows plus one). Larger images are split into pages of 1024 x 1024 (BakeTexture).
//
// Audio: sound effects as 16-bit PCM with the channels one after the other (as KOS' sound
// effect manager loads them into the AICA's 2 MB sound RAM). An AICA channel plays at most
// 65534 samples, so longer effects get a lower rate (at most 44.1 kHz). Songs as the AICA's
// 4-bit ADPCM, streamed from main RAM, mono at 22.05 kHz (about 11 KB per second; a
// three-minute song is 2 MB).

using System;

namespace Mgrt.Pipeline
{
    internal sealed class DreamcastBaker : Baker
    {
        private const int MaxSize = 1024, MinSize = 8;

        private const int SoundMaxRate = 44100, SoundMaxFrames = 65534, SongRate = 22050, SongChannels = 1;

        public override byte PlatformId => 2;

        public override bool SongNeedsPcm => true;
        public override bool SongNeedsVorbis => false;

        public override byte[] BakeSound(Audio source, string assetName)
        {
            int rate = SoundMaxRate;
            if ((long)source.Frames * rate / source.SampleRate > SoundMaxFrames)
            {
                rate = (int)((long)SoundMaxFrames * source.SampleRate / source.Frames);
                Console.WriteLine($"xnapipe: {assetName}: sound effect of {source.DurationMs} ms at {rate} Hz (an AICA channel plays at most {SoundMaxFrames} samples)");
            }
            var audio = source.Convert(rate, 2);
            if (audio.Frames > SoundMaxFrames)
                audio = new Audio { SampleRate = audio.SampleRate, Channels = audio.Channels, Pcm = audio.Pcm[..(SoundMaxFrames * audio.Channels)],
                                    LoopStart = 0, LoopLength = SoundMaxFrames, DurationMs = audio.DurationMs };
            var planar = new short[audio.Pcm.Length];
            int frames = audio.Frames;
            for (int c = 0; c < audio.Channels; c++)
                for (int i = 0; i < frames; i++)
                    planar[c * frames + i] = audio.Pcm[i * audio.Channels + c];
            return AudioAsset(audio, AudioPcm16Planar, PcmBytes(planar));
        }

        public override byte[] BakeSong(Audio source, string assetName)
        {
            var audio = source.Convert(SongRate, SongChannels);
            Console.WriteLine($"xnapipe: {assetName}: song {source.SampleRate} Hz x{source.Channels} -> ADPCM {audio.SampleRate} Hz x{audio.Channels}");
            return AudioAsset(audio, AudioAdpcm, AicaAdpcm.Encode(audio));
        }
        public override string Name => "dreamcast";

        // Images larger than the PVR's 1024 x 1024 are split into pages (Baker.BakePaged).
        protected override int MaxTextureSize => MaxSize;

        protected override byte[] BakeSingle(Image image, int width, int height)
        {
            int sw = NextPowerOfTwo(image.Width, MinSize), sh = NextPowerOfTwo(image.Height, MinSize);
            var px = image.Rgba;

            byte format = Texture16.ChooseFormat(px);

            // Only the rows of the image and one repeated row below it are stored (bilinear
            // filtering at the bottom edge reads it); the PVR never samples further down.
            int rows = Math.Min(sh, image.Height + 1);
            var w = NewWriter();
            TextureHeader(w, sw, sh, image.Width, image.Height, width, height, format, image.Premultiplied, rows);
            for (int y = 0; y < rows; y++)
            {
                int row = Math.Min(y, image.Height - 1) * image.Width;
                for (int x = 0; x < sw; x++)
                {
                    int i = (row + Math.Min(x, image.Width - 1)) * 4;
                    w.U16(Texture16.Pack(format, px[i], px[i + 1], px[i + 2], px[i + 3], image.Premultiplied));
                }
            }
            return w.ToArray();
        }
    }
}
