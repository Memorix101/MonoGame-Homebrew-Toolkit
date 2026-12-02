#!/usr/bin/env python3
"""Writes Content/sky.dds: an uncompressed 32x32 cube map (BGRA8), each face a vertical
gradient between two colours with a light border, for the EnvMap3D test (TextureCube loaded
through the content pipeline).

  python3 make_sky.py
"""
import os
import struct

HERE = os.path.dirname(os.path.abspath(__file__))
SIZE = 32
FACES = [((250, 150, 40), (120, 40, 10)), ((40, 120, 250), (10, 30, 90)), ((250, 250, 255), (170, 200, 240)),
         ((60, 50, 40), (20, 15, 10)), ((60, 220, 120), (10, 80, 40)), ((230, 60, 160), (90, 10, 60))]


def main():
    header = struct.pack("<4sIIIIIII", b"DDS ", 124, 0x100F, SIZE, SIZE, SIZE * 4, 0, 0) + b"\0" * 44
    header += struct.pack("<IIIIIIII", 32, 0x41, 0, 32, 0x00FF0000, 0x0000FF00, 0x000000FF, 0xFF000000)
    header += struct.pack("<IIIII", 0x1008, 0xFE00, 0, 0, 0)
    body = bytearray()
    for top, bottom in FACES:
        for y in range(SIZE):
            k = y / (SIZE - 1)
            for x in range(SIZE):
                if x in (0, SIZE - 1) or y in (0, SIZE - 1):
                    r, g, b = 235, 235, 235
                else:
                    r, g, b = (int(top[i] + (bottom[i] - top[i]) * k) for i in range(3))
                body += bytes((b, g, r, 255))
    with open(os.path.join(HERE, "Content", "sky.dds"), "wb") as f:
        f.write(header + bytes(body))


if __name__ == "__main__":
    main()
