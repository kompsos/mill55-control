using System;

namespace Mill55
{
    public enum MillState { Off, Ready, Running, Paused, ToolChange }

    /// <summary>
    /// What the screen needs from a mill. PracticeMill is pretend; RealMill talks to EMCO's controller.
    /// </summary>
    public interface IMill
    {
        MillState State { get; }
        P3 Position { get; }              // machine position, mm
        P3 WorkZero { get; set; }         // machine position of the work zero, mm
        P3 Travel { get; }
        double Rpm { get; }
        int CurrentLine { get; }
        double Progress { get; }
        string Message { get; }
        double FeedOverride { get; set; } // 0.1 to 1.5
        void Load(Program55 program);
        string Start();                   // null when started, otherwise the reason it can't
        void Pause();
        string Resume();                  // null when continued, otherwise the reason it can't
        void Stop();
        string Home();
        string Jog(int axis, double mm);
        string Spindle(double rpm);       // by hand: minus is counter-clockwise, 0 is off
        bool Homed { get; }
        string Problem { get; }           // what keeps it from running, or null
        void Tick(double seconds);
    }

    /// <summary>A pretend Concept Mill 55 with the travels from EMCO's data sheet. Moves nothing real.</summary>
    public class PracticeMill : IMill
    {
        Program55 program;
        int index;
        double done;              // mm or seconds completed in the current operation
        bool opStarted;
        P3? jogTarget;

        /// <summary>Tells the picture about every stretch of movement, so fast playback doesn't skip corners.</summary>
        public Action<P3, P3> Moved;

        P3 position;
        public MillState State { get; private set; }
        public P3 Position
        {
            get { return position; }
            private set { P3 from = position; position = value; if (Moved != null) Moved(from, value); }
        }
        public P3 WorkZero { get; set; }
        public P3 Travel { get; private set; }
        public double Rpm { get; private set; }
        public int CurrentLine { get; private set; }
        public string Message { get; private set; }

        double feedOverride = 1;
        public double FeedOverride
        {
            get { return feedOverride; }
            set { feedOverride = Math.Max(0.1, Math.Min(1.5, value)); }
        }

        public PracticeMill()
        {
            State = MillState.Ready;
            SetToolChanger(true);
            Position = new P3(95, 70, Travel.Z);
            WorkZero = new P3(95, 70, 40);
            Message = "";
        }

        /// <summary>The changer takes up height: 120 mm of Z stroke with it, 190 mm without (EMCO data sheet).</summary>
        public void SetToolChanger(bool fitted)
        {
            Travel = new P3(190, 140, fitted ? 120 : 190);
            if (Position.Z > Travel.Z) Position = new P3(Position.X, Position.Y, Travel.Z);
        }

        public double Progress
        {
            get { return program == null || program.Ops.Count == 0 ? 0 : Math.Min(1, (double)index / program.Ops.Count); }
        }

        public void Load(Program55 p)
        {
            if (State != MillState.Ready) throw new InvalidOperationException("Stop the mill before loading a program.");
            program = p; index = 0; CurrentLine = 0; opStarted = false; Message = "";
        }

        /// <summary>Which way the program would leave the travel, or null when it fits.</summary>
        public static string CheckTravel(Program55 p, P3 zero, P3 travel)
        {
            if (p == null || !p.HasMoves) return null;
            string s = "";
            for (int a = 0; a < 3; a++)
            {
                double lo = p.Min[a] + zero[a], hi = p.Max[a] + zero[a];
                string axis = "XYZ".Substring(a, 1);
                if (lo < -0.001) s += axis + " goes " + (-lo).ToString("0.0") + " mm too far in the minus direction. ";
                if (hi > travel[a] + 0.001) s += axis + " goes " + (hi - travel[a]).ToString("0.0") + " mm too far in the plus direction. ";
            }
            return s.Length == 0 ? null : s.Trim();
        }

        public string Start()
        {
            if (State != MillState.Ready) return "The mill is busy.";
            if (jogTarget != null) return "The mill is still moving.";
            if (program == null) return "Open a program first.";
            if (program.HasErrors) return "Fix the problems in the program first.";
            string t = CheckTravel(program, WorkZero, Travel);
            if (t != null) return "The program doesn't fit in the mill's travel. " + t;
            index = 0; done = 0; opStarted = false; Message = "";
            State = MillState.Running;
            return null;
        }

        public void Pause() { if (State == MillState.Running) { State = MillState.Paused; Message = "Paused. The spindle keeps its speed."; } }

        public string Resume()
        {
            if ((State == MillState.Paused || State == MillState.ToolChange) && jogTarget == null) { State = MillState.Running; Message = ""; }
            return null;
        }

        public bool Homed { get { return true; } }
        public string Problem { get { return null; } }

        public string Home()
        {
            if (State != MillState.Ready) return "Stop the program first.";
            jogTarget = new P3(Travel.X, Travel.Y, Travel.Z);
            return null;
        }

        public string Spindle(double rpm)
        {
            if (State != MillState.Ready) return "Stop the program first.";
            if (rpm != 0 && (Math.Abs(rpm) < Program55.MinRpm || Math.Abs(rpm) > Program55.MaxRpm)) return "The spindle runs from 150 to 3500 rpm.";
            Rpm = rpm;
            return null;
        }

        public void Stop()
        {
            jogTarget = null; Rpm = 0; opStarted = false;
            if (State != MillState.Ready) Message = "Stopped.";
            State = MillState.Ready;
        }

        public string Jog(int axis, double mm)
        {
            if (State != MillState.Ready) return "Stop the program before moving by hand.";
            if (jogTarget != null) return "Wait for the last move to finish.";
            P3 t = Position;
            t[axis] += mm;
            if (t[axis] < -1e-6 || t[axis] > Travel[axis] + 1e-6) return "That would pass the end of the " + "XYZ"[axis] + " travel.";
            jogTarget = t;
            return null;
        }

        static P3 Toward(P3 from, P3 to, double dist)
        {
            P3 d = to - from;
            double len = d.Length;
            if (len <= dist || len < 1e-12) return to;
            double k = dist / len;
            return new P3(from.X + d.X * k, from.Y + d.Y * k, from.Z + d.Z * k);
        }

        public void Tick(double seconds)
        {
            if (jogTarget != null)
            {
                Position = Toward(Position, jogTarget.Value, 1000.0 / 60 * seconds);
                if ((Position - jogTarget.Value).Length < 1e-9) jogTarget = null;
                return;
            }
            while (State == MillState.Running && seconds > 0)
            {
                Op o = program.Ops[index];
                CurrentLine = o.Line;
                if (!opStarted) { opStarted = true; done = 0; }
                bool finished = true;
                switch (o.Kind)
                {
                    case OpKind.Move:
                        P3 target = o.To + WorkZero;
                        // An axis the program has not mentioned yet stays where it is.
                        for (int a = 0; a < 3; a++) if (!o.Known[a]) target[a] = Position[a];
                        double speed = o.Feed * (o.Rapid ? Math.Min(1, FeedOverride) : FeedOverride) / 60;
                        speed = Math.Min(speed, Program55.MaxFeed / 60);
                        double left = (target - Position).Length;
                        double step = speed * seconds;
                        if (step < left) { Position = Toward(Position, target, step); seconds = 0; finished = false; }
                        else { Position = target; seconds -= left / speed; }
                        break;
                    case OpKind.Dwell:
                        double wait = o.Seconds - done;
                        if (seconds < wait) { done += seconds; seconds = 0; finished = false; }
                        else seconds -= wait;
                        break;
                    case OpKind.Spindle:
                        Rpm = o.SpindleDir * o.Rpm;
                        break;
                    case OpKind.Pause:
                        State = MillState.Paused; Message = "The program asked for a pause. Press Continue.";
                        break;
                    case OpKind.ToolChange:
                        State = MillState.ToolChange; Message = "Change to tool " + o.Tool + ", then press Continue.";
                        break;
                    case OpKind.End:
                        State = MillState.Ready; Rpm = 0; Message = "Finished.";
                        break;
                }
                if (finished) { index++; opStarted = false; }
            }
        }
    }
}
