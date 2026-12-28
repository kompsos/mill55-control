using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Mill55
{
    /// <summary>
    /// A 3D picture of the mill. The table and saddle carry the work in X and Y and the head carries the tool
    /// in Z, driven only by the position the mill reports, so the picture can't disagree with the mill.
    /// The shape was drawn for this app from the data sheet's sizes and by eye from photos. It isn't an exact copy.
    /// </summary>
    public class MillView : Control
    {
        // Data sheet: table 420 x 125 mm, spindle nose 77 to 337 mm above the table.
        const double TableX = 210, TableY = 62.5, NoseAtBottom = 77;

        public Program55 Program;
        public bool Fits = true;
        public bool ShowHousing = true, ShowPath = true, Changer;
        public double ToolDiameter = 6;                     // for tools the program gives no size for
        public Stock Shape;                                 // what the stock looks like before cutting, or null to work it out from the program

        public Stock Block { get { return stock; } }

        IMill mill;
        P3 anchor;                 // the work zero the block and path are drawn at; fixed while a program runs
        P3 last;
        Stock stock;
        bool moved;                // the mouse hint goes away once someone has turned the picture
        readonly Renderer renderer = new Renderer();
        readonly Camera camera = new Camera();
        readonly Timer settle = new Timer { Interval = 160 };
        readonly Part housing, floor, body, saddle, table, head, spindle, drum, tool, vise;
        readonly List<Part> work = new List<Part>();
        readonly List<Line3> path = new List<Line3>();
        ToolInfo current = new ToolInfo();                  // the tool in the spindle
        ToolInfo toolShown;
        double extraShown = double.NaN, spin, cost;
        P3 viseShown = new P3(double.NaN, 0, 0);
        bool pathStale = true, crisp, workChanged = true;
        int doneLine;
        Point mouse;
        string seen = "";

        static int C(int r, int g, int b) { return Mesh.Rgb(r, g, b); }
        static readonly int Light = C(214, 217, 220), Dark = C(58, 62, 70), Steel = C(168, 174, 182), Iron = C(104, 110, 120), Red = C(204, 34, 40), Black = C(38, 40, 46);

        public MillView()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.SizeAll;
            housing = new Part { Mesh = Housing(), Cutaway = true };
            floor = new Part { Mesh = Tray() };
            body = new Part { Mesh = Body() };
            saddle = new Part { Mesh = new Mesh().Box(-85, -78, -62, 85, 78, -40, Iron).Box(-120, -60, -40, 120, 60, -25, Dark) };
            table = new Part { Mesh = Table() };
            head = new Part { Mesh = Head() };
            spindle = new Part { Mesh = Nose() };
            drum = new Part { Mesh = Drum() };
            tool = new Part { Mesh = new Mesh() };
            vise = new Part { Mesh = new Mesh() };
            settle.Tick += delegate { settle.Stop(); crisp = true; Invalidate(); };
            Look("Work");
        }

        // ---- the parts, in millimetres. Table top = 0 ----

        static Mesh Housing()
        {
            var m = new Mesh();
            // Seen from above: straight back and sides, rounded front.
            double[] ring = { -430, 380, -430, -120, -330, -330, -170, -440, 0, -470, 170, -440, 330, -330, 430, -120, 430, 380, -430, 380 };
            m.Wall(-150, -60, Black, ring);
            m.Wall(-60, 660, Light, 330, -330, 430, -120, 430, 380, -430, 380, -430, -120, -330, -330);
            m.Wall(600, 660, Red, -330, -330, -170, -440, 0, -470, 170, -440, 330, -330);
            for (int i = 0; i + 3 < ring.Length; i += 2) m.Add(new V3(0, 0, 720), new V3(ring[i], ring[i + 1], 660), new V3(ring[i + 2], ring[i + 3], 660), Light);
            return m;
        }

        static Mesh Tray()
        {
            // The cabinet it stands on, with two doors in front.
            var m = new Mesh().Box(-400, -330, -790, 400, 360, -150, Red).Box(-400, -330, -810, 400, 360, -790, Black);
            m.Box(-385, -335, -770, -4, -330, -175, C(216, 44, 48)).Box(4, -335, -770, 385, -330, -175, C(216, 44, 48));
            m.Box(-34, -345, -500, -22, -335, -400, Black).Box(22, -345, -500, 34, -335, -400, Black);
            double[] r = { -430, 380, -430, -120, -330, -330, -170, -440, 0, -470, 170, -440, 330, -330, 430, -120, 430, 380 };
            for (int i = 2; i + 3 < r.Length; i += 2) m.Add(new V3(r[0], r[1], -149), new V3(r[i], r[i + 1], -149), new V3(r[i + 2], r[i + 3], -149), Black);
            return m;
        }

        static Mesh Body()
        {
            var m = new Mesh();
            m.Box(-150, -190, -150, 150, 330, -100, Dark);
            m.Box(-70, -165, -100, -42, 150, -62, Steel).Box(42, -165, -100, 70, 150, -62, Steel);
            m.Box(-105, 205, -100, 105, 330, 575, Dark);
            m.Box(-78, 190, -40, -46, 205, 560, Steel).Box(46, 190, -40, 78, 205, 560, Steel);
            m.Cylinder(0, 196, -40, 560, 9, C(196, 200, 206), 16);
            m.Box(-105, 205, 575, 105, 330, 600, Red);
            return m;
        }

        static Mesh Table()
        {
            var m = new Mesh();
            double x = TableX, s = 5.5;
            // Two T-slots, 11 mm wide and 90 mm apart, running along X.
            double[] y = { -TableY, -45 - s, -45 + s, 45 - s, 45 + s, TableY };
            for (int i = 0; i < 6; i += 2) m.Box(-x, y[i], -9, x, y[i + 1], 0, Steel);
            m.Box(-x, -TableY, -25, x, TableY, -9, C(120, 126, 134));
            m.Box(-x - 12, -50, -24, -x, 50, -4, Dark).Box(x, -50, -24, x + 12, 50, -4, Dark);
            m.Box(x + 12, -26, -30, x + 62, 26, 0, Black);
            return m;
        }

        // The head's zero is the spindle nose.
        static Mesh Head()
        {
            var m = new Mesh();
            m.Box(-92, 150, 10, 92, 190, 190, Iron);
            m.Box(-58, -52, 34, 58, 150, 150, Light);
            m.Box(-58.5, -52.5, 118, 58.5, 60, 132, Red);
            m.Cylinder(0, 0, 14, 34, 40, Iron, 32);
            m.Cylinder(0, 92, 150, 290, 50, Dark, 32);
            m.Cylinder(0, 92, 290, 302, 44, Black, 32);
            m.Cylinder(0, 0, 150, 176, 36, Black, 32);
            return m;
        }

        static Mesh Nose()
        {
            var m = new Mesh();
            m.Cylinder(0, 0, 0, 14, 27, Steel, 32);
            m.Box(-29, -5, 1, -25, 5, 13, Black).Box(25, -5, 1, 29, 5, 13, Black);
            return m;
        }

        static Mesh Drum()
        {
            var m = new Mesh();
            m.Cylinder(0, 0, 46, 74, 62, Red, 40).Cylinder(0, 0, 74, 100, 20, Dark);
            m.Box(16, 40, 78, 120, 80, 96, Iron);
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4, x = 46 * Math.Cos(a), y = 46 * Math.Sin(a);
                m.Cylinder(x, y, 28, 46, 13, Steel, 16).Cylinder(x, y, 2, 28, 3 + i % 3, C(206, 190, 120), 10);
            }
            return m;
        }

        /// <summary>Holder and end mill; the zero is the tip. The stripes make the turning visible.</summary>
        static Mesh Tool(ToolInfo t, double length)
        {
            var m = new Mesh();
            double r = t.Diameter / 2, point = Math.Min(t.Rise(r), length / 3), holder = Math.Max(12, length - 45);
            for (int i = 0; i < 16; i++)
                for (int k = 0; k < 8; k++)
                {
                    double z0 = point + (holder - point) * k / 8, z1 = point + (holder - point) * (k + 1) / 8, a = i * Math.PI / 8 + k * 0.45, b = a + Math.PI / 8;
                    int c = i % 8 < 4 ? C(226, 206, 128) : C(120, 104, 52);
                    m.Quad(new V3(r * Math.Cos(a), r * Math.Sin(a), z0), new V3(r * Math.Cos(b), r * Math.Sin(b), z0), new V3(r * Math.Cos(b + 0.45), r * Math.Sin(b + 0.45), z1), new V3(r * Math.Cos(a + 0.45), r * Math.Sin(a + 0.45), z1), c);
                    if (k > 0) continue;
                    // The end: flat, round or pointed.
                    for (int e = 0; e < 4; e++)
                    {
                        double ra = r * Math.Sin(e * Math.PI / 8), rb = r * Math.Sin((e + 1) * Math.PI / 8), ha = Math.Min(point, t.Rise(ra)), hb = Math.Min(point, t.Rise(rb));
                        m.Quad(new V3(ra * Math.Cos(b), ra * Math.Sin(b), ha), new V3(ra * Math.Cos(a), ra * Math.Sin(a), ha), new V3(rb * Math.Cos(a), rb * Math.Sin(a), hb), new V3(rb * Math.Cos(b), rb * Math.Sin(b), hb), t.Tip == Tip.Flat ? C(150, 134, 80) : c);
                    }
                }
            m.Cone(0, 0, holder, holder + 5, Math.Max(r + 2, 11), Math.Max(r + 4, 14), Iron);
            m.Cylinder(0, 0, holder + 5, Math.Max(holder + 6, length - 16), Math.Max(r + 4, 14), Iron);
            m.Cylinder(0, 0, Math.Max(holder + 6, length - 16), length, 21, Steel, 32);
            m.Box(-2, 13.4, holder + 6, 2, 15, Math.Max(holder + 7, length - 18), Black);
            return m;
        }

        /// <summary>A vise around the block, in table coordinates, or just a packing block when it wouldn't fit one.</summary>
        static Mesh Vise(Stock s, P3 at)
        {
            var m = new Mesh();
            double low = at.Z + s.Bottom, x = (s.X0 + s.X1) / 2 + at.X, y0 = s.Y0 + at.Y, y1 = s.Y1 + at.Y;
            if (low < 1) return m;
            if (y1 - y0 > 110 || low < 14) { m.Box(s.X0 + at.X + 3, y0 + 3, 0, s.X1 + at.X - 3, y1 - 3, low, Iron); return m; }
            double grip = Math.Max(low + 2, Math.Min(low + 9, at.Z + s.Lowest - 1.5)), w = Math.Min(60, Math.Max(35, (s.X1 - s.X0) / 2));
            m.Box(x - w, y0 - 30, 0, x + w, y1 + 34, 13, Dark);
            // Under a job that cuts right through, the stock rests on two strips with open space between.
            if (s.Lowest < s.Bottom - 0.01) m.Box(x - w, y0, 13, x + w, y0 + 4, low, Iron).Box(x - w, y1 - 4, 13, x + w, y1, low, Iron);
            else m.Box(x - w * 0.7, y0, 13, x + w * 0.7, y1, low, Iron);
            m.Box(x - w, y0 - 18, 13, x + w, y0 - 3, grip, Red).Box(x - w, y0 - 3, 13, x + w, y0, grip, Steel);
            m.Box(x - w, y1 + 3, 13, x + w, y1 + 22, grip, Red).Box(x - w, y1, 13, x + w, y1 + 3, grip, Steel);
            return m;
        }

        // ---- following the mill ----

        public IMill Mill
        {
            get { return mill; }
            set
            {
                var p = mill as PracticeMill; if (p != null) p.Moved = null;
                mill = value; anchor = mill.WorkZero; last = mill.Position;
                p = mill as PracticeMill; if (p != null) p.Moved = Swept;
                NewBlock();
            }
        }

        /// <summary>Puts a fresh block in the vise.</summary>
        public void NewBlock()
        {
            stock = Shape != null ? Shape.Copy() : Stock.For(Program, ToolDiameter);
            FindTool();
            if (mill != null) anchor = mill.WorkZero;
            pathStale = workChanged = true; doneLine = 0;
            Changed();
        }

        public ToolInfo CurrentTool { get { return current; } }

        /// <summary>The tool the program has asked for by the line the mill is on.</summary>
        void FindTool()
        {
            if (changesOf != Program) { changesOf = Program; changes = Program == null ? new Op[0] : Program.Ops.Where(o => o.Kind == OpKind.ToolChange).ToArray(); }
            int number = 0; bool idle = mill == null || mill.State == MillState.Ready || mill.State == MillState.Off;
            foreach (var o in changes)
            {
                if (number != 0 && (idle || o.Line > mill.CurrentLine)) break;
                number = o.Tool;
            }
            ToolInfo t;
            if (Program == null || !Program.Notes.Tools.TryGetValue(number, out t)) t = new ToolInfo { Number = number, Diameter = ToolDiameter };
            if (t.Number != current.Number || t.Diameter != current.Diameter || t.Tip != current.Tip) current = t;
            toolLine = mill == null ? 0 : mill.CurrentLine;
        }
        int toolLine;
        Program55 changesOf;
        Op[] changes = new Op[0];

        /// <summary>For display settings: draw again soon.</summary>
        public void Changed() { FindTool(); pathStale = true; crisp = false; seen = ""; Invalidate(); }

        void Swept(P3 a, P3 b)
        {
            if (stock == null || mill == null || mill.State == MillState.Ready || mill.State == MillState.Off) return;
            // From the work zero of this moment, because that is what the program's positions mean.
            if (toolLine != mill.CurrentLine) FindTool();
            stock.Cut(a - mill.WorkZero, b - mill.WorkZero, current);
        }

        /// <summary>Call this often. It draws only when something moved.</summary>
        public void Follow()
        {
            if (mill == null) return;
            P3 p = mill.Position;
            bool idle = mill.State == MillState.Ready || mill.State == MillState.Off;
            if (idle && (anchor - mill.WorkZero).Length > 1e-9)
            {
                anchor = mill.WorkZero; pathStale = true;
                if (stock != null && stock.Touched) NewBlock();
            }
            if (!(mill is PracticeMill) && mill.Homed && mill.State == MillState.Running) Swept(last, p);
            last = p;
            if (mill.Rpm != 0) spin += Math.Sign(mill.Rpm) * -(0.25 + Math.Min(0.45, Math.Abs(mill.Rpm) / 5000));
            if (toolLine != mill.CurrentLine) FindTool();
            string now = p.X.ToString("0.000") + p.Y.ToString("0.000") + p.Z.ToString("0.000") + mill.WorkZero.Z + mill.State + mill.CurrentLine + (mill.Rpm != 0 ? spin.ToString() : "") + mill.Travel.Z + mill.Homed;
            if (now == seen) return;
            seen = now; crisp = false; Invalidate();
        }

        public void Look(string from)
        {
            camera.Target = new V3(0, 0, 62);
            if (from == "Work") { camera.Yaw = -0.55; camera.Pitch = 0.46; camera.Distance = 540; }
            else if (from == "Machine") { camera.Yaw = -0.5; camera.Pitch = 0.2; camera.Distance = 2800; camera.Target = new V3(0, 0, -50); }
            else if (from == "Front") { camera.Yaw = 0; camera.Pitch = 0.06; camera.Distance = 760; }
            else if (from == "Side") { camera.Yaw = -Math.PI / 2; camera.Pitch = 0.06; camera.Distance = 760; }
            else if (from == "Top") { camera.Yaw = 0; camera.Pitch = 1.5; camera.Distance = 760; }
            crisp = false; Invalidate();
        }

        // ---- mouse ----

        protected override void OnMouseDown(MouseEventArgs e) { mouse = e.Location; Focus(); base.OnMouseDown(e); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int dx = e.X - mouse.X, dy = e.Y - mouse.Y;
            if (e.Button != MouseButtons.None && (dx != 0 || dy != 0))
            {
                if (e.Button == MouseButtons.Left && (ModifierKeys & Keys.Shift) == 0) { camera.Yaw -= dx * 0.008; camera.Pitch += dy * 0.008; }
                else
                {
                    camera.Update();
                    float k = (float)(camera.Distance / Math.Max(200, Math.Min(Width, Height * 1.3)) / 1.15);
                    camera.Target = camera.Target - camera.Right * (dx * k) + camera.Up * (dy * k);
                }
                moved = true; crisp = false; Invalidate();
            }
            mouse = e.Location;
            base.OnMouseMove(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            camera.Distance *= Math.Pow(0.88, e.Delta / 120.0);
            crisp = false; Invalidate();
            base.OnMouseWheel(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e) { Look("Work"); base.OnMouseDoubleClick(e); }

        // ---- drawing ----

        readonly List<int> pathLine = new List<int>();      // the program line of each piece of path
        int pathDone;                                       // pieces before this one are drawn as done

        void BuildPath()
        {
            path.Clear(); pathLine.Clear(); pathDone = 0;
            pathStale = false; doneLine = 0;
            if (Program == null || !ShowPath) return;
            int rapid = Theme.Now.Rapid.ToArgb() & 0xFFFFFF, cut = (Fits ? Theme.Now.Cut : Theme.Now.Bad).ToArgb() & 0xFFFFFF;
            Op first = null, end = null; var between = new List<P3>();
            Action put = () =>
            {
                if (first == null) return;
                path.Add(new Line3 { A = new V3(first.From.X, first.From.Y, first.From.Z + 0.15), B = new V3(end.To.X, end.To.Y, end.To.Z + 0.15), Dashed = first.Rapid, Faint = true, Color = first.Rapid ? rapid : cut });
                pathLine.Add(end.Line);
            };
            // CAM programs draw curves as thousands of tiny moves. Those that make a straight line in the picture become one piece.
            foreach (var o in Program.Ops)
            {
                if (o.Kind != OpKind.Move || !o.Drawable) continue;
                if (first != null && !o.Rapid && !first.Rapid && (o.From - end.To).Length < 1e-6 && Straight(first.From, o.To, end.To, between)) { between.Add(end.To); end = o; continue; }
                put(); first = end = o; between.Clear();
            }
            put();
        }

        /// <summary>True when every point is within 0.05 mm of the line from a to b, and the line isn't long.</summary>
        static bool Straight(P3 a, P3 b, P3 last, List<P3> points)
        {
            P3 d = b - a; double len2 = d.X * d.X + d.Y * d.Y + d.Z * d.Z;
            if (len2 > 25 || len2 < 1e-12 || points.Count > 60) return false;
            for (int i = points.Count; i >= 0; i--)
            {
                P3 q = (i == points.Count ? last : points[i]) - a;
                double t = Math.Max(0, Math.Min(1, (q.X * d.X + q.Y * d.Y + q.Z * d.Z) / len2)), x = q.X - d.X * t, y = q.Y - d.Y * t, z = q.Z - d.Z * t;
                if (x * x + y * y + z * z > 0.0025) return false;
            }
            return true;
        }

        /// <summary>Colours the path up to the line the mill is on. Only goes over the new part, because a program can have 100,000 moves.</summary>
        void ColourPath()
        {
            bool idle = mill.State == MillState.Ready || mill.State == MillState.Off;
            if (pathStale || (!idle && mill.CurrentLine < doneLine)) BuildPath();
            if (idle) return;
            doneLine = mill.CurrentLine;
            int done = Theme.Now.Good.ToArgb() & 0xFFFFFF;
            for (; pathDone < path.Count && pathLine[pathDone] < doneLine; pathDone++) { var l = path[pathDone]; l.Color = done; l.Faint = false; path[pathDone] = l; }
        }

        IList<Part> Place(out V3 work0)
        {
            P3 t = mill.Travel, p = mill.Homed ? mill.Position : new P3(t.X / 2, t.Y / 2, t.Z);
            V3 onTable = new V3(t.X / 2 - p.X, t.Y / 2 - p.Y, 0);          // the table goes the other way, so the tool ends up at p
            P3 zero = anchor - new P3(t.X / 2, t.Y / 2, 0);
            double extra = mill.State == MillState.Ready || mill.State == MillState.Off ? 0 : mill.WorkZero.Z - anchor.Z;   // a longer tool after a tool change
            double nose = p.Z + NoseAtBottom;
            if (toolShown != current || extraShown != extra) { tool.Mesh = Tool(current, Math.Max(25, NoseAtBottom + extra)); toolShown = current; extraShown = extra; }

            var list = new List<Part> { body, saddle, table, tool };
            bool above = camera.Pitch > 1.25;                              // from straight above, the head would only hide the work
            if (!above) { list.Add(head); list.Add(spindle); }
            saddle.At = new V3(0, onTable.Y, 0); table.At = onTable;
            head.At = spindle.At = new V3(0, 0, nose); tool.At = new V3(0, 0, nose - Math.Max(25, NoseAtBottom + extra));
            spindle.Spin = tool.Spin = spin;
            if (Changer && !above) { drum.At = new V3(-128, 10, nose); list.Add(drum); }
            if (ShowHousing) { list.Add(floor); list.Add(housing); }
            work0 = onTable + new V3(zero.X, zero.Y, zero.Z);
            if (stock != null)
            {
                var meshes = stock.Meshes;
                while (work.Count < meshes.Count) work.Add(new Part());
                for (int i = 0; i < meshes.Count; i++) { work[i].Mesh = meshes[i]; work[i].At = work0; list.Add(work[i]); }
                if (workChanged || (viseShown - zero).Length > 1e-9 || double.IsNaN(viseShown.X)) { vise.Mesh = Vise(stock, zero); viseShown = zero; }
                workChanged = false;
                vise.At = onTable; list.Add(vise);
            }
            return list;
        }

        /// <summary>Where the drawn tool tip is on the drawn work. The tests compare this with the mill's own position.</summary>
        public P3 TipOnWork()
        {
            V3 work0; Place(out work0);
            V3 d = tool.At - work0;
            return new P3(d.X, d.Y, d.Z);
        }

        /// <summary>Draws the picture at any size. The window and the tests both use this.</summary>
        public Bitmap Render(int w, int h, int samples)
        {
            V3 work0;
            var parts = Place(out work0);
            ColourPath();
            var lines = new List<Line3>(path.Count + 24);
            foreach (var l in path) { var c = l; c.A = l.A + work0; c.B = l.B + work0; lines.Add(c); }
            Action<V3, V3, int> mark = (a, b, c) => lines.Add(new Line3 { A = work0 + a, B = work0 + b, Color = c, OnTop = true });
            mark(new V3(0, 0, 0), new V3(18, 0, 0), C(236, 64, 64)); mark(new V3(0, 0, 0), new V3(0, 18, 0), C(48, 176, 84)); mark(new V3(0, 0, 0), new V3(0, 0, 18), C(66, 128, 246));
            if (!Fits)
            {
                // Where the tool can reach, drawn on the table, to show how far the program sticks out.
                P3 t = mill.Travel; V3 o = table.At + new V3(-t.X / 2, -t.Y / 2, 0);
                V3[] k = { o, o + new V3(t.X, 0, 0), o + new V3(t.X, t.Y, 0), o + new V3(0, t.Y, 0) };
                V3 up = new V3(0, 0, t.Z); int grey = Theme.Now.Muted.ToArgb() & 0xFFFFFF;
                for (int i = 0; i < 4; i++)
                {
                    lines.Add(new Line3 { A = k[i], B = k[(i + 1) % 4], Color = grey }); lines.Add(new Line3 { A = k[i] + up, B = k[(i + 1) % 4] + up, Color = grey }); lines.Add(new Line3 { A = k[i], B = k[i] + up, Color = grey });
                }
            }
            return renderer.Draw(w, h, samples, camera, parts, lines, Theme.Now.SkyTop, Theme.Now.SkyBottom);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (mill == null || Width < 40 || Height < 40) { g.Clear(Theme.Now.SkyBottom); return; }
            // Smooth edges cost four times the work: always when still, and while moving only if this PC keeps up.
            bool smooth = crisp || cost < 9;
            var clock = Stopwatch.StartNew();
            var picture = Render(Width, Height, smooth ? 2 : 1);
            double ms = clock.Elapsed.TotalMilliseconds; if (smooth) ms /= 3.2;
            cost = cost == 0 ? ms : cost * 0.8 + ms * 0.2;
            g.DrawImageUnscaled(picture, 0, 0);
            if (!smooth) { settle.Stop(); settle.Start(); }
            if (!moved) Plate(g, "Drag to turn, right-drag to move, wheel to zoom", Font, Theme.Px(10), Height - Font.Height - Theme.Px(20), Theme.Now.Text);
            if (!mill.Homed) Plate(g, "Not homed. This isn't the mill's true position.", Theme.Bold, 10, 10, Theme.Now.Bad);
        }

        static void Plate(Graphics g, string text, Font font, int x, int y, Color color)
        {
            var size = TextRenderer.MeasureText(text, font);
            var r = new Rectangle(x, y, size.Width + 12, size.Height + 8);
            using (var b = new SolidBrush(Color.FromArgb(230, Theme.Now.Card))) g.FillRectangle(b, r);
            TextRenderer.DrawText(g, text, font, r, color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }

        protected override void Dispose(bool disposing) { if (disposing) settle.Dispose(); base.Dispose(disposing); }
    }
}
