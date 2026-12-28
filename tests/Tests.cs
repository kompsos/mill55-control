using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Mill55;

static class Tests
{
    static int failed, count;
    static void Ok(bool c, string what) { count++; if (!c) { failed++; Console.WriteLine("FAIL " + what); } }
    static void Near(double a, double b, string what, double tol = 0.02) { Ok(Math.Abs(a - b) <= tol, what + ": got " + a + ", want " + b); }
    static bool Err(string g, string part) { return Program55.Parse(g).Issues.Any(i => i.IsError && i.Text.Contains(part)); }
    static void RunAll(PracticeMill m, int max = 200000) { for (int i = 0; i < max && m.State == MillState.Running; i++) m.Tick(0.05); }

    static int Main(string[] a)
    {
        System.Windows.Forms.Application.EnableVisualStyles(); System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);      // as the app does
        // parser
        var p = Program55.Parse("G21 G90\nS1000 M3\nG0 X10 Y20 Z5\nG1 Z-2 F100\nX30\nM30\nX999");
        Ok(!p.HasErrors, "plain program"); Near(p.Max.X, 30, "stops at M30"); Near(p.Min.Z, -2, "min z"); Near(p.Min.X, 10, "start point not counted");
        p = Program55.Parse("G20\nS1000 M3\nG0 X1 Y0 Z0\nG1 X2 F10"); Near(p.Max.X, 50.8, "inches"); Near(p.Ops.Last(o => o.Kind == OpKind.Move).Feed, 254, "inch feed");
        p = Program55.Parse("S1000 M3\nG0 X0 Y0 Z0\nG91\nG1 X5 F100\nX5\nG90 X1"); Near(p.Max.X, 10, "incremental");
        p = Program55.Parse("S1000 M3\nG0 X10 Y0 Z0\nG3 X10 Y0 I-10 J0 F100"); Near(p.Min.X, -10, "full circle x"); Near(p.Max.Y, 10, "full circle y"); Near(p.Min.Y, -10, "full circle -y");
        Near(p.Ops.Where(o => o.Kind == OpKind.Move && !o.Rapid).Sum(o => (o.To - o.From).Length), 2 * Math.PI * 10, "circle length", 0.1);
        p = Program55.Parse("S1000 M3\nG0 X0 Y0 Z0\nG2 X10 Y0 R5 F100"); Near(p.Max.Y, 5, "G2 R arcs over the top");
        p = Program55.Parse("S1000 M3\nG0 X0 Y0 Z0\nG3 X10 Y0 R5 F100"); Near(p.Min.Y, -5, "G3 R arcs under");
        p = Program55.Parse("S1000 M3\nG0 X10 Y0 Z0\nG3 X0 Y10 R10 F100"); Near(p.Max.X, 10, "short arc"); Near(p.Min.X, 0, "short arc min");
        p = Program55.Parse("S1000 M3\nG0 X10 Y0 Z0\nG3 X0 Y10 R-10 F100"); Ok(p.Max.X > 19.9, "long arc with negative R");
        p = Program55.Parse("S1000 M3\nG0 X0 Y0 Z0\nG18 G2 X10 Z0 I5 K0 F100"); Near(p.Min.Z, -5, "G18 G2 direction (seen from +Y, Z points down)");
        p = Program55.Parse("S1000 M3\nG0 X0 Y0 Z0\nG17 G3 X0 Y0 Z-5 I5 F100"); Near(p.Ops.Last(o => o.Kind == OpKind.Move).To.Z, -5, "helix");
        p = Program55.Parse("S1000 M3\nG0 Z10\nG0 X0 Y0\nG83 X5 Y5 Z-6 R2 Q3 F80\nX15\nG80");
        Ok(!p.HasErrors, "peck cycle"); Near(p.Min.Z, -6, "peck depth"); Near(p.Max.X, 15, "cycle repeats"); Near(p.Ops.Last(o => o.Kind == OpKind.Move).To.Z, 10, "returns to start height");
        Ok(Err("G0 X1 Y1 Z1\nG1 X5", "feed rate"), "missing feed");
        Ok(Err("G41 D1", "G41"), "cutter compensation refused"); Ok(Err("#1=5", "can't read"), "variables refused"); Ok(Err("S9000 M3", "150 to 3500"), "spindle range");
        Ok(Err("G55", "G54"), "other zeros refused"); Ok(Err("M98 P1", "M98"), "subprograms refused"); Ok(Err("X1 X2 G0", "twice"), "double letter");
        Ok(Err("G0 X0 Y0 Z0\nG2 X10 Y0 I3 J0 F10", "not on the circle"), "bad arc"); Ok(Err("(nothing)", "no moves"), "empty");
        Ok(Err("G91\nG1 X5 F100", "before giving it a position"), "relative first move");
        Ok(!Program55.Parse("%\nO0001 (NAME)\nN10 G0 X1. Y-.5 Z+3 ; hi\nN20 M30\n%").HasErrors, "header, comments, decimals");

        // practice mill
        var m = new PracticeMill(); P3 zero = m.WorkZero, home = m.Position;
        m.Load(Program55.Parse("G0 Z20\nS1000 M3\nG0 X5 Y5\nG1 Z0 F600\nX15\nM30"));
        Ok(m.Start() == null, "starts"); m.Tick(0.01); Near(m.Position.X, home.X, "unmentioned axes stay"); Near(m.Position.Y, home.Y, "unmentioned axes stay");
        RunAll(m); Ok(m.State == MillState.Ready && m.Message == "Finished.", "finishes"); Near(m.Position.X, zero.X + 15, "end x"); Near(m.Position.Z, zero.Z, "end z"); Ok(m.Rpm == 0, "spindle off at the end");
        m.Load(Program55.Parse("S500 M3\nG0 X0 Y0 Z5\nG1 X10 F600\nM0\nT3 M6\nG0 Z6\nM30"));
        m.Start(); RunAll(m); Ok(m.State == MillState.Paused, "M0 pauses"); m.Resume(); RunAll(m);
        Ok(m.State == MillState.ToolChange && m.Message.Contains("tool 3") && m.Rpm == 0, "tool change stops spindle"); m.Resume(); RunAll(m); Ok(m.State == MillState.Ready, "done");
        var timed = new PracticeMill(); timed.Load(Program55.Parse("G0 X0 Y0 Z0\nG1 X60 F600\nM30")); timed.WorkZero = timed.Position - new P3(0, 0, 10); timed.Start();
        double t = 0; while (timed.State == MillState.Running && t < 60) { timed.Tick(0.05); t += 0.05; } Near(t, 6.3, "60 mm at 600 mm/min takes 6 s plus the 10 mm fast move", 0.15);
        timed.FeedOverride = 0.5; timed.Load(Program55.Parse("G0 X0 Y0 Z0\nG1 X30 F600\nM30")); timed.Start(); t = 0; while (timed.State == MillState.Running && t < 60) { timed.Tick(0.05); t += 0.05; } Ok(t > 6 && t < 12, "half feed is slower: " + t);
        m.Load(Program55.Parse("G0 X500 Y0 Z0")); string why = m.Start(); Ok(why != null && why.Contains("X goes"), "refuses out of travel");
        m.Load(Program55.Parse("G41")); Ok(m.Start() != null, "refuses a program with errors");
        Ok(m.Jog(0, 1000) != null, "jog limit"); Ok(m.Jog(0, -1) == null, "jog"); double x = m.Position.X; for (int i = 0; i < 40; i++) m.Tick(0.05); Near(m.Position.X, x - 1, "jog distance", 1e-9);
        m.Load(Program55.Parse("G0 X0 Y0 Z5\nG1 X10 F10\nM30")); m.Start(); m.Tick(3); m.Pause(); var at = m.Position; m.Tick(5); Ok((m.Position - at).Length == 0, "pause holds position"); m.Stop(); Ok(m.State == MillState.Ready && m.Rpm == 0, "stop");

        // recordings
        foreach (string f in new[] { "test.pcapng", "test.pcap" })
        {
            var c = Capture.Load(Path.Combine(a[0], f)); string r = c.Report();
            Ok(c.Packets.Count == 9, f + " packets " + c.Packets.Count); Ok(c.Duplicates == (f == "test.pcapng" ? 1 : 0), f + " copies " + c.Duplicates);
            Ok(r.Contains("192.168.10.10:49191 -> 192.168.10.12:1122  TCP"), f + " conversation"); Ok(r.Contains("27 68 00 00 00 00 09 00"), f + " payload");
            Ok(r.Contains("4 times, about every 0.500 s"), f + " heartbeat"); Ok(r.Contains("who has 192.168.10.12?"), f + " arp"); Ok(r.Contains("UDP"), f + " udp");
        }
        byte[] good = File.ReadAllBytes(Path.Combine(a[0], "test.pcapng")); var rnd = new Random(1); string tmp = Path.GetTempFileName();
        for (int i = 0; i < 3000; i++)
        {
            byte[] d = good.Take(rnd.Next(24, good.Length)).ToArray(); for (int k = 0; k < 6; k++) d[rnd.Next(4, d.Length)] = (byte)rnd.Next(256);
            File.WriteAllBytes(tmp, d);
            try { Capture.Load(tmp).Report(); } catch (InvalidDataException) { } catch (Exception e) { Ok(false, "damaged file " + i + ": " + e.GetType().Name + " " + e.StackTrace.Split('\n')[0]); break; }
        }
        File.Delete(tmp);

        // listening: gets what the controller says and sends nothing
        var srv = new TcpListener(IPAddress.Loopback, 0); srv.Start(); int port = ((IPEndPoint)srv.LocalEndpoint).Port; int got = -1;
        var th = new Thread(() => { using (var c = srv.AcceptTcpClient()) { c.GetStream().Write(new byte[] { 1, 2, 3, 4 }, 0, 4); int n = 0; var b = new byte[100]; int k; while ((k = c.GetStream().Read(b, 0, 100)) > 0) n += k; got = n; } });
        th.Start();
        var ls = ListenSession.Run("127.0.0.1", port, 2, s => { }, CancellationToken.None); th.Join(5000); srv.Stop();
        Ok(ls.Connected && ls.Received.Length == 4, "listener receives"); Ok(got == 0, "listener sent " + got + " bytes");
        ls = ListenSession.Run("127.0.0.1", port, 2, s => { }, CancellationToken.None); Ok(!ls.Connected && ls.Result.Contains("isn't accepting"), "refused: " + ls.Result);
        Ok(MillNetwork.SetAddressArguments(7) == "interface ipv4 set address name=7 source=static address=192.168.10.10 mask=255.255.255.0", "netsh text");

        Picture();
        StockAndNotes(a[0]);
        // Windows only lets a window accept dropped files on a thread of this kind.
        Exception broke = null; step = "start";
        var ui = new Thread(() => { try { Layout(); } catch (Exception e) { broke = e; } }); ui.SetApartmentState(ApartmentState.STA); ui.IsBackground = true; ui.Start();
        if (!ui.Join(40000))
        {
            string where = ""; 
            try { ui.Suspend(); where = new System.Diagnostics.StackTrace(ui, false).ToString().Replace("\r", "").Replace("\n", " | "); ui.Resume(); } catch (Exception e) { where = e.Message; }
            Ok(false, "the window hangs at " + step + where);
        }
        Ok(broke == null, "the window opens: " + broke);

        Console.WriteLine(count - failed + " of " + count + " checks passed");
        return failed;
    }

    // what programs say about their tools and stock, and what the app works out from it
    static void StockAndNotes(string folder)
    {
        var p = Program55.Parse("(T1 1/4 in 2-flute end mill D6.35)\n(T2 D=0.25 - ball end mill)\n(T3 spot drill 90 deg D10)\n(T4 no size)\n(STOCK X-50 Y-25 Z-20 X50 Y25 Z0)\nG21 G90\nG0 X0 Y0 Z5\nT1 M6\nS2000 M3\nG1 Z-3 F100\nX30 F300\nM30");
        Near(p.Notes.Tools[1].Diameter, 6.35, "tool size"); Ok(p.Notes.Tools[1].Tip == Tip.Flat, "flat tool"); Ok(p.Notes.Tools[2].Tip == Tip.Ball, "ball tool"); Ok(p.Notes.Tools[3].Tip == Tip.Cone, "spot drill"); Ok(!p.Notes.Tools.ContainsKey(4), "tool without a size");
        Ok(p.Notes.HasStock, "stock line"); Near(p.Notes.StockMin.X, -50, "stock low x"); Near(p.Notes.StockMax.Y, 25, "stock high y");
        var fusion = Program55.Parse("(T1 1/4 in 2-flute end mill, 1-1/4 in flutes, for aluminum, flat end mill D10.)\n(STOCK X-152.4 Y-25.4 Z-25.4 X152.4 Y25. Z0.)\nG0 X0 Y0 Z5");
        Ok(fusion.Notes.HasStock && fusion.Notes.StockMax.Y == 25 && fusion.Notes.Tools[1].Diameter == 10, "numbers that end in a point, as Fusion writes them");
        var inch = Program55.Parse("(T1 D0.25 flat end mill)\n(STOCK X-1 Y-1 Z-0.5 X1 Y1 Z0)\nG20 G90\nG0 X0 Y0 Z1\nS2000 M3\nG1 Z0 F10\nM30");
        Near(inch.Notes.Tools[1].Diameter, 6.35, "inch tool"); Near(inch.Notes.StockMax.X, 25.4, "inch stock");
        Ok(!Program55.Parse("(STOCK X5 Y5 Z0 X-5 Y6 Z1)\nG0 X0 Y0 Z0").Notes.HasStock, "inside-out stock ignored");
        var from = Stock.For(p, 6); Ok(!from.Guessed, "stock from the program"); Near(from.X1 - from.X0, 100, "stock from the program is 100 long", 0.6);
        Ok(Stock.For(Program55.Parse("S1000 M3\nG0 X0 Y0 Z5\nG1 Z-3 F100\nX30\nM30"), 6).Guessed, "stock guessed without a line");

        // sizes typed in the app
        var size = new StockSize { Size = new P3(100, 50, 20) }; var block = size.Make();
        Near(block.X0, -50, "typed block x"); Near(block.Top, 0, "typed block top"); Near(block.Bottom, -20, "typed block bottom");
        size.Resize(0, 200); size.Resize(2, 30); Near(size.Min.X, -100, "longer both ways"); Near(size.Max.Z, 0, "top stays"); Near(size.Min.Z, -30, "deeper below");
        var side = new StockSize { Size = new P3(100, 50, 20), Zero = new P3(0, 0.3, 1) }; side.Resize(0, 60); side.Resize(1, 80);
        Near(side.Min.X, 0, "zero on the edge stays there"); Near((side.Min.Y + side.Max.Y) / 2, 10, "middle stays"); side.Resize(0, 99999); Near(side.Size.X, 500, "largest"); 
        var back = StockSize.Read(side.ToString()); Ok(back != null && (back.Min - side.Min).Length < 1e-9 && (back.Max - side.Max).Length < 1e-9, "stock text reads back");
        Ok(StockSize.Read("1 2 3") == null && StockSize.Read("a b c d e f g") == null && StockSize.Read("0 5 5 0 0 0 0") == null, "bad stock text");
        size = new StockSize { Size = new P3(100, 50, 25), Wall = 3 }; var tube = size.Make();
        Near(tube.Thickness(0, 0), 6, "tube wall, top and bottom", 0.1); Near(tube.Thickness(0, 24), 25, "tube side wall", 0.1);
        var mill = new ToolInfo { Diameter = 10 }; tube.Cut(new P3(0, 0, 5), new P3(0, 0, -4), mill);
        Near(tube.Thickness(0, 0), 3, "cut through the top wall leaves the bottom", 0.1); Near(tube.Thickness(20, 0), 6, "the rest is whole", 0.1);
        tube.Cut(new P3(0, 0, -4), new P3(0, 0, -26), mill); Ok(double.IsNegativeInfinity(tube.At(0, 0)), "hole through both walls"); Ok(double.IsNaN(tube.At(300, 0)), "outside the stock");
        Ok(tube.Meshes.Count > 0, "tube has a shape to draw");
        var ball = Stock.Block(new P3(-20, -20, -20), new P3(20, 20, 0)); ball.Cut(new P3(0, 0, -5), new P3(0, 0, -5), new ToolInfo { Diameter = 10, Tip = Tip.Ball });
        Near(ball.At(0, 0), -5, "ball depth", 0.1); Ok(ball.At(4, 0) > -3.5 && ball.At(4, 0) < -1.5, "ball side " + ball.At(4, 0));

        // a shape file: a solid box
        string stl = Path.Combine(folder, "box.stl"); File.WriteAllBytes(stl, Stl(new P3(0, 0, 0), new P3(60, 30, 20)));
        var shape = Stock.FromStl(stl, Program55.Parse("(STOCK X-30 Y-15 Z-20 X30 Y15 Z0)\nG0 X0 Y0 Z5").Notes);
        Near(shape.X0, -30, "shape moved onto the program's stock"); Near(shape.Top, 0, "shape top"); Near(shape.Thickness(0, 0), 20, "shape is solid", 0.1);
        Ok(Stock.FromStl(stl, p.Notes) == null, "shape of another size refused"); Near(Stock.FromStl(stl, null).Thickness(30, 15), 20, "shape alone", 0.1);
        var bytes = File.ReadAllBytes(stl); var rnd = new Random(2);
        for (int i = 0; i < 500; i++)
        {
            byte[] d = bytes.Take(rnd.Next(0, bytes.Length)).ToArray(); for (int k = 0; k < 4 && d.Length > 0; k++) d[rnd.Next(d.Length)] = (byte)rnd.Next(256);
            File.WriteAllBytes(stl, d);
            try { Stock.FromStl(stl, null); } catch (InvalidDataException) { } catch (Exception e) { Ok(false, "damaged shape " + i + ": " + e.GetType().Name + " " + e.Message); break; }
        }

        // warnings
        Func<string, StockSize, System.Collections.Generic.List<Issue>> check = (code, s) => StockCheck.Run(Program55.Parse(code), s.Make(), 6, CancellationToken.None);
        var solid = new StockSize { Size = new P3(100, 60, 20) };
        var w = check("S2000 M3\nG0 X0 Y0 Z5\nG1 Z-3 F100\nX30\nG0 X30 Y20\nZ5\nM30", solid); Ok(w.Count == 1 && w[0].IsWarning && w[0].Line == 5, "fast move through the stock");
        w = check("S2000 M3\nG0 X0 Y0 Z5\nG1 Z-3 F100\nX30\nG0 X0\nZ5\nM30", solid); Ok(w.Count == 0, "fast move back through its own slot is fine: " + string.Join(" / ", w.Select(i => i.ToString())));
        w = check("S2000 M3\nG0 X0 Y0 Z15\nG1 Z8 F100\nX30\nM30", solid); Ok(w.Count == 1 && w[0].Text.Contains("never touches"), "never touches the stock");
        w = check("S2000 M3\nG0 X0 Y0 Z5\nG1 Z-22 F100\nG0 Z5\nM30", solid); Ok(w.Count == 1 && !w[0].IsWarning && w[0].Text.Contains("2.0 mm below"), "goes below the stock");

        // time, units and remembered choices
        var timed = Program55.Parse("S1000 M3\nG0 X0 Y0 Z0\nG1 X60 F600\nX120\nM30");
        Near(timed.Estimate().TotalSeconds, 12, "estimate", 0.5); Near(timed.TimeLeft(3, 1).TotalSeconds, 6, "time left", 0.5); Near(timed.TimeLeft(3, 0.5).TotalSeconds, 12, "time left at half feed", 0.5); Near(timed.TimeLeft(5, 1).TotalSeconds, 0, "nothing left");
        Units.Inch = true; Ok(Units.Position(25.4) == "1.0000" && Units.Say(6.35) == "0.25 in" || Units.Say(6.35) == "0.250 in", "inches: " + Units.Position(25.4) + ", " + Units.Say(6.35)); Units.Inch = false; Ok(Units.Position(1) == "1.000", "millimetres");
        string file = Path.Combine(folder, "settings", "settings.txt"); var keep = new Settings(file); keep["theme"] = "dark";
        for (int i = 0; i < 12; i++) { keep.Opened("C:\\a=b\\" + i + ".nc"); keep.SetStock("C:\\a=b\\" + i + ".nc", "stock" + i); }
        keep.Opened("c:\\A=B\\8.nc"); keep = new Settings(file);
        Ok(keep["theme"] == "dark" && keep.Recent.Count == 8 && keep.Recent[0] == "c:\\A=B\\8.nc" && keep.Recent.Count(r => r.EndsWith("8.nc")) == 1, "settings read back");
        Ok(keep.Stock("C:\\a=b\\11.nc") == "stock11" && keep.Stock("C:\\a=b\\1.nc") == null, "stock kept for recent programs only");
    }

    // every word on the window has room, with the fonts this PC really has
    static string step;
    static void Layout()
    {
        // Inside another window, so a small screen doesn't squeeze it.
        using (var outer = new System.Windows.Forms.Form { StartPosition = System.Windows.Forms.FormStartPosition.Manual, Location = new System.Drawing.Point(0, 0) })
        using (var f = new MainForm { TopLevel = false, FormBorderStyle = System.Windows.Forms.FormBorderStyle.None })
        {
            var usual = f.Size;
            outer.Controls.Add(f); step = "show"; outer.Show(); f.Show(); f.WindowState = System.Windows.Forms.FormWindowState.Normal;
            foreach (var size in new[] { usual, f.MinimumSize })
            {
                step = "size " + size; f.Size = size; System.Windows.Forms.Application.DoEvents();
                step = "measure"; Fits(f, f.Width + " x " + f.Height);
            }
            step = "close"; outer.Close();
        }
    }

    static void Fits(System.Windows.Forms.Control parent, string when)
    {
        foreach (System.Windows.Forms.Control c in parent.Controls)
        {
            if (!c.Visible || c.Width == 0) continue;
            Fits(c, when);
            if (c is Digits)
            {
                // Every digit gets the width of the widest one, and the point half of that.
                string longest = c.Font.Size > 15 ? "-188.888" : "188.888";
                int cell = Digits.Cell(c.Font), w = cell * (longest.Length - 1) + cell / 2;
                Ok(w <= c.Width, when + ": the position " + longest + " needs " + w + ", has " + c.Width);
            }
            bool button = c is FlatButton, label = c is System.Windows.Forms.Label && ((System.Windows.Forms.Label)c).MaximumSize.Width == 0;
            if (c.Text.Length == 0 || !(button || label)) continue;
            int wide = c.Text.Split('\n').Max(t => System.Windows.Forms.TextRenderer.MeasureText(t.Trim(), c.Font, new System.Drawing.Size(9999, 99), System.Windows.Forms.TextFormatFlags.NoPadding).Width);
            bool wraps = label && c.Height > c.Font.Height * 2 - 2;
            if (!wraps && wide > c.Width) Ok(false, when + ": \"" + c.Text + "\" needs " + wide + ", has " + c.Width); else count++;
            if (button && (c.Right > parent.ClientSize.Width + 1 || c.Bottom > parent.ClientSize.Height + 1) && !(parent is System.Windows.Forms.ScrollableControl && ((System.Windows.Forms.ScrollableControl)parent).AutoScroll)) Ok(false, when + ": \"" + c.Text + "\" is cut off at the edge: " + c.Bounds + " in " + parent.ClientSize);
        }
    }

    static byte[] Stl(P3 a, P3 b)
    {
        int[,] face = { { 0, 1, 3, 2 }, { 4, 5, 7, 6 }, { 0, 1, 5, 4 }, { 2, 3, 7, 6 }, { 0, 2, 6, 4 }, { 1, 3, 7, 5 } };
        Func<int, P3> corner = i => new P3((i & 1) == 0 ? a.X : b.X, (i & 2) == 0 ? a.Y : b.Y, (i & 4) == 0 ? a.Z : b.Z);
        using (var m = new MemoryStream()) using (var w = new BinaryWriter(m))
        {
            w.Write(new byte[80]); w.Write(12);
            for (int f = 0; f < 6; f++) for (int t = 0; t < 2; t++)
            {
                for (int i = 0; i < 3; i++) w.Write(0f);
                foreach (int k in t == 0 ? new[] { 0, 1, 2 } : new[] { 0, 2, 3 }) { P3 c = corner(face[f, k]); w.Write((float)c.X); w.Write((float)c.Y); w.Write((float)c.Z); }
                w.Write((short)0);
            }
            w.Flush(); return m.ToArray();
        }
    }

    // the 3D picture: the tool is drawn where the mill says it is, and the block is cut where the program cuts
    static void Picture()
    {
        foreach (double step in new[] { 0.04, 2.4 })   // normal and 60x playback
        {
            var mill = new PracticeMill(); mill.SetToolChanger(true);
            var p = Program55.Parse("T1 M6\nS2000 M3\nG0 Z5\nG0 X-25 Y-20\nG1 Z-2 F100\nG1 X25 F300\nG3 X30 Y-15 R5\nG1 Y20\nG0 Z5\nG81 X-15 Y0 Z-4 R2 F80\nX0\nG80\nG0 Z20\nM30");
            mill.Load(p);
            var view = new MillView { Program = p, ToolDiameter = 6 }; view.Mill = mill; view.NewBlock();
            Ok(mill.Start() == null, "picture run starts");
            double worst = 0; int n = 0;
            while (mill.State != MillState.Ready && n++ < 100000)
            {
                if (mill.State == MillState.ToolChange) mill.Resume();
                mill.Tick(step); view.Follow();
                P3 d = view.TipOnWork() - (mill.Position - mill.WorkZero);
                worst = Math.Max(worst, d.Length);
            }
            Ok(worst < 0.001, "picture is " + worst + " mm from the mill at step " + step);
            var s = view.Block;
            Ok(Math.Abs(s.At(0, -20) + 2) < 0.01, "slot depth " + s.At(0, -20)); Ok(Math.Abs(s.At(30, 5) + 2) < 0.01, "side slot depth " + s.At(30, 5));
            Ok(Math.Abs(s.At(29.2, -19.2) - s.Top) < 0.01 || s.At(28.5, -18.5) < -1.9, "corner arc"); Ok(Math.Abs(s.At(-15, 0) + 4) < 0.01, "hole depth " + s.At(-15, 0));
            Ok(Math.Abs(s.At(-7.5, 0) - s.Top) < 0.01, "between holes uncut"); Ok(Math.Abs(s.At(0, -10) - s.Top) < 0.01, "middle uncut");
            // moving by hand and a new work zero
            mill.Jog(0, 10); for (int i = 0; i < 200; i++) mill.Tick(0.1);
            P3 z = mill.WorkZero; z.X = mill.Position.X; mill.WorkZero = z; view.Follow();
            Ok((view.TipOnWork() - (mill.Position - mill.WorkZero)).Length < 0.001, "picture after a new zero");
            foreach (var look in new[] { Theme.Light, Theme.Dark })
                foreach (string from in new[] { "Work", "Machine", "Front", "Side", "Top" })
                {
                    Theme.Now = look; view.Look(from);
                    var b = view.Render(320, 240, 1); var seen = new System.Collections.Generic.HashSet<int>();
                    for (int x = 0; x < 320; x += 4) for (int y = 0; y < 240; y += 4) seen.Add(b.GetPixel(x, y).ToArgb());
                    Ok(seen.Count > 20, from + " picture has " + seen.Count + " colours");
                }
        }
    }
}
