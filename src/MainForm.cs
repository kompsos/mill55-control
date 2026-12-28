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

        readonly MillView view = new MillView { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(6), 0, Theme.Px(6)) };
        readonly ProgramList listing = new ProgramList { Dock = DockStyle.Fill };
        readonly TextBox findings = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None };
        readonly Label[] workPos = new Label[3], machinePos = new Label[3];
        readonly Label stateText = new Label { AutoSize = true, Font = new Font("Segoe UI Semibold", 13), Margin = new Padding(0, 0,  0, Theme.Px(1)) };
        readonly Label messageText = new Label { Dock = DockStyle.Fill, Margin = Padding.Empty, Tag = "muted" };
        readonly Label spindleText = new Label { AutoSize = true, Margin = new Padding(Theme.Px(3), 0, Theme.Px(3), Theme.Px(2)), Tag = "muted" };
        readonly ProgressLine progress = new ProgressLine { Dock = DockStyle.Fill, Margin = Padding.Empty };
        readonly Choice jogStep = new Choice("0.01", "0.1", "1", "10") { SelectedIndex = 2 };
        readonly Choice speedUp = new Choice("1x", "10x", "60x");
        readonly Slider feed = new Slider { Minimum = 10, Maximum = 150, Value = 100, Dock = DockStyle.Top };
        readonly Label feedText = new Label { AutoSize = true, Text = "Feed 100%", Font = Theme.Title };
        readonly Switch changer = new Switch { Text = "Tool changer fitted", Checked = true };
        readonly Switch careful = new Switch { Text = "Careful: slow fast moves", Checked = true, Visible = false };
        readonly NumberBox spindleRpm = new NumberBox(150, 3500, 50, 500, Theme.Px(108));
        readonly NumberBox toolSize = new NumberBox(0.5, 40, 0.5, 6, Theme.Px(124));
        readonly Label banner = new Label { Dock = DockStyle.Fill, Margin = Padding.Empty, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(Theme.Px(14), 0,  0,  0), Font = Theme.Bold, Tag = "own" };
        readonly Choice pages = new Choice("Mill", "Connect to the mill");
        readonly Switch dark = new Switch { Text = "Dark" };
        Control millPage, connectPage;
        FlatButton open, start, pause, stop, home, spindleOn, spindleOff;
        FlatButton[] idleOnly;

        readonly ComboBox adapters = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Dock = DockStyle.Fill };
        readonly Label adapterStatus = new Label { AutoSize = true, MaximumSize = new Size(Theme.Px(900), 0) };
        readonly TextBox host = new TextBox { BorderStyle = BorderStyle.FixedSingle, Text = MillNetwork.ControllerAddress, Width = Theme.Px(130) };
        readonly TextBox log = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, BorderStyle = BorderStyle.None, Font = new Font("Consolas", 9.5f) };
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
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(54))); root.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(32))); root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.Controls.Add(BuildHeader(), 0, 0); root.Controls.Add(banner, 0, 1); root.Controls.Add(body, 0, 2);
            Controls.Add(root);
            pages.Picked += delegate { ShowPage(); };
            ShowPage();

            UseMill(practice);
            LoadProgram(Example, "Example program");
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
            BackColor = Theme.Now.Back;
            foreach (Control c in Controls) Theme.Apply(c, Theme.Now.Back);
            if (IsHandleCreated) Theme.TitleBar(this);
            ColourBanner();
            view.Changed();
        }

        void ColourBanner()
        {
            bool real = Real != null;
            banner.BackColor = real ? Theme.Now.Stop : Theme.Now.IsDark ? Color.FromArgb(24, 52, 36) : Color.FromArgb(216, 240, 222);
            banner.ForeColor = real ? Color.White : Theme.Now.IsDark ? Color.FromArgb(150, 230, 176) : Color.FromArgb(18, 82, 40);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key == Keys.Escape) { mill.Stop(); return true; }
            return base.ProcessCmdKey(ref msg, key);
        }

        static FlatButton Btn(string text, EventHandler click, Look look = Look.Plain)
        {
            var b = new FlatButton { Text = text, Look = look, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(Theme.Px(8), Theme.Px(3), Theme.Px(8), Theme.Px(3)), Margin = new Padding(Theme.Px(3)) };
            b.Click += click;
            return b;
        }

        static FlowLayoutPanel Row(params Control[] c)
        {
            var f = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty };
            foreach (var x in c) { x.Anchor = AnchorStyles.Left; f.Controls.Add(x); }
            return f;
        }

        static Label Head(string t) { return new Label { Text = t, AutoSize = true, Font = Theme.Title, Margin = new Padding(Theme.Px(3), Theme.Px(2), Theme.Px(3), Theme.Px(4)) }; }
        static Label Words(string t) { return new Label { Text = t, AutoSize = true, Margin = new Padding(Theme.Px(3)), Tag = "muted" }; }

        /// <summary>A card with its controls stacked from the top.</summary>
        static Card Stack(params Control[] c)
        {
            var card = new Card { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top };
            var t = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Dock = DockStyle.Top };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (var x in c) t.Controls.Add(x);
            card.Controls.Add(t);
            return card;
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
            var t = new Panel { Size = new Size(Theme.Px(1280), Theme.Px(54)), Dock = DockStyle.Fill, Margin = Padding.Empty };
            pages.Location = new Point(Theme.Px(222), Theme.Px(10));
            dark.AutoSize = false; dark.Size = new Size(Theme.Px(84), Theme.Px(30)); dark.Location = new Point(Theme.Px(1280 - 94), Theme.Px(12)); dark.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            t.Controls.Add(new LogoMark { Location = new Point(Theme.Px(12), Theme.Px(5)), Size = new Size(Theme.Px(30), Theme.Px(44)) });
            t.Controls.Add(new Label { Text = "mill55-control", Location = new Point(Theme.Px(44), Theme.Px(10)), Size = new Size(Theme.Px(170), Theme.Px(34)), TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 14, FontStyle.Bold) });
            t.Controls.Add(pages); t.Controls.Add(dark);
            return t;
        }

        Control BuildMill()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2, Padding = new Padding(Theme.Px(10), Theme.Px(10), Theme.Px(10), Theme.Px(2)) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(316))); root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(300)));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(74)));

            // Left: where the mill is, and moving it by hand.
            var pos = new TableLayoutPanel { AutoSize = true, ColumnCount = 4, Margin = Padding.Empty };
            string[] heads = { "", "Work, mm", "Machine", "" };
            for (int i = 0; i < 4; i++) pos.Controls.Add(new Label { Text = heads[i], AutoSize = true, Font = Theme.Small, Anchor = AnchorStyles.Right, Tag = "muted" }, i, 0);
            var zeros = new FlatButton[3];
            for (int i = 0; i < 3; i++)
            {
                int axis = i;
                pos.Controls.Add(new Label { Text = "XYZ".Substring(i, 1), AutoSize = true, Anchor = AnchorStyles.Left, Font = new Font("Segoe UI Semibold", 14), Margin = Padding.Empty }, 0, i + 1);
                workPos[i] = new Label { AutoSize = false, Width = Theme.Px(118), Height = Theme.Px(34), Margin = Padding.Empty, TextAlign = ContentAlignment.MiddleRight, Font = new Font("Consolas", 18, FontStyle.Bold) };
                machinePos[i] = new Label { AutoSize = false, Width = Theme.Px(70), Height = Theme.Px(34), Margin = Padding.Empty, TextAlign = ContentAlignment.MiddleRight, Font = new Font("Consolas", 10), Tag = "muted" };
                pos.Controls.Add(workPos[i], 1, i + 1); pos.Controls.Add(machinePos[i], 2, i + 1);
                zeros[i] = Btn("Zero", delegate { P3 z = mill.WorkZero; z[axis] = mill.Position[axis]; mill.WorkZero = z; CheckProgram(); });
                zeros[i].Padding = new Padding(Theme.Px(1), Theme.Px(1), Theme.Px(1), Theme.Px(1)); zeros[i].Anchor = AnchorStyles.Right;
                pos.Controls.Add(zeros[i], 3, i + 1);
            }

            var pad = new TableLayoutPanel { AutoSize = true, ColumnCount = 5, RowCount = 3, Margin = Padding.Empty };
            var jogs = new System.Collections.Generic.List<FlatButton>();
            Action<string, int, int, int, int> add = (t, axis, sign, col, row) =>
            {
                var j = new FlatButton { Text = t, Size = new Size(Theme.Px(56), Theme.Px(38)), Margin = new Padding(Theme.Px(3)), Font = Theme.Bold };
                j.Click += delegate { Jog(axis, sign); };
                pad.Controls.Add(j, col, row); jogs.Add(j);
            };
            add("Y+", 1, 1, 1, 0); add("X\u2212", 0, -1, 0, 1); add("X+", 0, 1, 2, 1); add("Y\u2212", 1, -1, 1, 2); add("Z+", 2, 1, 4, 0); add("Z\u2212", 2, -1, 4, 2);
            pad.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); pad.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); pad.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); pad.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(10)));

            spindleOn = Btn("On", delegate { Tell(mill.Spindle(spindleRpm.Value)); });
            spindleOff = Btn("Off", delegate { Tell(mill.Spindle(0)); });
            feed.ValueChanged += delegate { mill.FeedOverride = feed.Value / 100.0; feedText.Text = "Feed " + feed.Value + "%"; };
            changer.CheckedChanged += delegate { practice.SetToolChanger(changer.Checked); ShowChanger(); CheckProgram(); };
            careful.CheckedChanged += delegate { if (Real != null) Real.Careful = careful.Checked; };

            var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, AutoScroll = true, Margin = new Padding(0, 0, Theme.Px(10),  0) };
            left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            left.Controls.Add(Stack(pos));
            left.Controls.Add(Stack(Head("Move by hand"), Row(jogStep, Words("mm a click")), pad));
            left.Controls.Add(Stack(Head("Spindle by hand"), spindleText, Row(spindleRpm, Words("rpm"), spindleOn, spindleOff)));
            left.Controls.Add(Stack(feedText, feed, changer, careful));
            root.Controls.Add(left, 0, 0);
            idleOnly = zeros.Concat(jogs).Concat(new[] { spindleOn, spindleOff }).ToArray();

            // Middle: what it is doing, and the picture. The message has a fixed place so no button ever moves under the mouse.
            var mid = Rows(new RowStyle(SizeType.Absolute, Theme.Px(26)), new RowStyle(SizeType.Absolute, Theme.Px(40)), new RowStyle(SizeType.AutoSize), new RowStyle(SizeType.Percent, 100), new RowStyle(SizeType.Absolute, Theme.Px(14)));
            var look = new Choice("Work", "Machine", "Front", "Side", "Top");
            string[] looks = { "Work", "Machine", "Front", "Side", "Top" };
            look.Picked += delegate { view.Look(looks[look.SelectedIndex]); };
            var reset = Btn("Reset", delegate { view.Look(looks[look.SelectedIndex]); });
            var housing = new Switch { Text = "Housing", Checked = true }; housing.CheckedChanged += delegate { view.ShowHousing = housing.Checked; view.Changed(); };
            var path = new Switch { Text = "Path", Checked = true }; path.CheckedChanged += delegate { view.ShowPath = path.Checked; view.Changed(); };
            mid.Controls.Add(stateText, 0, 0); mid.Controls.Add(messageText, 0, 1); mid.Controls.Add(Row(look, reset, housing, path), 0, 2); mid.Controls.Add(view, 0, 3); mid.Controls.Add(progress, 0, 4);
            root.Controls.Add(mid, 1, 0);

            // Right: the program.
            var card = new Card { Dock = DockStyle.Fill, Margin = new Padding(Theme.Px(10), 0,  0, Theme.Px(8)) };
            var right = Rows(new RowStyle(SizeType.AutoSize), new RowStyle(SizeType.Percent, 62), new RowStyle(SizeType.AutoSize), new RowStyle(SizeType.Percent, 38), new RowStyle(SizeType.AutoSize), new RowStyle(SizeType.AutoSize));
            toolSize.ValueChanged += delegate { view.ToolDiameter = toolSize.Value; if (mill.State == MillState.Ready || mill.State == MillState.Off) view.NewBlock(); else view.Changed(); };
            right.Controls.Add(Head("Program"), 0, 0); right.Controls.Add(listing, 0, 1);
            right.Controls.Add(Head("Check"), 0, 2); right.Controls.Add(findings, 0, 3);
            right.Controls.Add(Row(Words("Tool in picture, mm"), toolSize), 0, 4);
            right.Controls.Add(Btn("Fresh block in picture", delegate { view.NewBlock(); }), 0, 5);
            card.Controls.Add(right);
            root.Controls.Add(card, 2, 0);

            // Bottom: running it. Stop is always in the same corner.
            open = Btn("Open program...", delegate { OpenProgram(); });
            home = Btn("Home", delegate { Tell(mill.Home()); });
            start = Btn("Start", delegate { StartRun(); }, Look.Go);
            pause = Btn("Pause", delegate { if (mill.State == MillState.Running) mill.Pause(); else { string why = mill.Resume(); if (why != null) Say(why); } }, Look.Accent);
            stop = Btn("STOP / RESET  (Esc)", delegate { mill.Stop(); }, Look.Stop);
            foreach (var b in new[] { open, home, start, pause }) { b.AutoSize = false; b.Size = new Size(Theme.Px(b == open ? 140 : 104), Theme.Px(44)); b.Font = Theme.Title; }
            stop.AutoSize = false; stop.Dock = DockStyle.Fill; stop.Font = new Font("Segoe UI", 13, FontStyle.Bold); stop.Margin = new Padding(Theme.Px(10), Theme.Px(3), 0, Theme.Px(3));
            var bar = new Card { Dock = DockStyle.Fill, Padding = new Padding(Theme.Px(8), Theme.Px(6), Theme.Px(8), Theme.Px(7)) };
            var barRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
            barRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); barRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); barRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(292)));
            barRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var play = Row(Words("Playback"), speedUp); play.Anchor = AnchorStyles.None;
            barRow.Controls.Add(Row(open, home, start, pause), 0, 0); barRow.Controls.Add(play, 1, 0); barRow.Controls.Add(stop, 2, 0);
            bar.Controls.Add(barRow);
            root.Controls.Add(bar, 0, 1); root.SetColumnSpan(bar, 3);
            return root;
        }

        void ShowChanger() { view.Changer = Real == null ? changer.Checked : version.Text.IndexOf("with tool changer", StringComparison.OrdinalIgnoreCase) >= 0; view.Changed(); }

        Control BuildConnect()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(Theme.Px(10), Theme.Px(10), Theme.Px(10), Theme.Px(2)) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 4; i++) root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            refresh = Btn("Refresh", delegate { LoadAdapters(); });
            setAddress = Btn("Set address for the mill", delegate { ChangeAddress(true); });
            automatic = Btn("Put back to automatic", delegate { ChangeAddress(false); });
            adapters.Width = Theme.Px(420); adapters.Dock = DockStyle.None;
            adapters.SelectedIndexChanged += delegate { ShowAdapter(); };
            root.Controls.Add(Stack(Head("1. Choose the network port the mill is plugged into"), Row(adapters, refresh, setAddress, automatic), adapterStatus));

            getFiles = Btn("Download from EMCO", delegate { DownloadFiles(); });
            pickFiles = Btn("Choose Machine.zip...", delegate { PickFiles(); });
            root.Controls.Add(Stack(Head("2. Get EMCO's setup files (once)"), Row(getFiles, pickFiles, filesText)));

            version.Items.AddRange(MillSetup.Titles); version.SelectedIndex = 0;
            drive.Items.AddRange(new object[] { "Lenze", "Felderer" }); drive.SelectedIndex = 0;
            connect = Btn("Connect to the real mill", delegate { ConnectNow(); }, Look.Accent);
            root.Controls.Add(Stack(Head("3. Connect"), Row(Words("Machine"), version, Words("Spindle drive in the cabinet"), drive), Row(Words("Controller address"), host, connect)));

            listen = Btn("Call and listen", delegate { ListenNow(); });
            record = Btn("Start recording", delegate { ToggleRecording(); });
            root.Controls.Add(Stack(Head("If connecting fails"),
                Row(listen, record, Btn("Open a recording...", delegate { OpenRecording(); }), Btn("Save log...", delegate { SaveLog(); }), Btn("Open the log folder", delegate { Directory.CreateDirectory(DataFolder); Process.Start(DataFolder); })),
                Words("Listening sends no commands. Recording keeps what passes over the network cable. Every connection is also written to the log folder.")));
            ShowFiles();
            var card = new Card { Dock = DockStyle.Fill }; card.Controls.Add(log);
            root.Controls.Add(card);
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
            listing.BeginUpdate(); listing.Items.Clear();
            listing.Items.AddRange(program.Lines.Cast<object>().ToArray());
            listing.EndUpdate();
            CheckProgram();
        }

        void CheckProgram()
        {
            travelProblem = PracticeMill.CheckTravel(program, mill.WorkZero, mill.Travel);
            view.Fits = travelProblem == null;
            var sb = new StringBuilder(programName).AppendLine();
            if (program.HasMoves)
            {
                P3 s = program.Max - program.Min;
                sb.AppendLine("Size " + s.X.ToString("0.0") + " x " + s.Y.ToString("0.0") + " x " + s.Z.ToString("0.0") + " mm, about " + Math.Ceiling(program.Estimate().TotalMinutes) + " min");
            }
            sb.AppendLine(travelProblem == null ? "Fits in the mill's travel from this work zero." : "Doesn't fit. " + travelProblem);
            foreach (var i in program.Issues.Take(200)) sb.AppendLine(i.ToString());
            if (program.Issues.Count == 0) sb.AppendLine("No problems found.");
            findings.Text = sb.ToString();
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
            stateText.Text = (Real != null ? "Real mill: " : "Practice mill: ") + (mill.State == MillState.Ready && Real != null && Real.Busy ? "Busy" : mill.State == MillState.Ready && !mill.Homed ? "Not homed" : names[(int)mill.State]);
            if (now > hintUntil) hint = null;
            string problem = mill.Problem;
            messageText.Text = hint ?? (mill.Message + (problem != null && !mill.Message.Contains(problem.TrimEnd('.')) ? "\r\n" + problem : ""));
            spindleText.Text = mill.Rpm == 0 ? "Spindle off" : "Spindle " + Math.Abs(mill.Rpm).ToString("0") + " rpm" + (mill.Rpm < 0 ? " (reverse)" : "");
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
