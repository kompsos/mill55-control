using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Mill55
{
    public class Adapter
    {
        public string Name, Description, Id, Mac, Address;
        public int Index;
        public bool CableConnected, HasInternet, IsMillAddress;

        public override string ToString()
        {
            return Name + " (" + Description + ")";
        }

        public string Status
        {
            get
            {
                if (HasInternet) return "This one is your internet connection. Pick another one for the mill.";
                if (!CableConnected) return "No signal on this port. Plug in the network cable and switch the mill on.";
                if (!IsMillAddress) return "Cable connected. The address still has to be set for the mill.";
                return "Ready. Cable connected and address set to " + MillNetwork.PcAddress + ".";
            }
        }
    }

    public static class MillNetwork
    {
        // PC address: EMCO's WinNC commissioning guide. Controller address and port: a published study of
        // two other EMCO Concept machines and one Concept 55 owner's recording. Not confirmed on a real Mill 55.
        public const string PcAddress = "192.168.10.10";
        public const string Mask = "255.255.255.0";
        public const string ControllerAddress = "192.168.10.12";
        public const int ControllerPort = 1122;

        public static List<Adapter> Adapters()
        {
            var list = new List<Adapter>();
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.NetworkInterfaceType == NetworkInterfaceType.Loopback || n.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                if (n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) continue;
                var a = new Adapter { Name = n.Name, Description = n.Description, Id = n.Id, CableConnected = n.OperationalStatus == OperationalStatus.Up };
                a.Mac = string.Join("-", n.GetPhysicalAddress().GetAddressBytes().Select(b => b.ToString("X2")).ToArray());
                try
                {
                    var p = n.GetIPProperties();
                    var v4 = p.UnicastAddresses.Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork).Select(u => u.Address.ToString()).ToList();
                    a.Address = v4.FirstOrDefault() ?? "";
                    a.IsMillAddress = v4.Contains(PcAddress);
                    a.HasInternet = a.CableConnected && p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
                    a.Index = p.GetIPv4Properties().Index;
                }
                catch (NetworkInformationException) { a.Address = a.Address ?? ""; }
                list.Add(a);
            }
            return list;
        }

        public static string SetAddressArguments(int index)
        {
            return "interface ipv4 set address name=" + index + " source=static address=" + PcAddress + " mask=" + Mask;
        }

        public static string AutomaticArguments(int index)
        {
            return "interface ipv4 set address name=" + index + " source=dhcp";
        }

        /// <summary>Runs netsh with Windows' permission prompt. Returns false when the person said no or it failed.</summary>
        public static bool RunNetsh(string arguments)
        {
            try
            {
                var p = Process.Start(new ProcessStartInfo("netsh", arguments) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
                if (!p.WaitForExit(20000)) return false;
                return p.ExitCode == 0;
            }
            catch (System.ComponentModel.Win32Exception) { return false; }
        }
    }

    /// <summary>
    /// Opens the network connection to the mill's controller and writes down whatever it says.
    /// It has no code that sends anything: after connecting, it only reads.
    /// </summary>
    public class ListenSession
    {
        public string Result = "";
        public byte[] Received = new byte[0];
        public bool Connected;

        public static ListenSession Run(string host, int port, int seconds, Action<string> report, CancellationToken cancel)
        {
            var s = new ListenSession();
            using (var c = new TcpClient(AddressFamily.InterNetwork))
            {
                report("Calling " + host + " on port " + port + "...");
                try
                {
                    var w = c.BeginConnect(IPAddress.Parse(host), port, null, null);
                    for (int i = 0; i < 50 && !w.AsyncWaitHandle.WaitOne(100); i++) if (cancel.IsCancellationRequested) { s.Result = "Cancelled."; return s; }
                    if (!w.IsCompleted) { s.Result = "No answer from " + host + ". Check that the mill is on, the cable is in, and it has had two minutes to start."; return s; }
                    c.EndConnect(w);
                }
                catch (SocketException e)
                {
                    s.Result = e.SocketErrorCode == SocketError.ConnectionRefused
                        ? "Something at " + host + " answered, but it isn't accepting connections on port " + port + "."
                        : "Could not reach " + host + ": " + e.Message;
                    return s;
                }
                s.Connected = true;
                report("Connected. Listening for " + seconds + " seconds. Nothing is being sent to the mill.");
                var all = new MemoryStream();
                var buf = new byte[4096];
                var clock = Stopwatch.StartNew();
                bool closed = false;
                while (clock.Elapsed.TotalSeconds < seconds && !cancel.IsCancellationRequested)
                {
                    try
                    {
                        if (!c.Client.Poll(200000, SelectMode.SelectRead)) continue;
                        int n = c.Client.Receive(buf);
                        if (n == 0) { closed = true; break; }
                        all.Write(buf, 0, n);
                        report(clock.Elapsed.TotalSeconds.ToString("0.000") + " s  received " + n + " bytes" + Environment.NewLine + Hex(buf, n));
                    }
                    catch (SocketException e) { s.Result = "The connection dropped: " + e.Message; break; }
                }
                s.Received = all.ToArray();
                if (s.Result.Length == 0)
                    s.Result = s.Received.Length > 0
                        ? "The mill's controller answered with " + s.Received.Length + " bytes. This is what we need to see next, so save the log."
                        : closed ? "The controller accepted the call and then hung up without saying anything."
                                 : "The controller accepted the call but said nothing.";
            }
            return s;
        }

        public static string Hex(byte[] d, int n)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < n; i += 16)
            {
                sb.Append("  ").Append(i.ToString("X4")).Append("  ");
                for (int k = 0; k < 16; k++) sb.Append(i + k < n ? d[i + k].ToString("X2") + " " : "   ");
                sb.Append(' ');
                for (int k = i; k < Math.Min(n, i + 16); k++) sb.Append(d[k] >= 32 && d[k] < 127 ? (char)d[k] : '.');
                sb.Append(Environment.NewLine);
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Records the traffic on one network port with pktmon, the recorder built into Windows 10 (1809 and later) and 11.
    /// The app starts a second copy of itself with administrator rights to do it, so Windows asks once.
    /// </summary>
    public static class Recorder
    {
        public const int MaxMinutes = 30;

        public static string[] FilterCommands(string mac)
        {
            // A packet is kept when any one of these fits. Broadcasts (address requests) are included
            // because a controller that has just started may use them before it has an address.
            return new[]
            {
                "filter add Mill55Port -m " + mac,
                "filter add Mill55Net -i 192.168.10.0/24",
                "filter add Mill55Arp -d ARP",
                "filter add Mill55Boot -p 67 68"
            };
        }

        public static Process StartElevated(string folder, string mac)
        {
            return Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location,
                "--record \"" + folder.TrimEnd('\\') + "\" " + mac) { UseShellExecute = true, Verb = "runas" });
        }

        static int Pktmon(string args, StringBuilder log)
        {
            string exe = Path.Combine(Environment.SystemDirectory, "pktmon.exe");
            using (var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true }))
            {
                var err = p.StandardError.ReadToEndAsync();
                log.AppendLine("> pktmon " + args).AppendLine(p.StandardOutput.ReadToEnd().Trim());
                if (err.Result.Trim().Length > 0) log.AppendLine(err.Result.Trim());
                p.WaitForExit();
                return p.ExitCode;
            }
        }

        /// <summary>The administrator copy: records until a file named "stop" appears in the folder.</summary>
        public static int RunHelper(string folder, string mac)
        {
            var log = new StringBuilder();
            string etl = Path.Combine(folder, "recording.etl"), pcap = Path.Combine(folder, "recording.pcapng");
            int code = 1;
            try
            {
                if (mac.Length != 17 || mac.Any(c => c != '-' && !Uri.IsHexDigit(c))) throw new ArgumentException("Bad network port address.");
                Pktmon("stop", log);
                Pktmon("filter remove", log);
                bool ok = true;
                var filters = FilterCommands(mac);
                for (int i = 0; i < filters.Length; i++) { bool added = Pktmon(filters[i], log) == 0; if (i == 0) ok = added; }   // only the first is essential
                if (!ok) throw new InvalidOperationException("Windows' recorder didn't accept its settings.");
                if (Pktmon("start --capture --comp nics --pkt-size 0 --file-name \"" + etl + "\" --file-size 256", log) != 0)
                    throw new InvalidOperationException("Windows' recorder didn't start.");
                File.WriteAllText(Path.Combine(folder, "started"), "");
                var clock = Stopwatch.StartNew();
                while (!File.Exists(Path.Combine(folder, "stop")) && clock.Elapsed.TotalMinutes < MaxMinutes) Thread.Sleep(300);
                Pktmon("stop", log);
                // The conversion command was called "pcapng" in one Windows 10 release.
                if (Pktmon("etl2pcap \"" + etl + "\" --out \"" + pcap + "\"", log) != 0 || !File.Exists(pcap))
                    Pktmon("pcapng \"" + etl + "\" -o \"" + pcap + "\"", log);
                if (!File.Exists(pcap)) throw new InvalidOperationException("The recording was made but Windows couldn't convert it.");
                code = 0;
            }
            catch (Exception e) { log.AppendLine("Failed: " + e.Message); }
            finally
            {
                try { Pktmon("filter remove", log); } catch (Exception e) { log.AppendLine(e.Message); }
                File.WriteAllText(Path.Combine(folder, "recorder-log.txt"), log.ToString());
            }
            return code;
        }
    }
}
