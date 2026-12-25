using System;
using System.Collections.Generic;
using System.Text;

namespace Capsule
{
    // Reads the QR codes in a capture, with nothing but this file: finds the three corner squares, samples the grid,
    // corrects errors (Reed-Solomon) and decodes the text. Made for codes shown on a screen, which are sharp and square:
    // it handles any size, the four right-angle turns and a code drawn light on dark, but not a photo's tilt or warp.
    public static class QrReader
    {
        public sealed class Code
        {
            public string Text = "";
            public int Left, Top, Right, Bottom;   // where it is in the capture, in pixels
        }

        // Every code found in the frame, each once.
        public static List<Code> Read(CaptureFrame frame)
        {
            var found = new List<Code>();
            if (frame == null || frame.Pixels == null) return found;
            int w = frame.Width, h = frame.Height;
            byte[] gray = Gray(frame);
            foreach (bool inverted in new[] { false, true })
            {
                bool[] dark = Binarize(gray, w, h, inverted);
                foreach (Code c in ReadAll(dark, w, h))
                    if (!found.Exists(f => f.Text == c.Text && Math.Abs(f.Left - c.Left) < 8 && Math.Abs(f.Top - c.Top) < 8)) found.Add(c);
                if (found.Count > 0) break;   // a light-on-dark code is only looked for when nothing else is there
            }
            return found;
        }

        static byte[] Gray(CaptureFrame f)
        {
            var g = new byte[f.Width * f.Height];
            byte[] p = f.Pixels;
            for (int i = 0, j = 0; i < g.Length; i++, j += 4) g[i] = (byte)((p[j + 2] * 299 + p[j + 1] * 587 + p[j] * 114) / 1000);
            return g;
        }

        // Dark where a pixel is clearly darker than its neighbourhood (an integral-image mean), so a code on any
        // background reads; a flat area is light.
        static bool[] Binarize(byte[] gray, int w, int h, bool inverted)
        {
            var sum = new long[(w + 1) * (h + 1)];
            for (int y = 0; y < h; y++)
            {
                long row = 0;
                for (int x = 0; x < w; x++)
                {
                    int v = gray[y * w + x];
                    row += inverted ? 255 - v : v;
                    sum[(y + 1) * (w + 1) + x + 1] = sum[y * (w + 1) + x + 1] + row;
                }
            }
            int r = Math.Max(8, Math.Min(Math.Min(w, h) / 8, 75));
            var dark = new bool[w * h];
            for (int y = 0; y < h; y++)
            {
                int y0 = Math.Max(0, y - r), y1 = Math.Min(h, y + r + 1);
                for (int x = 0; x < w; x++)
                {
                    int x0 = Math.Max(0, x - r), x1 = Math.Min(w, x + r + 1);
                    long s = sum[y1 * (w + 1) + x1] - sum[y0 * (w + 1) + x1] - sum[y1 * (w + 1) + x0] + sum[y0 * (w + 1) + x0];
                    int n = (x1 - x0) * (y1 - y0);
                    int v = inverted ? 255 - gray[y * w + x] : gray[y * w + x];
                    double mean = (double)s / n;
                    dark[y * w + x] = v < mean - 12 || (v < 90 && mean < 140);
                }
            }
            return dark;
        }

        // ---- Finding the corner squares (finder patterns): runs of dark, light, dark, light, dark in 1:1:3:1:1 ----

        sealed class Finder { public double X, Y, Module; public int Seen; }

        // How long matching the corner squares may take, and then trying the matches: a screen full of things that look like
        // them gives every three of them to try, which could take minutes. What was found by then is kept.
        internal static int BudgetMs = 3000;

        static List<Code> ReadAll(bool[] dark, int w, int h)
        {
            var finders = FindFinders(dark, w, h);
            var codes = new List<Code>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var used = new HashSet<Finder>();
            // Every three squares that make a right-angled corner, the closest together first: on a sheet of codes those are
            // one code's own, and the wider ones mix squares of several.
            var triples = new List<KeyValuePair<double, Finder[]>>();
            for (int a = 0; a < finders.Count; a++)
                for (int b = a + 1; b < finders.Count && clock.ElapsedMilliseconds < BudgetMs; b++)
                    for (int c = b + 1; c < finders.Count; c++)
                    {
                        Finder[] t = Corner(finders[a], finders[b], finders[c]);
                        if (t != null) triples.Add(new KeyValuePair<double, Finder[]>(Dist(t[0], t[1]) + Dist(t[0], t[2]), t));
                    }
            triples.Sort((p, q) => p.Key.CompareTo(q.Key));
            clock.Restart();
            foreach (var pair in triples)
            {
                if (clock.ElapsedMilliseconds >= BudgetMs) break;
                Finder[] t = pair.Value;
                if (used.Contains(t[0]) || used.Contains(t[1]) || used.Contains(t[2])) continue;
                Code code = Decode(dark, w, h, t[0], t[1], t[2]);
                if (code == null) continue;
                codes.Add(code);
                foreach (Finder f in t) used.Add(f);
            }
            return codes;
        }

        static List<Finder> FindFinders(bool[] dark, int w, int h)
        {
            var list = new List<Finder>();
            var lengths = new List<int>();
            var ends = new List<int>();
            var run = new int[5];
            for (int y = 0; y < h; y++)
            {
                // The row as alternating runs, the first one light (it may be empty).
                lengths.Clear(); ends.Clear();
                bool color = false;
                int length = 0;
                for (int x = 0; x < w; x++)
                {
                    bool d = dark[y * w + x];
                    if (d != color) { lengths.Add(length); ends.Add(x); color = d; length = 0; }
                    length++;
                }
                lengths.Add(length); ends.Add(w);
                // Dark runs sit at odd indexes; try every dark, light, dark, light, dark from each one.
                for (int k = 1; k + 4 < lengths.Count; k += 2)
                {
                    for (int r = 0; r < 5; r++) run[r] = lengths[k + r];
                    if (!Ratio(run)) continue;
                    double cx = ends[k + 4] - run[4] - run[3] - run[2] / 2.0;
                    Check(dark, w, h, cx, y, run, list);
                }
            }
            list.RemoveAll(f => f.Seen < (f.Module >= 2 ? 2 : 1));
            return list;
        }

        static bool Ratio(int[] run)
        {
            int total = 0;
            foreach (int r in run) { if (r == 0) return false; total += r; }
            if (total < 7) return false;
            double m = total / 7.0, slack = m / 1.6;
            return Math.Abs(m - run[0]) < slack && Math.Abs(m - run[1]) < slack && Math.Abs(3 * m - run[2]) < 3 * slack &&
                Math.Abs(m - run[3]) < slack && Math.Abs(m - run[4]) < slack;
        }

        // A horizontal hit checked down its column; then the vertical centre checked along its row again.
        static void Check(bool[] dark, int w, int h, double cx, int y, int[] run, List<Finder> list)
        {
            int total = 0;
            foreach (int r in run) total += r;
            double cy = Cross(dark, w, h, (int)cx, y, false, total);
            if (double.IsNaN(cy)) return;
            double cx2 = Cross(dark, w, h, (int)cx, (int)cy, true, total);
            if (double.IsNaN(cx2)) return;
            double module = total / 7.0;
            foreach (Finder f in list)
                if (Math.Abs(f.X - cx2) <= f.Module * 1.5 && Math.Abs(f.Y - cy) <= f.Module * 1.5 && Math.Abs(f.Module - module) <= Math.Max(1, f.Module * 0.4))
                {
                    f.X = (f.X * f.Seen + cx2) / (f.Seen + 1);
                    f.Y = (f.Y * f.Seen + cy) / (f.Seen + 1);
                    f.Module = (f.Module * f.Seen + module) / (f.Seen + 1);
                    f.Seen++;
                    return;
                }
            list.Add(new Finder { X = cx2, Y = cy, Module = module, Seen = 1 });
        }

        // Along a column (horizontal false) or a row through (x, y): the centre of a 1:1:3:1:1 pattern there, or NaN.
        static double Cross(bool[] dark, int w, int h, int x, int y, bool horizontal, int expected)
        {
            Func<int, bool> at = i => horizontal ? (i >= 0 && i < w && dark[y * w + i]) : (i >= 0 && i < h && dark[i * w + x]);
            int c = horizontal ? x : y, limit = horizontal ? w : h;
            if (!at(c)) return double.NaN;
            var run = new int[5];
            int i0 = c;
            while (i0 >= 0 && at(i0)) { run[2]++; i0--; }
            while (i0 >= 0 && !at(i0)) { run[1]++; i0--; }
            while (i0 >= 0 && at(i0)) { run[0]++; i0--; }
            int i1 = c + 1;
            while (i1 < limit && at(i1)) { run[2]++; i1++; }
            while (i1 < limit && !at(i1)) { run[3]++; i1++; }
            while (i1 < limit && at(i1)) { run[4]++; i1++; }
            int total = 0;
            foreach (int r in run) total += r;
            if (Math.Abs(total - expected) * 3 > expected * 2 || !Ratio(run)) return double.NaN;
            return i1 - run[4] - run[3] - run[2] / 2.0;
        }

        // The three as top-left, top-right and bottom-left (clockwise in screen coordinates), or null if they aren't a
        // right-angled, equal-sided corner of one code.
        static Finder[] Corner(Finder a, Finder b, Finder c)
        {
            double m = (a.Module + b.Module + c.Module) / 3;
            foreach (Finder f in new[] { a, b, c }) if (Math.Abs(f.Module - m) > m * 0.35) return null;
            double ab = Dist(a, b), bc = Dist(b, c), ca = Dist(c, a);
            Finder tl, p, q;
            if (bc >= ab && bc >= ca) { tl = a; p = b; q = c; }
            else if (ca >= ab && ca >= bc) { tl = b; p = c; q = a; }
            else { tl = c; p = a; q = b; }
            double d1 = Dist(tl, p), d2 = Dist(tl, q), hyp = Dist(p, q);
            if (Math.Abs(d1 - d2) > Math.Max(d1, d2) * 0.12) return null;
            if (Math.Abs(hyp - Math.Sqrt(2) * (d1 + d2) / 2) > hyp * 0.1) return null;
            if ((d1 + d2) / 2 / m < 12) return null;   // a version 1 code's squares sit 14 modules apart
            double cross = (p.X - tl.X) * (q.Y - tl.Y) - (p.Y - tl.Y) * (q.X - tl.X);
            return cross > 0 ? new[] { tl, p, q } : new[] { tl, q, p };
        }

        static double Dist(Finder a, Finder b) { return Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y)); }

        // ---- Reading one code ----

        static Code Decode(bool[] dark, int w, int h, Finder tl, Finder tr, Finder bl)
        {
            double module = (tl.Module + tr.Module + bl.Module) / 3;
            double span = (Dist(tl, tr) + Dist(tl, bl)) / 2 / module + 7;
            int guess = (int)Math.Round((span - 17) / 4);
            foreach (int delta in new[] { 0, -1, 1, -2, 2 })
            {
                int version = guess + delta;
                if (version < 1 || version > 40) continue;
                int dim = 17 + 4 * version;
                // The grid, mapped from the squares' centres (module 3.5 from the edges) to pixels.
                double ux = (tr.X - tl.X) / (dim - 7), uy = (tr.Y - tl.Y) / (dim - 7);
                double vx = (bl.X - tl.X) / (dim - 7), vy = (bl.Y - tl.Y) / (dim - 7);
                var bits = new bool[dim, dim];
                bool inside = true;
                for (int y = 0; y < dim && inside; y++)
                    for (int x = 0; x < dim; x++)
                    {
                        double px = tl.X + (x - 3) * ux + (y - 3) * vx, py = tl.Y + (x - 3) * uy + (y - 3) * vy;
                        int ix = (int)Math.Floor(px), iy = (int)Math.Floor(py);
                        if (ix < 0 || iy < 0 || ix >= w || iy >= h) { inside = false; break; }
                        bits[x, y] = dark[iy * w + ix];
                    }
                if (!inside) continue;
                string text = ReadGrid(bits, dim, version);
                if (text == null) continue;
                var code = new Code { Text = text };
                double[] xs = { tl.X - 3.5 * (ux + vx), tr.X + 3.5 * (ux - vx), bl.X + 3.5 * (vx - ux), tr.X + bl.X - tl.X + 3.5 * (ux + vx) };
                double[] ys = { tl.Y - 3.5 * (uy + vy), tr.Y + 3.5 * (uy - vy), bl.Y + 3.5 * (vy - uy), tr.Y + bl.Y - tl.Y + 3.5 * (uy + vy) };
                code.Left = (int)Math.Floor(Min(xs)); code.Right = (int)Math.Ceiling(Max(xs));
                code.Top = (int)Math.Floor(Min(ys)); code.Bottom = (int)Math.Ceiling(Max(ys));
                return code;
            }
            return null;
        }

        static double Min(double[] a) { double m = a[0]; foreach (double v in a) m = Math.Min(m, v); return m; }
        static double Max(double[] a) { double m = a[0]; foreach (double v in a) m = Math.Max(m, v); return m; }

        // The grid's text, or null when it doesn't read (wrong version guess, too many errors).
        internal static string ReadGrid(bool[,] bits, int dim, int version)
        {
            int format = Format(bits, dim);
            if (format < 0) return null;
            int level = new[] { 1, 0, 3, 2 }[format >> 3];   // the format's level bits (M=00, L=01, H=10, Q=11) as L, M, Q, H
            int mask = format & 7;
            bool[,] function = FunctionArea(dim, version);
            var codewords = new List<byte>();
            int current = 0, count = 0;
            bool up = true;
            for (int j = dim - 1; j > 0; j -= 2)
            {
                if (j == 6) j--;
                for (int k = 0; k < dim; k++)
                {
                    int y = up ? dim - 1 - k : k;
                    for (int c = 0; c < 2; c++)
                    {
                        int x = j - c;
                        if (function[x, y]) continue;
                        bool bit = bits[x, y] ^ Masked(mask, y, x);
                        current = (current << 1) | (bit ? 1 : 0);
                        if (++count == 8) { codewords.Add((byte)current); current = 0; count = 0; }
                    }
                }
                up = !up;
            }
            byte[] data = Correct(codewords, version, level);
            return data == null ? null : Text(data, version);
        }

        static bool Masked(int mask, int i, int j)   // i: row, j: column
        {
            switch (mask)
            {
                case 0: return (i + j) % 2 == 0;
                case 1: return i % 2 == 0;
                case 2: return j % 3 == 0;
                case 3: return (i + j) % 3 == 0;
                case 4: return (i / 2 + j / 3) % 2 == 0;
                case 5: return (i * j) % 2 + (i * j) % 3 == 0;
                case 6: return ((i * j) % 2 + (i * j) % 3) % 2 == 0;
                default: return ((i + j) % 2 + (i * j) % 3) % 2 == 0;
            }
        }

        // The 5 format bits (level and mask), from either copy, allowing 3 wrong bits; -1 when neither reads.
        static int Format(bool[,] b, int dim)
        {
            int one = 0, two = 0;
            Func<int, int, int> bit = (x, y) => b[x, y] ? 1 : 0;
            for (int i = 0; i <= 5; i++) one = (one << 1) | bit(i, 8);
            one = (one << 1) | bit(7, 8); one = (one << 1) | bit(8, 8); one = (one << 1) | bit(8, 7);
            for (int j = 5; j >= 0; j--) one = (one << 1) | bit(8, j);
            for (int j = dim - 1; j >= dim - 7; j--) two = (two << 1) | bit(8, j);
            for (int i = dim - 8; i < dim; i++) two = (two << 1) | bit(i, 8);
            int best = -1, bestDistance = 4;
            for (int d = 0; d < 32; d++)
            {
                int code = FormatCode(d);
                foreach (int seen in new[] { one, two })
                {
                    int distance = Bits(seen ^ code);
                    if (distance < bestDistance) { bestDistance = distance; best = d; }
                }
            }
            return best;
        }

        internal static int FormatCode(int data)
        {
            int rem = data << 10;
            for (int i = 14; i >= 10; i--) if ((rem >> i & 1) != 0) rem ^= 0x537 << (i - 10);
            return ((data << 10) | rem) ^ 0x5412;
        }

        static int Bits(int v) { int n = 0; while (v != 0) { n += v & 1; v >>= 1; } return n; }

        // Where the finders, separators, format and version information, timing lines and alignment squares are: no data.
        static bool[,] FunctionArea(int dim, int version)
        {
            var f = new bool[dim, dim];
            Action<int, int, int, int> fill = (x0, y0, ww, hh) => { for (int x = x0; x < x0 + ww; x++) for (int y = y0; y < y0 + hh; y++) if (x >= 0 && y >= 0 && x < dim && y < dim) f[x, y] = true; };
            fill(0, 0, 9, 9);
            fill(dim - 8, 0, 8, 9);
            fill(0, dim - 8, 9, 8);
            fill(6, 9, 1, dim - 17);
            fill(9, 6, dim - 17, 1);
            int[] centres = Alignment[version - 1];
            foreach (int cx in centres)
                foreach (int cy in centres)
                {
                    if ((cx == 6 && cy == 6) || (cx == 6 && cy == centres[centres.Length - 1]) || (cy == 6 && cx == centres[centres.Length - 1])) continue;
                    fill(cx - 2, cy - 2, 5, 5);
                }
            if (version >= 7)
            {
                fill(dim - 11, 0, 3, 6);
                fill(0, dim - 11, 6, 3);
            }
            return f;
        }

        // ---- Error correction (Reed-Solomon over GF(256), x^8 + x^4 + x^3 + x^2 + 1) ----

        static readonly int[] Exp = new int[512], Log = new int[256];

        static QrReader()
        {
            int v = 1;
            for (int i = 0; i < 255; i++) { Exp[i] = v; Log[v] = i; v <<= 1; if (v >= 256) v ^= 0x11D; }
            for (int i = 255; i < 512; i++) Exp[i] = Exp[i - 255];
        }

        static int Mul(int a, int b) { return a == 0 || b == 0 ? 0 : Exp[Log[a] + Log[b]]; }

        // The data codewords, de-interleaved from the blocks and corrected; null when a block has too many errors.
        static byte[] Correct(List<byte> raw, int version, int level)
        {
            int[] spec = Blocks[(version - 1) * 4 + level];
            var blocks = new List<int[]>();   // per block: total codewords, data codewords
            for (int g = 0; g + 2 < spec.Length; g += 3)
                for (int n = 0; n < spec[g]; n++) blocks.Add(new[] { spec[g + 1], spec[g + 2] });
            int total = 0;
            foreach (int[] b in blocks) total += b[0];
            if (raw.Count < total) return null;
            var parts = new List<byte>[blocks.Count];
            for (int i = 0; i < parts.Length; i++) parts[i] = new List<byte>();
            int at = 0, maxData = 0, ec = blocks[0][0] - blocks[0][1];
            foreach (int[] b in blocks) maxData = Math.Max(maxData, b[1]);
            for (int k = 0; k < maxData; k++)
                for (int i = 0; i < blocks.Count; i++) if (k < blocks[i][1]) parts[i].Add(raw[at++]);
            for (int k = 0; k < ec; k++)
                for (int i = 0; i < blocks.Count; i++) parts[i].Add(raw[at++]);
            var data = new List<byte>();
            for (int i = 0; i < blocks.Count; i++)
            {
                int[] block = new int[parts[i].Count];
                for (int k = 0; k < block.Length; k++) block[k] = parts[i][k];
                if (!Fix(block, ec)) return null;
                for (int k = 0; k < blocks[i][1]; k++) data.Add((byte)block[k]);
            }
            return data.ToArray();
        }

        // Corrects a block in place (Berlekamp-Massey, Chien, Forney). False when the errors are more than it can fix.
        internal static bool Fix(int[] block, int ecCount)
        {
            int n = block.Length;
            var syn = new int[ecCount];
            bool clean = true;
            for (int i = 0; i < ecCount; i++)
            {
                int s = 0;
                for (int k = 0; k < n; k++) s = Mul(s, Exp[i]) ^ block[k];
                syn[i] = s;
                if (s != 0) clean = false;
            }
            if (clean) return true;
            // Berlekamp-Massey: the error locator.
            var locator = new int[ecCount + 1]; locator[0] = 1;
            var prev = new int[ecCount + 1]; prev[0] = 1;
            int length = 0, shift = 1, b = 1;
            for (int r = 0; r < ecCount; r++)
            {
                int delta = syn[r];
                for (int i = 1; i <= length; i++) delta ^= Mul(locator[i], syn[r - i]);
                if (delta == 0) { shift++; continue; }
                var copy = (int[])locator.Clone();
                int coef = Mul(delta, Exp[255 - Log[b]]);
                for (int i = 0; i + shift <= ecCount; i++) locator[i + shift] ^= Mul(coef, prev[i]);
                if (2 * length <= r) { length = r + 1 - length; prev = copy; b = delta; shift = 1; }
                else shift++;
            }
            if (2 * length > ecCount) return false;
            // Chien search: positions where the locator is zero.
            var positions = new List<int>();
            for (int p = 0; p < n; p++)
            {
                int xInv = Exp[(255 - (n - 1 - p)) % 255];   // X^-1 for the coefficient of x^(n-1-p)
                int v = 0;
                for (int i = length; i >= 0; i--) v = Mul(v, xInv) ^ locator[i];
                if (v == 0) positions.Add(p);
            }
            if (positions.Count != length) return false;
            // Forney: the error values. Omega = S(x) * Lambda(x) mod x^ec.
            var omega = new int[ecCount];
            for (int i = 0; i < ecCount; i++)
                for (int j = 0; j <= length && j <= i; j++) omega[i] ^= Mul(syn[i - j], locator[j]);
            foreach (int p in positions)
            {
                int power = n - 1 - p;
                int x = Exp[power], xInv = Exp[(255 - power) % 255];
                int num = 0, den = 0, xi = 1;
                for (int i = 0; i < ecCount; i++) { num ^= Mul(omega[i], xi); xi = Mul(xi, xInv); }
                xi = 1;
                for (int i = 1; i <= length; i += 2) { den ^= Mul(locator[i], xi); xi = Mul(xi, Mul(xInv, xInv)); }
                if (den == 0) return false;
                int magnitude = Mul(Mul(num, Exp[255 - Log[den]]), x);
                block[p] ^= magnitude;
            }
            for (int i = 0; i < ecCount; i++)
            {
                int s = 0;
                for (int k = 0; k < n; k++) s = Mul(s, Exp[i]) ^ block[k];
                if (s != 0) return false;
            }
            return true;
        }

        // ---- The data: numeric, alphanumeric, bytes (UTF-8, or Latin-1), kanji, with ECI ----

        const string Alnum = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:";

        static string Text(byte[] data, int version)
        {
            var bits = new BitReader(data);
            var text = new StringBuilder();
            Encoding encoding = null;   // from an ECI; otherwise UTF-8 when the bytes are valid UTF-8, else Latin-1
            int size = version <= 9 ? 0 : version <= 26 ? 1 : 2;
            while (bits.Left >= 4)
            {
                int mode = bits.Read(4);
                if (mode == 0) break;
                if (mode == 1)
                {
                    int n = bits.Read(new[] { 10, 12, 14 }[size]);
                    for (; n >= 3; n -= 3) { int v = bits.Read(10); if (v > 999) return null; text.Append(v.ToString("D3")); }
                    if (n == 2) { int v = bits.Read(7); if (v > 99) return null; text.Append(v.ToString("D2")); }
                    else if (n == 1) { int v = bits.Read(4); if (v > 9) return null; text.Append(v); }
                }
                else if (mode == 2)
                {
                    int n = bits.Read(new[] { 9, 11, 13 }[size]);
                    for (; n >= 2; n -= 2) { int v = bits.Read(11); if (v >= 45 * 45) return null; text.Append(Alnum[v / 45]).Append(Alnum[v % 45]); }
                    if (n == 1) { int v = bits.Read(6); if (v >= 45) return null; text.Append(Alnum[v]); }
                }
                else if (mode == 4)
                {
                    int n = bits.Read(new[] { 8, 16, 16 }[size]);
                    if (bits.Left < n * 8) return null;
                    var bytes = new byte[n];
                    for (int i = 0; i < n; i++) bytes[i] = (byte)bits.Read(8);
                    text.Append(Bytes(bytes, encoding));
                }
                else if (mode == 8)
                {
                    int n = bits.Read(new[] { 8, 10, 12 }[size]);
                    var bytes = new byte[n * 2];
                    for (int i = 0; i < n; i++)
                    {
                        int v = bits.Read(13);
                        int c = (v / 0xC0) << 8 | (v % 0xC0);
                        c += c < 0x1F00 ? 0x8140 : 0xC140;
                        bytes[2 * i] = (byte)(c >> 8); bytes[2 * i + 1] = (byte)c;
                    }
                    text.Append(Encoding.GetEncoding(932).GetString(bytes));
                }
                else if (mode == 7)
                {
                    int eci = bits.Read(8);
                    if ((eci & 0x80) != 0) eci = (eci & 0x3F) << 8 | bits.Read(8);
                    encoding = eci == 26 ? new UTF8Encoding(false) : eci == 3 || eci == 1 ? Encoding.GetEncoding(28591) : eci == 20 ? Encoding.GetEncoding(932) : null;
                }
                else if (mode == 3) bits.Read(16);   // structured append: this code is one part of several
                else if (mode == 5) { }              // FNC1, first position
                else if (mode == 9) bits.Read(8);    // FNC1, second position
                else return null;
            }
            return text.ToString();
        }

        static string Bytes(byte[] bytes, Encoding encoding)
        {
            if (encoding != null) return encoding.GetString(bytes);
            try { return new UTF8Encoding(false, true).GetString(bytes); }
            catch (DecoderFallbackException) { return Encoding.GetEncoding(28591).GetString(bytes); }
        }

        sealed class BitReader
        {
            readonly byte[] data;
            int at;
            public BitReader(byte[] d) { data = d; }
            public int Left { get { return data.Length * 8 - at; } }
            public int Read(int n)
            {
                int v = 0;
                for (int i = 0; i < n; i++)
                {
                    int bit = at < data.Length * 8 ? (data[at >> 3] >> (7 - (at & 7))) & 1 : 0;
                    v = (v << 1) | bit;
                    at++;
                }
                return v;
            }
        }

        // Per version (1-40) and level (L, M, Q, H): groups of (block count, codewords per block, data codewords per block).
        static readonly int[][] Blocks =
        {
            new[] { 1, 26, 19 }, new[] { 1, 26, 16 }, new[] { 1, 26, 13 }, new[] { 1, 26, 9 },
            new[] { 1, 44, 34 }, new[] { 1, 44, 28 }, new[] { 1, 44, 22 }, new[] { 1, 44, 16 },
            new[] { 1, 70, 55 }, new[] { 1, 70, 44 }, new[] { 2, 35, 17 }, new[] { 2, 35, 13 },
            new[] { 1, 100, 80 }, new[] { 2, 50, 32 }, new[] { 2, 50, 24 }, new[] { 4, 25, 9 },
            new[] { 1, 134, 108 }, new[] { 2, 67, 43 }, new[] { 2, 33, 15, 2, 34, 16 }, new[] { 2, 33, 11, 2, 34, 12 },
            new[] { 2, 86, 68 }, new[] { 4, 43, 27 }, new[] { 4, 43, 19 }, new[] { 4, 43, 15 },
            new[] { 2, 98, 78 }, new[] { 4, 49, 31 }, new[] { 2, 32, 14, 4, 33, 15 }, new[] { 4, 39, 13, 1, 40, 14 },
            new[] { 2, 121, 97 }, new[] { 2, 60, 38, 2, 61, 39 }, new[] { 4, 40, 18, 2, 41, 19 }, new[] { 4, 40, 14, 2, 41, 15 },
            new[] { 2, 146, 116 }, new[] { 3, 58, 36, 2, 59, 37 }, new[] { 4, 36, 16, 4, 37, 17 }, new[] { 4, 36, 12, 4, 37, 13 },
            new[] { 2, 86, 68, 2, 87, 69 }, new[] { 4, 69, 43, 1, 70, 44 }, new[] { 6, 43, 19, 2, 44, 20 }, new[] { 6, 43, 15, 2, 44, 16 },
            new[] { 4, 101, 81 }, new[] { 1, 80, 50, 4, 81, 51 }, new[] { 4, 50, 22, 4, 51, 23 }, new[] { 3, 36, 12, 8, 37, 13 },
            new[] { 2, 116, 92, 2, 117, 93 }, new[] { 6, 58, 36, 2, 59, 37 }, new[] { 4, 46, 20, 6, 47, 21 }, new[] { 7, 42, 14, 4, 43, 15 },
            new[] { 4, 133, 107 }, new[] { 8, 59, 37, 1, 60, 38 }, new[] { 8, 44, 20, 4, 45, 21 }, new[] { 12, 33, 11, 4, 34, 12 },
            new[] { 3, 145, 115, 1, 146, 116 }, new[] { 4, 64, 40, 5, 65, 41 }, new[] { 11, 36, 16, 5, 37, 17 }, new[] { 11, 36, 12, 5, 37, 13 },
            new[] { 5, 109, 87, 1, 110, 88 }, new[] { 5, 65, 41, 5, 66, 42 }, new[] { 5, 54, 24, 7, 55, 25 }, new[] { 11, 36, 12, 7, 37, 13 },
            new[] { 5, 122, 98, 1, 123, 99 }, new[] { 7, 73, 45, 3, 74, 46 }, new[] { 15, 43, 19, 2, 44, 20 }, new[] { 3, 45, 15, 13, 46, 16 },
            new[] { 1, 135, 107, 5, 136, 108 }, new[] { 10, 74, 46, 1, 75, 47 }, new[] { 1, 50, 22, 15, 51, 23 }, new[] { 2, 42, 14, 17, 43, 15 },
            new[] { 5, 150, 120, 1, 151, 121 }, new[] { 9, 69, 43, 4, 70, 44 }, new[] { 17, 50, 22, 1, 51, 23 }, new[] { 2, 42, 14, 19, 43, 15 },
            new[] { 3, 141, 113, 4, 142, 114 }, new[] { 3, 70, 44, 11, 71, 45 }, new[] { 17, 47, 21, 4, 48, 22 }, new[] { 9, 39, 13, 16, 40, 14 },
            new[] { 3, 135, 107, 5, 136, 108 }, new[] { 3, 67, 41, 13, 68, 42 }, new[] { 15, 54, 24, 5, 55, 25 }, new[] { 15, 43, 15, 10, 44, 16 },
            new[] { 4, 144, 116, 4, 145, 117 }, new[] { 17, 68, 42 }, new[] { 17, 50, 22, 6, 51, 23 }, new[] { 19, 46, 16, 6, 47, 17 },
            new[] { 2, 139, 111, 7, 140, 112 }, new[] { 17, 74, 46 }, new[] { 7, 54, 24, 16, 55, 25 }, new[] { 34, 37, 13 },
            new[] { 4, 151, 121, 5, 152, 122 }, new[] { 4, 75, 47, 14, 76, 48 }, new[] { 11, 54, 24, 14, 55, 25 }, new[] { 16, 45, 15, 14, 46, 16 },
            new[] { 6, 147, 117, 4, 148, 118 }, new[] { 6, 73, 45, 14, 74, 46 }, new[] { 11, 54, 24, 16, 55, 25 }, new[] { 30, 46, 16, 2, 47, 17 },
            new[] { 8, 132, 106, 4, 133, 107 }, new[] { 8, 75, 47, 13, 76, 48 }, new[] { 7, 54, 24, 22, 55, 25 }, new[] { 22, 45, 15, 13, 46, 16 },
            new[] { 10, 142, 114, 2, 143, 115 }, new[] { 19, 74, 46, 4, 75, 47 }, new[] { 28, 50, 22, 6, 51, 23 }, new[] { 33, 46, 16, 4, 47, 17 },
            new[] { 8, 152, 122, 4, 153, 123 }, new[] { 22, 73, 45, 3, 74, 46 }, new[] { 8, 53, 23, 26, 54, 24 }, new[] { 12, 45, 15, 28, 46, 16 },
            new[] { 3, 147, 117, 10, 148, 118 }, new[] { 3, 73, 45, 23, 74, 46 }, new[] { 4, 54, 24, 31, 55, 25 }, new[] { 11, 45, 15, 31, 46, 16 },
            new[] { 7, 146, 116, 7, 147, 117 }, new[] { 21, 73, 45, 7, 74, 46 }, new[] { 1, 53, 23, 37, 54, 24 }, new[] { 19, 45, 15, 26, 46, 16 },
            new[] { 5, 145, 115, 10, 146, 116 }, new[] { 19, 75, 47, 10, 76, 48 }, new[] { 15, 54, 24, 25, 55, 25 }, new[] { 23, 45, 15, 25, 46, 16 },
            new[] { 13, 145, 115, 3, 146, 116 }, new[] { 2, 74, 46, 29, 75, 47 }, new[] { 42, 54, 24, 1, 55, 25 }, new[] { 23, 45, 15, 28, 46, 16 },
            new[] { 17, 145, 115 }, new[] { 10, 74, 46, 23, 75, 47 }, new[] { 10, 54, 24, 35, 55, 25 }, new[] { 19, 45, 15, 35, 46, 16 },
            new[] { 17, 145, 115, 1, 146, 116 }, new[] { 14, 74, 46, 21, 75, 47 }, new[] { 29, 54, 24, 19, 55, 25 }, new[] { 11, 45, 15, 46, 46, 16 },
            new[] { 13, 145, 115, 6, 146, 116 }, new[] { 14, 74, 46, 23, 75, 47 }, new[] { 44, 54, 24, 7, 55, 25 }, new[] { 59, 46, 16, 1, 47, 17 },
            new[] { 12, 151, 121, 7, 152, 122 }, new[] { 12, 75, 47, 26, 76, 48 }, new[] { 39, 54, 24, 14, 55, 25 }, new[] { 22, 45, 15, 41, 46, 16 },
            new[] { 6, 151, 121, 14, 152, 122 }, new[] { 6, 75, 47, 34, 76, 48 }, new[] { 46, 54, 24, 10, 55, 25 }, new[] { 2, 45, 15, 64, 46, 16 },
            new[] { 17, 152, 122, 4, 153, 123 }, new[] { 29, 74, 46, 14, 75, 47 }, new[] { 49, 54, 24, 10, 55, 25 }, new[] { 24, 45, 15, 46, 46, 16 },
            new[] { 4, 152, 122, 18, 153, 123 }, new[] { 13, 74, 46, 32, 75, 47 }, new[] { 48, 54, 24, 14, 55, 25 }, new[] { 42, 45, 15, 32, 46, 16 },
            new[] { 20, 147, 117, 4, 148, 118 }, new[] { 40, 75, 47, 7, 76, 48 }, new[] { 43, 54, 24, 22, 55, 25 }, new[] { 10, 45, 15, 67, 46, 16 },
            new[] { 19, 148, 118, 6, 149, 119 }, new[] { 18, 75, 47, 31, 76, 48 }, new[] { 34, 54, 24, 34, 55, 25 }, new[] { 20, 45, 15, 61, 46, 16 },
        };
        // Per version: the centre rows and columns of its alignment patterns.
        static readonly int[][] Alignment =
        {
            new int[] {  },
            new int[] { 6, 18 },
            new int[] { 6, 22 },
            new int[] { 6, 26 },
            new int[] { 6, 30 },
            new int[] { 6, 34 },
            new int[] { 6, 22, 38 },
            new int[] { 6, 24, 42 },
            new int[] { 6, 26, 46 },
            new int[] { 6, 28, 50 },
            new int[] { 6, 30, 54 },
            new int[] { 6, 32, 58 },
            new int[] { 6, 34, 62 },
            new int[] { 6, 26, 46, 66 },
            new int[] { 6, 26, 48, 70 },
            new int[] { 6, 26, 50, 74 },
            new int[] { 6, 30, 54, 78 },
            new int[] { 6, 30, 56, 82 },
            new int[] { 6, 30, 58, 86 },
            new int[] { 6, 34, 62, 90 },
            new int[] { 6, 28, 50, 72, 94 },
            new int[] { 6, 26, 50, 74, 98 },
            new int[] { 6, 30, 54, 78, 102 },
            new int[] { 6, 28, 54, 80, 106 },
            new int[] { 6, 32, 58, 84, 110 },
            new int[] { 6, 30, 58, 86, 114 },
            new int[] { 6, 34, 62, 90, 118 },
            new int[] { 6, 26, 50, 74, 98, 122 },
            new int[] { 6, 30, 54, 78, 102, 126 },
            new int[] { 6, 26, 52, 78, 104, 130 },
            new int[] { 6, 30, 56, 82, 108, 134 },
            new int[] { 6, 34, 60, 86, 112, 138 },
            new int[] { 6, 30, 58, 86, 114, 142 },
            new int[] { 6, 34, 62, 90, 118, 146 },
            new int[] { 6, 30, 54, 78, 102, 126, 150 },
            new int[] { 6, 24, 50, 76, 102, 128, 154 },
            new int[] { 6, 28, 54, 80, 106, 132, 158 },
            new int[] { 6, 32, 58, 84, 110, 136, 162 },
            new int[] { 6, 26, 54, 82, 110, 138, 166 },
            new int[] { 6, 30, 58, 86, 114, 142, 170 },
        };
    }
}
