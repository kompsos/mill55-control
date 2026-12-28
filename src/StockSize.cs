using System;
using System.Globalization;
using System.Linq;

namespace Mill55
{
    /// <summary>A plain block or tube with a size and a place, as typed in the app.</summary>
    public class StockSize
    {
        public P3 Size = new P3(80, 60, 20);
        public double Wall;                 // 0 for solid; otherwise a tube along X
        public P3 Zero = new P3(0.5, 0.5, 1); // where the work zero is in it: 0 for the low side, 1 for the high side

        public P3 Min { get { return new P3(-Size.X * Zero.X, -Size.Y * Zero.Y, -Size.Z * Zero.Z); } }
        public P3 Max { get { return Min + Size; } }

        /// <summary>The same place and size as a stock that came from somewhere else.</summary>
        public static StockSize Of(Stock s)
        {
            P3 min = new P3(s.X0, s.Y0, s.Bottom), size = new P3(s.X1, s.Y1, s.Top) - min;
            return new StockSize { Size = size, Zero = new P3(-min.X / size.X, -min.Y / size.Y, -min.Z / size.Z) };
        }

        /// <summary>A new size for one direction. The middle stays put in X and Y, and the top stays put in Z.</summary>
        public void Resize(int axis, double size)
        {
            size = Math.Max(1, Math.Min(500, size));
            double keep = axis == 2 ? 1 : 0.5, at = Size[axis] * (keep - Zero[axis]);     // where the part that stays is, from the zero
            P3 z = Zero, s = Size;
            s[axis] = size; z[axis] = keep - at / size;
            // A zero on an edge, or in the middle, stays exactly there.
            if (Math.Abs(Zero[axis]) < 1e-6 || Math.Abs(Zero[axis] - 1) < 1e-6 || Math.Abs(Zero[axis] - 0.5) < 1e-6) z[axis] = Zero[axis];
            Size = s; Zero = z;
        }

        /// <summary>One line of text, for the settings file.</summary>
        public override string ToString()
        {
            return string.Join(" ", new[] { Size.X, Size.Y, Size.Z, Wall, Zero.X, Zero.Y, Zero.Z }.Select(v => v.ToString("R", CultureInfo.InvariantCulture)));
        }

        /// <summary>Reads that line. Null when it isn't one.</summary>
        public static StockSize Read(string text)
        {
            if (text == null) return null;
            string[] w = text.Split(' '); var v = new double[7];
            if (w.Length != 7) return null;
            for (int i = 0; i < 7; i++) if (!double.TryParse(w[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]) || double.IsNaN(v[i]) || Math.Abs(v[i]) > 10000) return null;
            for (int i = 0; i < 3; i++) if (v[i] < 1 || v[i] > 500) return null;
            return new StockSize { Size = new P3(v[0], v[1], v[2]), Wall = Math.Max(0, v[3]), Zero = new P3(v[4], v[5], v[6]) };
        }

        public Stock Make()
        {
            return Wall > 0 ? Stock.Tube(Min, Max, Wall) : Stock.Block(Min, Max);
        }
    }
}
