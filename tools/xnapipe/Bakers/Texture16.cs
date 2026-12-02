// 16-bit texture formats shared by the Dreamcast and the PSP bakers: RGB565 without alpha,
// ARGB1555 when the alpha is (almost) only 0 or 255, ARGB4444 otherwise; colours rounded, not
// truncated. Red in the high bits (565: r << 11) as the Dreamcast's PVR has it; the PSP's GU
// has it in the low bits, and its runtime swaps red and blue when it loads them.

using System;

namespace Mgrt.Pipeline
{
    internal static class Texture16
    {
        public const byte RGB565 = 2, ARGB1555 = 3, ARGB4444 = 4;

        // Alpha that is almost only 0 and 255 (antialiasing of a few edge pixels in pixel art):
        // ARGB1555 with the edge pixels rounded to opaque or transparent keeps 5 bits per colour
        // instead of ARGB4444's 4.
        private const double MaxSemiTransparent = 0.01;

        private static int Round5(int v) => (v * 31 + 127) / 255;
        private static int Round6(int v) => (v * 63 + 127) / 255;
        private static int Round4(int v) => (v * 15 + 127) / 255;

        public static byte ChooseFormat(byte[] px)
        {
            int opaque = 0, semi = 0, transparent = 0;
            for (int i = 3; i < px.Length; i += 4)
            {
                if (px[i] == 255) opaque++;
                else if (px[i] == 0) transparent++;
                else semi++;
            }
            if (semi > 0 && semi > MaxSemiTransparent * (opaque + semi)) return ARGB4444;
            if (semi > 0 || transparent > 0) return ARGB1555;
            return RGB565;
        }

        public static int Pack(byte format, int r, int g, int b, int a, bool premultiplied)
        {
            switch (format)
            {
                case RGB565:
                    return (Round5(r) << 11) | (Round6(g) << 5) | Round5(b);
                case ARGB1555:
                    if (a != 0 && a != 255)
                    {
                        // round the alpha; premultiplied colours get their full value back
                        if (a >= 128)
                        {
                            if (premultiplied) { r = Math.Min(255, r * 255 / a); g = Math.Min(255, g * 255 / a); b = Math.Min(255, b * 255 / a); }
                            a = 255;
                        }
                        else { r = g = b = 0; a = 0; }
                    }
                    return ((a >> 7) << 15) | (Round5(r) << 10) | (Round5(g) << 5) | Round5(b);
                default:
                    return (Round4(a) << 12) | (Round4(r) << 8) | (Round4(g) << 4) | Round4(b);
            }
        }
    }
}
