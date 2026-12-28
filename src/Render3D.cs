using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Mill55
{
    public struct V3
    {
        public float X, Y, Z;
        public V3(double x, double y, double z) { X = (float)x; Y = (float)y; Z = (float)z; }
        public static V3 operator +(V3 a, V3 b) { return new V3(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
        public static V3 operator -(V3 a, V3 b) { return new V3(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
        public static V3 operator *(V3 a, float k) { return new V3(a.X * k, a.Y * k, a.Z * k); }
        public static float Dot(V3 a, V3 b) { return a.X * b.X + a.Y * b.Y + a.Z * b.Z; }
        public static V3 Cross(V3 a, V3 b) { return new V3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X); }
        public V3 Unit() { float l = (float)Math.Sqrt(Dot(this, this)); return l < 1e-9f ? this : this * (1 / l); }
    }

    public struct Tri { public V3 A, B, C, Na, Nb, Nc; public int Color; }

    /// <summary>Triangles in millimetres. Z points up and Y points away from the operator.</summary>
    public class Mesh
    {
        public readonly List<Tri> Tris = new List<Tri>();

        public static int Rgb(int r, int g, int b) { return r << 16 | g << 8 | b; }

        public void Add(V3 a, V3 b, V3 c, int color)
        {
            V3 n = V3.Cross(b - a, c - a).Unit();
            Tris.Add(new Tri { A = a, B = b, C = c, Na = n, Nb = n, Nc = n, Color = color });
        }

        public void Quad(V3 a, V3 b, V3 c, V3 d, int color) { Add(a, b, c, color); Add(a, c, d, color); }

        public Mesh Box(double x0, double y0, double z0, double x1, double y1, double z1, int color)
        {
            V3 a = new V3(x0, y0, z0), b = new V3(x1, y0, z0), c = new V3(x1, y1, z0), d = new V3(x0, y1, z0);
            V3 e = new V3(x0, y0, z1), f = new V3(x1, y0, z1), g = new V3(x1, y1, z1), h = new V3(x0, y1, z1);
            Quad(e, f, g, h, color); Quad(d, c, b, a, color);
            Quad(a, b, f, e, color); Quad(b, c, g, f, color); Quad(c, d, h, g, color); Quad(d, a, e, h, color);
            return this;
        }

        /// <summary>A round part standing on z0, with a radius at the bottom and one at the top.</summary>
        public Mesh Cone(double cx, double cy, double z0, double z1, double r0, double r1, int color, int sides = 28)
        {
            double slope = (r0 - r1) / (z1 - z0);
            for (int i = 0; i < sides; i++)
            {
                double p = 2 * Math.PI * i / sides, q = 2 * Math.PI * (i + 1) / sides;
                V3 a = new V3(cx + r0 * Math.Cos(p), cy + r0 * Math.Sin(p), z0), b = new V3(cx + r0 * Math.Cos(q), cy + r0 * Math.Sin(q), z0);
                V3 c = new V3(cx + r1 * Math.Cos(q), cy + r1 * Math.Sin(q), z1), d = new V3(cx + r1 * Math.Cos(p), cy + r1 * Math.Sin(p), z1);
                V3 np = new V3(Math.Cos(p), Math.Sin(p), slope).Unit(), nq = new V3(Math.Cos(q), Math.Sin(q), slope).Unit();
                Tris.Add(new Tri { A = a, B = b, C = c, Na = np, Nb = nq, Nc = nq, Color = color });
                Tris.Add(new Tri { A = a, B = c, C = d, Na = np, Nb = nq, Nc = np, Color = color });
                Add(new V3(cx, cy, z1), d, c, color);
                Add(new V3(cx, cy, z0), b, a, color);
            }
            return this;
        }

        public Mesh Cylinder(double cx, double cy, double z0, double z1, double r, int color, int sides = 28) { return Cone(cx, cy, z0, z1, r, r, color, sides); }

        /// <summary>An upright wall along a line of points; the outside is on the right when walking along it.</summary>
        public Mesh Wall(double z0, double z1, int color, params double[] xy)
        {
            for (int i = 0; i + 3 < xy.Length; i += 2)
                Quad(new V3(xy[i], xy[i + 1], z0), new V3(xy[i + 2], xy[i + 3], z0), new V3(xy[i + 2], xy[i + 3], z1), new V3(xy[i], xy[i + 1], z1), color);
            return this;
        }
    }

    public class Part
    {
        public Mesh Mesh;
        public V3 At;
        public double Spin;          // radians around the part's own upright axis
        public bool Cutaway;         // only the sides facing away are drawn, so it never hides what's inside
    }

    public struct Line3 { public V3 A, B; public int Color; public bool Dashed, OnTop, Faint; }   // Faint: shows weakly through what hides it

    public class Camera
    {
        public double Yaw = -0.62, Pitch = 0.42, Distance = 900;
        public V3 Target;
        public V3 Eye, Right, Up, Forward;

        public void Update()
        {
            Pitch = Math.Max(-0.35, Math.Min(1.55, Pitch));
            Distance = Math.Max(60, Math.Min(4500, Distance));
            Forward = new V3(-Math.Sin(Yaw) * Math.Cos(Pitch), Math.Cos(Yaw) * Math.Cos(Pitch), -Math.Sin(Pitch));
            Right = new V3(Math.Cos(Yaw), Math.Sin(Yaw), 0);
            Up = V3.Cross(Right, Forward);
            Eye = Target - Forward * (float)Distance;
        }
    }

    /// <summary>
    /// A small 3D drawing engine written for this app. It draws into a bitmap with a depth buffer, on the
    /// processor, so it needs no graphics library or driver.
    /// </summary>
    public class Renderer
    {
        struct Screen { public float X0, Y0, W0, X1, Y1, W1, X2, Y2, W2, R0, G0, B0, R1, G1, B1, R2, G2, B2, Top, Bottom; }

        const float Near = 8;
        int width, height, scale;
        int[] color = new int[0], output = new int[0];
        float[] depth = new float[0];
        Screen[] list = new Screen[4096];
        int count;
        float focal, cx, cy;
        Camera cam;
        Bitmap bitmap;

        public Bitmap Draw(int w, int h, int samples, Camera camera, IList<Part> parts, IList<Line3> lines, Color top, Color bottom)
        {
            cam = camera; cam.Update(); scale = samples;
            width = w * samples; height = h * samples;
            if (color.Length != width * height) { color = new int[width * height]; depth = new float[width * height]; }
            if (bitmap == null || bitmap.Width != w || bitmap.Height != h) { if (bitmap != null) bitmap.Dispose(); bitmap = new Bitmap(w, h, PixelFormat.Format32bppRgb); output = new int[w * h]; }
            focal = Math.Min(width, height * 1.3f) * 1.15f; cx = width / 2f; cy = height / 2f;

            count = 0;
            foreach (var p in parts) Place(p);
            int bands = Math.Max(1, Math.Min(16, Environment.ProcessorCount * 2));
            Parallel.For(0, bands, b =>
            {
                int y0 = height * b / bands, y1 = height * (b + 1) / bands;
                for (int y = y0; y < y1; y++)
                {
                    float t = (float)y / height;
                    int c = Pack(top.R + (bottom.R - top.R) * t, top.G + (bottom.G - top.G) * t, top.B + (bottom.B - top.B) * t);
                    for (int i = y * width, e = i + width; i < e; i++) { color[i] = c; depth[i] = 0; }
                }
                for (int i = 0; i < count; i++) if (list[i].Bottom >= y0 && list[i].Top < y1) Fill(ref list[i], y0, y1);
            });
            Outline(bands);
            foreach (var l in lines) DrawLine(l);
            Shrink(w, h);
            var d = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            for (int y = 0; y < h; y++) Marshal.Copy(output, y * w, IntPtr.Add(d.Scan0, y * d.Stride), w);
            bitmap.UnlockBits(d);
            return bitmap;
        }

        static int Pack(float r, float g, float b) { return (int)r << 16 | (int)g << 8 | (int)b; }

        V3 View(V3 p) { V3 d = p - cam.Eye; return new V3(V3.Dot(d, cam.Right), V3.Dot(d, cam.Up), V3.Dot(d, cam.Forward)); }

        /// <summary>Where a point lands on the finished picture. False when it is behind the viewer.</summary>
        public bool Project(V3 p, out PointF at)
        {
            V3 v = View(p); at = PointF.Empty;
            if (v.Z < Near) return false;
            at = new PointF((cx + v.X * focal / v.Z) / scale, (cy - v.Y * focal / v.Z) / scale);
            return true;
        }

        void Place(Part p)
        {
            float cos = (float)Math.Cos(p.Spin), sin = (float)Math.Sin(p.Spin);
            Func<V3, V3> turn = v => p.Spin == 0 ? v : new V3(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos, v.Z);
            foreach (var t in p.Mesh.Tris)
            {
                V3 a = turn(t.A) + p.At, b = turn(t.B) + p.At, c = turn(t.C) + p.At;
                V3 face = V3.Cross(b - a, c - a);
                bool front = V3.Dot(face, cam.Eye - a) > 0;
                if (front == p.Cutaway) continue;
                V3 na = turn(t.Na), nb = turn(t.Nb), nc = turn(t.Nc);
                if (p.Cutaway) { na = na * -1; nb = nb * -1; nc = nc * -1; }
                Clip(View(a), View(b), View(c), Light(na, a, t.Color), Light(nb, b, t.Color), Light(nc, c, t.Color));
            }
        }

        V3 Light(V3 n, V3 at, int c)
        {
            V3 eye = (cam.Eye - at).Unit();
            V3 key = (new V3(-0.45, -0.6, 0.9)).Unit();
            float k = 0.38f + 0.44f * Math.Max(0, V3.Dot(n, key)) + 0.24f * Math.Max(0, V3.Dot(n, eye)) + 0.06f * n.Z;
            float s = Math.Max(0, V3.Dot(n, (key + eye).Unit())); s *= s; s *= s; s *= s; s *= s;
            float shine = 46 * s * s;
            return new V3(Math.Max(0, Math.Min(255, (c >> 16 & 255) * k + shine)), Math.Max(0, Math.Min(255, (c >> 8 & 255) * k + shine)), Math.Max(0, Math.Min(255, (c & 255) * k + shine)));
        }

        void Clip(V3 a, V3 b, V3 c, V3 ca, V3 cb, V3 cc)
        {
            int inside = (a.Z >= Near ? 1 : 0) + (b.Z >= Near ? 1 : 0) + (c.Z >= Near ? 1 : 0);
            if (inside == 0) return;
            if (inside == 3) { Emit(a, b, c, ca, cb, cc); return; }
            V3[] v = { a, b, c }, k = { ca, cb, cc };
            var ov = new V3[4]; var ok = new V3[4]; int n = 0;
            for (int i = 0; i < 3; i++)
            {
                int j = (i + 1) % 3;
                if (v[i].Z >= Near) { ov[n] = v[i]; ok[n++] = k[i]; }
                if ((v[i].Z >= Near) != (v[j].Z >= Near)) { float t = (Near - v[i].Z) / (v[j].Z - v[i].Z); ov[n] = v[i] + (v[j] - v[i]) * t; ok[n++] = k[i] + (k[j] - k[i]) * t; }
            }
            Emit(ov[0], ov[1], ov[2], ok[0], ok[1], ok[2]);
            if (n == 4) Emit(ov[0], ov[2], ov[3], ok[0], ok[2], ok[3]);
        }

        void Emit(V3 a, V3 b, V3 c, V3 ca, V3 cb, V3 cc)
        {
            var s = new Screen
            {
                W0 = 1 / a.Z, W1 = 1 / b.Z, W2 = 1 / c.Z,
                R0 = ca.X, G0 = ca.Y, B0 = ca.Z, R1 = cb.X, G1 = cb.Y, B1 = cb.Z, R2 = cc.X, G2 = cc.Y, B2 = cc.Z
            };
            s.X0 = cx + a.X * focal * s.W0; s.Y0 = cy - a.Y * focal * s.W0;
            s.X1 = cx + b.X * focal * s.W1; s.Y1 = cy - b.Y * focal * s.W1;
            s.X2 = cx + c.X * focal * s.W2; s.Y2 = cy - c.Y * focal * s.W2;
            s.Top = Math.Min(s.Y0, Math.Min(s.Y1, s.Y2)); s.Bottom = Math.Max(s.Y0, Math.Max(s.Y1, s.Y2));
            if (s.Bottom < 0 || s.Top >= height || Math.Max(s.X0, Math.Max(s.X1, s.X2)) < 0 || Math.Min(s.X0, Math.Min(s.X1, s.X2)) >= width) return;
            if (count == list.Length) Array.Resize(ref list, count * 2);
            list[count++] = s;
        }

        static void Edge(float y, float xa, float ya, float xb, float yb, ref float lo, ref float hi)
        {
            if (ya == yb || (y < ya) == (y < yb)) return;
            float x = xa + (xb - xa) * (y - ya) / (yb - ya);
            if (x < lo) lo = x;
            if (x > hi) hi = x;
        }

        void Fill(ref Screen s, int y0, int y1)
        {
            float area = (s.X1 - s.X0) * (s.Y2 - s.Y0) - (s.X2 - s.X0) * (s.Y1 - s.Y0);
            if (Math.Abs(area) < 1e-6f) return;
            float inv = 1 / area;
            // How the two weights change per pixel to the right and per line down.
            float ux = (s.Y2 - s.Y0) * inv, uy = -(s.X2 - s.X0) * inv, vx = -(s.Y1 - s.Y0) * inv, vy = (s.X1 - s.X0) * inv;
            float wx = ux * (s.W1 - s.W0) + vx * (s.W2 - s.W0), rx = ux * (s.R1 - s.R0) + vx * (s.R2 - s.R0), gx = ux * (s.G1 - s.G0) + vx * (s.G2 - s.G0), bx = ux * (s.B1 - s.B0) + vx * (s.B2 - s.B0);
            int from = Math.Max(y0, (int)Math.Ceiling(Math.Max(s.Top, -1) - 0.5f)), to = Math.Min(y1 - 1, (int)Math.Floor(Math.Min(s.Bottom, height) - 0.5f));
            for (int y = from; y <= to; y++)
            {
                float py = y + 0.5f, lo = float.MaxValue, hi = float.MinValue;
                Edge(py, s.X0, s.Y0, s.X1, s.Y1, ref lo, ref hi); Edge(py, s.X1, s.Y1, s.X2, s.Y2, ref lo, ref hi); Edge(py, s.X2, s.Y2, s.X0, s.Y0, ref lo, ref hi);
                if (lo > hi || hi < 0 || lo > width) continue;
                int a = (int)Math.Ceiling(Math.Max(lo, 0) - 0.5f), b = (int)Math.Ceiling(Math.Min(hi, width) - 0.5f) - 1;
                if (a > b) continue;
                float dx = a + 0.5f - s.X0, dy = py - s.Y0, u = ux * dx + uy * dy, v = vx * dx + vy * dy;
                float w = s.W0 + u * (s.W1 - s.W0) + v * (s.W2 - s.W0), r = s.R0 + u * (s.R1 - s.R0) + v * (s.R2 - s.R0), g = s.G0 + u * (s.G1 - s.G0) + v * (s.G2 - s.G0), bl = s.B0 + u * (s.B1 - s.B0) + v * (s.B2 - s.B0);
                for (int i = y * width + a, e = y * width + b; i <= e; i++)
                {
                    if (w > depth[i]) { depth[i] = w; color[i] = Pack(Limit(r), Limit(g), Limit(bl)); }
                    w += wx; r += rx; g += gx; bl += bx;
                }
            }
        }

        static float Limit(float v) { return v < 0 ? 0 : v > 255 ? 255 : v; }

        /// <summary>Darkens the edge where a near part stands in front of a far one, which makes shapes easier to read.</summary>
        void Outline(int bands)
        {
            Parallel.For(0, bands, b =>
            {
                for (int y = height * b / bands, y1 = Math.Min(height - 1, height * (b + 1) / bands); y < y1; y++)
                    for (int i = y * width, e = i + width - 1; i < e; i++)
                    {
                        float d = depth[i], n = Math.Max(depth[i + 1], depth[i + width]), p = Math.Min(depth[i + 1], depth[i + width]);
                        if (d == 0 && n == 0) continue;
                        if (n > d * 1.03f || p < d * 0.97f) { int c = color[i]; color[i] = (c >> 16 & 255) * 5 / 8 << 16 | (c >> 8 & 255) * 5 / 8 << 8 | (c & 255) * 5 / 8; }
                    }
            });
        }

        void DrawLine(Line3 l)
        {
            V3 a = View(l.A), b = View(l.B);
            if (a.Z < Near && b.Z < Near) return;
            if (a.Z < Near) a = a + (b - a) * ((Near - a.Z) / (b.Z - a.Z));
            if (b.Z < Near) b = b + (a - b) * ((Near - b.Z) / (a.Z - b.Z));
            float wa = 1 / a.Z, wb = 1 / b.Z, xa = cx + a.X * focal * wa, ya = cy - a.Y * focal * wa, xb = cx + b.X * focal * wb, yb = cy - b.Y * focal * wb;
            float t0 = 0, t1 = 1, dx = xb - xa, dy = yb - ya;
            if (!Inside(-dx, xa, ref t0, ref t1) || !Inside(dx, width - 1 - xa, ref t0, ref t1) || !Inside(-dy, ya, ref t0, ref t1) || !Inside(dy, height - 1 - ya, ref t0, ref t1)) return;
            float length = Math.Max(Math.Abs(dx), Math.Abs(dy)) * (t1 - t0);
            int steps = (int)length + 1, dash = 5 * scale;
            for (int i = 0; i <= steps; i++)
            {
                if (l.Dashed && i / dash % 2 == 1) continue;
                float t = t0 + (t1 - t0) * i / steps, w = (wa + (wb - wa) * t) * 1.004f;
                int x = (int)(xa + dx * t), y = (int)(ya + dy * t);
                for (int oy = 0; oy < scale; oy++)
                    for (int ox = 0; ox < scale; ox++)
                    {
                        int px = x + ox, py = y + oy;
                        if (px < 0 || py < 0 || px >= width || py >= height) continue;
                        int k = py * width + px;
                        if (l.OnTop || w >= depth[k]) color[k] = l.Color;
                        else if (l.Faint && color[k] >> 24 == 0) { int c = color[k], n = l.Color; color[k] = 1 << 24 | ((c >> 16 & 255) * 2 + (n >> 16 & 255)) / 3 << 16 | ((c >> 8 & 255) * 2 + (n >> 8 & 255)) / 3 << 8 | ((c & 255) * 2 + (n & 255)) / 3; }      // the top byte marks a spot already done, so close lines don't pile up
                    }
            }
        }

        static bool Inside(float p, float q, ref float t0, ref float t1)
        {
            if (p == 0) return q >= 0;
            float r = q / p;
            if (p < 0) { if (r > t1) return false; if (r > t0) t0 = r; }
            else { if (r < t0) return false; if (r < t1) t1 = r; }
            return true;
        }

        void Shrink(int w, int h)
        {
            if (scale == 1) { Array.Copy(color, output, w * h); return; }
            int n = scale * scale;
            Parallel.For(0, h, y =>
            {
                for (int x = 0; x < w; x++)
                {
                    int r = 0, g = 0, b = 0;
                    for (int j = 0; j < scale; j++)
                        for (int i = 0, k = (y * scale + j) * width + x * scale; i < scale; i++, k++) { int c = color[k]; r += c >> 16 & 255; g += c >> 8 & 255; b += c & 255; }
                    output[y * w + x] = r / n << 16 | g / n << 8 | b / n;
                }
            });
        }
    }
}
