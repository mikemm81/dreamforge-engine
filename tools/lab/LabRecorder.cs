// Lab recorder: reads the emulated PC's RAM from DOSBox-X's memory file and logs the game's NPC and character tables
// as they change, plus the player's inputs while the DOSBox-X window is in front. Black-box: data only, no program code.
// Compiled at run time by recorder.ps1 (Add-Type). Output format: docs/lab.md.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public class LabRecorder
{
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Pt p);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h, ref Pt p);
    [StructLayout(LayoutKind.Sequential)] struct Pt { public int X, Y; }

    public const int NpcSize = 0x2E, CharSize = 0x41C;

    class Table { public int Id; public string Kind; public int At, Stride, Count; public byte[] Last; }

    readonly int pid; readonly string memPath, capture, outDir; readonly int memMs, searchMs, snapMs;
    readonly StreamWriter log; readonly Stopwatch clock = Stopwatch.StartNew();
    readonly List<Table> tables = new List<Table>();
    readonly HashSet<string> captureFiles = new HashSet<string>();
    int nextId = 1;

    static readonly int[] Keys = BuildKeys();
    readonly bool[] keyDown = new bool[256];
    static int[] BuildKeys()
    {
        var k = new List<int> { 0x08, 0x09, 0x0D, 0x10, 0x11, 0x12, 0x1B, 0x20, 0x2E };
        for (int v = 0x25; v <= 0x28; v++) k.Add(v);
        for (int v = 0x30; v <= 0x39; v++) k.Add(v);
        for (int v = 0x41; v <= 0x5A; v++) k.Add(v);
        for (int v = 0x60; v <= 0x69; v++) k.Add(v);
        for (int v = 0x70; v <= 0x79; v++) k.Add(v);
        return k.ToArray();
    }
    static readonly int[] Buttons = { 1, 2, 4 };   // VK_LBUTTON, VK_RBUTTON, VK_MBUTTON

    public LabRecorder(int pid, string memPath, string outPath, string capture, int hz, int searchSeconds, int snapSeconds)
    {
        this.pid = pid; this.memPath = memPath; this.capture = capture; outDir = Path.GetDirectoryName(outPath);
        memMs = 1000 / Math.Max(1, hz); searchMs = searchSeconds * 1000; snapMs = snapSeconds * 1000;
        log = new StreamWriter(outPath, true, new UTF8Encoding(false));
        Emit("\"k\":\"start\",\"wall\":\"" + DateTime.Now.ToString("o") + "\",\"hz\":" + hz);
    }

    void Emit(string body) { log.WriteLine("{\"t\":" + clock.ElapsedMilliseconds + "," + body + "}"); }

    // ---- recognising records (layouts from docs/formats/saves.md) ----

    // An NPC record as in LEVnnn.DAT: 0xD4 at +18, 0xFF x6 at +40, a plausible type and angle.
    public static bool IsNpc(byte[] m, int a)
    {
        if (a < 0 || a + NpcSize > m.Length) return false;
        if (m[a + 18] != 0xD4 || m[a + 19] != 0) return false;
        for (int k = 40; k < 46; k++) if (m[a + k] != 0xFF) return false;
        int type = BitConverter.ToInt16(m, a + 4), ang = BitConverter.ToUInt16(m, a);
        return type >= 0 && type < 512 && ang < 360;
    }

    // A character record as in SAVE.DAT: 1 = named and plausible, 2 = empty slot (status 0x8000, then 0xFF), 0 = neither.
    public static int CharKind(byte[] m, int a)
    {
        if (a < 0 || a + CharSize > m.Length) return 0;
        int status = BitConverter.ToUInt16(m, a + 0x10);
        if (status == 0x8000 && m[a] == 0xFF && m[a + 0x14] == 0xFF && m[a + 0x1C] == 0xFF) return 2;
        int len = 0;
        while (len < 16 && m[a + len] != 0) { if (m[a + len] < 0x20 || m[a + len] > 0x7E) return 0; len++; }
        if (len < 2 || len == 16) return 0;
        for (int i = len; i < 16; i++) if (m[a + i] != 0) return 0;
        int hp = BitConverter.ToInt16(m, a + 0x1C), max = BitConverter.ToInt16(m, a + 0x1E);
        if (max <= 0 || max >= 1000 || hp > max || hp < -20) return 0;
        if (m[a + 0x14] > 8 || m[a + 0x1A] > 8 || m[a + 0x1B] != 10) return 0;   // race, alignment, base AC 10
        if (m[a + 0x15] > 5) return 0;                                             // first class
        for (int c = 0x16; c <= 0x17; c++) if (m[a + c] > 5 && m[a + c] != 0xFF) return 0;
        int lv = BitConverter.ToInt16(m, a + 0x20); if (lv < 1 || lv > 40) return 0;
        for (int s = 0x32; s < 0x3E; s++) if (m[a + s] < 3 || m[a + s] > 25) return 0;   // abilities, base and current
        return 1;
    }

    int NpcRun(byte[] m, int a) { int n = 0; while (IsNpc(m, a + n * NpcSize)) n++; return n; }
    int CharRun(byte[] m, int a) { int n = 0; while (CharKind(m, a + n * CharSize) != 0) n++; return n; }

    bool Tracked(int a)
    {
        foreach (var t in tables) if (a >= t.At && a < t.At + t.Count * t.Stride) return true;
        return false;
    }

    void Search(byte[] m)
    {
        for (int a = 0; a + NpcSize <= m.Length; a += 2)
        {
            if (!IsNpc(m, a) || IsNpc(m, a - NpcSize) || Tracked(a)) continue;
            int n = NpcRun(m, a);
            if (n >= 3) Add(m, "npc", a, NpcSize, n);
        }
        for (int a = 0; a + CharSize <= m.Length; a += 2)
        {
            if (CharKind(m, a) != 1 || Tracked(a)) continue;
            // walk back to the first record of the run (an empty slot can come first)
            int s = a; while (CharKind(m, s - CharSize) != 0) s -= CharSize;
            if (Tracked(s)) continue;
            Add(m, "chars", s, CharSize, CharRun(m, s));
        }
    }

    void Add(byte[] m, string kind, int at, int stride, int count)
    {
        var t = new Table { Id = nextId++, Kind = kind, At = at, Stride = stride, Count = count };
        t.Last = new byte[count * stride];
        Buffer.BlockCopy(m, at, t.Last, 0, t.Last.Length);
        tables.Add(t);
        Emit("\"k\":\"found\",\"tab\":" + t.Id + ",\"what\":\"" + kind + "\",\"at\":" + at + ",\"n\":" + count);
        for (int i = 0; i < count; i++) Emit("\"k\":\"rec\",\"tab\":" + t.Id + ",\"i\":" + i + ",\"hex\":\"" + Hex(m, at + i * stride, stride) + "\"");
    }

    static string Hex(byte[] m, int a, int n)
    {
        var sb = new StringBuilder(n * 2);
        for (int i = 0; i < n; i++) sb.Append(m[a + i].ToString("x2"));
        return sb.ToString();
    }

    // Compare each tracked table with its last copy; log changed byte ranges per record.
    void Diff(byte[] m)
    {
        for (int ti = tables.Count - 1; ti >= 0; ti--)
        {
            var t = tables[ti];
            int n = t.Kind == "npc" ? NpcRun(m, t.At) : CharRun(m, t.At);
            if (n == 0) { Emit("\"k\":\"lost\",\"tab\":" + t.Id); tables.RemoveAt(ti); continue; }
            if (n != t.Count)
            {
                Emit("\"k\":\"resize\",\"tab\":" + t.Id + ",\"n\":" + n);
                var grown = new byte[n * t.Stride];
                Buffer.BlockCopy(t.Last, 0, grown, 0, Math.Min(t.Last.Length, grown.Length));
                for (int i = t.Count; i < n; i++)
                {
                    Buffer.BlockCopy(m, t.At + i * t.Stride, grown, i * t.Stride, t.Stride);
                    Emit("\"k\":\"rec\",\"tab\":" + t.Id + ",\"i\":" + i + ",\"hex\":\"" + Hex(m, t.At + i * t.Stride, t.Stride) + "\"");
                }
                t.Last = grown; t.Count = n;
            }
            for (int i = 0; i < t.Count; i++)
            {
                int b = i * t.Stride;
                StringBuilder ch = null; int k = 0;
                while (k < t.Stride)
                {
                    if (m[t.At + b + k] == t.Last[b + k]) { k++; continue; }
                    int s = k, gap = 0;
                    while (k < t.Stride && gap <= 2) { if (m[t.At + b + k] != t.Last[b + k]) gap = 0; else gap++; k++; }
                    int e = k - gap;
                    if (ch == null) ch = new StringBuilder(); else ch.Append(',');
                    ch.Append('[').Append(s).Append(",\"").Append(Hex(m, t.At + b + s, e - s)).Append("\"]");
                }
                if (ch != null)
                {
                    Emit("\"k\":\"d\",\"tab\":" + t.Id + ",\"i\":" + i + ",\"ch\":[" + ch + "]");
                    Buffer.BlockCopy(m, t.At + b, t.Last, b, t.Stride);
                }
            }
        }
    }

    void Inputs()
    {
        IntPtr h = GetForegroundWindow(); uint fp; GetWindowThreadProcessId(h, out fp);
        if (fp != (uint)pid) return;
        foreach (int k in Keys)
        {
            bool d = (GetAsyncKeyState(k) & 0x8000) != 0;
            if (d != keyDown[k]) { keyDown[k] = d; Emit("\"k\":\"key\",\"vk\":" + k + ",\"down\":" + (d ? "true" : "false")); }
        }
        foreach (int b in Buttons)
        {
            bool d = (GetAsyncKeyState(b) & 0x8000) != 0;
            if (d != keyDown[b])
            {
                keyDown[b] = d; Pt p; GetCursorPos(out p); ScreenToClient(h, ref p);
                Emit("\"k\":\"mouse\",\"b\":" + b + ",\"down\":" + (d ? "true" : "false") + ",\"x\":" + p.X + ",\"y\":" + p.Y);
            }
        }
    }

    // The whole RAM, gzipped, written in place (about 0.1 s every 30 s). For finding state the tables
    // don't cover (the clock, spell effects) by comparing snapshots.
    void Snapshot(byte[] m, long now)
    {
        string path = Path.Combine(outDir, string.Format("ram_{0:0000000}.bin.gz", now));
        Emit("\"k\":\"snap\",\"file\":\"" + Path.GetFileName(path) + "\"");
        using (var f = File.Create(path)) using (var g = new GZipStream(f, CompressionLevel.Fastest)) g.Write(m, 0, m.Length);
    }

    void Captures()
    {
        if (string.IsNullOrEmpty(capture) || !Directory.Exists(capture)) return;
        foreach (var f in Directory.GetFiles(capture))
        {
            string name = Path.GetFileName(f);
            if (captureFiles.Add(name)) Emit("\"k\":\"capture\",\"file\":\"" + name + "\"");
        }
    }

    public void Run()
    {
        Process proc; try { proc = Process.GetProcessById(pid); } catch { return; }
        using (var fs = new FileStream(memPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            var mem = new byte[fs.Length];
            long nextMem = 0, nextSearch = 0, nextSnap = 0;
            while (!proc.HasExited)
            {
                long now = clock.ElapsedMilliseconds;
                Inputs();
                if (now >= nextMem)
                {
                    nextMem = now + memMs;
                    fs.Position = 0; int got = 0;
                    while (got < mem.Length) { int r = fs.Read(mem, got, mem.Length - got); if (r <= 0) break; got += r; }
                    Diff(mem);
                    if (now >= nextSearch) { nextSearch = now + searchMs; Search(mem); Captures(); }
                    if (snapMs > 0 && now >= nextSnap) { nextSnap = now + snapMs; Snapshot(mem, now); }
                    log.Flush();
                }
                Thread.Sleep(10);
            }
            try { fs.Position = 0; int got = 0; while (got < mem.Length) { int r = fs.Read(mem, got, mem.Length - got); if (r <= 0) break; got += r; } if (snapMs > 0) Snapshot(mem, clock.ElapsedMilliseconds); } catch (IOException) { }
        }
        Emit("\"k\":\"end\"");
        log.Close();
    }
}
