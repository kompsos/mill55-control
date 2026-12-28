using System;

namespace Mill55
{
    /// <summary>
    /// The block being cut, as a grid of heights. Positions are millimetres from the work zero.
    /// The size is a guess from the program's cutting moves; the program itself doesn't say how big the block is.
    /// </summary>
    public class Stock
    {
        const int MaxCells = 130;
        public readonly double X0, Y0, X1, Y1, Top, Bottom, Lowest;
        readonly int nx, ny;
        readonly double step;
        readonly float[] h;
        public bool Changed = true;
        public bool Touched { get; private set; }
        Mesh mesh;

        Stock(double x0, double y0, double x1, double y1, double top, double bottom, double lowest)
        {
            X0 = x0; Y0 = y0; X1 = x1; Y1 = y1; Top = top; Bottom = bottom; Lowest = lowest;
            step = Math.Max(0.4, Math.Max(x1 - x0, y1 - y0) / MaxCells);
            nx = (int)Math.Ceiling((x1 - x0) / step) + 1; ny = (int)Math.Ceiling((y1 - y0) / step) + 1;
            h = new float[nx * ny];
            for (int i = 0; i < h.Length; i++) h[i] = (float)top;
        }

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
            if (x0 > x1) return null;
            // Most programs put Z zero on top of the block. When nothing cuts below zero, it's taken to be the bottom.
            double top = z0 < -1e-6 ? 0 : z1 + 0.5, bottom = z0 < -1e-6 ? Math.Min(z0 - 5, -15) : Math.Min(0, z0 - 5), m = tool / 2 + 4;
            return new Stock(x0 - m, y0 - m, x1 + m, y1 + m, top, bottom, z0);
        }

        public double At(double x, double y)
        {
            int i = (int)Math.Round((x - X0) / step), j = (int)Math.Round((y - Y0) / step);
            return i < 0 || j < 0 || i >= nx || j >= ny ? double.NaN : h[j * nx + i];
        }

        /// <summary>Removes what a flat-ended tool sweeps on its way between two points.</summary>
        public void Cut(P3 a, P3 b, double tool)
        {
            double r = tool / 2, dx = b.X - a.X, dy = b.Y - a.Y, dz = b.Z - a.Z, len2 = dx * dx + dy * dy;
            if (Math.Min(a.Z, b.Z) >= Top) return;
            int i0 = Math.Max(0, (int)Math.Ceiling((Math.Min(a.X, b.X) - r - X0) / step)), i1 = Math.Min(nx - 1, (int)Math.Floor((Math.Max(a.X, b.X) + r - X0) / step));
            int j0 = Math.Max(0, (int)Math.Ceiling((Math.Min(a.Y, b.Y) - r - Y0) / step)), j1 = Math.Min(ny - 1, (int)Math.Floor((Math.Max(a.Y, b.Y) + r - Y0) / step));
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    double px = X0 + i * step - a.X, py = Y0 + j * step - a.Y, z;
                    if (len2 < 1e-12) { if (px * px + py * py > r * r) continue; z = Math.Min(a.Z, b.Z); }
                    else
                    {
                        double t = (px * dx + py * dy) / len2, off2 = px * px + py * py - t * t * len2;
                        if (off2 > r * r) continue;
                        // The tool covers this spot for a while; the lowest point in that time counts.
                        double reach = Math.Sqrt((r * r - off2) / len2), t0 = Math.Max(0, t - reach), t1 = Math.Min(1, t + reach);
                        if (t0 > t1) continue;
                        z = a.Z + dz * (dz < 0 ? t1 : t0);
                    }
                    z = Math.Max(z, Bottom);
                    int k = j * nx + i;
                    if (z < h[k]) { h[k] = (float)z; Changed = true; Touched = true; }
                }
        }

        public Mesh Mesh
        {
            get
            {
                if (mesh != null && !Changed) return mesh;
                Changed = false;
                int fresh = Mesh.Rgb(196, 202, 210), cut = Mesh.Rgb(236, 190, 96), side = Mesh.Rgb(172, 178, 188);
                var m = new Mesh();
                Func<int, int, V3> at = (i, j) => new V3(Math.Min(X1, X0 + i * step), Math.Min(Y1, Y0 + j * step), h[j * nx + i]);
                for (int j = 0; j + 1 < ny; j++)
                    for (int i = 0; i + 1 < nx; i++)
                    {
                        // Untouched stretches become one long strip, which keeps the drawing fast.
                        int e = i;
                        while (e + 1 < nx && Flat(e, j)) e++;
                        if (e > i) { m.Quad(at(i, j), at(e, j), at(e, j + 1), at(i, j + 1), fresh); i = e - 1; continue; }
                        m.Quad(at(i, j), at(i + 1, j), at(i + 1, j + 1), at(i, j + 1), cut);
                    }
                float b = (float)Bottom;
                for (int i = 0; i + 1 < nx; i++) { Side(m, at(i, 0), at(i + 1, 0), b, side); Side(m, at(i + 1, ny - 1), at(i, ny - 1), b, side); }
                for (int j = 0; j + 1 < ny; j++) { Side(m, at(nx - 1, j), at(nx - 1, j + 1), b, side); Side(m, at(0, j + 1), at(0, j), b, side); }
                return mesh = m;
            }
        }

        bool Flat(int i, int j) { float t = (float)Top; int k = j * nx + i; return h[k] == t && h[k + 1] == t && h[k + nx] == t && h[k + nx + 1] == t; }
        static void Side(Mesh m, V3 a, V3 b, float z, int c) { m.Quad(new V3(a.X, a.Y, z), new V3(b.X, b.Y, z), b, a, c); }
    }
}
