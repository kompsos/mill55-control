using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Mill55
{
    public struct P3
    {
        public double X, Y, Z;
        public P3(double x, double y, double z) { X = x; Y = y; Z = z; }
        public double this[int i]
        {
            get { return i == 0 ? X : i == 1 ? Y : Z; }
            set { if (i == 0) X = value; else if (i == 1) Y = value; else Z = value; }
        }
        public static P3 operator +(P3 a, P3 b) { return new P3(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
        public static P3 operator -(P3 a, P3 b) { return new P3(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
        public double Length { get { return Math.Sqrt(X * X + Y * Y + Z * Z); } }
    }

    public enum OpKind { Move, Spindle, Dwell, ToolChange, Pause, End }

    /// <summary>One thing the mill has to do. Positions are millimetres from the work zero.</summary>
    public class Op
    {
        public OpKind Kind;
        public int Line;
        public P3 From, To;
        public bool[] Known;       // axes the program has positioned so far; the others stay put
        public bool Drawable;      // true when From is a real position too
        public bool Rapid;
        public double Feed;        // mm/min
        public int SpindleDir;     // 1 clockwise, -1 counter-clockwise, 0 off
        public double Rpm;
        public double Seconds;
        public int Tool;
    }

    public class Issue
    {
        public int Line;
        public bool IsError, IsWarning;
        public string Text;
        public override string ToString()
        {
            return (IsError ? "Problem" : IsWarning ? "Warning" : "Note") + (Line > 0 ? ", line " + Line : "") + ": " + Text;
        }
    }

    /// <summary>A mill program (G-code) turned into a list of operations.</summary>
    public class Program55
    {
        public const double MaxFeed = 2000;   // EMCO data sheet: 0-2 m/min
        public const double MinRpm = 150, MaxRpm = 3500;
        public const int ToolStations = 8;
        const double ArcTolerance = 0.01;     // mm, chord error of the flattened arcs

        public readonly List<string> Lines = new List<string>();
        public readonly List<Op> Ops = new List<Op>();
        public readonly List<Issue> Issues = new List<Issue>();
        public P3 Min, Max;
        public ProgramNotes Notes = new ProgramNotes();   // what the comments say about tools and stock
        public bool HasMoves;

        public bool HasErrors { get { return Issues.Exists(i => i.IsError); } }

        P3 pos;
        readonly bool[] known = new bool[3];
        readonly bool[] bounded = new bool[3];
        double unit = 1;
        bool absolute = true;
        int motion = -1;             // 0,1,2,3 or a drilling cycle number
        int plane = 17;
        double feed, rpm;
        int spindleDir;
        int tool;
        bool returnToR;
        double cycleZ, cycleR, cycleQ, cycleP, cycleStartZ;
        bool haveCycleZ, haveCycleR;
        bool ended;
        bool warnedSpindle;
        readonly HashSet<string> once = new HashSet<string>();

        public static Program55 Parse(string text)
        {
            var p = new Program55();
            p.Lines.AddRange(text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'));
            for (int i = 0; i < p.Lines.Count && !p.ended; i++)
                p.ParseLine(p.Lines[i], i + 1);
            if (!p.ended) p.Ops.Add(new Op { Kind = OpKind.End, Line = p.Lines.Count });
            p.Notes = ProgramNotes.Read(p.Lines, p.unit);
            if (!p.HasMoves) p.Error(0, "The program has no moves in it.");
            return p;
        }

        void Error(int line, string text) { Issues.Add(new Issue { Line = line, IsError = true, Text = text }); }
        void Note(int line, string text) { Issues.Add(new Issue { Line = line, Text = text }); }
        void NoteOnce(string key, int line, string text) { if (once.Add(key)) Note(line, text); }

        static string StripComments(string s)
        {
            var sb = new StringBuilder();
            int depth = 0;
            foreach (char c in s)
            {
                if (c == '(') depth++;
                else if (c == ')') { if (depth > 0) depth--; }
                else if (depth == 0) { if (c == ';') break; sb.Append(c); }
            }
            return sb.ToString().Trim();
        }

        void ParseLine(string raw, int n)
        {
            string s = StripComments(raw).ToUpperInvariant();
            if (s.Length == 0 || s[0] == '%') return;
            if (s[0] == '/') { NoteOnce("skip", n, "Lines starting with / are treated as normal lines, not skipped."); s = s.Substring(1); }
            if (s[0] == 'O' && s.Length > 1 && char.IsDigit(s[1])) { int k = 1; while (k < s.Length && char.IsDigit(s[k])) k++; s = s.Substring(k); }

            var words = new List<KeyValuePair<char, double>>();
            int i = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (char.IsWhiteSpace(c)) { i++; continue; }
                int j = i + 1;
                while (j < s.Length && s[j] == ' ') j++;
                int start = j;
                while (j < s.Length && (char.IsDigit(s[j]) || s[j] == '.' || s[j] == '-' || s[j] == '+')) j++;
                double v;
                if (c < 'A' || c > 'Z' || !double.TryParse(s.Substring(start, j - start), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                {
                    Error(n, "I can't read \"" + raw.Trim() + "\". This app reads standard G-code, without variables or loops.");
                    return;
                }
                words.Add(new KeyValuePair<char, double>(c, v));
                i = j;
            }

            var val = new Dictionary<char, double>();
            var gs = new List<double>();
            var ms = new List<int>();
            foreach (var w in words)
            {
                if (w.Key == 'G') gs.Add(Math.Round(w.Value, 1));
                else if (w.Key == 'M') ms.Add((int)w.Value);
                else if ("XYZIJKRFSTPQNHDL".IndexOf(w.Key) < 0) { Error(n, "The letter " + w.Key + " is not supported on this mill."); return; }
                else if (val.ContainsKey(w.Key)) { Error(n, "The letter " + w.Key + " appears twice."); return; }
                else val[w.Key] = w.Value;
            }

            bool dwell = false, machineCoords = false, skipMove = false;
            foreach (double g in gs)
            {
                if (g == 0 || g == 1 || g == 2 || g == 3) motion = (int)g;
                else if (g == 80) motion = -1;
                else if (g == 81 || g == 82 || g == 83 || g == 73)
                {
                    if (motion < 73) { cycleStartZ = pos.Z; haveCycleZ = haveCycleR = false; }
                    motion = (int)g;
                }
                else if (g == 4) dwell = true;
                else if (g == 17 || g == 18 || g == 19) plane = (int)g;
                else if (g == 20 || g == 70) unit = 25.4;
                else if (g == 21 || g == 71) unit = 1;
                else if (g == 90) absolute = true;
                else if (g == 91) absolute = false;
                else if (g == 98) returnToR = false;
                else if (g == 99) returnToR = true;
                else if (g == 53) machineCoords = true;
                else if (g == 28 || g == 30) { skipMove = true; NoteOnce("g28", n, "G28 and G30 (go to reference) are skipped, so check the tool is clear there."); }
                else if (g == 43 || g == 49) NoteOnce("g43", n, "Tool length offsets are ignored. Set the Z zero again after each tool change.");
                else if (g >= 55 && g <= 59) { Error(n, "Only one work zero (G54) is supported, and this line uses G" + g.ToString("0", CultureInfo.InvariantCulture) + "."); return; }
                else if (g == 54 || g == 40 || g == 64 || g == 61 || g == 94 || g == 91.1 || g == 50 || g == 69) { }
                else { Error(n, "G" + g.ToString("0.#", CultureInfo.InvariantCulture) + " is not supported."); return; }
            }

            double f;
            if (val.TryGetValue('F', out f))
            {
                feed = f * unit;
                if (feed <= 0) { Error(n, "The feed rate has to be more than zero."); return; }
                if (feed > MaxFeed) { NoteOnce("feed", n, "The feed rate is above the mill's top speed of 2000 mm/min and is limited to it."); feed = MaxFeed; }
            }
            double sp;
            bool newRpm = val.TryGetValue('S', out sp);
            if (newRpm)
            {
                rpm = sp;
                if (rpm != 0 && (rpm < MinRpm || rpm > MaxRpm)) { Error(n, "Spindle speed " + rpm.ToString("0", CultureInfo.InvariantCulture) + " is outside the mill's range of 150 to 3500 rpm."); return; }
            }
            double t;
            if (val.TryGetValue('T', out t))
            {
                tool = (int)t;
                if (tool > ToolStations) NoteOnce("tool", n, "Tool " + tool + " is higher than the changer's 8 stations.");
            }

            bool stopAfter = false, endAfter = false, spindleOffAfter = false, spindleSet = false;
            foreach (int m in ms)
            {
                if (m == 3 || m == 4)
                {
                    if (rpm == 0) { Error(n, "The spindle is started without a speed (S)."); return; }
                    spindleDir = m == 3 ? 1 : -1; spindleSet = true;
                }
                else if (m == 5) spindleOffAfter = true;
                else if (m == 6)
                {
                    spindleDir = 0;
                    Ops.Add(new Op { Kind = OpKind.Spindle, Line = n });
                    Ops.Add(new Op { Kind = OpKind.ToolChange, Line = n, Tool = tool });
                }
                else if (m == 0 || m == 1) stopAfter = true;
                else if (m == 2 || m == 30) endAfter = true;
                else if (m >= 7 && m <= 9) NoteOnce("cool", n, "Coolant commands are ignored.");
                else { Error(n, "M" + m + " is not supported."); return; }
            }
            if (spindleSet || (newRpm && spindleDir != 0))
                Ops.Add(new Op { Kind = OpKind.Spindle, Line = n, SpindleDir = spindleDir, Rpm = rpm });

            if (dwell)
            {
                double sec = val.ContainsKey('P') ? val['P'] / 1000 : val.ContainsKey('X') ? val['X'] : 0;
                if (sec < 0) { Error(n, "The waiting time can't be negative."); return; }
                Ops.Add(new Op { Kind = OpKind.Dwell, Line = n, Seconds = sec });
            }
            else if (!skipMove && (val.ContainsKey('X') || val.ContainsKey('Y') || val.ContainsKey('Z') ||
                     ((motion == 2 || motion == 3) && (val.ContainsKey('I') || val.ContainsKey('J') || val.ContainsKey('K')))))
            {
                if (machineCoords) { Error(n, "G53 (machine position) moves are not supported."); return; }
                if (motion < 0) { Error(n, "This line moves without saying how (G0, G1, G2 or G3)."); return; }
                if (motion != 0 && feed <= 0) { Error(n, "This is a cutting move but no feed rate (F) has been set."); return; }
                if (!DoMotion(val, n)) return;
            }

            if (spindleOffAfter) { spindleDir = 0; Ops.Add(new Op { Kind = OpKind.Spindle, Line = n }); }
            if (stopAfter) Ops.Add(new Op { Kind = OpKind.Pause, Line = n });
            if (endAfter)
            {
                Ops.Add(new Op { Kind = OpKind.Spindle, Line = n });
                Ops.Add(new Op { Kind = OpKind.End, Line = n });
                ended = true;
            }
        }

        bool DoMotion(Dictionary<char, double> val, int n)
        {
            if (motion >= 73) return DoCycle(val, n);
            P3 to = pos;
            for (int a = 0; a < 3; a++)
            {
                double v;
                if (!val.TryGetValue("XYZ"[a], out v)) continue;
                if (!absolute && !known[a]) { Error(n, "The program moves " + "XYZ"[a] + " by a distance (G91) before giving it a position (G90)."); return false; }
                to[a] = absolute ? v * unit : pos[a] + v * unit;
                if (motion < 2) known[a] = true;
            }
            if (motion == 0 || motion == 1)
            {
                Move(to, motion == 0, n);
                return true;
            }
            return Arc(val, to, n);
        }

        void Move(P3 to, bool rapid, int n)
        {
            if (!rapid && spindleDir == 0 && !warnedSpindle)
            {
                warnedSpindle = true;
                Note(n, "This is a cutting move with the spindle off.");
            }
            bool drawable = bounded[0] && bounded[1] && bounded[2];
            Ops.Add(new Op { Kind = OpKind.Move, Line = n, From = pos, To = to, Rapid = rapid, Feed = rapid ? MaxFeed : feed, Known = (bool[])known.Clone(), Drawable = drawable });
            pos = to;
            HasMoves = true;
            for (int a = 0; a < 3; a++)
            {
                if (!known[a]) continue;
                if (!bounded[a]) { bounded[a] = true; Min[a] = Max[a] = to[a]; }
                if (to[a] < Min[a]) Min[a] = to[a];
                if (to[a] > Max[a]) Max[a] = to[a];
            }
        }

        bool Arc(Dictionary<char, double> val, P3 to, int n)
        {
            // a, b: the two axes of the arc's plane. c: the axis across it.
            int a = plane == 17 ? 0 : plane == 18 ? 2 : 1;
            int b = plane == 17 ? 1 : plane == 18 ? 0 : 2;
            int c = 3 - a - b;
            double sa = pos[a], sb = pos[b], ea = to[a], eb = to[b], ca, cb, r;
            bool cw = motion == 2;
            if (!known[a] || !known[b]) { Error(n, "The arc starts before the program has given a position."); return false; }
            if (val.ContainsKey('R'))
            {
                r = val['R'] * unit;
                double dx = ea - sa, dy = eb - sb, d = Math.Sqrt(dx * dx + dy * dy);
                if (d < 1e-9) { Error(n, "A full circle can't be given with R. Use I and J."); return false; }
                double h2 = r * r - d * d / 4;
                if (h2 < -1e-3 * Math.Abs(r)) { Error(n, "The arc radius is too small to reach the end point."); return false; }
                double h = Math.Sqrt(Math.Max(0, h2));
                if (cw != (r < 0)) h = -h;
                ca = sa + dx / 2 - h * dy / d;
                cb = sb + dy / 2 + h * dx / d;
                r = Math.Abs(r);
            }
            else
            {
                double ia, ib;
                bool ha = val.TryGetValue("IJK"[a], out ia), hb = val.TryGetValue("IJK"[b], out ib);
                if (!ha && !hb) { Error(n, "The arc has no centre (I, J, K) or radius (R)."); return false; }
                ca = sa + ia * unit; cb = sb + ib * unit;
                r = Math.Sqrt((sa - ca) * (sa - ca) + (sb - cb) * (sb - cb));
                double r2 = Math.Sqrt((ea - ca) * (ea - ca) + (eb - cb) * (eb - cb));
                if (r < 1e-6) { Error(n, "The arc has no size."); return false; }
                if (Math.Abs(r - r2) > Math.Max(0.02, 0.002 * r)) { Error(n, "The arc's end point is not on the circle."); return false; }
            }
            double a0 = Math.Atan2(sb - cb, sa - ca), a1 = Math.Atan2(eb - cb, ea - ca), sweep = a1 - a0;
            if (cw) { while (sweep >= -1e-9) sweep -= 2 * Math.PI; }
            else { while (sweep <= 1e-9) sweep += 2 * Math.PI; }
            double step = 2 * Math.Acos(Math.Max(0.5, 1 - ArcTolerance / Math.Max(r, ArcTolerance)));
            int count = Math.Max(2, Math.Min(5000, (int)Math.Ceiling(Math.Abs(sweep) / step)));
            double c0 = pos[c];
            known[c] |= val.ContainsKey("XYZ"[c]);
            for (int k = 1; k <= count; k++)
            {
                P3 q = to;
                if (k < count)
                {
                    double ang = a0 + sweep * k / count;
                    q[a] = ca + r * Math.Cos(ang);
                    q[b] = cb + r * Math.Sin(ang);
                    q[c] = c0 + (to[c] - c0) * k / count;
                }
                Move(q, false, n);
            }
            return true;
        }

        bool DoCycle(Dictionary<char, double> val, int n)
        {
            if (plane != 17) { Error(n, "Drilling cycles only work in the XY plane (G17)."); return false; }
            if (!absolute) { Error(n, "Drilling cycles in incremental mode (G91) are not supported."); return false; }
            double v;
            if (val.TryGetValue('Z', out v)) { cycleZ = v * unit; haveCycleZ = true; }
            if (val.TryGetValue('R', out v)) { cycleR = v * unit; haveCycleR = true; }
            if (val.TryGetValue('Q', out v)) cycleQ = Math.Abs(v) * unit;
            if (val.TryGetValue('P', out v)) cycleP = v / 1000;
            if (!haveCycleZ || !haveCycleR) { Error(n, "The drilling cycle needs a depth (Z) and a start height (R)."); return false; }
            if (cycleZ > cycleR) { Error(n, "The drilling depth (Z) is above the start height (R)."); return false; }
            bool peck = motion == 83 || motion == 73;
            if (peck && cycleQ <= 0) { Error(n, "The peck drilling cycle needs a peck depth (Q)."); return false; }
            if (!known[2]) { Error(n, "Give a safe Z height before the first drilling cycle."); return false; }
            if ((!known[0] && !val.ContainsKey('X')) || (!known[1] && !val.ContainsKey('Y'))) { Error(n, "The drilling cycle has no X and Y position."); return false; }
            P3 p = pos;
            if (p.Z < cycleR) { p.Z = cycleR; Move(p, true, n); }
            if (val.TryGetValue('X', out v)) p.X = v * unit;
            if (val.TryGetValue('Y', out v)) p.Y = v * unit;
            known[0] = known[1] = true;
            Move(p, true, n);
            p.Z = cycleR; Move(p, true, n);
            if (!peck) { p.Z = cycleZ; Move(p, false, n); }
            else
            {
                double z = cycleR;
                while (z > cycleZ + 1e-9)
                {
                    double next = Math.Max(cycleZ, z - cycleQ);
                    p.Z = next; Move(p, false, n);
                    if (next > cycleZ + 1e-9)
                    {
                        if (motion == 83)
                        {
                            p.Z = cycleR; Move(p, true, n);
                            p.Z = Math.Min(cycleR, next + 0.5); Move(p, true, n);
                        }
                        else { p.Z = Math.Min(cycleR, next + 0.5); Move(p, true, n); }
                    }
                    z = next;
                }
            }
            if (motion == 82 && cycleP > 0) Ops.Add(new Op { Kind = OpKind.Dwell, Line = n, Seconds = cycleP });
            p.Z = returnToR ? cycleR : Math.Max(cycleR, cycleStartZ);
            Move(p, true, n);
            return true;
        }

        double[] cutting, fast;     // seconds from each operation to the end

        public TimeSpan Estimate() { return TimeLeft(0, 1); }

        /// <summary>The tool a line asks for, or the last one before it. 0 when there is none.</summary>
        public int ToolAt(int line)
        {
            var last = Ops.FindLast(o => o.Kind == OpKind.ToolChange && o.Line <= line);
            return last == null ? 0 : last.Tool;
        }

        /// <summary>How long the lines after this one take, at a feed override.</summary>
        public TimeSpan TimeLeft(int line, double feedOverride)
        {
            if (cutting == null)
            {
                cutting = new double[Ops.Count + 1]; fast = new double[Ops.Count + 1];
                for (int i = Ops.Count - 1; i >= 0; i--)
                {
                    var o = Ops[i]; double s = o.Kind == OpKind.Move && o.Drawable ? (o.To - o.From).Length / o.Feed * 60 : 0;
                    bool slow = o.Kind == OpKind.Move && !o.Rapid;
                    cutting[i] = cutting[i + 1] + (slow ? s : 0); fast[i] = fast[i + 1] + (slow ? 0 : s) + (o.Kind == OpKind.Dwell ? o.Seconds : 0);
                }
            }
            int lo = 0, hi = Ops.Count;
            while (lo < hi) { int mid = (lo + hi) / 2; if (Ops[mid].Line <= line) lo = mid + 1; else hi = mid; }
            return TimeSpan.FromSeconds(cutting[lo] / Math.Max(0.1, feedOverride) + fast[lo]);
        }
    }
}
