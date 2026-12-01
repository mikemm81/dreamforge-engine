#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-only
"""Decode EH type-2 resources (fonts) from DreamForge RES files.

Format (docs/formats/images.md, "Fonts (type 2)"):
  entry : "EH", u8 type (2), u16 header_length, then header_length bytes:
          a table (header_length - 8 bytes; in M: 128 character widths, the pen advance of codes 0-127),
          then the 8-byte sprite header (s16 count, s16 height, u8 width/8, u8 transparent, u8 compression, u8 flag),
          then the pixel stream as in type 1 (one glyph per character code).

usage: res_fonts.py RESFILE [--out DIR --colors COLORS [--palette N]] [--hash]
  --hash prints an FNV-1a hash of each font's widths and pixels (for cross-checking the engine's decoder).
"""
import os, struct, sys, argparse
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from res_sprites import lzss, rle, png   # noqa: E402


def fonts(d):
    n = struct.unpack_from('<I', d, 0)[0]
    offs = list(struct.unpack_from(f'<{n}I', d, 4)) + [len(d)]
    for i in range(n):
        e0, e1 = offs[i], offs[i + 1]
        if e1 - e0 < 13 or d[e0:e0 + 2] != b'EH' or d[e0 + 2] != 2:
            continue
        hl = struct.unpack_from('<H', d, e0 + 3)[0]
        h0 = e0 + 5 + hl - 8
        table = d[e0 + 5:h0]
        cnt, h, wb, tr, comp, fl = struct.unpack_from('<hhBBBB', d, h0)
        w = wb * 8
        p = e0 + 5 + hl
        size = cnt * w * h
        if comp == 0:
            px = d[p:min(e1, p + size)]
        elif comp == 1:
            px, _ = rle(d[:e1], p, size)
        elif comp == 3:
            px, _ = lzss(d[:e1], p, size, 0xFE)
        else:
            print(f'entry {i}: compression {comp} unsupported'); continue
        yield i, table, cnt, w, h, tr, comp, px


def fnv(b, h=0x811C9DC5):
    for x in b:
        h = ((h ^ x) * 0x01000193) & 0xFFFFFFFF
    return h


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('res'); ap.add_argument('--out'); ap.add_argument('--colors'); ap.add_argument('--palette', type=int, default=0)
    ap.add_argument('--hash', action='store_true')
    a = ap.parse_args()
    d = open(a.res, 'rb').read()
    pal = None
    if a.out:
        cd = open(a.colors, 'rb').read()
        pal = cd[1 + 768 * a.palette:1 + 768 * (a.palette + 1)]
        os.makedirs(a.out, exist_ok=True)
    for i, table, cnt, w, h, tr, comp, px in fonts(d):
        line = f'entry {i}: {cnt} glyphs {w}x{h} transparent {tr} compression {comp} table {len(table)} bytes'
        if a.hash:
            line += f' widths {fnv(table):08x} pixels {fnv(px):08x}'
        print(line)
        if a.out:
            # one sheet: glyphs 32-127 in rows of 16
            cols, rows = 16, (cnt - 32 + 15) // 16
            W, H = cols * w, rows * h
            sheet = bytearray([tr]) * (W * H)
            for c in range(32, cnt):
                gx, gy = (c - 32) % cols * w, (c - 32) // cols * h
                for y in range(h):
                    sheet[(gy + y) * W + gx:(gy + y) * W + gx + w] = px[(c * h + y) * w:(c * h + y + 1) * w]
            png(os.path.join(a.out, f'{i:04d}_font_{w}x{h}.png'), W, H, bytes(sheet), pal, tr)
            with open(os.path.join(a.out, f'{i:04d}_widths.txt'), 'w') as f:
                f.write(' '.join(str(b) for b in table) + '\n')


if __name__ == '__main__':
    main()
