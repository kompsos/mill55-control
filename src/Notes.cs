using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Mill55
{
    public enum Tip { Flat, Ball, Drill, Cone }

    /// <summary>A cutter as the picture needs it. Sizes are millimetres.</summary>
    public class ToolInfo
    {
        public int Number;
        public double Diameter = 6;
        public Tip Tip;
        public string Text = "";

        /// <summary>How far the cutting edge is above the tip at this distance from the middle.</summary>
        public double Rise(double off)
        {
            double r = Diameter / 2;
            if (Tip == Tip.Ball) return r - Math.Sqrt(Math.Max(0, r * r - off * off));
            if (Tip == Tip.Drill) return off * 0.6009;     // a 118 degree point
            return Tip == Tip.Cone ? off : 0;              // a 90 degree point
        }
    }

    /// <summary>
    /// What a program says about its tools and stock in its comments. CAM programs write lines like
    /// "(T1 D=6.35 CR=0. - flat end mill)". The Mill 55 post also writes "(STOCK X-50 Y-25 Z-20 X50 Y25 Z0)".
    /// None of it changes how the mill moves. It is only for the picture and its warnings.
    /// </summary>
    public class ProgramNotes
    {
        public readonly Dictionary<int, ToolInfo> Tools = new Dictionary<int, ToolInfo>();
        public bool HasStock;
        public P3 StockMin, StockMax;

        const string Number = @"\s*=?\s*(-?(?:\d+\.?\d*|\.\d+))";
        static readonly Regex Comment = new Regex(@"\(([^)]*)\)|;(.*)$");
        static readonly Regex ToolLine = new Regex(@"^\s*T\s*(\d{1,3})\b(.*)$", RegexOptions.IgnoreCase);
        static readonly Regex Diameter = new Regex(@"(?:\bD(?:IA\w*)?\.?)" + Number + @"(?!\s*DEG)", RegexOptions.IgnoreCase);
        static readonly Regex StockLine = new Regex(@"^\s*STOCK\s+X" + Number + @"\s+Y" + Number + @"\s+Z" + Number + @"\s+X" + Number + @"\s+Y" + Number + @"\s+Z" + Number + @"\s*$", RegexOptions.IgnoreCase);

        /// <summary>unit is the number of millimetres in one of the program's own units.</summary>
        public static ProgramNotes Read(IEnumerable<string> lines, double unit)
        {
            var notes = new ProgramNotes();
            foreach (string line in lines)
            {
                if (line.IndexOf('(') < 0 && line.IndexOf(';') < 0) continue;
                foreach (Match c in Comment.Matches(line))
                {
                    string text = c.Groups[1].Success ? c.Groups[1].Value : c.Groups[2].Value;
                    Match m = StockLine.Match(text);
                    if (m.Success)
                    {
                        P3 a = new P3(), b = new P3(); bool solid = true;
                        for (int i = 0; i < 3; i++) { a[i] = Value(m, i + 1) * unit; b[i] = Value(m, i + 4) * unit; solid &= b[i] - a[i] > 0.05 && b[i] - a[i] < 2000; }
                        if (solid) { notes.HasStock = true; notes.StockMin = a; notes.StockMax = b; }
                        continue;
                    }
                    m = ToolLine.Match(text);
                    if (!m.Success) continue;
                    // The last D is taken: a description can hold one of its own, and the size is written after it.
                    MatchCollection sizes = Diameter.Matches(m.Groups[2].Value);
                    if (sizes.Count == 0) continue;
                    double d = Value(sizes[sizes.Count - 1], 1) * unit;
                    if (d < 0.05 || d > 150) continue;
                    int number = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                    notes.Tools[number] = new ToolInfo { Number = number, Diameter = d, Tip = Shape(text), Text = m.Groups[2].Value.Trim(' ', '-', ',') };
                }
            }
            return notes;
        }

        static double Value(Match m, int group) { return double.Parse(m.Groups[group].Value, NumberStyles.Float, CultureInfo.InvariantCulture); }

        static Tip Shape(string text)
        {
            string s = text.ToLowerInvariant();
            if (s.Contains("ball")) return Tip.Ball;
            if (s.Contains("spot") || s.Contains("chamfer") || s.Contains("countersink") || s.Contains("center drill") || s.Contains("engrav")) return Tip.Cone;
            return s.Contains("drill") ? Tip.Drill : Tip.Flat;
        }
    }
}
