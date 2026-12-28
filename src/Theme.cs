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
        public Color Card, Field, Key, KeyEdge, Line, Text, Muted, Accent, OnAccent, Mark, Go, OnGo, Good, Bad, Stop, StopHover, Select, Cut, Rapid, SkyTop, SkyBottom;

        /// <summary>How much bigger than normal Windows is set to show things. 1.5 for 150%.</summary>
        static readonly float Zoom = ReadZoom();
        static float ReadZoom() { using (var g = Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(1, g.DpiX / 96); }
        public static int Px(int n) { return (int)Math.Round(n * Zoom); }

        static Color H(int rgb) { return Color.FromArgb(255, rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255); }

        // The greys follow the mill's own paint. Bright colours are kept for things that need a look: Start, Stop, faults and the running line.
        public static readonly Theme Light = new Theme
        {
            Card = H(0xE6E7E4), Field = H(0xF8F8F6), Key = H(0xF3F3F1), KeyEdge = H(0xA6A9A4), Line = H(0xBFC2BD), Text = H(0x1D1F1D), Muted = H(0x565A55), Accent = H(0x2E312E), OnAccent = H(0xF8F8F6), Mark = H(0xD9482B),
            Go = H(0x1E7A3C), OnGo = Color.White, Good = H(0x1E7A3C), Bad = H(0xB3261E), Stop = H(0xC4161C), StopHover = H(0xA81016), Select = H(0xDADCD7),
            Cut = H(0x0B5CC4), Rapid = H(0x96590B), SkyTop = H(0xD3D6D2), SkyBottom = H(0xEFF0ED)
        };
        public static readonly Theme Dark = new Theme
        {
            IsDark = true,
            Card = H(0x2A2C2A), Field = H(0x1D1F1D), Key = H(0x3A3D3A), KeyEdge = H(0x121312), Line = H(0x141514), Text = H(0xE8E9E5), Muted = H(0xA7ABA5), Accent = H(0xDADCD7), OnAccent = H(0x1D1F1D), Mark = H(0xF06A45),
            Go = H(0x2F9E55), OnGo = H(0x04140A), Good = H(0x4CC274), Bad = H(0xFF8A80), Stop = H(0xC9252A), StopHover = H(0xDE3B3F), Select = H(0x3A3D3A),
            Cut = H(0x6DB3F2), Rapid = H(0xDDA44C), SkyTop = H(0x3A3D3B), SkyBottom = H(0x1B1D1C)
        };
        // The position readout looks the same in both, like the display on a machine.
        public static readonly Color Display = H(0x181A18), DisplayText = H(0xF4F5F0), DisplayMuted = H(0x9CA19A), DisplayKey = H(0x353835);

        public static Theme Now = Light;
        public static readonly Font Normal = new Font("Segoe UI", 9.5f), Bold = new Font("Segoe UI Semibold", 9.5f), Small = new Font("Segoe UI", 8.5f), Title = Din(10.5f, FontStyle.Bold);

        /// <summary>The lettering used on machine panels. It comes with Windows 10 and 11.</summary>
        public static Font Din(float size, FontStyle style = FontStyle.Regular)
        {
            var f = new Font("Bahnschrift", size, style);
            return f.Name == "Bahnschrift" ? f : new Font("Segoe UI", size, style);
        }

        /// <summary>Colours a control and everything in it. A control's Tag picks its colours: "muted" for quieter text, "field" for the surround of a text field, "lines" for a grid whose gaps show as thin lines, "own" to leave it alone.</summary>
        public static void Apply(Control c, Color behind)
        {
            string tag = c.Tag as string;
            if (tag != "own")
            {
                bool field = c is TextBoxBase || c is ListBox || c is ComboBox;
                c.BackColor = field || tag == "field" ? Now.Field : tag == "lines" ? Now.Line : behind;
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

    public enum Look { Plain, Accent, Go, Stop, Display }

    /// <summary>A key with a darker lower edge, which sinks when pressed.</summary>
    public class FlatButton : Button
    {
        public Look Look;
        public string Note;                 // small text under the main text
        public int? Arrow;                  // degrees: a small arrow above, beside or below the text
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

        public override Size GetPreferredSize(Size s) { return new Size(TextRenderer.MeasureText(Text, Font).Width + Theme.Px(20), Theme.Px(30)); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var n = Theme.Now;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool dark = Look == Look.Display;
            Color fill = Look == Look.Accent ? n.Accent : Look == Look.Go ? n.Go : Look == Look.Stop ? n.Stop : dark ? Theme.DisplayKey : n.Key;
            Color text = Look == Look.Accent ? n.OnAccent : Look == Look.Go ? n.OnGo : Look == Look.Stop ? Color.White : dark ? Theme.DisplayText : n.Text;
            Color edge = Look == Look.Plain ? n.KeyEdge : dark ? Color.Black : Mix(fill, Color.Black, 0.35);
            if (!Enabled) { fill = dark ? Theme.Display : n.Card; text = Mix(dark ? Theme.DisplayMuted : n.Muted, fill, 0.35); edge = dark ? Theme.DisplayKey : n.IsDark ? n.Key : n.Line; }
            else if (over) fill = Look == Look.Stop ? n.StopHover : Mix(fill, n.IsDark || dark ? Color.White : Color.Black, 0.07);
            int lip = Enabled && !down ? 1 : 0;
            using (var p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Theme.Px(5))) using (var b = new SolidBrush(edge)) g.FillPath(b, p);
            using (var p = Theme.Round(new RectangleF(1.5f, 1.5f, Width - 3, Height - 3 - lip), Theme.Px(4))) using (var b = new SolidBrush(fill)) g.FillPath(b, p);
            if (Focused && Enabled)
                using (var p = Theme.Round(new RectangleF(3.5f, 3.5f, Width - 7, Height - 8), Theme.Px(3))) using (var pen = new Pen(text, 1)) g.DrawPath(pen, p);
            var at = ClientRectangle; at.Height -= lip; if (down) at.Offset(0, 1);
            const TextFormatFlags f = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
            if (Arrow.HasValue)
            {
                double a = Arrow.Value * Math.PI / 180; int dx = (int)Math.Round(Math.Cos(a)), dy = -(int)Math.Round(Math.Sin(a));
                bool alone = Text.Length == 0;
                float k = Theme.Px(4), x = at.X + at.Width / 2f + (alone ? 0 : dx * Theme.Px(19)), y = at.Y + at.Height / 2f + (alone ? 0 : dy * Theme.Px(12));
                using (var b = new SolidBrush(text)) g.FillPolygon(b, new[] { new PointF(x + dx * k, y + dy * k), new PointF(x + dy * k, y + dx * k), new PointF(x - dy * k, y - dx * k) });
                at.Offset(-dx * Theme.Px(4), -dy * Theme.Px(5));
            }
            if (Note != null)
            {
                int h = Font.Height, top = at.Y + (at.Height - h - Theme.Small.Height) / 2;
                TextRenderer.DrawText(g, Note, Theme.Small, new Rectangle(at.X, top + h, at.Width, Theme.Small.Height), text, f);
                at = new Rectangle(at.X, top, at.Width, h);
            }
            TextRenderer.DrawText(g, Text, Font, at, text, f);
        }

        public static Color Mix(Color a, Color b, double k) { return Color.FromArgb((int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k)); }
    }

    /// <summary>A number with every digit in its own place, so it doesn't shiver while it counts.</summary>
    public class Digits : Control
    {
        /// <summary>The room for one digit. Measured as a row of ten, because measuring one alone can come out twice too wide on Windows.</summary>
        public static int Cell(Font font)
        {
            int widest = 0;
            for (char c = '0'; c <= '9'; c++) widest = Math.Max(widest, TextRenderer.MeasureText(new string(c, 10), font, new Size(9999, 999), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width);
            return (widest + 9) / 10;
        }

        public Digits() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); TabStop = false; Margin = Padding.Empty; Tag = "own"; }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor);
            const TextFormatFlags f = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter;
            int cell = Cell(Font);
            int x = Width;
            for (int i = Text.Length - 1; i >= 0; i--)
            {
                int w = Text[i] == '.' || Text[i] == ',' ? cell / 2 : cell; x -= w;
                TextRenderer.DrawText(g, Text[i] == '-' ? "\u2212" : Text[i].ToString(), Font, new Rectangle(x - 2, 0, w + 4, Height), ForeColor, f);
            }
        }
    }

    /// <summary>A row of choices with one picked.</summary>
    public class Choice : Control
    {
        string[] items; int picked;
        public bool Tabs;                   // words with a line under the picked one, instead of keys
        public event EventHandler Picked;

        public Choice(params string[] items)
        {
            this.items = items; Font = Theme.Normal; TabStop = true; Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Size = GetPreferredSize(Size.Empty);
        }

        /// <summary>Other words for the same number of choices.</summary>
        public void Rename(params string[] words) { items = words; Size = GetPreferredSize(Size.Empty); Invalidate(); }

        public int SelectedIndex
        {
            get { return picked; }
            set { value = Math.Max(0, Math.Min(items.Length - 1, value)); if (value == picked) return; picked = value; Invalidate(); if (Picked != null) Picked(this, EventArgs.Empty); }
        }

        public override Size GetPreferredSize(Size s) { return new Size(items.Sum(i => TextRenderer.MeasureText(i, Font).Width + Theme.Px(14)) + 2, Theme.Px(30)); }

        RectangleF Slot(int i)
        {
            float all = items.Sum(t => TextRenderer.MeasureText(t, Font).Width + (float)Theme.Px(14)), x = 1, room = Width - 2;
            for (int k = 0; k < i; k++) x += (TextRenderer.MeasureText(items[k], Font).Width + Theme.Px(14)) * room / all;
            return new RectangleF(x, 0, (TextRenderer.MeasureText(items[i], Font).Width + Theme.Px(14)) * room / all, Height);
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
            g.Clear(BackColor);
            const TextFormatFlags f = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
            if (!Tabs)
            {
                using (var b = new SolidBrush(Enabled ? n.Key : n.Card)) g.FillRectangle(b, 0, 0, Width - 1, Height - 1);
                using (var pen = new Pen(Enabled ? n.KeyEdge : n.IsDark ? n.Key : n.Line)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
            for (int i = 0; i < items.Length; i++)
            {
                var r = Rectangle.Round(Slot(i)); bool on = i == picked;
                Color text = !Enabled ? FlatButton.Mix(n.Muted, n.Card, 0.35) : Tabs ? (on ? n.Text : n.Muted) : on ? n.OnAccent : n.Text;
                if (Tabs) { if (on) using (var b = new SolidBrush(n.Mark)) g.FillRectangle(b, r.X + Theme.Px(7), Height - Theme.Px(3), r.Width - Theme.Px(14), Theme.Px(3)); }
                else if (on && Enabled) using (var b = new SolidBrush(n.Accent)) g.FillRectangle(b, r.X, 1, r.Width, Height - 2);
                else if (i > 0 && i != picked + 1) using (var pen = new Pen(n.IsDark ? n.Card : n.Line)) g.DrawLine(pen, r.X, 1, r.X, Height - 2);
                TextRenderer.DrawText(g, items[i], Font, r, text, f);
                if (on && Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(r, -Theme.Px(3), -Theme.Px(4)), text, Tabs ? BackColor : n.Accent);
            }
        }
    }

    /// <summary>A checkbox in the app's colours.</summary>
    public class Tick : CheckBox
    {
        public Tick() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); AutoSize = true; Cursor = Cursors.Hand; }
        public override Size GetPreferredSize(Size s) { return new Size(TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.Px(26), Theme.Px(30)); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var n = Theme.Now;
            g.Clear(BackColor);
            int d = Theme.Px(15), y = (Height - d) / 2;
            using (var b = new SolidBrush(!Enabled ? n.Card : Checked ? n.Accent : n.Field)) g.FillRectangle(b, 0, y, d, d);
            using (var pen = new Pen(!Enabled ? n.IsDark ? n.Key : n.Line : Checked ? n.Accent : n.IsDark ? n.Muted : n.KeyEdge)) g.DrawRectangle(pen, 0, y, d, d);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Checked) using (var pen = new Pen(Enabled ? n.OnAccent : n.Muted, Theme.Px(2))) g.DrawLines(pen, new[] { new PointF(d * 0.22f, y + d * 0.52f), new PointF(d * 0.43f, y + d * 0.73f), new PointF(d * 0.8f, y + d * 0.28f) });
            var r = new Rectangle(Theme.Px(22), 0, Width - Theme.Px(22), Height);
            TextRenderer.DrawText(g, Text, Font, r, Enabled ? n.Text : n.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            if (Focused && ShowFocusCues) { int h = Font.Height + 2; ControlPaint.DrawFocusRectangle(g, new Rectangle(r.X - 2, (Height - h) / 2, r.Width, h), n.Text, BackColor); }
        }
    }

    /// <summary>A slider with a mark every ten percent and a longer one at 100.</summary>
    public class Slider : Control
    {
        public int Minimum = 0, Maximum = 100, Step = 5;
        int value;
        public event EventHandler ValueChanged;
        public Slider() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true); TabStop = true; Height = Theme.Px(30); Cursor = Cursors.Hand; }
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
            float y = Theme.Px(10), x = Place(value);
            using (var pen = new Pen(n.Muted)) for (int v = Minimum; v <= Maximum; v += 10) { float t = (float)Math.Round(Place(v)); g.DrawLine(pen, t, Theme.Px(20), t, Theme.Px(v == 100 ? 28 : 24)); }
            using (var b = new SolidBrush(n.IsDark ? n.Muted : n.KeyEdge)) g.FillRectangle(b, 9, y - 1.5f, Width - 18, 3);
            float w = Theme.Px(6), h = Theme.Px(9);
            using (var p = Theme.Round(new RectangleF(x - w, y - h, 2 * w, 2 * h), Theme.Px(4))) using (var b = new SolidBrush(n.Accent)) g.FillPath(b, p);
            using (var pen = new Pen(n.OnAccent, Theme.Px(1))) g.DrawLine(pen, x, y - h / 2, x, y + h / 2);
            if (Focused) using (var pen = new Pen(n.Text)) g.DrawRectangle(pen, x - w - 2, y - h - 1, 2 * w + 4, 2 * h + 2);
        }
        float Place(double v) { return 9 + (float)((Width - 18) * (v - Minimum) / (Maximum - Minimum)); }
    }

    /// <summary>A number with minus and plus buttons. Typed values count when the field is left or Enter is pressed.</summary>
    public class NumberBox : TableLayoutPanel
    {
        readonly TextBox box = new TextBox { BorderStyle = BorderStyle.None, TextAlign = HorizontalAlignment.Center, Dock = DockStyle.Fill, Margin = new Padding(Theme.Px(2), Theme.Px(6), Theme.Px(2), 0) };
        readonly double min, max; double step, value, unit = 1; string format = "0.##";
        public event EventHandler ValueChanged;
        public NumberBox(double min, double max, double step, double start, int width)
        {
            this.min = min; this.max = max; this.step = step; value = start;
            ColumnCount = 3; RowCount = 1; Width = width; Height = Theme.Px(30); Margin = new Padding(0, 0, Theme.Px(8), 0);
            ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(28))); ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(28)));
            RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var less = new FlatButton { Text = "\u2212", Dock = DockStyle.Fill, Margin = Padding.Empty }; var more = new FlatButton { Text = "+", Dock = DockStyle.Fill, Margin = Padding.Empty };
            less.Click += delegate { Take(); Value = value - step; }; more.Click += delegate { Take(); Value = value + step; };
            Controls.Add(less, 0, 0); Controls.Add(box, 1, 0); Controls.Add(more, 2, 0);
            box.Leave += delegate { Take(); };
            box.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter) { Take(); e.SuppressKeyPress = true; } };
            Show(value);
        }
        /// <summary>Shows and takes the number in another unit. The value itself doesn't change.</summary>
        public void ShowIn(double size, double newStep, string newFormat) { Take(); unit = size; step = newStep; format = newFormat; Show(value); }

        void Show(double v) { box.Text = shown = (v / unit).ToString(format, CultureInfo.CurrentCulture); }
        string shown;
        void Take() { double v; if (box.Text == shown) return; if (double.TryParse(box.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out v) && !double.IsNaN(v)) Value = v * unit; else Show(value); }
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
            var g = e.Graphics; g.Clear(Theme.Now.Line);
            using (var b = new SolidBrush(Theme.Now.Good)) g.FillRectangle(b, 0, 0, (float)(Width * value), Height);
        }
    }

    /// <summary>Menus in the app's colours.</summary>
    public class MenuLook : ToolStripProfessionalRenderer
    {
        class Colors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Theme.Now.Field; } }
            public override Color ImageMarginGradientBegin { get { return Theme.Now.Field; } }
            public override Color ImageMarginGradientMiddle { get { return Theme.Now.Field; } }
            public override Color ImageMarginGradientEnd { get { return Theme.Now.Field; } }
            public override Color MenuItemSelected { get { return Theme.Now.Select; } }
            public override Color MenuItemBorder { get { return Theme.Now.Select; } }
            public override Color MenuBorder { get { return Theme.Now.KeyEdge; } }
            public override Color SeparatorDark { get { return Theme.Now.KeyEdge; } }
            public override Color SeparatorLight { get { return Theme.Now.Field; } }
        }
        public MenuLook() : base(new Colors()) { RoundedEdges = false; }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = Theme.Now.Text; base.OnRenderItemText(e); }
    }

    /// <summary>The program, with line numbers, coloured words and the running line marked.</summary>
    public class ProgramList : ListBox
    {
        public readonly HashSet<int> Bad = new HashSet<int>();     // lines with a problem or warning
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
            TextRenderer.DrawText(e.Graphics, (e.Index + 1).ToString().PadLeft(4), Font, new Rectangle(x, e.Bounds.Y, cell * 5, e.Bounds.Height), Bad.Contains(e.Index + 1) ? n.Bad : n.Muted, f);
            if (Bad.Contains(e.Index + 1)) using (var b = new SolidBrush(n.Bad)) e.Graphics.FillRectangle(b, x + cell * 5 - 1, e.Bounds.Y + 2, 2, e.Bounds.Height - 4);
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
