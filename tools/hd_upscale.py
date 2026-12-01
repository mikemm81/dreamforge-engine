#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-only
"""Upscale the engine's exported HD originals with a local AI model, keeping transparency.

Reads every <HD folder>/originals/RES<n>/*.png (written by the engine's "Export ALL ..." actions, see
docs/hd-textures.md) and writes <HD folder>/RES<n>/<same name>.png, the override files the engine reads.

usage: hd_upscale.py HD_FOLDER --models DIR [--force] [--pre FILE] [--model FILE] [--no-pre]
  HD_FOLDER  the folder holding originals/ (e.g. D:\\Games\\menzo_hd)
  --models   folder with the model files (not part of this repository; see docs/hd-textures.md)
  --pre      1x clean-up model run on the colour first (default 1x-DitherDeleterV3-Smooth.pth)
  --model    4x upscaling model (default 4x-Fatal-Pixels.pth)
  --no-pre   skip the clean-up pass
  --force    redo files whose output already exists (default: skip them, so runs are resumable)

NOT standard library only, unlike the other tools: needs PyTorch with CUDA (an NVIDIA GPU), spandrel,
numpy and Pillow (pip install torch spandrel numpy pillow; pick the torch build for your CUDA version).

Per image (opaque and transparent alike):
  1. transparent pixels' RGB := nearest opaque colour, so the model doesn't pull black into the edges
  2. colour: clean-up model (dedither), then the 4x model
  3. alpha: the 4x model on the mask as grey (no clean-up); < 16 -> 0, > 239 -> 255; then alpha is kept only
     within 2 output pixels (half a source pixel) of the original outline, which removes the haze the model
     puts in narrow transparent gaps (e.g. between chair legs)
  4. RGBA, exactly 4x the original in both directions
Fonts are never upscaled (the model invents detail and makes small text worse): every file a folder's
manifest.txt marks FLAGGED. They are listed in HD_FOLDER/upscale_skipped_fonts.txt.
Outputs are written as NAME.png.part and renamed, so an interrupted run never leaves a half-written file.
A file that fails is reported at the end and the run goes on; exit code 1 if any failed.
"""
import argparse, glob, os, re, sys, time, traceback

DEFAULT_PRE = '1x-DitherDeleterV3-Smooth.pth'
DEFAULT_MODEL = '4x-Fatal-Pixels.pth'


def fmt(s):
    s = int(s)
    return f'{s // 3600}h{s // 60 % 60:02d}m{s % 60:02d}s' if s >= 3600 else f'{s // 60}m{s % 60:02d}s'


def flagged(src_dir):
    """File names a folder's manifest.txt marks FLAGGED (fonts)."""
    out = set()
    man = os.path.join(src_dir, 'manifest.txt')
    if os.path.exists(man):
        with open(man, encoding='utf-8', errors='replace') as f:
            for line in f:
                name = line.split('\t', 1)[0]
                if 'FLAGGED' in line and name.lower().endswith('.png'):
                    out.add(name)
    return out


class Upscaler:
    def __init__(self, models_dir, pre_name, model_name):
        import numpy as np
        import torch
        from PIL import Image, ImageFilter
        from spandrel import ModelLoader
        self.np, self.torch, self.Image, self.ImageFilter = np, torch, Image, ImageFilter
        if not torch.cuda.is_available():
            raise SystemExit('error: no CUDA GPU found by PyTorch (this tool needs an NVIDIA GPU)')

        def load(name):
            path = os.path.join(models_dir, name)
            if not os.path.exists(path):
                raise SystemExit(f'error: model file not found: {path}')
            d = ModelLoader().load_from_file(path)
            d.cuda().eval()
            return d
        self.pre = load(pre_name) if pre_name else None
        self.model = load(model_name)
        if self.model.scale != 4:
            raise SystemExit(f'error: {model_name} is {self.model.scale}x; a 4x model is needed')

    def run(self, d, im):
        np, torch = self.np, self.torch
        with torch.inference_mode():
            x = torch.from_numpy(np.asarray(im, dtype=np.float32) / 255.0).permute(2, 0, 1)[None].cuda()
            y = d.model(x).clamp(0, 1)[0].permute(1, 2, 0).cpu().numpy()
        return self.Image.fromarray((y * 255.0 + 0.5).astype(np.uint8))

    def bleed(self, rgb, mask):
        """Fill pixels where mask is False with the nearest True pixel's colour (8-neighbour dilation)."""
        np = self.np
        if not mask.any():
            return np.zeros_like(rgb)
        rgb = rgb.astype(np.float32).copy()
        known = mask.copy()
        while not known.all():
            acc = np.zeros_like(rgb)
            cnt = np.zeros(mask.shape, np.float32)
            for dy in (-1, 0, 1):
                for dx in (-1, 0, 1):
                    if dy == dx == 0:
                        continue
                    k = np.roll(known, (dy, dx), (0, 1))
                    acc += np.roll(rgb, (dy, dx), (0, 1)) * k[..., None]
                    cnt += k
            new = (~known) & (cnt > 0)
            rgb[new] = acc[new] / cnt[new][:, None]
            known |= new
        return rgb.round().astype(np.uint8)

    def upscale(self, src, dst):
        np, Image, ImageFilter = self.np, self.Image, self.ImageFilter
        a = np.asarray(Image.open(src).convert('RGBA'))
        rgb, al = a[..., :3], a[..., 3]
        h, w = al.shape
        col = Image.fromarray(self.bleed(rgb, al > 0))
        if self.pre is not None:
            col = self.run(self.pre, col)
        col = self.run(self.model, col)
        am = self.run(self.model, Image.fromarray(np.repeat(al[..., None], 3, 2)))
        am = np.asarray(am).astype(np.float32).mean(2)
        am[am < 16] = 0
        am[am > 239] = 255
        near = Image.fromarray(al).resize((w * 4, h * 4), Image.NEAREST)
        outer = np.asarray(near.filter(ImageFilter.MaxFilter(5))) > 0   # 2 px dilation
        inner = np.asarray(near.filter(ImageFilter.MinFilter(5))) > 0   # 2 px erosion
        am[~outer] = 0
        am[inner] = 255
        if col.size != (w * 4, h * 4):
            raise RuntimeError(f'unexpected model output size {col.size} for {w}x{h}')
        res = np.dstack([np.asarray(col), am.round().astype(np.uint8)])
        tmp = dst + '.part'
        Image.fromarray(res, 'RGBA').save(tmp, format='PNG')
        os.replace(tmp, dst)
        return w, h


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('hd_folder')
    ap.add_argument('--models', required=True)
    ap.add_argument('--pre', default=DEFAULT_PRE)
    ap.add_argument('--model', default=DEFAULT_MODEL)
    ap.add_argument('--no-pre', action='store_true')
    ap.add_argument('--force', action='store_true')
    a = ap.parse_args()
    root = os.path.abspath(a.hd_folder)
    orig = os.path.join(root, 'originals')

    sets = sorted((d for d in os.listdir(orig) if re.fullmatch(r'RES\d+', d) and os.path.isdir(os.path.join(orig, d))),
                  key=lambda d: int(d[3:])) if os.path.isdir(orig) else []
    if not sets:
        print(f'No originals/RES*/ folders under {root}. Export the originals from the engine first.')
        return 2

    jobs, fonts, stats = [], [], {}
    for s in sets:
        src_dir, dst_dir = os.path.join(orig, s), os.path.join(root, s)
        skip = flagged(src_dir)
        files = sorted(f for f in glob.glob(os.path.join(src_dir, '*')) if f.lower().endswith('.png'))
        st = stats[s] = {'found': len(files), 'font': 0, 'exists': 0, 'todo': 0, 'done': 0, 'failed': 0}
        os.makedirs(dst_dir, exist_ok=True)
        for f in files:
            name = os.path.basename(f)
            dst = os.path.join(dst_dir, name)
            if name in skip:
                st['font'] += 1
                fonts.append(f'{s}/{name}')
            elif not a.force and os.path.exists(dst):
                st['exists'] += 1
            else:
                st['todo'] += 1
                jobs.append((s, f, dst))

    total = sum(st['found'] for st in stats.values())
    print(f'Found {total} PNGs in {len(sets)} folders; {len(jobs)} to process'
          + (' (--force: redoing existing)' if a.force else '') + '. Output:')
    for s in sets:
        st = stats[s]
        print(f'  originals/{s}/ -> {os.path.join(root, s)}/   {st["found"]} found, {st["todo"]} to do, '
              f'{st["exists"]} already done, {st["font"]} fonts skipped')
    if fonts:
        with open(os.path.join(root, 'upscale_skipped_fonts.txt'), 'w') as f:
            f.write('# Not upscaled on purpose (fonts: the model would wreck legibility). Written by hd_upscale.py.\n')
            f.write('\n'.join(fonts) + '\n')
        print(f'  {len(fonts)} font files skipped, listed in {os.path.join(root, "upscale_skipped_fonts.txt")}')

    failed, t0 = [], time.time()
    if jobs:
        print(f'Loading models from {a.models} ...', flush=True)
        up = Upscaler(a.models, None if a.no_pre else a.pre, a.model)
        t0 = time.time()   # ETA from the first image on, not counting model loading
        for i, (s, src, dst) in enumerate(jobs, 1):
            name = f'{s}/{os.path.basename(src)}'
            try:
                w, h = up.upscale(src, dst)
                stats[s]['done'] += 1
                el = time.time() - t0
                print(f'[{i}/{len(jobs)}] {name} {w}x{h} -> {w * 4}x{h * 4}   elapsed {fmt(el)}, '
                      f'ETA {fmt(el / i * (len(jobs) - i))}', flush=True)
            except KeyboardInterrupt:
                print('\nInterrupted. Re-run the same command to resume.')
                break
            except Exception as e:
                stats[s]['failed'] += 1
                failed.append((name, f'{type(e).__name__}: {e}'))
                print(f'[{i}/{len(jobs)}] {name} FAILED: {type(e).__name__}: {e}', flush=True)
                if os.environ.get('UPSCALE_DEBUG'):
                    traceback.print_exc(file=sys.stdout)
                if os.path.exists(dst + '.part'):
                    os.remove(dst + '.part')
    else:
        print('Nothing to do.')

    print(f'\nSummary (time {fmt(time.time() - t0)}):')
    print(f'  {"folder":<7} {"done":>6} {"skipped":>8} {"fonts":>6} {"failed":>7}')
    for s in sets:
        st = stats[s]
        print(f'  {s:<7} {st["done"]:>6} {st["exists"]:>8} {st["font"]:>6} {st["failed"]:>7}')
    tot = {k: sum(st[k] for st in stats.values()) for k in ('done', 'exists', 'font', 'failed')}
    print(f'  {"total":<7} {tot["done"]:>6} {tot["exists"]:>8} {tot["font"]:>6} {tot["failed"]:>7}'
          '   (skipped = output already existed)')
    for n, err in failed:
        print(f'  FAILED {n}: {err}')
    return 1 if failed else 0


if __name__ == '__main__':
    sys.exit(main())
