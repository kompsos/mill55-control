using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace Mill55
{
    /// <summary>A small window in the app's own colours, with OK and Cancel.</summary>
    public class Ask : Form
    {
        protected readonly TableLayoutPanel Body = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Location = new Point(Theme.Px(18), Theme.Px(16)) };
        protected Func<string> Check;        // what's wrong with the answers, or null
        readonly Label wrong = new Label { AutoSize = true, MaximumSize = new Size(Theme.Px(356), 0), Margin = new Padding(0, Theme.Px(6), 0, 0) };

        protected Ask(string title)
        {
            Text = title; Font = Theme.Normal; AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            Body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(186))); Body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(176)));
            Controls.Add(Body);
        }

        protected void Note(string text)
        {
            var l = new Label { Text = text, AutoSize = true, MaximumSize = new Size(Theme.Px(356), 0), Margin = new Padding(0, 0, 0, Theme.Px(12)), Tag = "muted" };
            Body.Controls.Add(l); Body.SetColumnSpan(l, 2);
        }

        protected T Field<T>(string name, T field) where T : Control
        {
            Body.Controls.Add(new Label { Text = name, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, Theme.Px(16), 0) });
            field.Anchor = AnchorStyles.Left; field.Margin = new Padding(0, Theme.Px(4), 0, Theme.Px(4));
            Body.Controls.Add(field);
            return field;
        }

        protected static TextBox Box(double value, string format) { return new TextBox { Text = value.ToString(format, CultureInfo.CurrentCulture), Width = Theme.Px(90), BorderStyle = BorderStyle.FixedSingle }; }
        protected static bool Read(TextBox box, out double v) { return double.TryParse(box.Text.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v); }

        protected void Finish(string yes)
        {
            Body.Controls.Add(wrong); Body.SetColumnSpan(wrong, 2);
            var ok = new FlatButton { Text = yes, Look = Look.Accent, Size = new Size(Theme.Px(110), Theme.Px(34)), Margin = new Padding(0, 0, Theme.Px(8), 0) };
            var cancel = new FlatButton { Text = "Cancel", Size = new Size(Theme.Px(90), Theme.Px(34)), DialogResult = DialogResult.Cancel, Margin = Padding.Empty };
            ok.Click += delegate
            {
                string why = Check == null ? null : Check();
                if (why == null) { DialogResult = DialogResult.OK; if (!Modal) Close(); return; }
                wrong.Text = why; wrong.ForeColor = Theme.Now.Bad; Fit();
            };
            cancel.Click += delegate { if (!Modal) Close(); };
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(12), 0, 0) };
            row.Controls.Add(ok); row.Controls.Add(cancel);
            Body.Controls.Add(row); Body.SetColumnSpan(row, 2);
            AcceptButton = ok; CancelButton = cancel;
            BackColor = Theme.Now.Card;
            Theme.Apply(Body, Theme.Now.Card);
            Load += delegate { Theme.TitleBar(this); Fit(); };
            Fit();
        }

        void Fit() { var s = Body.GetPreferredSize(Size.Empty); ClientSize = new Size(Math.Max(Theme.Px(300), s.Width + Theme.Px(36)), s.Height + Theme.Px(34)); }
    }

    /// <summary>Asks what the work position is right now, for an edge finder or a touch-off.</summary>
    public class AskPosition : Ask
    {
        double answer;
        AskPosition(string axis, double now) : base("Set " + axis)
        {
            Note(axis == "Z" ? "Type the height the tool tip is at now, measured from the zero you want. With 0.1 mm paper under the tool, type " + (0.1 / Units.Size).ToString("0.###") + "."
                             : "Type where the middle of the tool is now, measured from the zero you want. With a tool or edge finder touching the " + (axis == "X" ? "left" : "front") + " edge, type half its diameter with a minus in front.");
            var box = Field(axis + " is now, " + Units.Name, Box(now / Units.Size, Units.Inch ? "0.0000" : "0.000"));
            Check = () => { double v; if (!Read(box, out v)) return "Type a number."; answer = v * Units.Size; return Math.Abs(answer) > 1000 ? "That is too far away." : null; };
            Finish("Set " + axis);
            Shown += delegate { box.Focus(); box.SelectAll(); };
        }

        /// <summary>Opens beside the main window, which stays usable, so Stop can still be pressed. Esc stops the mill here too.</summary>
        public static AskPosition Open(Form owner, int axis, double now, Action<double> done, Action stop)
        {
            var d = new AskPosition("XYZ".Substring(axis, 1), now) { stopMill = stop };
            d.FormClosed += delegate { if (d.DialogResult == DialogResult.OK) done(d.answer); d.Dispose(); };
            d.Show(owner);
            d.Location = new Point(owner.Left + Theme.Px(330), owner.Top + Theme.Px(150));
            return d;
        }

        Action stopMill;
        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key == Keys.Escape) { stopMill(); Close(); return true; }
            return base.ProcessCmdKey(ref msg, key);
        }
    }

    /// <summary>Everything about a block or tube: size, wall and where the work zero is on it.</summary>
    public class AskStock : Ask
    {
        static ComboBox List(int picked, params string[] items)
        {
            var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = Theme.Px(170) };
            c.Items.AddRange(items); c.SelectedIndex = picked; return c;
        }

        AskStock(StockSize s) : base("Stock")
        {
            string f = Units.Inch ? "0.####" : "0.###", u = ", " + Units.Name;
            var size = new TextBox[3]; string[] names = { "Length, left to right (X)", "Width, front to back (Y)", "Height (Z)" };
            for (int i = 0; i < 3; i++) size[i] = Field(names[i] + u, Box(s.Size[i] / Units.Size, f));
            var wall = Field("Tube wall, 0 for solid" + u, Box(s.Wall / Units.Size, f));
            Func<double, int> spot = z => z < 0.01 ? 0 : z > 0.99 ? 2 : Math.Abs(z - 0.5) < 0.01 ? 1 : 3;
            Func<int, string, string, string, ComboBox> side = (axis, a, b, c) =>
            {
                int at = spot(s.Zero[axis]);
                return at == 3 ? List(3, a, b, c, "As it is now") : List(at, a, b, c);
            };
            var zx = Field("Work zero, X", side(0, "Left edge", "Middle", "Right edge"));
            var zy = Field("Work zero, Y", side(1, "Front edge", "Middle", "Back edge"));
            var zz = Field("Work zero, Z", side(2, "Bottom", "Middle", "Top"));
            Check = () =>
            {
                P3 to = new P3(), zero = s.Zero; double w;
                for (int i = 0; i < 3; i++)
                {
                    double v; if (!Read(size[i], out v)) return "Type a number for each size.";
                    to[i] = v * Units.Size;
                    if (to[i] < 1 || to[i] > 500) return "Each size has to be between " + Units.Say(1) + " and " + Units.Say(500) + ".";
                }
                if (!Read(wall, out w) || w < 0) return "The wall has to be 0 or more.";
                w *= Units.Size;
                if (w > 0 && w * 2 >= Math.Min(to.Y, to.Z)) return "That wall is too thick for this size. Use 0 for a solid block.";
                int k = 0; foreach (var c in new[] { zx, zy, zz }) { if (c.SelectedIndex < 3) zero[k] = c.SelectedIndex / 2.0; k++; }
                s.Size = to; s.Wall = w; s.Zero = zero;
                return null;
            };
            Finish("Use this");
            Shown += delegate { size[0].Focus(); size[0].SelectAll(); };
        }

        /// <summary>Changes s and returns true when the person pressed OK.</summary>
        public static bool Show(IWin32Window owner, StockSize s) { using (var d = new AskStock(s)) return d.ShowDialog(owner) == DialogResult.OK; }
    }
}
