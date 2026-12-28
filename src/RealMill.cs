using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Mill55
{
    /// <summary>The three files EMCO's controller needs at every start, read from EMCO's own Machine.zip.</summary>
    public class MillSetup
    {
        public const string Page = "https://www.emco-world.com/en/products/industrial-training/softwarecontrols/winnc/fanuc-series-31i.html";
        public const string Download = "https://www.emco-world.com/fileadmin/user_upload/_Group/Software/Machine.zip";
        public static readonly string[] Names = { "mill55a", "mill55b", "mill55_", "mill55c", "mill55d" };
        public static readonly string[] Titles =
        {
            "Standard Concept Mill 55", "With rotary axis (untested)", "Tool changer version, short Z (untested)",
            "With tool changer (untested)", "With tool changer and rotary axis (untested)"
        };
        static readonly int[] PlcVersion = { 2, 4, 1, 8, 16 };

        public string Name;
        public byte[] Machine, SimPlc, Plc, Options;

        public static MillSetup Load(string zipFile, int version, bool lenze)
        {
            var s = new MillSetup { Name = Names[version] };
            using (var z = ZipFile.OpenRead(zipFile))
            {
                s.Machine = Read(z, s.Name + ".msd");
                s.SimPlc = Read(z, "simacc.awl");
                s.Plc = Read(z, "mill55.awl");
            }
            // B2 = network controller fitted, B20 = make of the spindle drive, B100 = machine version.
            s.Options = Encoding.ASCII.GetBytes("[PLC-MSD]\r\nB2=1\r\nB20=" + (lenze ? 1 : 0) + "\r\nB100=" + PlcVersion[version] + "\r\n");
            return s;
        }

        static byte[] Read(ZipArchive z, string name)
        {
            var e = z.Entries.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
            if (e == null) throw new InvalidDataException("That zip doesn't contain " + name + ". It has to be Machine.zip from EMCO's website.");
            if (e.Length > 5000000) throw new InvalidDataException(name + " is too big to be the right file.");
            using (var s = e.Open()) { var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); }
        }
    }

    /// <summary>
    /// Controls the mill through its original EMCO controller over the network.
    /// The message numbers were worked out from EMCO's own controller program and tested against that
    /// program in a simulation. Limits, door and emergency stop are also enforced by the controller itself.
    /// </summary>
    public class RealMill : IMill, IDisposable
    {
        const int MaxQueued = 24;
        const double QueueSeconds = 2.0;
        const double LostSeconds = 2.0;

        class Block { public int Op; public double Seconds; }

        readonly object gate = new object();
        readonly Action<string> report;
        readonly string logFile;
        readonly Stopwatch clock = Stopwatch.StartNew();
        TcpClient client;
        Thread worker;
        StreamWriter log;
        volatile bool closing;
        MillSetup setup;

        double[] low, high;                        // travel limits in the controller's coordinates, mm
        readonly double[] pos = new double[3];
        readonly bool[] referenced = new bool[3];
        byte[] alarms = new byte[32], notices = new byte[32];
        bool homing, jogging, controllerReady = true;
        double homingSince, homedAt, readyAt, probedAt, jogSince, lastHeard, resetAt = -1, endedAt = -1, spindleSpeed;

        Program55 program;
        int next;                                  // next operation to send
        readonly List<Block> sent = new List<Block>();
        int finishedBlocks, credits;
        bool endSent, startSent;
        OpKind breakKind;                          // why the current stretch of the program ends
        int breakTool;
        double[] planned;                          // where the sent moves end, controller coordinates, mm
        double[] resumeAt;                         // program position to return to after a break
        int programDir; double programRpm;
        bool careful = true;
        double feedOverride = 1;

        public MillState State { get; private set; }
        public string Message { get; private set; }
        public P3 WorkZero { get; set; }
        public int CurrentLine { get; private set; }
        public bool Homed { get { lock (gate) return referenced[0] && referenced[1] && referenced[2] && !homing; } }
        public bool Busy { get { lock (gate) return homing || jogging || whenReady != null || resetAt >= 0 || endedAt >= 0 || clock.Elapsed.TotalSeconds < readyAt; } }
        public bool Connected { get { return State != MillState.Off; } }

        public P3 Travel { get { lock (gate) return low == null ? new P3(190, 140, 260) : new P3(high[0] - low[0], high[1] - low[1], high[2] - low[2]); } }
        public P3 Position { get { lock (gate) return low == null ? new P3() : new P3(pos[0] - low[0], pos[1] - low[1], pos[2] - low[2]); } }
        public double Rpm { get { lock (gate) return Math.Abs(spindleSpeed) < 1 ? 0 : spindleSpeed; } }
        public double Progress { get { lock (gate) return program == null || program.Ops.Count == 0 || State == MillState.Ready ? 0 : Math.Min(1, (double)OpNow() / program.Ops.Count); } }

        public double FeedOverride
        {
            get { return feedOverride; }
            set { lock (gate) { feedOverride = Math.Max(0.1, Math.Min(1.5, value)); if (Connected) SendOverride(); } }
        }

        /// <summary>Holds fast moves to 300 mm/min and hand moves to 150 mm/min, for the first tries.</summary>
        public bool Careful
        {
            get { return careful; }
            set { lock (gate) { careful = value; if (Connected) SendSpeeds(); } }
        }

        public RealMill(Action<string> report, string logFile)
        {
            this.report = report; this.logFile = logFile; Message = ""; State = MillState.Off;
        }

        // ---- connection ----

        /// <summary>Connects and starts the controller. Takes up to half a minute; call it off the screen's thread.</summary>
        public void Connect(string host, int port, MillSetup files)
        {
            if (client != null) throw new InvalidOperationException("Already connected.");
            setup = files;
            var c = new TcpClient(AddressFamily.InterNetwork) { NoDelay = true, SendTimeout = 3000 };
            try
            {
                var w = c.BeginConnect(IPAddress.Parse(host), port, null, null);
                if (!w.AsyncWaitHandle.WaitOne(6000)) throw new IOException("No answer from " + host + ". Check that the mill is on, the cable is in, and it has had two minutes to start.");
                c.EndConnect(w);
            }
            catch { c.Close(); throw; }
            client = c;
            if (logFile != null) { Directory.CreateDirectory(Path.GetDirectoryName(logFile)); log = new StreamWriter(logFile) { AutoFlush = true }; }
            started.Reset(); failure = null;
            worker = new Thread(Work) { IsBackground = true, Name = "Mill link" };
            worker.Start();
            if (!started.WaitOne(30000)) { failure = "The controller took the call but didn't finish starting."; }
            if (failure != null) { string f = failure; Dispose(); throw new IOException(f); }
        }

        readonly ManualResetEvent started = new ManualResetEvent(false);
        volatile string failure;

        public void Dispose()
        {
            lock (gate)
            {
                if (client == null) return;
                if (Connected && !closing) try { Send(0x6004, 1, null); } catch (IOException) { }
                closing = true;
                State = MillState.Off;
            }
            Thread.Sleep(150);
            client.Close();
            if (Thread.CurrentThread != worker) worker.Join(2000);
            if (log != null) log.Dispose();
        }

        static byte[] D(double v) { return BitConverter.GetBytes(v); }
        static byte[] U2(int v) { return BitConverter.GetBytes((ushort)v); }
        static byte[] Join(params byte[][] parts) { return parts.SelectMany(p => p).ToArray(); }

        void Note(string s) { if (log != null) lock (log) { try { log.WriteLine(clock.Elapsed.TotalSeconds.ToString("0.000") + " " + s); } catch (ObjectDisposedException) { } } }

        static string Hex(byte[] d) { return BitConverter.ToString(d, 0, Math.Min(d.Length, 64)).Replace("-", ""); }

        void Raw(int type, int length, uint param, byte[] data)
        {
            var b = new byte[8 + data.Length];
            BitConverter.GetBytes((ushort)type).CopyTo(b, 0);
            BitConverter.GetBytes((ushort)length).CopyTo(b, 2);
            BitConverter.GetBytes(param).CopyTo(b, 4);
            data.CopyTo(b, 8);
            int done = 0;
            try { while (done < b.Length) done += client.Client.Send(b, done, b.Length - done, SocketFlags.None); }
            catch (SocketException e) { throw new IOException(e.Message, e); }
            catch (ObjectDisposedException e) { throw new IOException("closed", e); }
        }

        void Send(int type, uint param, byte[] data)
        {
            data = data ?? new byte[0];
            Note("> " + type.ToString("X4") + " " + param.ToString("X8") + " " + Hex(data));
            Raw(type, data.Length, param, data);
        }

        void SendFile(int index, byte[] data) { Note("> file " + index + ", " + data.Length + " bytes"); Raw(0x4008, index, (uint)data.Length, data); }

        void Command(int type, int value = 0, byte[] data = null) { Send(type, (uint)value << 16, data); }

        void SendSetup()
        {
            SendFile(6, setup.Options);
            SendFile(0, setup.Machine);
            SendFile(3, new byte[0]);
            SendFile(4, setup.SimPlc);
            SendFile(5, setup.Plc);
            var b = new byte[436];
            Encoding.ASCII.GetBytes(setup.Name).CopyTo(b, 0x140);
            b[0x161] = b[0x162] = 0xFF;            // one channel only
            b[0x164] = 1; b[0x16C] = 4;            // control type and working units, as EMCO's software sends them
            b[0x173] = b[0x174] = b[0x179] = b[0x17A] = b[0x17B] = b[0x17C] = 1;
            Send(0x4002, 0, b);
        }

        void SendOverride() { Command(0x6801, (int)Math.Round(feedOverride * 1000)); }

        void SendSpeeds()
        {
            Send(0x580E, 0, D(careful ? 0.005 : Program55.MaxFeed / 60000));
            Send(0x580A, 0, D(careful ? 0.0025 : 0.010));
        }

        void Work()
        {
            var buf = new byte[65536];
            var data = new List<byte>();
            string end = null;
            try
            {
                var sock = client.Client;
                lastHeard = clock.Elapsed.TotalSeconds;
                while (!closing)
                {
                    if (sock.Poll(5000, SelectMode.SelectRead))
                    {
                        int n = sock.Receive(buf);
                        if (n == 0) { end = "The controller closed the connection."; break; }
                        lastHeard = clock.Elapsed.TotalSeconds;
                        for (int i = 0; i < n; i++) data.Add(buf[i]);
                        int used = 0;
                        while (data.Count - used >= 8)
                        {
                            var h = data.GetRange(used, 8).ToArray();
                            int type = BitConverter.ToUInt16(h, 0), len = BitConverter.ToUInt16(h, 2);
                            uint par = BitConverter.ToUInt32(h, 4);
                            long body = type == 0x4008 ? (long)par : len;
                            if (body > 1000000) throw new IOException("The controller sent something this app doesn't understand.");
                            if (data.Count - used < 8 + body) break;
                            var d = data.GetRange(used + 8, (int)body).ToArray();
                            used += 8 + (int)body;
                            lock (gate) if (!closing) Received(type, len, par, d);
                        }
                        data.RemoveRange(0, used);
                    }
                    else if (Connected && clock.Elapsed.TotalSeconds - lastHeard > LostSeconds) { end = "The mill stopped answering."; break; }
                    lock (gate) if (!closing && Connected) { try { Step(); } catch (LeavesTravel e) { Abort(e.Message); } }
                }
            }
            catch (SocketException e) { end = "The connection failed: " + e.Message; }
            catch (IOException e) { end = "The connection failed: " + e.Message; }
            catch (ObjectDisposedException) { }
            if (closing) return;
            bool wasOn;
            lock (gate)
            {
                wasOn = Connected;
                State = MillState.Off; homing = jogging = false; whenReady = null; Array.Clear(referenced, 0, 3);
                Message = (end ?? "Disconnected.") + (wasOn ? " If anything is still moving, press the red emergency stop." : "");
            }
            Note("! " + Message);
            if (!wasOn) { failure = failure ?? Message; started.Set(); }
            else report(Message);
        }

        // ---- what the controller says ----

        void Received(int type, int len, uint par, byte[] d)
        {
            if (type != 0x880 && type != 0x802 && type != 0x803 && type != 0x4000) Note("< " + type.ToString("X4") + " " + par.ToString("X8") + " " + (type == 0x4008 ? "file " + len + ", " + d.Length + " bytes" : Hex(d)));
            int hi = (int)(par >> 16);
            switch (type)
            {
                case 0x1F: SendSetup(); return;
                case 1:
                    if (Connected) return;
                    State = MillState.Ready;
                    Message = "Connected. Home the mill next.";
                    SendOverride(); Command(0x6802, 1000); SendSpeeds(); Command(0x6815, 0);
                    if (low != null) started.Set();
                    return;
                case 0x802:
                    for (int i = 0; i + 18 <= d.Length; i += 18) if (d[i] < 3) pos[d[i]] = BitConverter.ToDouble(d, i + 2) * 1000;
                    return;
                case 0x824: case 0x825:
                    if (d.Length >= 24)
                    {
                        var v = new double[3];
                        for (int i = 0; i < 3; i++) v[i] = BitConverter.ToDouble(d, i * 8) * 1000;
                        if (type == 0x824) lowSeen = v; else highSeen = v;
                        if (lowSeen != null && highSeen != null)
                        {
                            bool first = low == null;
                            low = lowSeen; high = highSeen;
                            if (first) WorkZero = new P3((high[0] - low[0]) / 2, (high[1] - low[1]) / 2, 40);
                            if (Connected) started.Set();
                        }
                    }
                    return;
                case 0x808: for (int i = 0; i < 3 && i < d.Length; i++) referenced[i] = d[i] != 0; return;
                case 0x846: if (d.Length >= 8) spindleSpeed = BitConverter.ToDouble(d, 0) * 60; return;
                case 0x0F: Bits(ref alarms, d); if (alarms.Any(b => b != 0)) Alarmed(); return;
                case 0x10: Bits(ref notices, d); return;
                case 0x81D: mode = hi; modeAt = clock.Elapsed.TotalSeconds; return;
                case 0x813: controllerReady = hi != 0; return;
                case 0x80F: if (State == MillState.Running || State == MillState.Paused) credits++; return;
                case 0x826:
                    if (jogging) { jogging = false; readyAt = clock.Elapsed.TotalSeconds + 0.25; return; }   // the last position follows shortly
                    if (d.Length >= 4) finishedBlocks = Math.Max(finishedBlocks, Math.Min(sent.Count, BitConverter.ToInt32(d, 0)));
                    return;
                case 0x834: if (State == MillState.Running) Abort("The controller refused to start. " + (Problem ?? "Check that the door is shut.")); return;
                case 0x0D: if (startSent && hi == 0 && (par & 0xFFFF) == 2) endedAt = clock.Elapsed.TotalSeconds; return;
                case 0x806: if (resetSent) resetAt = -1; return;
            }
            if (type >= 0x7000 && type < 0x8000)
            {
                string t = ErrorText(type, hi);
                Note("! " + t);
                if (!Connected) { failure = t; started.Set(); return; }
                if (State == MillState.Running || State == MillState.Paused || homing || jogging) Abort(t); else Message = t;
                report(t);
            }
        }
        double[] lowSeen, highSeen;

        static void Bits(ref byte[] store, byte[] d) { var n = new byte[32]; Array.Copy(d, n, Math.Min(32, d.Length)); store = n; }

        static string ErrorText(int type, int value)
        {
            switch (type)
            {
                case 0x7041: return "An axis reached the end of its travel.";
                case 0x700B: return "The controller didn't accept the machine file.";
                case 0x701F: return "The controller didn't accept the safety program file.";
                default: return "The controller reported error " + type + " (" + value + ").";
            }
        }

        static readonly Dictionary<int, string> Texts = new Dictionary<int, string>
        {
            { 6000, "Emergency stop is pressed" }, { 6009, "Fault in the safety circuit" }, { 6010, "X drive not ready" }, { 6011, "Y drive not ready" },
            { 6012, "Z drive not ready" }, { 6013, "Spindle drive not ready" }, { 6024, "Door was opened while the mill was running" },
            { 6072, "Vise not ready" }, { 7000, "Unknown tool number" }, { 7016, "Drives are off" }, { 7017, "Home the mill first" }, { 7020, "Special mode is active" },
            { 7022, "The tool changer needs homing" }, { 7023, "Waiting for the spindle drive" }, { 7040, "The door is open" }, { 7042, "The automatic door needs one open and close" }, { 7054, "The vise is open" }
        };

        static IEnumerable<string> Names(byte[] bits, int start)
        {
            for (int i = 0; i < 256; i++)
            {
                if ((bits[i / 8] >> (i % 8) & 1) == 0) continue;
                string t;
                yield return Texts.TryGetValue(start + i, out t) ? t : "EMCO message " + (start + i);
            }
        }

        bool Alarm { get { return alarms.Any(b => b != 0); } }

        /// <summary>What keeps the mill from running right now, or null. "Home the mill first" isn't counted.</summary>
        public string Problem
        {
            get
            {
                lock (gate)
                {
                    var l = Names(alarms, 6000).Concat(Names(notices, 7000)).Where(t => t != Texts[7017]).ToList();
                    return l.Count == 0 ? null : string.Join(". ", l.ToArray()) + ".";
                }
            }
        }

        void Alarmed()
        {
            if (State == MillState.Running || State == MillState.Paused || homing || jogging)
                Abort("Stopped. " + string.Join(". ", Names(alarms, 6000).ToArray()) + ".");
        }

        // ---- commands from the screen ----

        string Guard(bool mustBeHomed)
        {
            if (!Connected) return "Connect to the mill first.";
            if (State != MillState.Ready && State != MillState.ToolChange) return "Stop the program first.";
            if (Busy) return "Wait for the mill to finish what it's doing.";
            if (Problem != null) return Problem + (Alarm ? " Fix it, then press Stop / reset." : "");
            if (mustBeHomed && !Homed) return "Home the mill first.";
            return null;
        }

        string Try(Func<string> what)
        {
            lock (gate)
            {
                try { return what(); }
                catch (IOException e) { return "The connection failed: " + e.Message; }
                catch (LeavesTravel e) { Abort(e.Message); return e.Message; }
            }
        }

        class LeavesTravel : Exception { public LeavesTravel() : base("Stopped. The next move would leave the travel.") { } }

        public string Home()
        {
            return Try(() =>
            {
                string why = State == MillState.ToolChange ? "Stop the program first." : Guard(false);
                if (why != null) return why;
                Array.Clear(referenced, 0, 3);
                InMode(10, () => { Send(0x6803, 0, BitConverter.GetBytes(7u)); homing = true; homingSince = homedAt = clock.Elapsed.TotalSeconds; });
                Message = "Homing: Z goes up first, then X and Y.";
                return null;
            });
        }

        public string Jog(int axis, double mm)
        {
            return Try(() =>
            {
                string why = Guard(true);
                if (why != null) return why;
                double t = pos[axis] + mm;
                if (t < low[axis] - 1e-6 || t > high[axis] + 1e-6) return "That would pass the end of the " + "XYZ"[axis] + " travel.";
                InMode(0, () => { Send(0x6807, 0, Join(U2(axis), D(mm / 1000))); jogging = true; jogSince = clock.Elapsed.TotalSeconds; });
                return null;
            });
        }

        public string Spindle(double rpm)
        {
            return Try(() =>
            {
                string why = rpm == 0 ? (Connected && (State == MillState.Ready || State == MillState.ToolChange) ? null : "Use Stop.") : Guard(true);
                if (why != null) return why;
                if (rpm != 0 && (Math.Abs(rpm) < Program55.MinRpm || Math.Abs(rpm) > Program55.MaxRpm)) return "The spindle runs from 150 to 3500 rpm.";
                if (rpm == 0) { Command(0x6813, 5); return null; }
                InMode(0, () => { Send(0x6811, 0, D(Math.Abs(rpm) / 60)); Command(0x6813, rpm > 0 ? 3 : 4); });
                return null;
            });
        }

        public void Load(Program55 p)
        {
            lock (gate)
            {
                if (State != MillState.Ready && State != MillState.Off) throw new InvalidOperationException("Stop the mill before loading a program.");
                program = p; CurrentLine = 0;
            }
        }

        public string Start()
        {
            return Try(() =>
            {
                string why = Guard(true);
                if (why != null) return why;
                if (State != MillState.Ready) return "The mill is busy.";
                if (program == null) return "Open a program first.";
                if (program.HasErrors) return "Fix the problems in the program first.";
                string t = PracticeMill.CheckTravel(program, WorkZero, Travel);
                if (t != null) return "The program doesn't fit in the mill's travel. " + t;
                next = 0; programDir = 0; programRpm = 0; resumeAt = null; CurrentLine = 0; Message = "";
                BeginStretch();
                return null;
            });
        }

        public void Pause()
        {
            Try(() =>
            {
                if (State != MillState.Running || whenReady != null || endedAt >= 0 || stretchOver) return null;
                Key(9); State = MillState.Paused; Message = "Paused. The spindle is still turning.";
                return null;
            });
        }

        /// <summary>Continues after Pause, or after a stop the program asked for. Returns the reason when it can't.</summary>
        public string Resume()
        {
            return Try(() =>
            {
                if (State == MillState.Paused && sent.Count > 0) { Key(10); State = MillState.Running; Message = ""; return null; }
                if (State != MillState.Paused && State != MillState.ToolChange) return null;
                if (Busy) return "Wait for the mill to finish what it's doing.";
                if (Problem != null) return Problem;
                if (!Homed) return "The mill lost its position. Press Stop, home it and start again.";
                string t = PracticeMill.CheckTravel(program, WorkZero, Travel);
                if (t != null) return "The program doesn't fit in the mill's travel any more. " + t;
                Message = "";
                BeginStretch();
                return null;
            });
        }

        public void Stop()
        {
            Try(() => { if (Connected) { Abort(State == MillState.Ready && !Busy ? "Reset." : "Stopped."); ackAt = clock.Elapsed.TotalSeconds + 1.5; } return null; });
        }

        // The controller ignores or refuses a command that arrives while it is still changing its mode,
        // so the command waits here until the controller has confirmed the change.
        int mode; double modeAt; int modeWanted; Action whenReady;

        void InMode(int wanted, Action then)
        {
            modeWanted = wanted; whenReady = then;
            double now = clock.Elapsed.TotalSeconds;
            if (mode == wanted) { if (now > modeAt + 0.25) RunReady(); }
            else { Command(0x6815, wanted); modeAt = now; }
        }

        void RunReady() { var a = whenReady; whenReady = null; a(); }

        void Key(int k) { Command(0x6825, k); keyUp = k; keyUpAt = clock.Elapsed.TotalSeconds + 0.15; }
        int keyUp = -1; double keyUpAt;

        void Abort(string why)
        {
            Command(0x6009); Send(0x6004, 1, null);
            resetAt = clock.Elapsed.TotalSeconds; resetSent = false; endedAt = -1; stretchOver = false;
            whenReady = null; homing = jogging = false; startSent = false; sent.Clear(); readyAt = 0;
            State = MillState.Ready; Message = why;
        }
        bool resetSent;
        double ackAt = -1;

        // ---- running a program ----
        // The program is sent in stretches. Each stretch ends at a tool change, a programmed pause or the
        // program end, and leaves the controller idle, so the door can be opened safely in between.

        double Low(int a, double workValue) { return workValue + WorkZero[a] + low[a]; }

        void BeginStretch()
        {
            sent.Clear(); finishedBlocks = 0; credits = 28; endSent = startSent = false; endedAt = -1;
            State = MillState.Running;
            InMode(4, StretchReady);
        }

        void StretchReady()
        {
            planned = (double[])pos.Clone();
            SendOverride(); SendSpeeds();
            if (resumeAt != null)
            {
                if (programDir != 0) SpindleBlock(programDir, programRpm);
                // Back to where the program was: up first, then across, then down.
                double z = Low(2, resumeAt[2]);
                if (!double.IsNaN(z) && z > planned[2]) LineBlock(new[] { double.NaN, double.NaN, z }, true, 0);
                LineBlock(new[] { Low(0, resumeAt[0]), Low(1, resumeAt[1]), double.NaN }, true, 0);
                LineBlock(new[] { double.NaN, double.NaN, z }, true, 0);
                resumeAt = null;
            }
            Fill();
        }

        void SendBlock(double seconds, params byte[][] tokens)
        {
            sent.Add(new Block { Op = next, Seconds = seconds });
            credits--;
            Send(0x5800, 0, Join(U2(0), BitConverter.GetBytes(sent.Count), Join(tokens), U2(150)));
        }

        void LineBlock(double[] target, bool rapid, double feed)
        {
            var t = new List<byte[]>(); double sum = 0;
            for (int a = 0; a < 3; a++)
            {
                if (double.IsNaN(target[a]) || Math.Abs(target[a] - planned[a]) < 1e-6) continue;
                if (target[a] < low[a] - 0.002 || target[a] > high[a] + 0.002) throw new LeavesTravel();
                sum += (target[a] - planned[a]) * (target[a] - planned[a]);
                planned[a] = target[a];
                t.Add(U2(30 + a)); t.Add(D(target[a] / 1000));
            }
            if (t.Count == 0) return;
            if (!rapid) { t.Insert(0, D(feed / 60000)); t.Insert(0, U2(24)); }
            t.Add(U2(rapid ? 100 : 101));
            double speed = rapid ? (careful ? 300 : Program55.MaxFeed) : feed;
            SendBlock(Math.Sqrt(sum) / (speed / 60), t.ToArray());
        }

        void SpindleBlock(int dir, double rpm)
        {
            if (dir == 0) SendBlock(0.5, U2(15), U2(5));
            else SendBlock(0.5, U2(26), D(rpm / 60), U2(15), U2(dir > 0 ? 3 : 4));
        }

        void Fill()
        {
            while (!endSent && credits > 2)
            {
                int queued = sent.Count - finishedBlocks;
                if (queued >= MaxQueued) break;
                if (queued >= 3 && sent.Skip(finishedBlocks).Sum(b => b.Seconds) > QueueSeconds) break;
                Op o = program.Ops[next];
                switch (o.Kind)
                {
                    case OpKind.Move:
                        var target = new double[3];
                        for (int a = 0; a < 3; a++) target[a] = o.Known[a] ? Low(a, o.To[a]) : double.NaN;
                        LineBlock(target, o.Rapid, o.Feed);
                        break;
                    case OpKind.Dwell: SendBlock(o.Seconds, U2(104), D(o.Seconds)); break;
                    case OpKind.Spindle: programDir = o.SpindleDir; programRpm = o.Rpm; SpindleBlock(o.SpindleDir, o.Rpm); break;
                    default:
                        breakKind = o.Kind; breakTool = o.Tool; endSent = true;
                        if (o.Kind == OpKind.ToolChange) programDir = 0;
                        SendBlock(0, U2(15), U2(30));
                        break;
                }
                next++;
            }
            if (!startSent) { Command(0x6814); startSent = true; }
        }

        int OpNow() { return sent.Count == 0 ? next : sent[Math.Min(finishedBlocks, sent.Count - 1)].Op; }

        void Step()
        {
            double now = clock.Elapsed.TotalSeconds;
            if (now > probedAt + 0.5) { probedAt = now; Raw(0x4000, 0, 0, new byte[0]); }   // the controller echoes this, so silence means trouble
            if (ackAt >= 0 && now > ackAt) { ackAt = -1; if (Alarm) Command(0x6009); }   // the door alarm can come straight back while the door circuit settles
            if (keyUp >= 0 && now > keyUpAt) { Command(0x6825, keyUp | 0xF000); keyUp = -1; }
            if (resetAt >= 0)
            {
                if (!resetSent && now > resetAt + 0.4) { Send(0x5000, 0, null); resetSent = true; }
                if (now > resetAt + 3) resetAt = -1;
                return;
            }
            if (stretchOver) StretchOver();
            if (whenReady != null)
            {
                if (mode == modeWanted && now > modeAt + 0.25) RunReady();
                else if (now > modeAt + 4) Abort("The controller didn't change its mode.");
                return;
            }
            if (homing)
            {
                bool all = referenced[0] && referenced[1] && referenced[2];
                if (!all) homedAt = now;
                // The new position arrives a moment after the "referenced" flags, so wait for it.
                else if (now > homedAt + 0.6 && Enumerable.Range(0, 3).All(a => pos[a] >= low[a] && pos[a] <= high[a]))
                {
                    homing = false; Command(0x6815, 0); readyAt = now + 0.4;
                    Message = "Homed.";
                }
                else if (now - homingSince > 300) Abort("Homing took too long, so it was stopped.");
                return;
            }
            if (jogging && now - jogSince > 120) Abort("The move took too long, so it was stopped.");
            if (State == MillState.Running) Fill();
            if (State == MillState.Running && sent.Count > 0) CurrentLine = program.Ops[Math.Min(OpNow(), program.Ops.Count - 1)].Line;
            if (endedAt >= 0 && now > endedAt + 0.4 && (controllerReady || now > endedAt + 4))
            {
                endedAt = -1; startSent = false;
                // Without this the controller ignores the next start.
                Send(0x5000, 0, null); resetSent = true; resetAt = now; stretchOver = true;
            }
        }
        bool stretchOver;

        void StretchOver()
        {
            stretchOver = false; sent.Clear();
            if (breakKind == OpKind.End) { State = MillState.Ready; Message = "Finished."; return; }
            resumeAt = new double[3];
            for (int a = 0; a < 3; a++) resumeAt[a] = planned[a] - low[a] - WorkZero[a];
            if (breakKind == OpKind.ToolChange) { State = MillState.ToolChange; Message = "Change to tool " + breakTool + ". Set its Z zero, shut the door, then press Continue."; }
            else { State = MillState.Paused; Message = "The program asked for a pause. Shut the door and press Continue."; }
        }

        public void Tick(double seconds) { }
    }
}
