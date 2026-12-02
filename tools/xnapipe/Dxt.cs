// Decoders for the DXT (S3TC) block formats MonoGame's processors produce with
// TextureFormat=Compressed, so the result can be baked into the platform's format.
// Colours are expanded from 5/6 bits by bit replication and interpolated as 2/3 + 1/3,
// as GPUs decode them.

namespace Mgrt.Pipeline
{
    internal static class Dxt
    {
        // DXT3: per 4x4 block 8 bytes explicit 4-bit alpha, then a DXT1 colour block
        // (always the 4-colour mode).
        public static byte[] DecodeDxt3(byte[] data, int width, int height)
        {
            var rgba = new byte[width * height * 4];
            int bw = (width + 3) / 4, bh = (height + 3) / 4;
            for (int by = 0; by < bh; by++)
            for (int bx = 0; bx < bw; bx++)
            {
                int block = (by * bw + bx) * 16;
                var colors = Palette(data, block + 8, true);
                uint indices = (uint)(data[block + 12] | (data[block + 13] << 8) | (data[block + 14] << 16) | (data[block + 15] << 24));
                for (int py = 0; py < 4; py++)
                for (int px = 0; px < 4; px++)
                {
                    int x = bx * 4 + px, y = by * 4 + py;
                    if (x >= width || y >= height) continue;
                    int i = py * 4 + px;
                    int a4 = (data[block + i / 2] >> ((i & 1) * 4)) & 0xF;
                    int c = (int)((indices >> (i * 2)) & 3);
                    int o = (y * width + x) * 4;
                    rgba[o] = colors[c * 4];
                    rgba[o + 1] = colors[c * 4 + 1];
                    rgba[o + 2] = colors[c * 4 + 2];
                    rgba[o + 3] = (byte)(a4 * 17);
                }
            }
            return rgba;
        }

        private static byte[] Palette(byte[] data, int at, bool fourColours)
        {
            int c0 = data[at] | (data[at + 1] << 8), c1 = data[at + 2] | (data[at + 3] << 8);
            var p = new byte[16];
            Expand(c0, p, 0);
            Expand(c1, p, 4);
            for (int k = 0; k < 3; k++)
            {
                if (fourColours || c0 > c1)
                {
                    p[8 + k] = (byte)((2 * p[k] + p[4 + k]) / 3);
                    p[12 + k] = (byte)((p[k] + 2 * p[4 + k]) / 3);
                }
                else
                {
                    p[8 + k] = (byte)((p[k] + p[4 + k]) / 2);
                    p[12 + k] = 0;
                }
            }
            p[3] = p[7] = p[11] = 255;
            p[15] = (byte)(fourColours || c0 > c1 ? 255 : 0);
            return p;
        }

        private static void Expand(int c, byte[] p, int at)
        {
            int r = (c >> 11) & 31, g = (c >> 5) & 63, b = c & 31;
            p[at] = (byte)((r << 3) | (r >> 2));
            p[at + 1] = (byte)((g << 2) | (g >> 4));
            p[at + 2] = (byte)((b << 3) | (b >> 2));
        }
    }
}
