using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Mill55
{
    /// <summary>The colours of the light and dark look, and the few controls Windows Forms can't colour itself.</summary>
    public class Theme
    {
        public bool IsDark;
        public Color Back, Card, Field, Line, Text, Muted, Accent, OnAccent, Mark, Go, OnGo, Good, Bad, Stop, StopHover, Hover, Select, Cut, Rapid, SkyTop, SkyBottom;

        /// <summary>How much bigger than normal Windows is set to show things. 1.5 for 150%.</summary>
        static readonly float Zoom = ReadZoom();
        static float ReadZoom() { using (var g = Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(1, g.DpiX / 96); }
        public static int Px(int n) { return (int)Math.Round(n * Zoom); }

        static Color H(int rgb) { return Color.FromArgb(255, rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255); }

        public static readonly Theme Light = new Theme
        {
            Back = H(0xEEF1F4), Card = H(0xFFFFFF), Field = H(0xF3F5F8), Line = H(0xD3DAE1), Text = H(0x1F2A33), Muted = H(0x5A6771), Accent = H(0x1F2A33), OnAccent = Color.White, Mark = H(0xD9482B),
            Go = H(0x17803D), OnGo = Color.White, Good = H(0x17803D), Bad = H(0xC62828), Stop = H(0xD31A1A), StopHover = H(0xB51212), Hover = H(0xE4E9EE), Select = H(0xDFE6ED),
            Cut = H(0x0B5CC4), Rapid = H(0xA86A12), SkyTop = H(0xDCE4EB), SkyBottom = H(0xF7F9FA)
        };
        public static readonly Theme Dark = new Theme
        {
            IsDark = true,
            Back = H(0x131A20), Card = H(0x1C262E), Field = H(0x25313A), Line = H(0x35444F), Text = H(0xE9EDF3), Muted = H(0x9DABB7), Accent = H(0xA9C1D3), OnAccent = H(0x131A20), Mark = H(0xE8623F),
            Go = H(0x35C46B), OnGo = H(0x04160B), Good = H(0x35C46B), Bad = H(0xFF7B72), Stop = H(0xDC2626), StopHover = H(0xF04040), Hover = H(0x2F3D48), Select = H(0x2E404E),
            Cut = H(0x5CB2FF), Rapid = H(0xE6AC4A), SkyTop = H(0x2A3741), SkyBottom = H(0x11171C)
        };

        public static Theme Now = Light;
        public static readonly Font Normal = new Font("Segoe UI", 9.5f), Bold = new Font("Segoe UI Semibold", 9.5f), Small = new Font("Segoe UI", 8.5f), Title = new Font("Segoe UI Semibold", 10.5f);

        /// <summary>Colours a control and everything in it. A control's Tag picks the text colour: "muted" or "own" (left alone).</summary>
        public static void Apply(Control c, Color behind)
        {
            string tag = c.Tag as string;
            if (c is Card) behind = Now.Card;
            if (tag != "own")
            {
                bool field = c is TextBoxBase || c is ListBox || c is ComboBox;
                c.BackColor = field ? Now.Field : behind;
                c.ForeColor = tag == "muted" ? Now.Muted : Now.Text;
                if (field) DarkBars(c);
            }
            foreach (Control k in c.Controls) Apply(k, tag == "own" ? c.BackColor : behind);
            c.Invalidate();
        }

        public static GraphicsPath Round(RectangleF r, float d)
        {
            var p = new GraphicsPath();
            d = Math.Max(1, Math.Min(d, Math.Min(r.Width, r.Height)));
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr window, string app, string ids);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        // Both are cosmetic, and older Windows versions don't have them.
        static void DarkBars(Control c)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            try { SetWindowTheme(c.Handle, Now.IsDark ? "DarkMode_Explorer" : "Explorer", null); } catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
        }

        public static void TitleBar(Form f)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            int on = Now.IsDark ? 1 : 0;
            try { if (DwmSetWindowAttribute(f.Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref on, 4); } catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
        }
    }

    /// <summary>The spindle and cutter from the project's logo, drawn so it stays sharp at any size.</summary>
    public class LogoMark : Control
    {
        public LogoMark() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); TabStop = false; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = Math.Min(Width / 50f, Height / 118f), x = Width / 2f;
            Color ink = Theme.Now.Text;
            Action<float, float, float, float, Color> block = (half, y0, y1, round, c) => { using (var p = Theme.Round(new RectangleF(x - half * k, y0 * k, 2 * half * k, (y1 - y0) * k), round * k)) using (var b = new SolidBrush(c)) g.FillPath(b, p); };
            block(18, 0, 44, 13, ink); block(24.8f, 44.8f, 54.5f, 5, Theme.Now.Mark); block(12, 55, 73.5f, 7, ink); block(8, 74, 82.5f, 4, ink); block(4, 83, 117, 5, Theme.Now.Muted);
            using (var b = new SolidBrush(BackColor)) for (int i = 0; i < 3; i++) g.FillRectangle(b, x - 14 * k, (11 + 9 * i) * k, 28 * k, 2.4f * k);
            using (var pen = new Pen(BackColor, 1.8f * k)) for (int i = 0; i < 3; i++) g.DrawLine(pen, x - 4.5f * k, (91.5f + 8 * i) * k, x + 4.5f * k, (87 + 8 * i) * k);
        }
    }

    public enum Look { Plain, Accent, Go, Stop }

    public class FlatButton : Button
    {
        public Look Look;
        bool over, down;

        public FlatButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
        }

        protected override void OnMouseEnter(EventArgs e) { over = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { over = down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        public override Size GetPreferredSize(Size s)
        {
            var t = TextRenderer.MeasureText(Text, Font);
            return new Size(t.Width + Padding.Horizontal + Theme.Px(12), t.Height + Padding.Vertical + Theme.Px(8));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var n = Theme.Now;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = Look == Look.Accent ? n.Accent : Look == Look.Go ? n.Go : Look == Look.Stop ? n.Stop : n.Field;
            Color text = Look == Look.Accent ? n.OnAccent : Look == Look.Go ? n.OnGo : Look == Look.Stop ? Color.White : n.Text;
            if (!Enabled) { fill = n.Field; text = Mix(n.Muted, n.Field, 0.45); }
            else if (over) fill = Look == Look.Stop ? n.StopHover : Look == Look.Plain ? n.Hover : Mix(fill, n.IsDark ? Color.White : Color.Black, 0.12);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var p = Theme.Round(r, 12))
            using (var b = new SolidBrush(fill))
            using (var pen = new Pen(Focused && Enabled ? n.Accent : Look == Look.Plain || !Enabled ? n.Line : fill, Focused && Enabled ? 1.8f : 1))
            { g.FillPath(b, p); g.DrawPath(pen, p); }
            if (Focused && Look != Look.Plain && Enabled)
                using (var p = Theme.Round(new RectangleF(3, 3, Width - 6.5f, Height - 6.5f), 9)) using (var pen = new Pen(text, 1)) g.DrawPath(pen, p);
            var at = ClientRectangle; if (down) at.Offset(0, 1);
            TextRenderer.DrawText(g, Text, Font, at, text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }

        public static Color Mix(Color a, Color b, double k) { return Color.FromArgb((int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k)); }
    }

    /// <summary>A rounded panel.</summary>
    public class Card : Panel
    {
        public Card() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); Padding = new Padding(Theme.Px(12), Theme.Px(8), Theme.Px(12), Theme.Px(10)); Margin = new Padding(0, 0, 0, Theme.Px(8)); }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Now.Back);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 14))
            using (var b = new SolidBrush(Theme.Now.Card)) using (var pen = new Pen(Theme.Now.Line)) { e.Graphics.FillPath(b, p); e.Graphics.DrawPath(pen, p); }
        }
    }

    /// <summary>A row of choices with one picked.</summary>
    public class Choice : Control
    {
        readonly string[] items; int picked;
        public event EventHandler Picked;

        public Choice(params string[] items)
        {
            this.items = items; Font = Theme.Normal; TabStop = true; Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Size = GetPreferredSize(Size.Empty);
        }

        public int SelectedIndex
        {
            get { return picked; }
            set { value = Math.Max(0, Math.Min(items.Length - 1, value)); if (value == picked) return; picked = value; Invalidate(); if (Picked != null) Picked(this, EventArgs.Empty); }
        }

        public override Size GetPreferredSize(Size s) { return new Size(items.Sum(i => TextRenderer.MeasureText(i, Font).Width + Theme.Px(14)) + Theme.Px(6), Font.Height + Theme.Px(15)); }

        RectangleF Slot(int i)
        {
            float all = items.Sum(t => TextRenderer.MeasureText(t, Font).Width + (float)Theme.Px(14)), x = 3, room = Width - 7;
            for (int k = 0; k < i; k++) x += (TextRenderer.MeasureText(items[k], Font).Width + Theme.Px(14)) * room / all;
            return new RectangleF(x, 3, (TextRenderer.MeasureText(items[i], Font).Width + Theme.Px(14)) * room / all, Height - 7);
        }

        protected override void OnMouseDown(MouseEventArgs e) { Focus(); for (int i = 0; i < items.Length; i++) if (Slot(i).Contains(e.X, Height / 2)) SelectedIndex = i; base.OnMouseDown(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Left) SelectedIndex--; else if (e.KeyCode == Keys.Right) SelectedIndex++; base.OnKeyDown(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var n = Theme.Now;
            g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 12))
            using (var b = new SolidBrush(n.Field)) using (var pen = new Pen(Focused ? n.Accent : n.Line)) { g.FillPath(b, p); g.DrawPath(pen, p); }
            for (int i = 0; i < items.Length; i++)
            {
                var r = Slot(i);
                if (i == picked) using (var p = Theme.Round(r, 9)) using (var b = new SolidBrush(Enabled ? n.Accent : n.Line)) g.FillPath(b, p);
                TextRenderer.DrawText(g, items[i], Font, Rectangle.Round(r), i == picked && Enabled ? n.OnAccent : Enabled ? n.Text : n.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
        }
    }

    /// <summary>A checkbox drawn as a switch.</summary>
    public class Switch : CheckBox
    {
        public Switch() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); AutoSize = true; Cursor = Cursors.Hand; }
        public override Size GetPreferredSize(Size s) { var t = TextRenderer.MeasureText(Text, Font); return new Size(t.Width + Theme.Px(44), t.Height + Theme.Px(8)); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var n = Theme.Now;
            g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = Theme.Px(100) / 100f, y = (Height - 18 * k) / 2;
            using (var p = Theme.Round(new RectangleF(1, y, 33 * k, 17 * k), 17 * k)) using (var b = new SolidBrush(!Enabled ? n.Line : Checked ? n.Accent : FlatButton.Mix(n.Muted, n.Card, 0.3))) g.FillPath(b, p);
            using (var b = new SolidBrush(Checked ? n.OnAccent : n.Card)) g.FillEllipse(b, (Checked ? 19 : 3) * k, y + 2.5f * k, 12 * k, 12 * k);
            if (Focused) using (var p = Theme.Round(new RectangleF(0, y - 1.5f, 33 * k + 2.5f, 17 * k + 3), 20 * k)) using (var pen = new Pen(n.Accent)) g.DrawPath(pen, p);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(Theme.Px(38), 0, Width - Theme.Px(38), Height), Enabled ? n.Text : n.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
    }

    public class Slider : Control
    {
        public int Minimum = 0, Maximum = 100, Step = 5;
        int value;
        public event EventHandler ValueChanged;
        public Slider() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true); TabStop = true; Height = Theme.Px(26); Cursor = Cursors.Hand; }
        public int Value
        {
            get { return value; }
            set { value = Math.Max(Minimum, Math.Min(Maximum, value)); if (value == this.value) return; this.value = value; Invalidate(); if (ValueChanged != null) ValueChanged(this, EventArgs.Empty); }
        }
        void At(int x) { Value = (int)Math.Round((Minimum + (Maximum - Minimum) * (x - 9.0) / (Width - 18)) / Step) * Step; }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); if (e.Button == MouseButtons.Left) At(e.X); base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (e.Button == MouseButtons.Left) At(e.X); base.OnMouseMove(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Left) Value -= Step; else if (e.KeyCode == Keys.Right) Value += Step; base.OnKeyDown(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var n = Theme.Now;
            g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            float y = Height / 2f, x = 9 + (Width - 18f) * (value - Minimum) / (Maximum - Minimum);
            using (var pen = new Pen(n.Line, 4) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(pen, 9, y, Width - 9, y);
            using (var pen = new Pen(n.Accent, 4) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(pen, 9, y, x, y);
            using (var b = new SolidBrush(n.Accent)) g.FillEllipse(b, x - 8, y - 8, 16, 16);
            using (var b = new SolidBrush(n.Card)) g.FillEllipse(b, x - 4, y - 4, 8, 8);
            if (Focused) using (var pen = new Pen(n.Text)) g.DrawEllipse(pen, x - 8, y - 8, 16, 16);
        }
    }

    /// <summary>A number with minus and plus buttons. Typed values count when the field is left or Enter is pressed.</summary>
    public class NumberBox : TableLayoutPanel
    {
        readonly TextBox box = new TextBox { BorderStyle = BorderStyle.None, TextAlign = HorizontalAlignment.Center, Dock = DockStyle.Fill, Margin = new Padding(Theme.Px(3), Theme.Px(8), Theme.Px(3), 0) };
        readonly double min, max, step; double value;
        public event EventHandler ValueChanged;
        public NumberBox(double min, double max, double step, double start, int width)
        {
            this.min = min; this.max = max; this.step = step; value = start;
            ColumnCount = 3; RowCount = 1; Width = width; Height = Theme.Px(34); Margin = new Padding(Theme.Px(3));
            ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(32))); ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(32)));
            RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var less = new FlatButton { Text = "\u2212", Dock = DockStyle.Fill, Margin = Padding.Empty }; var more = new FlatButton { Text = "+", Dock = DockStyle.Fill, Margin = Padding.Empty };
            less.Click += delegate { Take(); Value = value - step; }; more.Click += delegate { Take(); Value = value + step; };
            Controls.Add(less, 0, 0); Controls.Add(box, 1, 0); Controls.Add(more, 2, 0);
            box.Leave += delegate { Take(); };
            box.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter) { Take(); e.SuppressKeyPress = true; } };
            Show(value);
        }
        void Show(double v) { box.Text = v.ToString("0.##", CultureInfo.CurrentCulture); }
        void Take() { double v; if (double.TryParse(box.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out v) && !double.IsNaN(v)) Value = v; else Show(value); }
        public double Value
        {
            get { Take(); return value; }
            set { value = Math.Max(min, Math.Min(max, value)); bool changed = value != this.value; this.value = value; Show(value); if (changed && ValueChanged != null) ValueChanged(this, EventArgs.Empty); }
        }
    }

    public class ProgressLine : Control
    {
        double value;
        public ProgressLine() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        public double Value { get { return value; } set { if (Math.Abs(value - this.value) < 0.0005) return; this.value = value; Invalidate(); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            float y = Height / 2f;
            using (var pen = new Pen(Theme.Now.Line, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(pen, 4, y, Width - 5, y);
            if (value > 0) using (var pen = new Pen(Theme.Now.Good, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(pen, 4, y, 4 + (Width - 9) * (float)value, y);
        }
    }

    /// <summary>The program, with line numbers, coloured words and the running line marked.</summary>
    public class ProgramList : ListBox
    {
        public ProgramList() { DrawMode = DrawMode.OwnerDrawFixed; BorderStyle = BorderStyle.None; IntegralHeight = false; Font = new Font("Consolas", 10f); ItemHeight = Font.Height + 4; }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); ItemHeight = Font.Height + 4; }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            var n = Theme.Now; bool on = (e.State & DrawItemState.Selected) != 0;
            using (var b = new SolidBrush(on ? n.Select : n.Field)) e.Graphics.FillRectangle(b, e.Bounds);
            if (on) using (var b = new SolidBrush(n.Mark)) e.Graphics.FillRectangle(b, e.Bounds.X, e.Bounds.Y, 3, e.Bounds.Height);
            const TextFormatFlags f = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;
            int cell = TextRenderer.MeasureText(e.Graphics, "0000000000", Font, Size.Empty, f).Width / 10, x = e.Bounds.X + 6;
            TextRenderer.DrawText(e.Graphics, (e.Index + 1).ToString().PadLeft(4), Font, new Rectangle(x, e.Bounds.Y, cell * 5, e.Bounds.Height), n.Muted, f);
            x += cell * 6;
            foreach (var w in Words(Items[e.Index].ToString()))
            {
                char c = char.ToUpperInvariant(w[0]);
                Color k = c == '(' || c == ';' || c == '%' ? n.Muted : c == 'G' ? n.Cut : c == 'M' || c == 'T' ? n.Good : c == 'F' || c == 'S' ? n.Rapid : n.Text;
                if (x > e.Bounds.Right) break;
                TextRenderer.DrawText(e.Graphics, w, Font, new Rectangle(x, e.Bounds.Y, e.Bounds.Right - x, e.Bounds.Height), k, f);
                x += cell * w.Length;
            }
        }

        static IEnumerable<string> Words(string s)
        {
            int i = 0;
            while (i < s.Length)
            {
                int j = i + 1;
                if (s[i] == '(') { while (j < s.Length && s[j - 1] != ')') j++; }
                else if (s[i] == ';') j = s.Length;
                else while (j < s.Length && !char.IsLetter(s[j]) && s[j] != '(' && s[j] != ';') j++;
                yield return s.Substring(i, j - i);
                i = j;
            }
        }
    }
}
