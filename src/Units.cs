using System;

namespace Mill55
{
    /// <summary>Millimetres or inches on the screen. Everything inside the app stays in millimetres.</summary>
    public static class Units
    {
        public static bool Inch;
        public static string Name { get { return Inch ? "in" : "mm"; } }
        public static double Size { get { return Inch ? 25.4 : 1; } }

        /// <summary>A position, as finely as the mill can place it.</summary>
        public static string Position(double mm) { return Tidy((mm / Size).ToString(Inch ? "0.0000" : "0.000")); }
        public static string Length(double mm) { return Tidy((mm / Size).ToString(Inch ? "0.00#" : "0.0")); }
        public static string Say(double mm) { return Length(mm) + " " + Name; }
        public static string Box(P3 size) { return Length(size.X) + " x " + Length(size.Y) + " x " + Length(size.Z) + " " + Name; }

        static string Tidy(string s) { return s.StartsWith("-") && s.Trim('-', '0', '.', ',').Length == 0 ? s.Substring(1) : s; }   // no "-0.000"
    }
}
