using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Mill55
{
    /// <summary>Draws the mill's travel, the program's path and the tool, from above or at an angle.</summary>
    public class ToolpathView : Control
    {
        static readonly Color Back = Color.FromArgb(250, 250, 248), TravelLine = Color.FromArgb(120, 124, 130),
            Rapid = Color.FromArgb(190, 160, 90), Cut = Color.FromArgb(28, 92, 160), Tool = Color.FromArgb(200, 40, 40), Bad = Color.FromArgb(200, 40, 40);
        public Program55 Program;
        public IMill Mill;
        public bool Angled = true;
        public bool Fits = true;
        float scale, ox, oy;

        public ToolpathView() { DoubleBuffered = true; ResizeRedraw = true; }

        PointF Flat(P3 p)
        {
            if (!Angled) return new PointF((float)p.X, (float)-p.Y);
            return new PointF((float)((p.X - p.Y) * 0.866), (float)(-(p.X + p.Y) * 0.5 - p.Z * 0.9));
        }
        PointF At(P3 p) { var f = Flat(p); return new PointF(ox + f.X * scale, oy + f.Y * scale); }

        IEnumerable<P3> Corners()
        {
            P3 t = Mill.Travel;
            for (int i = 0; i < 8; i++) yield return new P3((i & 1) * t.X, (i >> 1 & 1) * t.Y, (i >> 2) * t.Z);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Back);
            if (Mill == null || Width < 40 || Height < 40) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float x0 = float.MaxValue, y0 = x0, x1 = float.MinValue, y1 = x1;
            var all = new List<P3>(Corners());
            if (Program != null && Program.HasMoves) { all.Add(Program.Min + Mill.WorkZero); all.Add(Program.Max + Mill.WorkZero); }
            foreach (var c in all)
            {
                var f = Flat(c);
                x0 = Math.Min(x0, f.X); x1 = Math.Max(x1, f.X); y0 = Math.Min(y0, f.Y); y1 = Math.Max(y1, f.Y);
            }
            float margin = Font.Height * 1.6f;
            scale = Math.Min((Width - 2 * margin) / (x1 - x0), (Height - 2 * margin) / (y1 - y0));
            if (scale <= 0) return;
            ox = Width / 2f - (x0 + x1) / 2 * scale; oy = (Height - Font.Height) / 2f - (y0 + y1) / 2 * scale;

            P3 t = Mill.Travel;
            using (var pen = new Pen(TravelLine, 1))
            {
                g.DrawPolygon(pen, new[] { At(new P3(0, 0, 0)), At(new P3(t.X, 0, 0)), At(new P3(t.X, t.Y, 0)), At(new P3(0, t.Y, 0)) });
                if (Angled)
                {
                    pen.DashStyle = DashStyle.Dot;
                    g.DrawPolygon(pen, new[] { At(new P3(0, 0, t.Z)), At(new P3(t.X, 0, t.Z)), At(new P3(t.X, t.Y, t.Z)), At(new P3(0, t.Y, t.Z)) });
                    for (int i = 0; i < 4; i++) { var b = new P3((i & 1) * t.X, (i >> 1) * t.Y, 0); g.DrawLine(pen, At(b), At(new P3(b.X, b.Y, t.Z))); }
                }
            }
            if (Program != null)
            {
                using (var rapid = new Pen(Rapid, 1) { DashStyle = DashStyle.Dash })
                using (var cut = new Pen(Fits ? Cut : Bad, 1.6f))
                {
                    foreach (var o in Program.Ops)
                    {
                        if (o.Kind != OpKind.Move || !o.Drawable) continue;
                        g.DrawLine(o.Rapid ? rapid : cut, At(o.From + Mill.WorkZero), At(o.To + Mill.WorkZero));
                    }
                }
            }
            var z = At(Mill.WorkZero);
            using (var pen = new Pen(Color.Black, 1.5f)) { g.DrawLine(pen, z.X - 6, z.Y, z.X + 6, z.Y); g.DrawLine(pen, z.X, z.Y - 6, z.X, z.Y + 6); }
            var tip = At(Mill.Position);
            using (var b = new SolidBrush(Tool))
            {
                if (Angled) g.FillPolygon(b, new[] { tip, new PointF(tip.X - 5, tip.Y - 12), new PointF(tip.X + 5, tip.Y - 12) });
                else g.FillEllipse(b, tip.X - 4, tip.Y - 4, 8, 8);
            }
            string caption = "Grey: travel " + t.X.ToString("0") + " x " + t.Y.ToString("0") + " x " + t.Z.ToString("0") + " mm. Blue: cutting. Dashed: fast moves. Red: tool. Cross: work zero.";
            TextRenderer.DrawText(g, caption, Font, new Rectangle(6, Height - Font.Height * 2 - 6, Width - 12, Font.Height * 2 + 4), Color.FromArgb(90, 94, 100), TextFormatFlags.WordBreak | TextFormatFlags.Bottom);
        }
    }
}
