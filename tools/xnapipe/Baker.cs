// A baker knows everything about the content that depends on the target platform (as in the
// Godot Retro Runtime's addons/retro_runtime/bakers): byte order, texture size rules and
// formats. The rest of xnapipe is platform independent.

using System;
using System.IO;

namespace Mgrt.Pipeline
{
    // A processed image: RGBA8 pixels, rows from the top.
    internal sealed class Image
    {
        public int Width, Height;
        public byte[] Rgba;
        public bool Premultiplied;
    }

    internal abstract class Baker
    {
        public abstract byte PlatformId { get; }
        public abstract string Name { get; }
        public virtual bool BigEndian => false;

        // The texture asset (docs/package-format.md, type 1) for an image: one texture, or pages
        // when the image is larger than the platform takes (MaxTextureSize).
        public byte[] BakeTexture(Image image, string assetName)
        {
            int max = MaxTextureSize;
            if (max <= 0 || (image.Width <= max && image.Height <= max)) return BakeSingle(image, image.Width, image.Height);
            return BakePaged(image, assetName);
        }

        // One texture asset; `width`/`height` are the size the game sees.
        protected abstract byte[] BakeSingle(Image image, int width, int height);

        // The largest texture side of the platform (0: none).
        protected virtual int MaxTextureSize => 0;

        // Side of the pages of an image larger than MaxTextureSize: small pages (256 x 256 by
        // default; --page-size) so a tile atlas only costs memory for the parts the game draws,
        // and a power of two so tiles of 8, 16, 32, 64 ... pixels never cross a page.
        public int PageSize = 256;

        public const byte FlagPaged = 2;

        // A paged texture (flags bit 1, format 0): page grid, offset table, then the pages, each
        // a texture asset (docs/package-format.md). The runtime uploads a page when a sprite
        // from it is drawn first.
        private byte[] BakePaged(Image source, string assetName)
        {
            int size = PageSize;
            int cols = (source.Width + size - 1) / size, rows = (source.Height + size - 1) / size;
            Console.WriteLine($"xnapipe: {assetName}: {source.Width}x{source.Height} in {cols}x{rows} pages of {size}x{size} (loaded when used)");
            var pages = new byte[cols * rows][];
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    int x0 = c * size, y0 = r * size;
                    int pw = Math.Min(size, source.Width - x0), ph = Math.Min(size, source.Height - y0);
                    var page = new Image { Width = pw, Height = ph, Rgba = new byte[pw * ph * 4], Premultiplied = source.Premultiplied };
                    for (int y = 0; y < ph; y++)
                        Array.Copy(source.Rgba, ((y0 + y) * source.Width + x0) * 4, page.Rgba, y * pw * 4, pw * 4);
                    pages[r * cols + c] = BakeSingle(page, pw, ph);
                }
            }

            var w = NewWriter();
            TextureHeader(w, size, size, source.Width, source.Height, source.Width, source.Height, 0,
                source.Premultiplied, 0, FlagPaged);
            w.U16(cols);
            w.U16(rows);
            w.U32(0);
            int offset = 16 + 8 + pages.Length * 8;
            foreach (var page in pages)
            {
                w.U32((uint)offset);
                w.U32((uint)page.Length);
                offset += (page.Length + 3) & ~3;
            }
            foreach (var page in pages)
            {
                w.Bytes(page);
                w.Align4();
            }
            return w.ToArray();
        }

        // Sound effect (type 3) and song (type 4) assets.
        public abstract byte[] BakeSound(Audio audio, string assetName);
        public abstract byte[] BakeSong(Audio audio, string assetName);
        // What BakeSong needs from the pipeline: PCM, and/or SongProcessor's Ogg Vorbis file.
        public abstract bool SongNeedsPcm { get; }
        public abstract bool SongNeedsVorbis { get; }

        public const byte AudioPcm16 = 1, AudioAdpcm = 2, AudioVorbis = 3, AudioPcm16Planar = 4;

        public static Baker For(string platform)
        {
            switch (platform)
            {
                case "pc": return new PcBaker();
                case "dreamcast": return new DreamcastBaker();
                case "psp": return new PspBaker();
                case "wii": return new WiiBaker();
                case "xbox": return new XboxBaker();
                default: throw new ArgumentException("unknown platform: " + platform + " (pc, dreamcast, psp, wii, xbox)");
            }
        }

        // --- helpers for bakers ---------------------------------------------------------

        protected Writer NewWriter() => new Writer(BigEndian);

        protected static void TextureHeader(Writer w, int storedW, int storedH, int contentW, int contentH,
            int width, int height, byte format, bool premultiplied, int storedRows = 0, byte extraFlags = 0)
        {
            w.U16(storedW); w.U16(storedH);
            w.U16(contentW); w.U16(contentH);
            w.U16(width); w.U16(height);
            w.U8(format); w.U8((byte)((premultiplied ? 1 : 0) | extraFlags));
            w.U16(storedRows == storedH ? 0 : storedRows);
        }

        // The 32-byte header of sound and song assets (docs/package-format.md).
        protected byte[] AudioAsset(Audio audio, byte format, byte[] data)
        {
            var w = NewWriter();
            w.U32((uint)audio.SampleRate);
            w.U16(audio.Channels);
            w.U8(format);
            w.U8(0);
            w.U32((uint)(audio.Pcm != null ? audio.Frames : audio.LoopLength));
            w.U32((uint)audio.LoopStart);
            w.U32((uint)audio.LoopLength);
            w.U32((uint)audio.DurationMs);
            w.U32((uint)data.Length);
            w.U32(0);
            w.Bytes(data);
            return w.ToArray();
        }

        protected byte[] PcmBytes(short[] pcm)
        {
            var bytes = new byte[pcm.Length * 2];
            for (int i = 0; i < pcm.Length; i++)
            {
                ushort v = (ushort)pcm[i];
                if (BigEndian) { bytes[i * 2] = (byte)(v >> 8); bytes[i * 2 + 1] = (byte)v; }
                else { bytes[i * 2] = (byte)v; bytes[i * 2 + 1] = (byte)(v >> 8); }
            }
            return bytes;
        }

        // Scales an image down with a box filter so that it fits max x max.
        protected static Image FitInto(Image src, int max)
        {
            if (src.Width <= max && src.Height <= max) return src;
            double s = Math.Min((double)max / src.Width, (double)max / src.Height);
            int w = Math.Max(1, (int)(src.Width * s)), h = Math.Max(1, (int)(src.Height * s));
            var dst = new Image { Width = w, Height = h, Rgba = new byte[w * h * 4], Premultiplied = src.Premultiplied };
            for (int y = 0; y < h; y++)
            {
                int y0 = y * src.Height / h, y1 = Math.Max(y0 + 1, (y + 1) * src.Height / h);
                for (int x = 0; x < w; x++)
                {
                    int x0 = x * src.Width / w, x1 = Math.Max(x0 + 1, (x + 1) * src.Width / w);
                    int r = 0, g = 0, b = 0, a = 0, n = 0;
                    for (int sy = y0; sy < y1; sy++)
                        for (int sx = x0; sx < x1; sx++)
                        {
                            int i = (sy * src.Width + sx) * 4;
                            r += src.Rgba[i]; g += src.Rgba[i + 1]; b += src.Rgba[i + 2]; a += src.Rgba[i + 3]; n++;
                        }
                    int o = (y * w + x) * 4;
                    dst.Rgba[o] = (byte)(r / n); dst.Rgba[o + 1] = (byte)(g / n); dst.Rgba[o + 2] = (byte)(b / n); dst.Rgba[o + 3] = (byte)(a / n);
                }
            }
            return dst;
        }

        protected static int NextPowerOfTwo(int v, int min)
        {
            int p = min;
            while (p < v) p <<= 1;
            return p;
        }
    }

    // Writes values in the target byte order.
    internal sealed class Writer
    {
        private readonly MemoryStream stream = new MemoryStream();
        private readonly bool bigEndian;

        public Writer(bool bigEndian) { this.bigEndian = bigEndian; }

        public long Position => stream.Position;
        public byte[] ToArray() => stream.ToArray();

        public void U8(byte v) => stream.WriteByte(v);
        public void U16(int v) { var b = BitConverter.GetBytes((ushort)v); if (bigEndian) Array.Reverse(b); stream.Write(b, 0, 2); }
        public void U32(uint v) { var b = BitConverter.GetBytes(v); if (bigEndian) Array.Reverse(b); stream.Write(b, 0, 4); }
        public void F32(float v) { var b = BitConverter.GetBytes(v); if (bigEndian) Array.Reverse(b); stream.Write(b, 0, 4); }
        public void Bytes(byte[] data) => stream.Write(data, 0, data.Length);
        public void Align4() { while (stream.Position % 4 != 0) stream.WriteByte(0); }
        public void PatchU32(long at, uint v)
        {
            var b = BitConverter.GetBytes(v); if (bigEndian) Array.Reverse(b);
            var keep = stream.Position; stream.Position = at; stream.Write(b, 0, 4); stream.Position = keep;
        }
    }
}
