using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Mill55
{
    public class MainForm : Form
    {
        const string Example = "(Example: a 60 x 40 mm outline with round corners, 2 mm deep)\r\nG21 G90 G17\r\nT1 M6\r\nS2000 M3\r\nG0 Z5\r\nG0 X-25 Y-20\r\nG1 Z-1 F100\r\nG1 X25 F300\r\nG3 X30 Y-15 R5\r\nG1 Y15\r\nG3 X25 Y20 R5\r\nG1 X-25\r\nG3 X-30 Y15 R5\r\nG1 Y-15\r\nG3 X-25 Y-20 R5\r\nG1 Z-2 F100\r\nG1 X25 F300\r\nG3 X30 Y-15 R5\r\nG1 Y15\r\nG3 X25 Y20 R5\r\nG1 X-25\r\nG3 X-30 Y15 R5\r\nG1 Y-15\r\nG3 X-25 Y-20 R5\r\nG0 Z5\r\nG81 X-15 Y0 Z-4 R2 F80\r\nX0\r\nX15\r\nG80\r\nG0 Z20\r\nM5\r\nM30\r\n";

        readonly PracticeMill practice = new PracticeMill();
        IMill mill;
        RealMill Real { get { return mill as RealMill; } }
        Program55 program;
        string programName;
        string travelProblem;

        readonly MillView view = new MillView { Dock = DockStyle.Fill, Margin = Padding.Empty };
        readonly ProgramList listing = new ProgramList { Dock = DockStyle.Fill, Margin = Padding.Empty };
        readonly TextBox findings = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, TabStop = false, BorderStyle = BorderStyle.None, Margin = new Padding(Theme.Px(12), Theme.Px(8), Theme.Px(4), Theme.Px(4)) };
        readonly Label programText = new Label { AutoSize = false, AutoEllipsis = true, Dock = DockStyle.Fill, Font = Theme.Title, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(Theme.Px(9), 0, Theme.Px(6), 0) };
        readonly Label programSize = new Label { AutoSize = true, Margin = new Padding(Theme.Px(9), 0, 0, Theme.Px(8)), Tag = "muted" };
        readonly Digits[] workPos = new Digits[3], machinePos = new Digits[3];
        readonly Label stateText = new Label { AutoSize = true, Font = Theme.Din(15, FontStyle.Bold), Margin = new Padding(Theme.Px(9), Theme.Px(7), 0, 0) };
        readonly Label messageText = new Label { Dock = DockStyle.Fill, Margin = new Padding(Theme.Px(10), Theme.Px(1), Theme.Px(8), 0), Tag = "muted" };
        readonly Label spindleText = Side("Off");
        readonly ProgressLine progress = new ProgressLine { Dock = DockStyle.Fill, Margin = Padding.Empty };
        readonly Choice jogStep = new Choice("0.01", "0.1", "1", "10") { SelectedIndex = 2 };
        readonly Label jogText = new Label { Dock = DockStyle.Fill, Margin = Padding.Empty, Text = "1 mm", TextAlign = ContentAlignment.MiddleCenter, Tag = "muted" };
        readonly Choice speedUp = new Choice("1x", "10x", "60x");
        readonly Slider feed = new Slider { Minimum = 10, Maximum = 150, Value = 100, Dock = DockStyle.Fill, Margin = Padding.Empty };
        readonly Label feedText = Side("100%");
        readonly Tick changer = new Tick { Text = "Tool changer fitted", Checked = true };
        readonly Tick careful = new Tick { Text = "Careful: slow fast moves", Checked = true, Visible = false };
        readonly NumberBox spindleRpm = new NumberBox(150, 3500, 50, 500, Theme.Px(108));
        readonly NumberBox toolSize = new NumberBox(0.5, 40, 0.5, 6, Theme.Px(92));
        readonly Label banner = new Label { Dock = DockStyle.Fill, Margin = Padding.Empty, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(Theme.Px(9), 0, 0, 0), Tag = "own" };
        readonly Choice pages = new Choice("Mill", "Connect to the mill") { Tabs = true, Font = Theme.Din(11.5f) };
        readonly Tick dark = new Tick { Text = "Dark" };
        Control millPage, connectPage;
        FlatButton open, start, pause, stop, home, spindleOn, spindleOff;
        FlatButton[] idleOnly;

        readonly ComboBox adapters = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Dock = DockStyle.Fill };
        readonly Label adapterStatus = new Label { AutoSize = true, MaximumSize = new Size(Theme.Px(900), 0) };
        readonly TextBox host = new TextBox { BorderStyle = BorderStyle.FixedSingle, Text = MillNetwork.ControllerAddress, Width = Theme.Px(130) };
        readonly TextBox log = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, Font = new Font("Consolas", 9.5f) };
        readonly ComboBox version = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = Theme.Px(330) };
        readonly ComboBox drive = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = Theme.Px(110) };
        readonly Label filesText = new Label { AutoSize = true };
        bool connecting;
        FlatButton connect, getFiles, pickFiles, listen, record, setAddress, automatic, refresh;
        CancellationTokenSource listening;
        string recordFolder;
        Process recordHelper;

        readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 40 };
        readonly Stopwatch watch = Stopwatch.StartNew();
        double lastTick;

        public MainForm()
        {
            SuspendLayout();
            Text = "Mill 55";
            using (var icon = typeof(MainForm).Assembly.GetManifestResourceStream("Mill55.ico")) Icon = new Icon(icon, SystemInformation.IconSize);
            Font = Theme.Normal;
            AutoScaleMode = AutoScaleMode.None;      // sizes go through Theme.Px instead
            ClientSize = new Size(Theme.Px(1280), Theme.Px(780));
            MinimumSize = new Size(Theme.Px(1180), Theme.Px(680));
            StartPosition = FormStartPosition.CenterScreen;

            mill = practice;
            millPage = BuildMill(); connectPage = BuildConnect();
            var body = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            body.Controls.Add(millPage); body.Controls.Add(connectPage);
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty, Tag = "lines" };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(48))); root.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(27))); root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.Controls.Add(BuildHeader(), 0, 0); root.Controls.Add(banner, 0, 1); root.Controls.Add(body, 0, 2);
            Controls.Add(root);
            pages.Picked += delegate { ShowPage(); };
            ShowPage();

            ActiveControl = view;
            UseMill(practice);
            LoadProgram(Example, "Example program");
            Log("What happens while connecting is written here.");
            LoadAdapters();
            dark.Checked = StartDark();
            UseTheme();
            dark.CheckedChanged += delegate { UseTheme(); SaveTheme(); };
            Load += delegate
            {
                UseTheme();
                var room = Screen.FromControl(this).WorkingArea;
                if (Width > room.Width || Height > room.Height) WindowState = FormWindowState.Maximized;   // so Stop is never off the screen
            };
            ResumeLayout(false);
            PerformLayout();
            clock.Tick += delegate { Tick(); };
            clock.Start();
            FormClosing += OnClosing;
        }

        void ShowPage() { millPage.Visible = pages.SelectedIndex == 0; connectPage.Visible = !millPage.Visible; }

        // ---- light and dark ----

        static string ThemePath { get { return Path.Combine(DataFolder, "theme.txt"); } }

        /// <summary>The last choice, or what Windows itself is set to.</summary>
        static bool StartDark()
        {
            try
            {
                if (File.Exists(ThemePath)) return File.ReadAllText(ThemePath).Trim() == "dark";
                return Equals(Microsoft.Win32.Registry.GetValue("HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize", "AppsUseLightTheme", 1), 0);
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (System.Security.SecurityException) { return false; }
        }

        // Losing this choice does no harm, so a failure to save it is not worth a message.
        void SaveTheme()
        {
            try { Directory.CreateDirectory(DataFolder); File.WriteAllText(ThemePath, dark.Checked ? "dark" : "light"); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void UseTheme()
        {
            Theme.Now = dark.Checked ? Theme.Dark : Theme.Light;
            BackColor = Theme.Now.Card;
            foreach (Control c in Controls) Theme.Apply(c, Theme.Now.Card);
            ColourFindings();
            foreach (var d in workPos) { d.BackColor = Theme.Display; d.ForeColor = Theme.DisplayText; }
            foreach (var d in machinePos) { d.BackColor = Theme.Display; d.ForeColor = Theme.DisplayMuted; }
            if (IsHandleCreated) Theme.TitleBar(this);
            ColourBanner();
            view.Changed();
        }

        void ColourFindings() { findings.BackColor = Theme.Now.Card; findings.ForeColor = CanRun ? Theme.Now.Text : Theme.Now.Bad; }
        bool CanRun { get { return travelProblem == null && program != null && !program.HasErrors; } }

        void ColourBanner()
        {
            bool real = Real != null;
            banner.BackColor = real ? Theme.Now.Stop : Theme.Now.Select;
            banner.ForeColor = real ? Color.White : Theme.Now.Text;
            banner.Font = real ? Theme.Bold : Theme.Normal;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key == Keys.Escape) { mill.Stop(); return true; }
            if (key == (Keys.Control | Keys.O) && open.Enabled) { OpenProgram(); return true; }
            return base.ProcessCmdKey(ref msg, key);
        }

        static FlatButton Btn(string text, EventHandler click, Look look = Look.Plain)
        {
            var b = new FlatButton { Text = text, Look = look, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0, 0, Theme.Px(6), 0) };
            b.Click += click;
            return b;
        }

        static FlowLayoutPanel Row(params Control[] c)
        {
            var f = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty };
            foreach (var x in c) { x.Anchor = AnchorStyles.Left; f.Controls.Add(x); }
            return f;
        }

        static Label Head(string t) { return new Label { Text = t, AutoSize = true, Font = Theme.Title, Margin = new Padding(0, 0, 0, Theme.Px(6)) }; }
        static Label Words(string t) { return new Label { Text = t, AutoSize = true, Margin = new Padding(0, 0, Theme.Px(8), 0), Tag = "muted" }; }
        static Label Side(string t) { return new Label { Text = t, AutoSize = true, Font = Theme.Title, Margin = new Padding(0, 0, 0, Theme.Px(6)), Anchor = AnchorStyles.Right }; }

        /// <summary>A heading with its present value at the other end of the line.</summary>
        static TableLayoutPanel Head(string t, Label value)
        {
            var row = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.Controls.Add(Head(t), 0, 0); row.Controls.Add(value, 1, 0);
            return row;
        }

        /// <summary>A group of controls, stacked from the top.</summary>
        static TableLayoutPanel Stack(params Control[] c)
        {
            var t = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 1), Padding = new Padding(Theme.Px(12), Theme.Px(10), Theme.Px(12), Theme.Px(12)) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (var x in c) t.Controls.Add(x);
            return t;
        }

        static TableLayoutPanel Rows(params RowStyle[] rows)
        {
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = rows.Length, Margin = Padding.Empty };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (var r in rows) t.RowStyles.Add(r);
            return t;
        }

        Control BuildHeader()
        {
            var t = new Panel { Size = new Size(Theme.Px(1280), Theme.Px(47)), Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 1) };
            pages.AutoSize = false; pages.Size = new Size(pages.PreferredSize.Width + Theme.Px(12), Theme.Px(47)); pages.Location = new Point(Theme.Px(190), 0);
            dark.AutoSize = false; dark.Size = new Size(Theme.Px(66), Theme.Px(30)); dark.Location = new Point(Theme.Px(1280 - 76), Theme.Px(9)); dark.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            t.Controls.Add(new LogoMark { Location = new Point(Theme.Px(10), Theme.Px(4)), Size = new Size(Theme.Px(22), Theme.Px(39)) });
            t.Controls.Add(new Label { Text = "mill55-control", Location = new Point(Theme.Px(36), Theme.Px(8)), Size = new Size(Theme.Px(150), Theme.Px(30)), TextAlign = ContentAlignment.MiddleLeft, Font = Theme.Din(14, FontStyle.Bold) });
            t.Controls.Add(pages); t.Controls.Add(dark);
            return t;
        }

        /// <summary>The position display, with a key beside each axis that sets its work zero.</summary>
        Control BuildPosition(FlatButton[] zeros)
        {
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, RowCount = 4, Margin = new Padding(0, 0, 0, 1), Padding = new Padding(Theme.Px(12), Theme.Px(6), Theme.Px(12), Theme.Px(8)), Tag = "own", BackColor = Theme.Display };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(22))); t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(122))); t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            Func<string, Font, Color, Label> say = (text, font, color) => new Label { Text = text, AutoSize = true, Font = font, ForeColor = color, BackColor = Theme.Display, Margin = Padding.Empty, Tag = "own" };
            var a = say("Work, mm", Theme.Small, Theme.DisplayMuted); var b = say("Machine", Theme.Small, Theme.DisplayMuted);
            a.Anchor = b.Anchor = AnchorStyles.Right; t.Controls.Add(a, 1, 0); t.Controls.Add(b, 2, 0);
            for (int i = 0; i < 3; i++)
            {
                int axis = i; string name = "XYZ".Substring(i, 1);
                var letter = say(name, Theme.Din(16, FontStyle.Bold), Theme.DisplayText); letter.Anchor = AnchorStyles.Left;
                workPos[i] = new Digits { Dock = DockStyle.Fill, Height = Theme.Px(38), Font = Theme.Din(21) };
                machinePos[i] = new Digits { Dock = DockStyle.Fill, Height = Theme.Px(38), Font = Theme.Din(10.5f) };
                zeros[i] = Btn("Zero " + name, delegate { P3 z = mill.WorkZero; z[axis] = mill.Position[axis]; mill.WorkZero = z; CheckProgram(); }, Look.Display);
                zeros[i].Margin = new Padding(Theme.Px(12), 0, 0, 0); zeros[i].Anchor = AnchorStyles.Right; zeros[i].Tag = "own"; zeros[i].BackColor = Theme.Display;
                t.Controls.Add(letter, 0, i + 1); t.Controls.Add(workPos[i], 1, i + 1); t.Controls.Add(machinePos[i], 2, i + 1); t.Controls.Add(zeros[i], 3, i + 1);
            }
            return t;
        }

        Control BuildMill()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2, Margin = Padding.Empty, Tag = "lines" };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(312))); root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(322)));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(66)));

            // Left: where the mill is, and moving it by hand.
            var zeros = new FlatButton[3];
            var pos = BuildPosition(zeros);
            var pad = new TableLayoutPanel { AutoSize = true, ColumnCount = 5, RowCount = 3, Margin = new Padding(0, Theme.Px(8), 0, 0) };
            foreach (int w in new[] { 62, 62, 62, 38, 62 }) pad.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(w)));
            var jogs = new System.Collections.Generic.List<FlatButton>();
            Action<string, int, int, int, int, int> add = (t, axis, sign, col, row, arrow) =>
            {
                var j = new FlatButton { Text = t, Arrow = arrow, Size = new Size(Theme.Px(60), Theme.Px(42)), Margin = new Padding(0, 0, Theme.Px(2), Theme.Px(2)), Font = Theme.Din(11.5f) };
                j.Click += delegate { Jog(axis, sign); };
                pad.Controls.Add(j, col, row); jogs.Add(j);
            };
            add("Y+", 1, 1, 1, 0, 90); add("X\u2212", 0, -1, 0, 1, 180); add("X+", 0, 1, 2, 1, 0); add("Y\u2212", 1, -1, 1, 2, 270); add("Z+", 2, 1, 4, 0, 90); add("Z\u2212", 2, -1, 4, 2, 270);
            pad.Controls.Add(jogText, 1, 1);
            string[] steps = { "0.01 mm", "0.1 mm", "1 mm", "10 mm" };
            jogStep.Picked += delegate { jogText.Text = steps[jogStep.SelectedIndex]; };

            spindleOn = Btn("On", delegate { Tell(mill.Spindle(spindleRpm.Value)); });
            spindleOff = Btn("Off", delegate { Tell(mill.Spindle(0)); });
            foreach (var b in new[] { spindleOn, spindleOff }) { b.AutoSize = false; b.Size = new Size(Theme.Px(56), Theme.Px(30)); }
            feed.ValueChanged += delegate { mill.FeedOverride = feed.Value / 100.0; feedText.Text = feed.Value + "%"; };
            changer.CheckedChanged += delegate { practice.SetToolChanger(changer.Checked); ShowChanger(); CheckProgram(); };
            careful.CheckedChanged += delegate { if (Real != null) Real.Careful = careful.Checked; };

            var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, AutoScroll = true, Margin = new Padding(0, 0, 1, 1), Tag = "lines" };
            left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 4; i++) left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            left.Controls.Add(pos);
            left.Controls.Add(Stack(Head("Move by hand"), Row(Words("Step, mm"), jogStep), pad));
            left.Controls.Add(Stack(Head("Spindle", spindleText), Row(spindleRpm, Words("rpm"), spindleOn, spindleOff)));
            left.Controls.Add(Stack(Head("Feed", feedText), feed, changer, careful));
            left.Controls.Add(new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty });
            root.Controls.Add(left, 0, 0);
            idleOnly = zeros.Concat(jogs).Concat(new[] { spindleOn, spindleOff }).ToArray();

            // Middle: what it is doing, and the picture. The message has a fixed place so no button ever moves under the mouse.
            var mid = Rows(new RowStyle(SizeType.Absolute, Theme.Px(78)), new RowStyle(SizeType.Absolute, Theme.Px(4)), new RowStyle(SizeType.Absolute, Theme.Px(39)), new RowStyle(SizeType.Percent, 100));
            mid.Margin = new Padding(0, 0, 1, 1);
            var look = new Choice("Work", "Machine", "Front", "Side", "Top") { Tabs = true, Margin = new Padding(0, 0, Theme.Px(10), 0) };
            look.AutoSize = false; look.Size = new Size(look.PreferredSize.Width, Theme.Px(39));
            string[] looks = { "Work", "Machine", "Front", "Side", "Top" };
            look.Picked += delegate { view.Look(looks[look.SelectedIndex]); };
            var reset = Btn("Reset view", delegate { view.Look(looks[look.SelectedIndex]); });
            var housing = new Tick { Text = "Housing", Checked = true, Margin = new Padding(Theme.Px(10), 0, 0, 0) }; housing.CheckedChanged += delegate { view.ShowHousing = housing.Checked; view.Changed(); };
            var path = new Tick { Text = "Path", Checked = true, Margin = new Padding(Theme.Px(12), 0, 0, 0) }; path.CheckedChanged += delegate { view.ShowPath = path.Checked; view.Changed(); };
            var status = Rows(new RowStyle(SizeType.AutoSize), new RowStyle(SizeType.Percent, 100));
            status.Controls.Add(stateText, 0, 0); status.Controls.Add(messageText, 0, 1);
            mid.Controls.Add(status, 0, 0); mid.Controls.Add(progress, 0, 1); mid.Controls.Add(Row(look, reset, housing, path), 0, 2); mid.Controls.Add(view, 0, 3);
            root.Controls.Add(mid, 1, 0);

            // Right: the program.
            var right = Rows(new RowStyle(SizeType.Absolute, Theme.Px(32)), new RowStyle(SizeType.AutoSize), new RowStyle(SizeType.Percent, 100), new RowStyle(SizeType.Absolute, Theme.Px(112)), new RowStyle(SizeType.AutoSize));
            right.Margin = new Padding(0, 0, 0, 1); right.Tag = "lines";
            foreach (Control c in new Control[] { programText, programSize }) { c.Padding = new Padding(c.Margin.Left, 0, 0, c.Margin.Bottom); c.Margin = Padding.Empty; c.Dock = DockStyle.Fill; }
            toolSize.ValueChanged += delegate { view.ToolDiameter = toolSize.Value; if (mill.State == MillState.Ready || mill.State == MillState.Off) view.NewBlock(); else view.Changed(); };
            var check = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(Theme.Px(12), Theme.Px(9), Theme.Px(2), Theme.Px(4)) }; check.Controls.Add(findings);
            var picture = Stack(Row(Words("Drawn tool, mm"), toolSize, Btn("New block", delegate { view.NewBlock(); }))); picture.Margin = new Padding(0, 1, 0, 0); picture.Padding = new Padding(Theme.Px(12), Theme.Px(8), 0, Theme.Px(8));
            right.Controls.Add(programText, 0, 0); right.Controls.Add(programSize, 0, 1); right.Controls.Add(listing, 0, 2); right.Controls.Add(check, 0, 3); right.Controls.Add(picture, 0, 4);
            root.Controls.Add(right, 2, 0);

            // Bottom: running it. Stop is always in the same corner.
            open = Btn("Open program", delegate { OpenProgram(); });
            home = Btn("Home", delegate { Tell(mill.Home()); });
            start = Btn("Start", delegate { StartRun(); }, Look.Go);
            pause = Btn("Pause", delegate { if (mill.State == MillState.Running) mill.Pause(); else { string why = mill.Resume(); if (why != null) Say(why); } }, Look.Accent);
            stop = Btn("Stop / reset", delegate { mill.Stop(); }, Look.Stop); stop.Note = "Esc";
            foreach (var b in new[] { open, home, start, pause }) { b.AutoSize = false; b.Size = new Size(Theme.Px(116), Theme.Px(46)); b.Font = Theme.Din(11.5f); }
            start.Margin = new Padding(Theme.Px(18), 0, Theme.Px(6), 0);
            stop.AutoSize = false; stop.Dock = DockStyle.Fill; stop.Font = Theme.Din(15, FontStyle.Bold); stop.Margin = new Padding(0, Theme.Px(6), Theme.Px(8), Theme.Px(6));
            var bar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(322)));
            bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var run = Row(open, home, start, pause); run.Anchor = AnchorStyles.Left; run.Margin = new Padding(Theme.Px(12), 0, 0, 0);
            var play = Row(Words("Practice speed"), speedUp); play.Anchor = AnchorStyles.Right; play.Margin = new Padding(0, 0, Theme.Px(14), 0);
            bar.Controls.Add(run, 0, 0); bar.Controls.Add(play, 1, 0); bar.Controls.Add(stop, 2, 0);
            root.Controls.Add(bar, 0, 1); root.SetColumnSpan(bar, 3);
            return root;
        }

        void ShowChanger() { view.Changer = Real == null ? changer.Checked : version.Text.IndexOf("with tool changer", StringComparison.OrdinalIgnoreCase) >= 0; view.Changed(); }

        /// <summary>One numbered step of the connection page.</summary>
        static Control Step(string number, string title, params Control[] c)
        {
            var t = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, Theme.Px(26)) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(34))); t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Font big = Theme.Din(13, FontStyle.Bold);
            t.Controls.Add(new Label { Text = number, AutoSize = true, Font = big, Margin = Padding.Empty, Tag = "muted" }, 0, 0);
            t.Controls.Add(new Label { Text = title, AutoSize = true, Font = big, Margin = new Padding(0, 0, 0, Theme.Px(8)) }, 1, 0);
            for (int i = 0; i < c.Length; i++) { c[i].Margin = new Padding(0, 0, 0, Theme.Px(8)); t.Controls.Add(c[i], 1, i + 1); }
            return t;
        }

        /// <summary>Labels in one column and what they name in the next, so the fields line up.</summary>
        static TableLayoutPanel Fields(params object[] pairs)
        {
            var t = new TableLayoutPanel { AutoSize = true, ColumnCount = 1 };
            for (int i = 0; i < pairs.Length; i += 2)
            {
                var name = Words((string)pairs[i]); name.AutoSize = false; name.Size = new Size(Theme.Px(188), Theme.Px(24)); name.TextAlign = ContentAlignment.MiddleLeft;
                var row = Row(name, (Control)pairs[i + 1]); row.Margin = new Padding(0, 0, 0, Theme.Px(3));
                t.Controls.Add(row);
            }
            return t;
        }

        Control BuildConnect()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty, Tag = "lines" };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(640))); root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            refresh = Btn("Refresh", delegate { LoadAdapters(); });
            setAddress = Btn("Set address for the mill", delegate { ChangeAddress(true); });
            automatic = Btn("Put back to automatic", delegate { ChangeAddress(false); });
            adapters.Width = Theme.Px(440); adapters.Dock = DockStyle.None; adapters.Margin = new Padding(0, 0, Theme.Px(8), 0);
            adapterStatus.MaximumSize = new Size(Theme.Px(550), 0);
            adapters.SelectedIndexChanged += delegate { ShowAdapter(); };
            getFiles = Btn("Download from EMCO", delegate { DownloadFiles(); });
            pickFiles = Btn("Choose Machine.zip...", delegate { PickFiles(); });
            filesText.MaximumSize = new Size(Theme.Px(550), 0);
            version.Items.AddRange(MillSetup.Titles); version.SelectedIndex = 0;
            drive.Items.AddRange(new object[] { "Lenze", "Felderer" }); drive.SelectedIndex = 0;
            connect = Btn("Connect to the real mill", delegate { ConnectNow(); }, Look.Accent);
            connect.AutoSize = false; connect.Size = new Size(Theme.Px(220), Theme.Px(42)); connect.Font = Theme.Din(11.5f);

            var steps = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, AutoScroll = true, Margin = new Padding(0, 0, 1, 0), Padding = new Padding(Theme.Px(24), Theme.Px(22), Theme.Px(16), 0) };
            steps.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            steps.Controls.Add(Step("1", "Choose the network port the mill is plugged into", Row(adapters, refresh), adapterStatus, Row(setAddress, automatic)));
            steps.Controls.Add(Step("2", "Get EMCO's setup files, once", filesText, Row(getFiles, pickFiles)));
            steps.Controls.Add(Step("3", "Connect", Fields("Machine", version, "Spindle drive in the cabinet", drive, "Controller address", host), Row(connect)));
            root.Controls.Add(steps, 0, 0);

            listen = Btn("Call and listen", delegate { ListenNow(); });
            record = Btn("Start recording", delegate { ToggleRecording(); });
            var help = Words("Listening sends no commands. Recording keeps what passes over the network cable. Every connection is also written to the log folder."); help.MaximumSize = new Size(Theme.Px(500), 0); help.Margin = new Padding(0, 0, 0, Theme.Px(10));
            var side = Rows(new RowStyle(SizeType.AutoSize), new RowStyle(SizeType.Percent, 100), new RowStyle(SizeType.AutoSize)); side.Tag = "lines";
            var tools = Stack(Head("If connecting fails"), help, Row(listen, record, Btn("Open a recording...", delegate { OpenRecording(); }))); tools.Padding = new Padding(Theme.Px(16), Theme.Px(22), Theme.Px(12), Theme.Px(14));
            var logBox = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 1), Padding = new Padding(Theme.Px(16), Theme.Px(12), 0, 0), Tag = "field" }; logBox.Controls.Add(log);
            var below = Stack(Row(Btn("Save log...", delegate { SaveLog(); }), Btn("Open the log folder", delegate { Directory.CreateDirectory(DataFolder); Process.Start(DataFolder); }))); below.Margin = Padding.Empty; below.Padding = new Padding(Theme.Px(16), Theme.Px(10), 0, Theme.Px(10));
            side.Controls.Add(tools, 0, 0); side.Controls.Add(logBox, 0, 1); side.Controls.Add(below, 0, 2);
            root.Controls.Add(side, 1, 0);
            ShowFiles();
            return root;
        }

        // ---- practice ----

        void OpenProgram()
        {
            using (var d = new OpenFileDialog { Filter = "Mill programs|*.nc;*.ngc;*.tap;*.cnc;*.gcode;*.txt;*.mpf|All files|*.*" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    if (new FileInfo(d.FileName).Length > 20000000) { Say("That file is over 20 MB, which is too big for this app."); return; }
                    LoadProgram(File.ReadAllText(d.FileName), Path.GetFileName(d.FileName));
                }
                catch (IOException e) { Say("The file couldn't be opened. " + e.Message); }
                catch (UnauthorizedAccessException e) { Say("The file couldn't be opened. " + e.Message); }
            }
        }

        void LoadProgram(string text, string name)
        {
            program = Program55.Parse(text);
            programName = name;
            mill.Load(program);
            view.Program = program;
            view.NewBlock();
            Text = name + " - Mill 55";
            listing.BeginUpdate(); listing.Items.Clear();
            listing.Items.AddRange(program.Lines.Cast<object>().ToArray());
            listing.EndUpdate();
            CheckProgram();
        }

        void CheckProgram()
        {
            travelProblem = PracticeMill.CheckTravel(program, mill.WorkZero, mill.Travel);
            view.Fits = travelProblem == null;
            programText.Text = programName;
            P3 s = program.Max - program.Min;
            programSize.Text = !program.HasMoves ? "Nothing moves in this file." : s.X.ToString("0.0") + " x " + s.Y.ToString("0.0") + " x " + s.Z.ToString("0.0") + " mm, about " + Math.Ceiling(program.Estimate().TotalMinutes) + " min";
            var sb = new StringBuilder();
            sb.AppendLine(travelProblem == null ? "Fits in the mill's travel from this work zero." : "Doesn't fit. " + travelProblem);
            foreach (var i in program.Issues.Take(200)) sb.AppendLine(i.ToString());
            if (program.Issues.Count == 0) sb.AppendLine("No problems found in the code.");
            findings.ScrollBars = program.Issues.Count > 2 ? ScrollBars.Vertical : ScrollBars.None;
            findings.Text = sb.ToString();
            ColourFindings();
            view.Changed();
        }

        void Tell(string why) { if (why != null) { hint = why; hintUntil = watch.Elapsed.TotalSeconds + 6; } }
        string hint; double hintUntil;

        void StartRun()
        {
            if (Real != null && MessageBox.Show(this, "This starts the real mill.\r\n\r\nIs the work zero set, the tool clear of the vise, and your hand near the red emergency stop?", "Mill 55", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            string why = mill.Start();
            if (why != null) Say(why); else view.NewBlock();
        }

        void UseMill(IMill m)
        {
            mill = m; view.Mill = m;
            bool real = m is RealMill;
            banner.Text = real ? "REAL MILL. The buttons on the Mill page move the machine. In danger use the red emergency stop on the mill, not this screen."
                               : "Practice mill. Nothing real moves. To use your machine, open \"Connect to the mill\".";
            ColourBanner(); ShowChanger();
            speedUp.Enabled = changer.Visible = !real; careful.Visible = real;
            if (real) { speedUp.SelectedIndex = 0; careful.Checked = true; }
            if (feed.Value != 100) feed.Value = 100;
            m.FeedOverride = 1;
            if (program != null) { m.Load(program); CheckProgram(); }
        }

        void Jog(int axis, int sign)
        {
            double[] steps = { 0.01, 0.1, 1, 10 };
            string why = mill.Jog(axis, sign * steps[jogStep.SelectedIndex]);
            Tell(why);
        }

        void Tick()
        {
            double now = watch.Elapsed.TotalSeconds, dt = Math.Min(0.5, now - lastTick);
            lastTick = now;
            double[] rate = { 1, 10, 60 };
            mill.Tick(dt * (mill.State == MillState.Running ? rate[Math.Max(0, speedUp.SelectedIndex)] : 1));
            for (int i = 0; i < 3; i++)
            {
                workPos[i].Text = mill.Homed ? (mill.Position[i] - mill.WorkZero[i]).ToString("0.000") : "--";
                machinePos[i].Text = mill.Homed ? mill.Position[i].ToString("0.000") : "--";
            }
            string[] names = { "Off", "Ready", "Running", "Paused", "Waiting for a tool" };
            stateText.Text = (Real != null ? "Real mill: " : "") + (mill.State == MillState.Ready && Real != null && Real.Busy ? "Busy" : mill.State == MillState.Ready && !mill.Homed ? "Not homed" : names[(int)mill.State]);
            if (now > hintUntil) hint = null;
            string problem = mill.Problem;
            string message = mill.Message + (problem != null && !mill.Message.Contains(problem.TrimEnd('.')) ? "\r\n" + problem : "");
            if (message.Trim().Length == 0 && program != null) message = mill.State == MillState.Running ? "Line " + mill.CurrentLine + " of " + program.Lines.Count : mill.State == MillState.Ready && mill.Homed && program.HasMoves ? CanRun ? "Press Start to run " + programName + "." : "This program can't run yet. The reason is beside the picture, under the code." : "";
            messageText.Text = hint ?? message;
            spindleText.Text = mill.Rpm == 0 ? "Off" : Math.Abs(mill.Rpm).ToString("0") + " rpm" + (mill.Rpm < 0 ? ", reverse" : "");
            progress.Value = mill.Progress;
            bool ready = mill.State == MillState.Ready;
            bool byHand = ready || (mill.State == MillState.ToolChange && Real != null);
            foreach (var b in idleOnly) b.Enabled = byHand && mill.Homed;
            open.Enabled = ready || mill.State == MillState.Off; home.Enabled = ready;
            changer.Enabled = ready;
            start.Enabled = ready && mill.Homed;
            pause.Enabled = !ready && mill.State != MillState.Off;
            pause.Text = mill.State == MillState.Running || ready || mill.State == MillState.Off ? "Pause" : "Continue";
            // A button that goes grey drops the keyboard focus, and then Esc wouldn't arrive. Hand it to Stop.
            if (!ready && (ActiveControl == null || !ActiveControl.Enabled) && Form.ActiveForm == this) stop.Focus();
            int line = mill.CurrentLine - 1;
            if (!ready && line >= 0 && line < listing.Items.Count && listing.SelectedIndex != line) listing.SelectedIndex = line;
            if (millPage.Visible) view.Follow();
        }

        // ---- connection ----

        static string DataFolder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Mill55"); } }
        static string FilesPath { get { return Path.Combine(DataFolder, "Machine.zip"); } }

        void ShowFiles()
        {
            bool have = File.Exists(FilesPath);
            filesText.Text = have ? "Ready." : "Not here yet. They come free from EMCO's website. You need internet for this step.";
            connect.Enabled = Real != null || (have && !connecting);
        }

        /// <summary>Keeps the file only when it really holds the setup files.</summary>
        void KeepFiles(string from)
        {
            MillSetup.Load(from, 0, true);
            Directory.CreateDirectory(DataFolder);
            File.Copy(from, FilesPath, true);
            Log("EMCO's setup files are ready.");
        }

        async void DownloadFiles()
        {
            getFiles.Enabled = false; filesText.Text = "Downloading...";
            string temp = Path.Combine(Path.GetTempPath(), "mill55-" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
                using (var w = new System.Net.WebClient()) await w.DownloadFileTaskAsync(new Uri(MillSetup.Download), temp);
                KeepFiles(temp);
            }
            catch (Exception e)
            {
                Log("The download didn't work: " + e.Message);
                Say("The download didn't work. Get Machine.zip from the downloads on this page, then press \"Choose Machine.zip\":\r\n\r\n" + MillSetup.Page);
            }
            finally { try { File.Delete(temp); } catch (IOException) { } }
            if (IsDisposed) return;
            getFiles.Enabled = true; ShowFiles();
        }

        void PickFiles()
        {
            using (var d = new OpenFileDialog { Filter = "Machine.zip|*.zip" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { KeepFiles(d.FileName); } catch (Exception e) { Say("Those files can't be used. " + e.Message); }
                ShowFiles();
            }
        }

        async void ConnectNow()
        {
            if (Real != null)
            {
                if (Real.State != MillState.Off && Real.State != MillState.Ready && MessageBox.Show(this, "A program is running. Stop it and disconnect?", "Mill 55", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
                Real.Dispose(); UseMill(practice);
                connect.Text = "Connect to the real mill"; ShowFiles(); Log("Disconnected.");
                return;
            }
            System.Net.IPAddress ip;
            string h = host.Text.Trim();
            if (!System.Net.IPAddress.TryParse(h, out ip)) { Say("The controller address isn't right. EMCO's is " + MillNetwork.ControllerAddress + "."); return; }
            if (practice.State != MillState.Ready) { Say("Stop the practice run first."); return; }
            if (MessageBox.Show(this, "Before connecting, check:\r\n\r\n- the mill has been on for two minutes\r\n- the vise is empty, no tool is in the spindle, and the door is shut\r\n- nobody's hands are in the mill\r\n- you can reach the red emergency stop\r\n\r\nThe mill switches its drives on when it connects. Is all of this right?", "Mill 55", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            connecting = true; connect.Enabled = false; connect.Text = "Connecting...";
            string file = Path.Combine(DataFolder, "logs", DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".txt");
            int v = version.SelectedIndex; bool lenze = drive.SelectedIndex == 0;
            var m = new RealMill(Log, file);
            try
            {
                await Task.Run(() => m.Connect(h, MillNetwork.ControllerPort, MillSetup.Load(FilesPath, v, lenze)));
                if (IsDisposed) { m.Dispose(); return; }
                UseMill(m);
                Log("Connected to the mill's controller.");
                pages.SelectedIndex = 0;
            }
            catch (Exception e) { Log("Connecting failed: " + e.Message + " Details are in " + file); if (!IsDisposed) Say("Connecting failed. " + e.Message); }
            connecting = false;
            if (IsDisposed) return;
            connect.Text = Real != null ? "Disconnect" : "Connect to the real mill"; ShowFiles();
        }

        Adapter Chosen { get { return adapters.SelectedItem as Adapter; } }

        void LoadAdapters()
        {
            string id = Chosen == null ? null : Chosen.Id;
            adapters.Items.Clear();
            foreach (var a in MillNetwork.Adapters()) adapters.Items.Add(a);
            var pick = adapters.Items.Cast<Adapter>().OrderByDescending(a => a.Id == id).ThenByDescending(a => a.IsMillAddress).ThenBy(a => a.HasInternet).ThenByDescending(a => a.CableConnected).FirstOrDefault();
            adapters.SelectedItem = pick;
            ShowAdapter();
        }

        void ShowAdapter()
        {
            var a = Chosen;
            adapterStatus.Text = a == null ? "No wired network port found. Plug in a USB network adapter and press Refresh." : a.Status;
            setAddress.Enabled = a != null && !a.HasInternet && a.Index > 0 && !a.IsMillAddress;
            automatic.Enabled = a != null && a.IsMillAddress;
            record.Enabled = recordFolder != null || (a != null && a.Mac.Length == 17);
        }

        void ChangeAddress(bool forMill)
        {
            var a = Chosen;
            if (a == null) return;
            string ask = forMill
                ? "Set \"" + a.Name + "\" to the address EMCO's guide gives for the mill's PC (" + MillNetwork.PcAddress + ")?\r\n\r\nThis port can't be used for the internet until you put it back to automatic."
                : "Put \"" + a.Name + "\" back to an automatic address?";
            if (MessageBox.Show(this, ask, "Mill 55", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            if (!MillNetwork.RunNetsh(forMill ? MillNetwork.SetAddressArguments(a.Index) : MillNetwork.AutomaticArguments(a.Index)))
                Say("Windows didn't change the address. Try again and choose Yes when Windows asks for permission.");
            LoadAdapters();
        }

        void Log(string s)
        {
            if (IsDisposed || Disposing) return;
            if (InvokeRequired) { try { BeginInvoke((Action)(() => Log(s))); } catch (InvalidOperationException) { } return; }
            log.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + s + Environment.NewLine);
        }

        async void ListenNow()
        {
            if (Real != null || connecting) { Say("Disconnect from the mill first."); return; }
            if (listening != null) { listening.Cancel(); return; }
            System.Net.IPAddress ip;
            string h = host.Text.Trim();
            if (!System.Net.IPAddress.TryParse(h, out ip) || !h.StartsWith("192.168.10.")) { Say("The controller address has to start with 192.168.10."); return; }
            if (!MillNetwork.Adapters().Any(x => x.CableConnected && x.Address.StartsWith("192.168.10."))) { Say("Do step 1 first: plug in the cable and set the address for the mill."); return; }
            if (MessageBox.Show(this, "Is the mill's red emergency stop pressed in?", "Mill 55", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            listening = new CancellationTokenSource();
            listen.Text = "Stop listening";
            try
            {
                var token = listening.Token;
                var r = await Task.Run(() => ListenSession.Run(h, MillNetwork.ControllerPort, 60, Log, token));
                Log(r.Result);
            }
            catch (Exception e) { Log("Listening failed: " + e.Message); }
            listening = null;
            if (!IsDisposed) listen.Text = "Call and listen";
        }

        async void ToggleRecording()
        {
            if (recordFolder != null)
            {
                record.Enabled = false; record.Text = "Saving...";
                string folder = recordFolder;
                var helper = recordHelper;
                try
                {
                    File.WriteAllText(Path.Combine(folder, "stop"), "");
                    bool ended = await Task.Run(() => helper.WaitForExit(60000));
                    FinishRecording(folder, ended);
                }
                catch (Exception e) { Log("The recording couldn't be saved: " + e.Message); }
                recordFolder = null; recordHelper = null;
                record.Text = "Start recording"; ShowAdapter();
                return;
            }
            var a = Chosen;
            if (a == null) return;
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Mill 55 recordings", DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss"));
            try
            {
                Directory.CreateDirectory(dir);
                recordHelper = Recorder.StartElevated(dir, a.Mac);
            }
            catch (System.ComponentModel.Win32Exception) { Log("Recording needs permission. Press Start recording again and choose Yes."); return; }
            catch (Exception e) { Log("Recording couldn't start: " + e.Message); return; }
            recordFolder = dir;
            record.Enabled = false; record.Text = "Starting...";
            var proc = recordHelper;
            bool ok = await Task.Run(() =>
            {
                for (int i = 0; i < 150; i++) { if (File.Exists(Path.Combine(dir, "started"))) return true; if (proc.HasExited) return false; Thread.Sleep(100); }
                return false;
            });
            if (!ok)
            {
                try { File.WriteAllText(Path.Combine(dir, "stop"), ""); } catch (IOException) { }
                await Task.Run(() => proc.WaitForExit(5000));
                string helperLog = Path.Combine(dir, "recorder-log.txt");
                Log("Recording didn't start." + (File.Exists(helperLog) ? "\r\n" + File.ReadAllText(helperLog) : ""));
                recordFolder = null; recordHelper = null; record.Text = "Start recording"; ShowAdapter();
                return;
            }
            record.Text = "Stop recording"; record.Enabled = true;
            Log("Recording \"" + a.Name + "\". It stops by itself after " + Recorder.MaxMinutes + " minutes; press Stop recording to save it.");
        }

        void FinishRecording(string folder, bool ended)
        {
            string pcap = Path.Combine(folder, "recording.pcapng");
            if (!ended || !File.Exists(pcap))
            {
                string l = Path.Combine(folder, "recorder-log.txt");
                Log("The recording wasn't saved properly. Files are in " + folder + (File.Exists(l) ? "\r\n" + File.ReadAllText(l) : ""));
                return;
            }
            ShowReport(pcap, Path.Combine(folder, "report.txt"));
        }

        void ShowReport(string file, string saveTo)
        {
            string report = Mill55.Capture.Load(file).Report();
            if (saveTo != null) File.WriteAllText(saveTo, report);
            log.AppendText(Environment.NewLine + (report.Length > 200000 ? report.Substring(0, 200000) + "... (the rest is in the saved report)" : report) + Environment.NewLine);
            Log(saveTo != null ? "Saved in " + Path.GetDirectoryName(saveTo) : "End of " + Path.GetFileName(file));
        }

        void OpenRecording()
        {
            using (var d = new OpenFileDialog { Filter = "Network recordings|*.pcapng;*.pcap;*.cap;*.txt|All files|*.*" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { ShowReport(d.FileName, null); }
                catch (Exception e) { Say("The recording couldn't be read. " + e.Message); }
            }
        }

        void SaveLog()
        {
            using (var d = new SaveFileDialog { FileName = "mill55-log.txt", Filter = "Text|*.txt" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { File.WriteAllText(d.FileName, log.Text); }
                catch (Exception e) { Say("The log couldn't be saved. " + e.Message); }
            }
        }

        void Say(string s) { MessageBox.Show(this, s, "Mill 55", MessageBoxButtons.OK, MessageBoxIcon.Information); }

        void OnClosing(object sender, FormClosingEventArgs e)
        {
            if (Real != null)
            {
                if ((Real.State == MillState.Running || Real.State == MillState.Paused) && e.CloseReason == CloseReason.UserClosing && MessageBox.Show(this, "The mill is running. Stop it and close?", "Mill 55", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) { e.Cancel = true; return; }
                Real.Dispose();
            }
            if (listening != null) listening.Cancel();
            if (recordFolder != null)
            {
                try { File.WriteAllText(Path.Combine(recordFolder, "stop"), ""); } catch (IOException) { }
            }
        }
    }
}
