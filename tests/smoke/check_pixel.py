#!/usr/bin/env python3
"""Checks that the centre pixel of a PNG screenshot has the expected RGB value.

usage: check_pixel.py image.png R G B
Plain Python (zlib), no image library needed. Handles 8-bit RGB/RGBA with all PNG filters."""
import struct
import sys
import zlib


def read_png(path):
    data = open(path, 'rb').read()
    width, height, depth, ctype = struct.unpack('>IIBB', data[16:26])
    if depth != 8 or ctype not in (2, 6):
        raise SystemExit('unsupported PNG: depth %d, colour type %d' % (depth, ctype))
    bpp = 4 if ctype == 6 else 3
    pos, idat = 8, b''
    while pos < len(data):
        length = struct.unpack('>I', data[pos:pos + 4])[0]
        if data[pos + 4:pos + 8] == b'IDAT':
            idat += data[pos + 8:pos + 8 + length]
        pos += 12 + length
    raw = zlib.decompress(idat)
    stride = width * bpp
    rows, prev = [], bytearray(stride)
    for y in range(height):
        f = raw[y * (stride + 1)]
        line = bytearray(raw[y * (stride + 1) + 1:(y + 1) * (stride + 1)])
        for x in range(stride):
            a = line[x - bpp] if x >= bpp else 0
            b = prev[x]
            c = prev[x - bpp] if x >= bpp else 0
            if f == 1: line[x] = (line[x] + a) & 255
            elif f == 2: line[x] = (line[x] + b) & 255
            elif f == 3: line[x] = (line[x] + (a + b) // 2) & 255
            elif f == 4:
                p = a + b - c
                pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
                line[x] = (line[x] + (a if pa <= pb and pa <= pc else b if pb <= pc else c)) & 255
        rows.append(line)
        prev = line
    return width, height, bpp, rows


def main():
    path, expected = sys.argv[1], tuple(int(v) for v in sys.argv[2:5])
    width, height, bpp, rows = read_png(path)
    x, y = width // 2, height // 2
    got = tuple(rows[y][x * bpp:x * bpp + 3])
    if got != expected:
        print('smoke: FAIL, pixel (%d,%d) is %s, expected %s' % (x, y, got, expected))
        return 1
    print('smoke: ok, pixel (%d,%d) is %s' % (x, y, got))
    return 0


if __name__ == '__main__':
    sys.exit(main())
