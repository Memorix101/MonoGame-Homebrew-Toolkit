#!/usr/bin/env python3
"""Compares a screenshot with the reference screenshot (real MonoGame).

usage: compare_png.py reference.png actual.png [tolerance] [max_percent] [diff.png]

A pixel differs when any channel differs by more than `tolerance` (default 24 of 255:
rasterization and filtering differ slightly between GL implementations at edges). The test
fails when more than `max_percent` (default 0.5) of the pixels differ. With diff.png, the
differing pixels are written in red over a dimmed copy of the reference."""
import struct
import sys
import zlib

sys.path.insert(0, __file__.rsplit('/', 1)[0] + '/smoke')
from check_pixel import read_png  # noqa: E402


def write_png(path, w, h, rows):
    raw = b''.join(b'\x00' + bytes(r) for r in rows)

    def chunk(t, d):
        return struct.pack('>I', len(d)) + t + d + struct.pack('>I', zlib.crc32(t + d) & 0xffffffff)
    open(path, 'wb').write(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, 2, 0, 0, 0)) +
                           chunk(b'IDAT', zlib.compress(raw)) + chunk(b'IEND', b''))


def main():
    ref, act = sys.argv[1], sys.argv[2]
    tol = int(sys.argv[3]) if len(sys.argv) > 3 else 24
    max_pct = float(sys.argv[4]) if len(sys.argv) > 4 else 0.5
    diff_path = sys.argv[5] if len(sys.argv) > 5 else None
    w1, h1, b1, r1 = read_png(ref)
    w2, h2, b2, r2 = read_png(act)
    if (w1, h1) != (w2, h2):
        print('compare: FAIL, size %dx%d vs %dx%d' % (w1, h1, w2, h2))
        return 1
    bad, worst, out = 0, 0, []
    for y in range(h1):
        row = bytearray()
        for x in range(w1):
            a = r1[y][x * b1:x * b1 + 3]
            b = r2[y][x * b2:x * b2 + 3]
            d = max(abs(a[i] - b[i]) for i in range(3))
            worst = max(worst, d)
            if d > tol:
                bad += 1
                row += bytes((255, 0, 0))
            else:
                row += bytes(v // 3 for v in a)
        out.append(row)
    pct = 100.0 * bad / (w1 * h1)
    if diff_path:
        write_png(diff_path, w1, h1, out)
    ok = pct <= max_pct
    print('compare: %s, %d of %d pixels differ (%.3f%%, limit %.2f%%), largest difference %d' %
          ('ok' if ok else 'FAIL', bad, w1 * h1, pct, max_pct, worst))
    return 0 if ok else 1


if __name__ == '__main__':
    sys.exit(main())
