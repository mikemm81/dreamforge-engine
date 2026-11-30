#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-only
"""Print the party and built-in characters of a Menzoberranzan SAVE.DAT (see docs/formats/saves.md).

Prints field values only: names, numbers, item numbers. Never writes anything.

  party:     at 50 + 0x2F2F (state block) + 4 + 4 (ticks, clock) + 4 (item on the cursor), 4 records
  built-ins: the 9 records before the last 0x10 bytes of the file (the containers before them have
             capacities that are in the program, not the save, so they are found from the end)

usage: save_dump.py SAVE.DAT [--all]   (--all also prints empty party slots)
"""
import argparse, struct

REC = 0x41C
NAME = 50
STATE = 0x2F2F
PARTY = NAME + STATE + 4 + 4 + 4
BUILTINS = 9
TAIL = 0x10
ABILITIES = ('STR', 'DEX', 'CON', 'INT', 'WIS', 'CHA')
SLOTS = (['backpack %d' % i for i in range(12)] + ['ring 1', 'ring 2', 'right hand', 'left hand',
         'armour', 'helm', 'cloak', 'quiver', 'gauntlets'])


def character(b, o):
    r = b[o:o + REC]
    c = dict(offset=o)
    c['name'] = r[0:16].split(b'\0')[0].decode('latin-1')
    c['status'] = struct.unpack_from('<H', r, 0x10)[0]
    c['portrait'] = struct.unpack_from('<b', r, 0x12)[0]
    c['sex'] = r[0x13]
    c['race'] = r[0x14]
    c['classes'] = list(struct.unpack_from('<3b', r, 0x15))
    c['alignment'] = r[0x1A]
    c['ac'] = struct.unpack_from('<b', r, 0x1B)[0]
    c['hp'], c['hp_max'] = struct.unpack_from('<hh', r, 0x1C)
    c['levels'] = list(struct.unpack_from('<3h', r, 0x20))
    c['xp'] = list(struct.unpack_from('<3I', r, 0x26))
    c['abilities'] = [(r[0x32 + 2 * i], r[0x33 + 2 * i]) for i in range(6)]
    c['exceptional'] = (r[0x3E], r[0x3F])
    c['items'] = list(struct.unpack_from('<21h', r, 0x40))
    c['thac0'] = r[0x18A]
    return c


def show(c, label):
    print(f"{label} @0x{c['offset']:X}: {c['name']!r} status 0x{c['status']:04X} portrait {c['portrait']} "
          f"sex {c['sex']} race {c['race']} classes {c['classes']} alignment {c['alignment']} AC {c['ac']} "
          f"HP {c['hp']}/{c['hp_max']} levels {c['levels']} XP {c['xp']} THAC0 {c['thac0']}")
    print('    ' + ' '.join(f'{n} {b}/{cur}' for n, (b, cur) in zip(ABILITIES, c['abilities'])) +
          f" exc {c['exceptional'][0]}/{c['exceptional'][1]}")
    print('    items: ' + ', '.join(f'{SLOTS[i]} {v}' for i, v in enumerate(c['items']) if v != -1))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('save')
    ap.add_argument('--all', action='store_true')
    a = ap.parse_args()
    b = open(a.save, 'rb').read()
    print(f'{a.save}: {len(b)} bytes, title {b[:NAME].split(b"\0")[0].decode("latin-1")!r}')
    level, y, x, angle = struct.unpack_from('<iiii', b, NAME + 0x38)   # state block: level, y, x (16.16), angle
    print(f'position: level {level} x {x / 65536:.6f} y {y / 65536:.6f} angle {angle}')
    for i in range(4):
        c = character(b, PARTY + i * REC)
        if c['status'] & 0x8000 and not a.all:
            print(f'party {i}: empty (status 0x{c["status"]:04X})'); continue
        show(c, f'party {i}')
    start = len(b) - TAIL - BUILTINS * REC
    for i in range(BUILTINS):
        show(character(b, start + i * REC), f'built-in {i}')


if __name__ == '__main__':
    main()
