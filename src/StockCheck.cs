using System;
using System.Collections.Generic;
using System.Threading;

namespace Mill55
{
    /// <summary>
    /// Runs a program against its stock without a mill, faster than real time, and reports moves that look wrong.
    /// It knows the stock and the cutting part of each tool. It doesn't know the vise, clamps or tool holder.
    /// </summary>
    public static class StockCheck
    {
        const int Most = 6;

        public static List<Issue> Run(Program55 p, Stock start, double usualTool, CancellationToken stop)
        {
            var found = new List<Issue>();
            if (p == null || start == null || !p.HasMoves) return found;
            var s = start.Copy();
            var tool = new ToolInfo { Diameter = usualTool };
            double low = double.MaxValue; int lowLine = 0, hits = 0, lastHit = -1;
            foreach (var o in p.Ops)
            {
                if (stop.IsCancellationRequested) return found;
                if (o.Kind == OpKind.ToolChange && !p.Notes.Tools.TryGetValue(o.Tool, out tool)) tool = new ToolInfo { Number = o.Tool, Diameter = usualTool };
                if (o.Kind != OpKind.Move || !o.Drawable) continue;
                double r = tool.Diameter / 2;
                if (o.Rapid)
                {
                    double deep = s.Depth(o.From, o.To, tool);
                    if (deep > 0.2)
                    {
                        if (o.Line != lastHit && ++hits <= Most) found.Add(new Issue { Line = o.Line, IsWarning = true, Text = "A fast move goes through the stock, " + Units.Say(deep) + " deep." });
                        lastHit = o.Line;
                    }
                }
                s.Cut(o.From, o.To, tool);
                bool over = Math.Max(o.From.X, o.To.X) > s.X0 - r && Math.Min(o.From.X, o.To.X) < s.X1 + r && Math.Max(o.From.Y, o.To.Y) > s.Y0 - r && Math.Min(o.From.Y, o.To.Y) < s.Y1 + r;
                double z = Math.Min(o.From.Z, o.To.Z);
                if (over && z < low) { low = z; lowLine = o.Line; }
            }
            if (hits > Most) found.Add(new Issue { IsWarning = true, Text = (hits - Most) + " more fast moves go through the stock." });
            if (start.Guessed) return found;      // a guessed block says nothing about depth or place
            if (!s.Touched) found.Add(new Issue { IsWarning = true, Text = "The program never touches the stock. Check the work zero in the CAM setup." });
            if (low < s.Bottom - 0.02) found.Add(new Issue { Line = lowLine, Text = "The tool goes " + Units.Say(s.Bottom - low) + " below the stock. Leave open space under it." });
            return found;
        }
    }
}
