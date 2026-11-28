// SPDX-License-Identifier: GPL-3.0-only
// Pictures drawn on wall faces by cell records: wall switches (kind 2, including the disabled ones that are
// pictures only, such as level 1's banners) and locks (kind 4). Documented (docs/formats/levels.md): 0x08
// wall overlay, 0x0E wall face, 0x0F 0-1 upper row, 2-3 lower row. The rest is INFERRED, as marked below.
using System.Collections.Generic;
using DreamForge.Formats;
using UnityEngine;

namespace DreamForge.World
{
    public struct WallOverlay
    {
        public CellRecord Record;
        /// <summary>The wall cell the record is on, and the open cell its face looks into.</summary>
        public Vector2Int Wall, From;
        public int Face, Row, Half;
        /// <summary>RES4 entry: a type-6 column shape, drawn like a masked wall half.</summary>
        public int Entry;
    }

    public static class WallOverlays
    {
        /// <summary>
        /// INFERRED from data, not in docs: the overlay number (0x08) counts from the start of the level's
        /// wall set, like face texture numbers, and lands on a 64 x 192 column shape (874 of 877 switches and
        /// all 35 locks in M; the other three have overlay 0, face 0, position 0 and are skipped). The shape
        /// is one half-row of the face.
        /// </summary>
        public const int OverlayShapeWidth = 64;

        /// <summary>
        /// INFERRED from data, WEAK: which half an even position (0 or 2) is on, 0 = the viewer's left (odd is
        /// the other half). Chosen to match the face's own order (left before right); the only data test (seam
        /// continuity of 17 overlays that reach both edges of their canvas) favours odd = right, 12 to 5.
        /// To be checked in the game: level 1's banner at (2, 2) is position 2, those at (6, 1) and (9, 1) are 3.
        /// </summary>
        public const int EvenPositionHalf = 0;

        public static bool IsOverlayKind(byte kind) => kind == RecordKind.WallSwitch || kind == RecordKind.Lock;

        /// <summary>The documented row: positions 0-1 are the upper row, 2-3 the lower row.</summary>
        public static int Row(byte position) => position < 2 ? 1 : 0;

        public static int Half(byte position) => (position & 1) == 0 ? EvenPositionHalf : 1 - EvenPositionHalf;

        /// <summary>Grid step from a wall cell out through face f (0 = x-1, 1 = y+1, 2 = x+1, 3 = y-1).</summary>
        public static Vector2Int FaceStep(int face)
        {
            switch (face)
            {
                case 0: return new Vector2Int(-1, 0);
                case 1: return new Vector2Int(0, 1);
                case 2: return new Vector2Int(1, 0);
                case 3: return new Vector2Int(0, -1);
                default: throw new System.ArgumentException($"face {face}");
            }
        }

        /// <summary>The overlays of a level that can be drawn; reasons for the others go to <paramref name="skipped"/>.</summary>
        public static List<WallOverlay> Find(Level lv, LevelTextures textures, ICollection<Vector2Int> doorCells,
                                             List<string> skipped)
        {
            var list = new List<WallOverlay>();
            int rows = LevelTextures.Rows(lv.Header);
            foreach (var r in lv.Records)
            {
                if (!IsOverlayKind(r.Kind)) continue;
                string at = $"kind {r.Kind} at ({r.X}, {r.Y}) face {r.Face} position {r.Row} overlay {r.Overlay}";
                if (r.X >= lv.Width || r.Y >= lv.Height || lv.At(r.X, r.Y).IsOpen) { skipped?.Add($"{at}: not on a wall cell"); continue; }
                if (r.Face > 3) { skipped?.Add($"{at}: no such face"); continue; }
                var wall = new Vector2Int(r.X, r.Y);
                var from = wall + FaceStep(r.Face);
                if (from.x < 0 || from.y < 0 || from.x >= lv.Width || from.y >= lv.Height || !lv.At(from.x, from.y).IsOpen)
                { skipped?.Add($"{at}: the face doesn't look into an open cell"); continue; }
                if (doorCells != null && doorCells.Contains(wall)) { skipped?.Add($"{at}: on a door"); continue; }
                int row = Row(r.Row);
                if (row >= rows) { skipped?.Add($"{at}: upper row on a one-row level"); continue; }
                int entry = textures.ShapeEntry(r.Overlay);
                if (entry < 0) { skipped?.Add($"{at}: overlay is not a column shape in the wall set"); continue; }
                list.Add(new WallOverlay
                {
                    Record = r, Wall = wall, From = from, Face = r.Face, Row = row, Half = Half(r.Row), Entry = entry,
                });
            }
            return list;
        }
    }
}
