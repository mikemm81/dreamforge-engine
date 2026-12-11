// Pulls single frames out of a DOSBox(-X) ZMBV AVI as PNG, for reading what was on screen at a moment of a lab run.
// ZMBV: each frame is zlib data (one stream, restarted at every key frame). Key frame: 6-byte header, then palette
// (8-bit video) and pixels. Other frames: optional palette XOR, then per block a (dx,dy) vector and an XOR flag, then
// the XOR data of flagged blocks. 8-bit (palette) and 32-bit frames are handled; 15/16-bit are not.
// Used from frames.ps1: [VideoFrames]::Dump(avi, outDir, seconds in the video, offset added to file names)
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

public static class VideoFrames
{
    public static string Dump(string avi, string outDir, double[] seconds, double nameOffset)
    {
        var data = File.ReadAllBytes(avi);
        int usPerFrame = 0, w = 0, h = 0;
        var chunks = new List<int[]>();   // offset, size of each video chunk
        Walk(data, 12, data.Length, ref usPerFrame, ref w, ref h, chunks);
        if (w == 0 || chunks.Count == 0) return "no video";
        var want = new SortedDictionary<int, double>();
        foreach (var s in seconds) { int f = (int)Math.Round(s * 1e6 / usPerFrame); if (f >= 0 && f < chunks.Count) want[f] = s; }
        if (want.Count == 0) return "no frame in range (" + chunks.Count + " frames)";
        int last = 0; foreach (var k in want.Keys) last = k;

        var pal = new byte[768]; int bpp = 1; var cur = new byte[w * h * 4]; var prev = new byte[w * h * 4];
        int bw = 16, bh = 16; MemoryStream z = null; DeflateStream inflate = null; var log = new List<string>(); int broken = 0;
        for (int f = 0; f <= last; f++)
        {
            int at = chunks[f][0], size = chunks[f][1];
            try {
            if (size == 0) { /* unchanged frame */ }
            else
            {
                byte flags = data[at];
                int p = at + 1;
                if ((flags & 1) != 0)
                {
                    // key frame: hi ver, lo ver, compression, format, block w, block h; then a fresh zlib stream
                    bpp = data[p + 3] == 8 ? 4 : data[p + 3] >= 5 ? 2 : 1; bw = data[p + 4]; bh = data[p + 5]; p += 6;
                    z = new MemoryStream(); inflate = null;
                    z.Write(data, p + 2, at + size - p - 2);   // skip the 2-byte zlib header
                    z.Position = 0; inflate = new DeflateStream(z, CompressionMode.Decompress, true);
                    if (bpp == 1) ReadFull(inflate, pal, 768);
                    ReadFull(inflate, cur, w * h * bpp);
                }
                else if (inflate != null)
                {
                    long pos = z.Position; z.Position = z.Length; z.Write(data, p, at + size - p); z.Position = pos;
                    if ((flags & 2) != 0 && bpp == 1) { var x = new byte[768]; ReadFull(inflate, x, 768); for (int i = 0; i < 768; i++) pal[i] ^= x[i]; }
                    int bx = (w + bw - 1) / bw, by = (h + bh - 1) / bh, nb = bx * by;
                    var vec = new byte[(nb * 2 + 3) & ~3]; ReadFull(inflate, vec, vec.Length);
                    Buffer.BlockCopy(cur, 0, prev, 0, cur.Length);
                    for (int b = 0; b < nb; b++)
                    {
                        int dx = (sbyte)vec[b * 2] >> 1, dy = (sbyte)vec[b * 2 + 1] >> 1; bool xor = (vec[b * 2] & 1) != 0;
                        int x0 = (b % bx) * bw, y0 = (b / bx) * bh, cw = Math.Min(bw, w - x0), ch = Math.Min(bh, h - y0);
                        for (int y = 0; y < ch; y++)
                            for (int x = 0; x < cw; x++)
                            {
                                int sx = x0 + x + dx, sy = y0 + y + dy;
                                for (int k = 0; k < bpp; k++) cur[((y0 + y) * w + x0 + x) * bpp + k] = (sx >= 0 && sx < w && sy >= 0 && sy < h) ? prev[(sy * w + sx) * bpp + k] : (byte)0;
                            }
                        if (xor)
                        {
                            var xb = new byte[cw * ch * bpp]; ReadFull(inflate, xb, xb.Length);
                            for (int y = 0; y < ch; y++) for (int x = 0; x < cw * bpp; x++) cur[((y0 + y) * w + x0) * bpp + x] ^= xb[y * cw * bpp + x];
                        }
                    }
                }
            }
            } catch (EndOfStreamException) { inflate = null; broken++; }   // lost sync: wait for the next key frame
            if (want.ContainsKey(f))
            {
                string name = Path.Combine(outDir, string.Format("frame_{0:000000.0}s.png", want[f] + nameOffset));
                Save(cur, pal, w, h, bpp, name); log.Add(name);
            }
        }
        return string.Join("\n", log);
    }

    static void ReadFull(Stream s, byte[] buf, int n)
    {
        int got = 0; while (got < n) { int r = s.Read(buf, got, n - got); if (r <= 0) throw new EndOfStreamException(); got += r; }
    }

    // Minimal PNG writer (RGB, filter 0), so no imaging library is needed.
    static void Save(byte[] px, byte[] pal, int w, int h, int bpp, string path)
    {
        var raw = new MemoryStream();
        using (var zs = new ZLibStream(raw, CompressionLevel.Fastest, true))
        {
            var row = new byte[1 + w * 3];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (bpp == 4) { row[1 + x * 3] = px[i * 4 + 2]; row[2 + x * 3] = px[i * 4 + 1]; row[3 + x * 3] = px[i * 4]; }
                    else { int c = px[i] * 3; row[1 + x * 3] = pal[c]; row[2 + x * 3] = pal[c + 1]; row[3 + x * 3] = pal[c + 2]; }
                }
                zs.Write(row, 0, row.Length);
            }
        }
        using (var f = File.Create(path))
        {
            f.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);
            var hdr = new byte[13]; BE(hdr, 0, w); BE(hdr, 4, h); hdr[8] = 8; hdr[9] = 2;
            Chunk(f, "IHDR", hdr); Chunk(f, "IDAT", raw.ToArray()); Chunk(f, "IEND", new byte[0]);
        }
    }
    static void BE(byte[] b, int o, int v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }
    static uint[] crcTable;
    static void Chunk(Stream f, string type, byte[] body)
    {
        if (crcTable == null) { crcTable = new uint[256]; for (uint n = 0; n < 256; n++) { uint c = n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; crcTable[n] = c; } }
        var len = new byte[4]; BE(len, 0, body.Length); f.Write(len, 0, 4);
        var t = System.Text.Encoding.ASCII.GetBytes(type); f.Write(t, 0, 4); f.Write(body, 0, body.Length);
        uint crc = 0xFFFFFFFFu;
        foreach (var b in t) crc = crcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        foreach (var b in body) crc = crcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        crc ^= 0xFFFFFFFFu; var c4 = new byte[4]; BE(c4, 0, (int)crc); f.Write(c4, 0, 4);
    }

    // RIFF walk: avih (µs per frame), strf of the video stream (width, height), and the '00dc' chunks in movi.
    static void Walk(byte[] d, int start, int end, ref int us, ref int w, ref int h, List<int[]> chunks)
    {
        int p = start;
        while (p + 8 <= end)
        {
            string id = System.Text.Encoding.ASCII.GetString(d, p, 4); int size = BitConverter.ToInt32(d, p + 4);
            if (id == "LIST" || id == "RIFF") Walk(d, p + 12, Math.Min(end, p + 8 + size), ref us, ref w, ref h, chunks);
            else if (id == "avih") us = BitConverter.ToInt32(d, p + 8);
            else if (id == "strf" && w == 0 && size >= 40) { w = BitConverter.ToInt32(d, p + 12); h = Math.Abs(BitConverter.ToInt32(d, p + 16)); }
            else if (id == "00dc") chunks.Add(new[] { p + 8, size });
            p += 8 + size + (size & 1);
        }
    }
}
