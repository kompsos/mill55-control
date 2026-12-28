using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Mill55
{
    /// <summary>
    /// The piece being cut, as a grid of upright columns. Each column is a list of solid stretches (bottom, top, bottom, top...),
    /// so hollow tube and cross holes work too. Positions are millimetres from the work zero.
    /// </summary>
    public class Stock
    {
        const int MaxCells = 30000, Tile = 24;
        const float Thin = 0.002f;                   // stretches thinner than this are nothing

        public readonly double X0, Y0, X1, Y1, Top, Bottom;
        public double Lowest;                        // the deepest the program goes
        public bool Guessed;                         // true when nobody said what the stock is, so it was made to fit the program
        public bool Touched { get; private set; }

        readonly int nx, ny, tx, ty;
        readonly double sx, sy;
        readonly float[][] cells;
        readonly bool[] cut;
        readonly Mesh[] tiles;
        static readonly float[] Nothing = new float[0];

        Stock(P3 min, P3 max)
        {
            X0 = min.X; Y0 = min.Y; X1 = max.X; Y1 = max.Y; Top = max.Z; Bottom = Lowest = min.Z;
            double step = Math.Max(0.35, Math.Sqrt((X1 - X0) * (Y1 - Y0) / MaxCells));
            nx = Math.Max(1, (int)Math.Ceiling((X1 - X0) / step)); ny = Math.Max(1, (int)Math.Ceiling((Y1 - Y0) / step));
            sx = (X1 - X0) / nx; sy = (Y1 - Y0) / ny;
            tx = (nx + Tile - 1) / Tile; ty = (ny + Tile - 1) / Tile;
            tiles = new Mesh[tx * ty];
            cut = new bool[nx * ny];
            cells = new float[nx * ny][];
            var full = new[] { (float)Bottom, (float)Top };
            for (int i = 0; i < cells.Length; i++) cells[i] = full;
        }

        Stock(Stock s) : this(new P3(s.X0, s.Y0, s.Bottom), new P3(s.X1, s.Y1, s.Top))
        {
            Lowest = s.Lowest; Guessed = s.Guessed;
            Array.Copy(s.cells, cells, cells.Length);      // columns are replaced, never changed, so they can be shared
        }

        public Stock Copy() { return new Stock(this); }

        // ---- where the shape comes from ----

        public static Stock Block(P3 min, P3 max) { return new Stock(min, max); }

        /// <summary>A rectangular tube lying along X.</summary>
        public static Stock Tube(P3 min, P3 max, double wall)
        {
            var s = new Stock(min, max);
            if (wall <= 0 || wall * 2 >= Math.Min(max.Y - min.Y, max.Z - min.Z)) return s;
            var walls = new[] { (float)min.Z, (float)(min.Z + wall), (float)(max.Z - wall), (float)max.Z };
            for (int j = 0; j < s.ny; j++)
            {
                double y = s.Y(j);
                if (y > min.Y + wall && y < max.Y - wall) for (int i = 0; i < s.nx; i++) s.cells[j * s.nx + i] = walls;
            }
            return s;
        }

        /// <summary>
        /// A shape from an STL file. An STL has no units and its own zero, so when the program says where the stock is,
        /// the shape is scaled and moved to fit there. Null when the two don't have the same proportions.
        /// </summary>
        public static Stock FromStl(string file, ProgramNotes notes)
        {
            var v = ReadStl(File.ReadAllBytes(file));
            P3 lo = new P3(double.MaxValue, double.MaxValue, double.MaxValue), hi = new P3(double.MinValue, double.MinValue, double.MinValue);
            foreach (P3 p in v) for (int a = 0; a < 3; a++) { lo[a] = Math.Min(lo[a], p[a]); hi[a] = Math.Max(hi[a], p[a]); }
            for (int a = 0; a < 3; a++) if (hi[a] - lo[a] < 1e-6) throw new InvalidDataException("The shape in that file is flat.");
            if (notes != null && notes.HasStock)
            {
                P3 want = notes.StockMax - notes.StockMin, have = hi - lo;
                double k = want.X / have.X;
                for (int a = 1; a < 3; a++) if (Math.Abs(have[a] * k - want[a]) > Math.Max(0.1, want[a] * 0.01)) return null;
                for (int i = 0; i < v.Count; i++) { P3 p = v[i] - lo; v[i] = new P3(p.X * k, p.Y * k, p.Z * k) + notes.StockMin; }
                lo = notes.StockMin; hi = notes.StockMax;
            }
            for (int a = 0; a < 3; a++) if (hi[a] - lo[a] > 2000 || hi[a] - lo[a] < 0.05) throw new InvalidDataException("The shape in that file is " + (hi[a] - lo[a]).ToString("0.###") + " mm in one direction. Save the STL in millimetres.");
            var s = new Stock(lo, hi);
            s.Carve(v);
            return s;
        }

        /// <summary>Corner points of the triangles, three by three.</summary>
        public static List<P3> ReadStl(byte[] d)
        {
            var v = new List<P3>();
            long n = d.Length >= 84 ? (long)BitConverter.ToUInt32(d, 80) : -1;
            if (n > 0 && 84 + n * 50 == d.Length)
            {
                for (int t = 0; t < n; t++)
                    for (int c = 0, at = 84 + t * 50 + 12; c < 3; c++, at += 12) v.Add(new P3(BitConverter.ToSingle(d, at), BitConverter.ToSingle(d, at + 4), BitConverter.ToSingle(d, at + 8)));
            }
            else
            {
                string text = Encoding.ASCII.GetString(d);
                if (!text.TrimStart().StartsWith("solid", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("That isn't an STL file.");
                foreach (string line in text.Split('\n'))
                {
                    var w = line.Split(new[] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                    if (w.Length != 4 || w[0] != "vertex") continue;
                    P3 p = new P3();
                    for (int a = 0; a < 3; a++) { double x; if (!double.TryParse(w[a + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out x)) throw new InvalidDataException("That STL file is damaged."); p[a] = x; }
                    v.Add(p);
                }
            }
            if (v.Count < 12 || v.Count % 3 != 0) throw new InvalidDataException("That STL file has no solid shape in it.");
            foreach (P3 p in v) if (double.IsNaN(p.Length) || double.IsInfinity(p.Length)) throw new InvalidDataException("That STL file is damaged.");
            return v;
        }

        /// <summary>Keeps only what is inside the triangles, by looking straight up through each column.</summary>
        void Carve(List<P3> v)
        {
            var hits = new List<float>[nx * ny];
            for (int t = 0; t < v.Count; t += 3)
            {
                P3 a = v[t], b = v[t + 1], c = v[t + 2];
                double area = (b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y);
                if (Math.Abs(area) < 1e-12) continue;
                int i0 = Math.Max(0, (int)((Math.Min(a.X, Math.Min(b.X, c.X)) - X0) / sx) - 1), i1 = Math.Min(nx - 1, (int)((Math.Max(a.X, Math.Max(b.X, c.X)) - X0) / sx) + 1);
                int j0 = Math.Max(0, (int)((Math.Min(a.Y, Math.Min(b.Y, c.Y)) - Y0) / sy) - 1), j1 = Math.Min(ny - 1, (int)((Math.Max(a.Y, Math.Max(b.Y, c.Y)) - Y0) / sy) + 1);
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        // A little off centre, so a column never runs exactly along an edge that two triangles share.
                        double x = X(i) + sx * 0.0137, y = Y(j) + sy * 0.0071;
                        double p = ((b.X - x) * (c.Y - y) - (c.X - x) * (b.Y - y)) / area, q = ((c.X - x) * (a.Y - y) - (a.X - x) * (c.Y - y)) / area, r = 1 - p - q;
                        if (p < 0 || q < 0 || r < 0) continue;
                        int k = j * nx + i;
                        (hits[k] ?? (hits[k] = new List<float>(4))).Add((float)(p * a.Z + q * b.Z + r * c.Z));
                    }
            }
            for (int k = 0; k < cells.Length; k++)
            {
                if (hits[k] == null) { cells[k] = Nothing; continue; }
                hits[k].Sort();
                var solid = new List<float>();
                for (int i = 0; i + 1 < hits[k].Count; i += 2) if (hits[k][i + 1] - hits[k][i] > Thin) { solid.Add(hits[k][i]); solid.Add(hits[k][i + 1]); }
                cells[k] = k > 0 && Same(solid, cells[k - 1]) ? cells[k - 1] : solid.ToArray();
            }
        }

        static bool Same(IList<float> a, IList<float> b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (Math.Abs(a[i] - b[i]) > 1e-4f) return false;
            return true;
        }

        /// <summary>The stock the program describes, or a block guessed from where it cuts.</summary>
        public static Stock For(Program55 p, double tool)
        {
            if (p == null || !p.HasMoves) return null;
            double x0 = 1e9, y0 = 1e9, z0 = 1e9, x1 = -1e9, y1 = -1e9, z1 = -1e9;
            foreach (var o in p.Ops)
            {
                if (o.Kind != OpKind.Move || o.Rapid || !o.Drawable) continue;
                foreach (P3 q in new[] { o.From, o.To })
                {
                    x0 = Math.Min(x0, q.X); x1 = Math.Max(x1, q.X); y0 = Math.Min(y0, q.Y); y1 = Math.Max(y1, q.Y);
                }
                z0 = Math.Min(z0, o.To.Z); z1 = Math.Max(z1, o.To.Z);
            }
            if (p.Notes.HasStock) return new Stock(p.Notes.StockMin, p.Notes.StockMax) { Lowest = z0 < 1e8 ? z0 : p.Notes.StockMin.Z };
            if (x0 > x1) return null;
            foreach (var t in p.Notes.Tools.Values) tool = Math.Max(tool, t.Diameter);
            // Most programs put Z zero on top of the block. When nothing cuts below zero, it's taken to be the bottom.
            double top = z0 < -1e-6 ? 0 : z1 + 0.5, bottom = z0 < -1e-6 ? Math.Min(z0 - 5, -15) : Math.Min(0, z0 - 5), m = tool / 2 + 4;
            return new Stock(new P3(x0 - m, y0 - m, bottom), new P3(x1 + m, y1 + m, top)) { Guessed = true, Lowest = z0 };
        }

        // ---- cutting ----

        double X(int i) { return X0 + (i + 0.5) * sx; }
        double Y(int j) { return Y0 + (j + 0.5) * sy; }

        /// <summary>The top of the material here. NaN outside the stock, minus infinity where nothing is left.</summary>
        public double At(double x, double y)
        {
            if (x < X0 || y < Y0 || x > X1 || y > Y1) return double.NaN;
            var c = cells[Math.Min(ny - 1, (int)((y - Y0) / sy)) * nx + Math.Min(nx - 1, (int)((x - X0) / sx))];
            return c.Length == 0 ? double.NegativeInfinity : c[c.Length - 1];
        }

        /// <summary>How much solid material is here, in millimetres of height.</summary>
        public double Thickness(double x, double y)
        {
            if (x < X0 || y < Y0 || x > X1 || y > Y1) return 0;
            var c = cells[Math.Min(ny - 1, (int)((y - Y0) / sy)) * nx + Math.Min(nx - 1, (int)((x - X0) / sx))];
            double sum = 0; for (int i = 0; i < c.Length; i += 2) sum += c[i + 1] - c[i];
            return sum;
        }

        /// <summary>Removes what a tool sweeps on its way between two points.</summary>
        public void Cut(P3 a, P3 b, ToolInfo tool) { Sweep(a, b, tool, tool.Diameter / 2, true); }

        /// <summary>
        /// How deep in material the tool would be, somewhere on the way between two points. The outer edge of the tool isn't counted,
        /// because the grid is coarse and a tool may slide along a wall it has just cut.
        /// </summary>
        public double Depth(P3 a, P3 b, ToolInfo tool) { return Sweep(a, b, tool, tool.Diameter / 2 - Math.Max(sx, sy) - 0.05, false); }

        double Sweep(P3 a, P3 b, ToolInfo tool, double r, bool remove)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y, dz = b.Z - a.Z, len2 = dx * dx + dy * dy, most = 0;
            if (r <= 0 || Math.Min(a.Z, b.Z) >= Top) return 0;
            int i0 = Math.Max(0, (int)Math.Ceiling((Math.Min(a.X, b.X) - r - X0) / sx - 0.5)), i1 = Math.Min(nx - 1, (int)Math.Floor((Math.Max(a.X, b.X) + r - X0) / sx - 0.5));
            int j0 = Math.Max(0, (int)Math.Ceiling((Math.Min(a.Y, b.Y) - r - Y0) / sy - 0.5)), j1 = Math.Min(ny - 1, (int)Math.Floor((Math.Max(a.Y, b.Y) + r - Y0) / sy - 0.5));
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    int k = j * nx + i;
                    var c = cells[k];
                    if (c.Length == 0) continue;
                    double px = X(i) - a.X, py = Y(j) - a.Y, z;
                    if (len2 < 1e-12)
                    {
                        double off2 = px * px + py * py;
                        if (off2 > r * r) continue;
                        z = Math.Min(a.Z, b.Z) + tool.Rise(Math.Sqrt(off2));
                    }
                    else
                    {
                        double t = (px * dx + py * dy) / len2, off2 = Math.Max(0, px * px + py * py - t * t * len2);
                        if (off2 > r * r) continue;
                        // The tool covers this spot for a while; the lowest point in that time counts.
                        double reach = Math.Sqrt((r * r - off2) / len2), t0 = Math.Max(0, t - reach), t1 = Math.Min(1, t + reach);
                        if (t0 > t1) continue;
                        if (tool.Tip == Tip.Flat) z = a.Z + dz * (dz < 0 ? t1 : t0);
                        else
                        {
                            z = double.MaxValue;
                            for (int s = 0; s <= 4; s++)
                            {
                                double at = s == 4 ? Math.Max(t0, Math.Min(t1, t)) : t0 + (t1 - t0) * s / 3, along = (at - t) * (at - t) * len2;
                                z = Math.Min(z, a.Z + dz * at + tool.Rise(Math.Sqrt(off2 + along)));
                            }
                        }
                    }
                    if (z >= c[c.Length - 1] - Thin) continue;
                    most = Math.Max(most, c[c.Length - 1] - z);
                    if (remove) { cells[k] = Below(c, (float)z); cut[k] = Touched = true; Stale(i, j); }
                }
            return most;
        }

        static float[] Below(float[] c, float z)
        {
            int n = 0;
            while (n < c.Length && c[n] < z - Thin) n += 2;
            if (n == 0) return Nothing;
            var d = new float[n];
            Array.Copy(c, d, n);
            d[n - 1] = Math.Min(d[n - 1], z);
            return d;
        }

        void Stale(int i, int j)
        {
            int x = i / Tile, y = j / Tile;
            tiles[y * tx + x] = null;
            // Walls belong to the solid side, so a cut at a tile's edge changes the next tile too.
            if (i % Tile == 0 && x > 0) tiles[y * tx + x - 1] = null; else if (i % Tile == Tile - 1 && x + 1 < tx) tiles[y * tx + x + 1] = null;
            if (j % Tile == 0 && y > 0) tiles[(y - 1) * tx + x] = null; else if (j % Tile == Tile - 1 && y + 1 < ty) tiles[(y + 1) * tx + x] = null;
        }

        // ---- drawing ----

        static readonly int Fresh = Mesh.Rgb(196, 202, 210), Gold = Mesh.Rgb(236, 190, 96), Flank = Mesh.Rgb(172, 178, 188);

        /// <summary>The surface, in square pieces. Only pieces that changed are made again.</summary>
        public IList<Mesh> Meshes
        {
            get
            {
                for (int t = 0; t < tiles.Length; t++) if (tiles[t] == null) tiles[t] = Build(t % tx, t / tx);
                return tiles;
            }
        }

        float[] Cell(int i, int j) { return i < 0 || j < 0 || i >= nx || j >= ny ? Nothing : cells[j * nx + i]; }
        bool IsCut(int i, int j) { return i >= 0 && j >= 0 && i < nx && j < ny && cut[j * nx + i]; }

        Mesh Build(int tileX, int tileY)
        {
            var m = new Mesh();
            int i0 = tileX * Tile, i1 = Math.Min(nx, i0 + Tile), j0 = tileY * Tile, j1 = Math.Min(ny, j0 + Tile);
            // Equal neighbours become one long strip, which keeps the drawing fast.
            for (int j = j0; j < j1; j++)
                for (int i = i0; i < i1; i++)
                {
                    var c = Cell(i, j); int e = i + 1;
                    while (e < i1 && IsCut(e, j) == IsCut(i, j) && Same(c, Cell(e, j))) e++;
                    double x0 = X0 + i * sx, x1 = X0 + e * sx, y0 = Y0 + j * sy, y1 = y0 + sy;
                    for (int n = 0; n < c.Length; n += 2)
                    {
                        float lo = c[n], hi = c[n + 1];
                        m.Quad(new V3(x0, y0, hi), new V3(x1, y0, hi), new V3(x1, y1, hi), new V3(x0, y1, hi), n + 2 == c.Length && IsCut(i, j) ? Gold : Fresh);
                        m.Quad(new V3(x0, y1, lo), new V3(x1, y1, lo), new V3(x1, y0, lo), new V3(x0, y0, lo), Flank);
                    }
                    i = e - 1;
                }
            for (int j = j0; j < j1; j++)
                foreach (int d in new[] { -1, 1 })
                    for (int i = i0; i < i1; i++)
                    {
                        int e = i + 1;
                        while (e < i1 && IsCut(e, j + d) == IsCut(i, j + d) && Same(Cell(i, j), Cell(e, j)) && Same(Cell(i, j + d), Cell(e, j + d))) e++;
                        double y = Y0 + (d < 0 ? j : j + 1) * sy, xa = X0 + i * sx, xb = X0 + e * sx;
                        Walls(m, i, j, i, j + d, e - i, d < 0 ? xa : xb, y, d < 0 ? xb : xa, y);
                        i = e - 1;
                    }
            for (int i = i0; i < i1; i++)
                foreach (int d in new[] { -1, 1 })
                    for (int j = j0; j < j1; j++)
                    {
                        int e = j + 1;
                        while (e < j1 && IsCut(i + d, e) == IsCut(i + d, j) && Same(Cell(i, j), Cell(i, e)) && Same(Cell(i + d, j), Cell(i + d, e))) e++;
                        double x = X0 + (d < 0 ? i : i + 1) * sx, ya = Y0 + j * sy, yb = Y0 + e * sy;
                        Walls(m, i, j, i + d, j, e - j, x, d < 0 ? yb : ya, x, d < 0 ? ya : yb);
                        j = e - 1;
                    }
            return m;
        }

        /// <summary>The upright faces of one column where the column beside it is open.</summary>
        void Walls(Mesh m, int i, int j, int oi, int oj, int run, double xa, double ya, double xb, double yb)
        {
            float[] c = Cell(i, j), o = Cell(oi, oj);
            if (c.Length == 0 || Same(c, o)) return;
            for (int n = 0; n < c.Length; n += 2)
            {
                float from = c[n];
                for (int k = 0; k <= o.Length; k += 2)
                {
                    // Open from the last solid stretch next door up to the next one.
                    float to = k < o.Length ? Math.Min(c[n + 1], o[k]) : c[n + 1];
                    if (to - from > Thin)
                    {
                        V3 p = new V3(xa, ya, from), q = new V3(xb, yb, from), r = new V3(xb, yb, to), s = new V3(xa, ya, to);
                        V3 flat = new V3(oi - i, oj - j, 0), normal = run > 6 ? flat : Slope(i, j, (from + to) / 2, flat);
                        int color = IsCut(oi, oj) ? Gold : Flank;
                        m.Tris.Add(new Tri { A = p, B = q, C = r, Na = normal, Nb = normal, Nc = normal, Color = color });
                        m.Tris.Add(new Tri { A = p, B = r, C = s, Na = normal, Nb = normal, Nc = normal, Color = color });
                    }
                    if (k < o.Length) from = Math.Max(from, o[k + 1]);
                    if (from >= c[n + 1]) break;
                }
            }
        }

        /// <summary>Which way a wall really faces, from what is open around it. It makes stepped round walls look round.</summary>
        V3 Slope(int i, int j, float z, V3 flat)
        {
            double x = 0, y = 0;
            for (int b = -3; b <= 3; b++)
                for (int a = -3; a <= 3; a++)
                {
                    if (a * a + b * b > 10 || Solid(Cell(i + a, j + b), z)) continue;
                    x += a; y += b;
                }
            V3 n = new V3(x, y, 0).Unit();
            float d = V3.Dot(n, flat);
            return d > 0.05f && d < 0.94f ? n : flat;
        }

        static bool Solid(float[] c, float z) { for (int i = 0; i < c.Length; i += 2) if (z >= c[i] && z <= c[i + 1]) return true; return false; }
    }
}
