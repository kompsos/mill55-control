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

        readonly ToolpathView view = new ToolpathView { Dock = DockStyle.Fill };
        readonly ListBox listing = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true };
        readonly TextBox findings = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = SystemColors.Window };
        readonly Label[] workPos = new Label[3], machinePos = new Label[3];
        readonly Label stateText = new Label { AutoSize = true, Font = new Font("Segoe UI", 12, FontStyle.Bold) };
        readonly Label messageText = new Label { AutoSize = true, MaximumSize = new Size(280, 0) };
        readonly Label spindleText = new Label { AutoSize = true };
        readonly ProgressBar progress = new ProgressBar { Dock = DockStyle.Fill, Maximum = 1000 };
        readonly ComboBox jogStep = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 90 };
        readonly ComboBox speedUp = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 90 };
        readonly TrackBar feed = new TrackBar { Minimum = 10, Maximum = 150, Value = 100, TickFrequency = 10, Dock = DockStyle.Fill };
        readonly Label feedText = new Label { AutoSize = true, Text = "Feed 100%" };
        readonly CheckBox changer = new CheckBox { Text = "Tool changer fitted", Checked = true, AutoSize = true };
        readonly CheckBox careful = new CheckBox { Text = "Careful: slow fast moves", Checked = true, AutoSize = true, Visible = false };
        readonly NumericUpDown spindleRpm = new NumericUpDown { Minimum = 150, Maximum = 3500, Increment = 50, Value = 500, Width = 80 };
        readonly Label banner = new Label { Dock = DockStyle.Top, AutoSize = false, Height = 34, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(10, 0, 0, 0), Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
        readonly TabControl tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(14, 5) };
        Button open, start, pause, stop, home, spindleOn, spindleOff;
        Button[] idleOnly;

        readonly ComboBox adapters = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
        readonly Label adapterStatus = new Label { AutoSize = true, MaximumSize = new Size(900, 0) };
        readonly TextBox host = new TextBox { Text = MillNetwork.ControllerAddress, Width = 130 };
        readonly TextBox log = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 9), BackColor = SystemColors.Window };
        readonly ComboBox version = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 330 };
        readonly ComboBox drive = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
        readonly Label filesText = new Label { AutoSize = true };
        bool connecting;
        Button connect, getFiles, pickFiles, listen, record, setAddress, automatic, refresh;
        CancellationTokenSource listening;
        string recordFolder;
        Process recordHelper;

        readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 40 };
        readonly Stopwatch watch = Stopwatch.StartNew();
        double lastTick;

        public MainForm()
        {
            Text = "Mill 55";
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(1180, 740);
            MinimumSize = new Size(980, 640);
            StartPosition = FormStartPosition.CenterScreen;

            mill = practice;
            var a = new TabPage("Mill") { BackColor = SystemColors.Control };
            var b = new TabPage("Connect to the mill") { BackColor = SystemColors.Control };
            a.Controls.Add(BuildPractice());
            b.Controls.Add(BuildConnect());
            tabs.TabPages.Add(a); tabs.TabPages.Add(b);
            Controls.Add(tabs);
            Controls.Add(banner);

            UseMill(practice);
            LoadProgram(Example, "Example program");
            LoadAdapters();
            clock.Tick += delegate { Tick(); };
            clock.Start();
            FormClosing += OnClosing;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key == Keys.Escape) { mill.Stop(); return true; }
            return base.ProcessCmdKey(ref msg, key);
        }

        static Button Btn(string text, EventHandler click)
        {
            var b = new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 3, 8, 3), Margin = new Padding(3) };
            b.Click += click;
            return b;
        }

        static FlowLayoutPanel Row(params Control[] c)
        {
            var f = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0) };
            foreach (var x in c) { if (x is Label || x is CheckBox) x.Margin = new Padding(3, 9, 3, 3); f.Controls.Add(x); }
            return f;
        }

        static Label Head(string t) { return new Label { Text = t, AutoSize = true, Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), Margin = new Padding(3, 12, 3, 4) }; }

        Control BuildPractice()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2, Padding = new Padding(6) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 320));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 300));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            open = Btn("Open program...", delegate { OpenProgram(); });
            start = Btn("Start", delegate { StartRun(); });
            pause = Btn("Pause", delegate { if (mill.State == MillState.Running) mill.Pause(); else { string why = mill.Resume(); if (why != null) Say(why); } });
            stop = Btn("Stop / reset (Esc)", delegate { mill.Stop(); });
            stop.BackColor = Color.FromArgb(190, 32, 32); stop.ForeColor = Color.White; stop.FlatStyle = FlatStyle.Flat;
            speedUp.Items.AddRange(new object[] { "Real time", "10x faster", "60x faster" }); speedUp.SelectedIndex = 0;
            var angled = new CheckBox { Text = "View at an angle", Checked = true, AutoSize = true };
            angled.CheckedChanged += delegate { view.Angled = angled.Checked; view.Invalidate(); };
            home = Btn("Home", delegate { Tell(mill.Home()); });
            var bar = Row(home, open, start, pause, stop, new Label { Text = "Playback:", AutoSize = true }, speedUp, angled);
            root.Controls.Add(bar, 0, 0); root.SetColumnSpan(bar, 3);

            var left = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
            left.Controls.Add(stateText); left.Controls.Add(messageText);
            var pos = new TableLayoutPanel { AutoSize = true, ColumnCount = 4, Margin = new Padding(0, 8, 0, 0) };
            string[] heads = { "", "From work zero", "On the mill", "" };
            for (int i = 0; i < 4; i++) pos.Controls.Add(new Label { Text = heads[i], AutoSize = true, ForeColor = SystemColors.GrayText }, i, 0);
            var zeros = new Button[3];
            for (int i = 0; i < 3; i++)
            {
                int axis = i;
                pos.Controls.Add(new Label { Text = "XYZ".Substring(i, 1), AutoSize = true, Font = new Font("Segoe UI", 14, FontStyle.Bold) }, 0, i + 1);
                workPos[i] = new Label { AutoSize = false, Width = 110, Height = 32, TextAlign = ContentAlignment.MiddleRight, Font = new Font("Consolas", 15, FontStyle.Bold) };
                machinePos[i] = new Label { AutoSize = false, Width = 75, Height = 32, TextAlign = ContentAlignment.MiddleRight, Font = new Font("Consolas", 10) };
                pos.Controls.Add(workPos[i], 1, i + 1); pos.Controls.Add(machinePos[i], 2, i + 1);
                zeros[i] = Btn("Zero", delegate { P3 z = mill.WorkZero; z[axis] = mill.Position[axis]; mill.WorkZero = z; CheckProgram(); });
                pos.Controls.Add(zeros[i], 3, i + 1);
            }
            left.Controls.Add(pos);
            left.Controls.Add(spindleText);
            left.Controls.Add(Head("Move by hand"));
            jogStep.Items.AddRange(new object[] { "0.01 mm", "0.1 mm", "1 mm", "10 mm" }); jogStep.SelectedIndex = 2;
            left.Controls.Add(Row(new Label { Text = "Step", AutoSize = true }, jogStep));
            var pad = new TableLayoutPanel { AutoSize = true, ColumnCount = 4, RowCount = 3 };
            var jogs = new System.Collections.Generic.List<Button>();
            Action<string, int, int, int, int> add = (t, axis, sign, col, row) =>
            {
                var j = new Button { Text = t, Size = new Size(56, 38), Margin = new Padding(3) };
                j.Click += delegate { Jog(axis, sign); };
                pad.Controls.Add(j, col, row); jogs.Add(j);
            };
            add("Y+", 1, 1, 1, 0); add("X-", 0, -1, 0, 1); add("X+", 0, 1, 2, 1); add("Y-", 1, -1, 1, 2); add("Z+", 2, 1, 3, 0); add("Z-", 2, -1, 3, 2);
            left.Controls.Add(pad);
            left.Controls.Add(Head("Spindle by hand"));
            spindleOn = Btn("On", delegate { Tell(mill.Spindle((double)spindleRpm.Value)); });
            spindleOff = Btn("Off", delegate { Tell(mill.Spindle(0)); });
            left.Controls.Add(Row(spindleRpm, new Label { Text = "rpm", AutoSize = true }, spindleOn, spindleOff));
            left.Controls.Add(Head("Speed"));
            left.Controls.Add(feedText);
            feed.Width = 270; feed.Dock = DockStyle.None;
            feed.ValueChanged += delegate { mill.FeedOverride = feed.Value / 100.0; feedText.Text = "Feed " + feed.Value + "%"; };
            left.Controls.Add(feed);
            changer.CheckedChanged += delegate { practice.SetToolChanger(changer.Checked); CheckProgram(); };
            left.Controls.Add(changer);
            careful.CheckedChanged += delegate { if (Real != null) Real.Careful = careful.Checked; };
            left.Controls.Add(careful);
            root.Controls.Add(left, 0, 1);
            idleOnly = zeros.Concat(jogs).Concat(new[] { spindleOn, spindleOff }).ToArray();

            var mid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            mid.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); mid.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            mid.Controls.Add(view, 0, 0); mid.Controls.Add(progress, 0, 1);
            root.Controls.Add(mid, 1, 1);

            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize)); right.RowStyles.Add(new RowStyle(SizeType.Percent, 62));
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize)); right.RowStyles.Add(new RowStyle(SizeType.Percent, 38));
            listing.Font = new Font("Consolas", 9.5f);
            right.Controls.Add(Head("Program"), 0, 0); right.Controls.Add(listing, 0, 1);
            right.Controls.Add(Head("Check"), 0, 2); right.Controls.Add(findings, 0, 3);
            root.Controls.Add(right, 2, 1);
            return root;
        }

        Control BuildConnect()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 12, Padding = new Padding(10) };
            for (int i = 0; i < 11; i++) root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Func<string, Label> text = t => new Label { Text = t, AutoSize = true, MaximumSize = new Size(1100, 0), Margin = new Padding(3, 0, 3, 4) };

            root.Controls.Add(Head("1. Choose the network port the mill is plugged into"));
            refresh = Btn("Refresh", delegate { LoadAdapters(); });
            setAddress = Btn("Set address for the mill", delegate { ChangeAddress(true); });
            automatic = Btn("Put back to automatic", delegate { ChangeAddress(false); });
            adapters.Width = 420; adapters.Dock = DockStyle.None;
            adapters.SelectedIndexChanged += delegate { ShowAdapter(); };
            root.Controls.Add(Row(adapters, refresh, setAddress, automatic));
            root.Controls.Add(adapterStatus);
            root.Controls.Add(Head("2. Get EMCO's setup files (once)"));
            getFiles = Btn("Download from EMCO", delegate { DownloadFiles(); });
            pickFiles = Btn("Choose Machine.zip...", delegate { PickFiles(); });
            root.Controls.Add(Row(getFiles, pickFiles, filesText));
            root.Controls.Add(Head("3. Connect"));
            version.Items.AddRange(MillSetup.Titles); version.SelectedIndex = 0;
            drive.Items.AddRange(new object[] { "Lenze", "Felderer" }); drive.SelectedIndex = 0;
            connect = Btn("Connect to the real mill", delegate { ConnectNow(); });
            root.Controls.Add(Row(new Label { Text = "Machine", AutoSize = true }, version, new Label { Text = "Spindle drive in the cabinet", AutoSize = true }, drive));
            root.Controls.Add(Row(new Label { Text = "Controller address", AutoSize = true }, host, connect));
            root.Controls.Add(Head("If connecting fails"));
            listen = Btn("Call and listen", delegate { ListenNow(); });
            record = Btn("Start recording", delegate { ToggleRecording(); });
            root.Controls.Add(Row(listen, record, Btn("Open a recording...", delegate { OpenRecording(); }), Btn("Save log...", delegate { SaveLog(); }), Btn("Open the log folder", delegate { Directory.CreateDirectory(DataFolder); Process.Start(DataFolder); })));
            root.Controls.Add(text("Listening sends no commands. Recording keeps what passes over the network cable. Every connection is also written to the log folder."));
            ShowFiles();
            root.Controls.Add(log);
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
            listing.BeginUpdate(); listing.Items.Clear();
            int n = 0;
            listing.Items.AddRange(program.Lines.Select(l => (object)((++n).ToString().PadLeft(4) + "  " + l)).ToArray());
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
            view.Invalidate();
        }

        void Tell(string why) { if (why != null) { hint = why; hintUntil = watch.Elapsed.TotalSeconds + 6; } }
        string hint; double hintUntil;

        void StartRun()
        {
            if (Real != null && MessageBox.Show(this, "This starts the real mill.\r\n\r\nIs the work zero set, the tool clear of the vise, and your hand near the red emergency stop?", "Mill 55", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            string why = mill.Start();
            if (why != null) Say(why);
        }

        void UseMill(IMill m)
        {
            mill = m; view.Mill = m;
            bool real = m is RealMill;
            banner.Text = real ? "REAL MILL. The buttons on the Mill tab move the machine. In danger use the red emergency stop on the mill, not this screen."
                               : "Practice mill. Nothing real moves. To use your machine, go to the \"Connect to the mill\" tab.";
            banner.BackColor = real ? Color.FromArgb(190, 32, 32) : Color.FromArgb(214, 232, 214);
            banner.ForeColor = real ? Color.White : Color.FromArgb(20, 60, 20);
            speedUp.Enabled = changer.Visible = !real; careful.Visible = real;
            if (real) { speedUp.SelectedIndex = 0; careful.Checked = true; }
            if (feed.Value != 100) feed.Value = 100;
            m.FeedOverride = 1;
            if (program != null) { m.Load(program); CheckProgram(); }
            view.Invalidate();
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
            progress.Value = (int)(mill.Progress * 1000);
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
            view.Invalidate();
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
                tabs.SelectedIndex = 0;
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
