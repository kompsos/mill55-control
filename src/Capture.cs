using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Mill55
{
    public class Packet
    {
        public double Time;          // seconds from the first packet
        public string From, To, Protocol;
        public int FromPort, ToPort;
        public uint Sequence;
        public byte[] Payload = new byte[0];
        public string Note = "";
        public string Key;           // identical for the copies Windows makes of one packet
    }

    /// <summary>Reads a network recording (.pcapng or .pcap) and describes who said what.</summary>
    public class Capture
    {
        public readonly List<Packet> Packets = new List<Packet>();
        public int Duplicates;
        double? first;

        public static Capture Load(string path)
        {
            byte[] d = File.ReadAllBytes(path);
            var c = new Capture();
            if (d.Length < 24) throw new InvalidDataException("The file is too short to be a network recording.");
            uint magic = BitConverter.ToUInt32(d, 0);
            if (magic == 0x0A0D0D0A) c.ReadNg(d);
            else if (magic == 0xA1B2C3D4 || magic == 0xA1B23C4D || magic == 0xD4C3B2A1 || magic == 0x4D3CB2A1) c.ReadClassic(d, magic);
            else throw new InvalidDataException("This isn't a network recording (.pcapng or .pcap).");
            c.RemoveCopies();
            return c;
        }

        static uint U32(byte[] d, int o, bool big)
        {
            return big ? (uint)(d[o] << 24 | d[o + 1] << 16 | d[o + 2] << 8 | d[o + 3]) : BitConverter.ToUInt32(d, o);
        }
        static int U16(byte[] d, int o, bool big) { return big ? d[o] << 8 | d[o + 1] : d[o] | d[o + 1] << 8; }

        void ReadClassic(byte[] d, uint magic)
        {
            bool big = magic == 0xD4C3B2A1 || magic == 0x4D3CB2A1;
            double frac = magic == 0xA1B23C4D || magic == 0x4D3CB2A1 ? 1e-9 : 1e-6;
            int link = (int)(U32(d, 20, big) & 0xFFFF);
            int o = 24;
            while (o + 16 <= d.Length)
            {
                double t = U32(d, o, big) + U32(d, o + 4, big) * frac;
                long n = U32(d, o + 8, big);
                o += 16;
                if (n > d.Length - o) break;      // cut-off file
                Add(t, d, o, (int)n, link);
                o += (int)n;
            }
        }

        void ReadNg(byte[] d)
        {
            var links = new List<int>();
            var ticks = new List<double>();
            bool big = false;
            int o = 0;
            while (o + 12 <= d.Length)
            {
                if (BitConverter.ToUInt32(d, o) == 0x0A0D0D0A)
                {
                    big = BitConverter.ToUInt32(d, o + 8) == 0x4D3C2B1A;
                    links.Clear(); ticks.Clear();
                }
                uint type = U32(d, o, big);
                long len = U32(d, o + 4, big);
                if (len < 12 || len % 4 != 0 || len > d.Length - o) break;
                int end = o + (int)len - 4;
                if (type == 1 && len >= 20)
                {
                    links.Add(U16(d, o + 8, big));
                    double res = 1e-6;
                    int p = o + 16;
                    while (p + 4 <= end)
                    {
                        int code = U16(d, p, big), size = U16(d, p + 2, big);
                        if (code == 0 || p + 4 + size > end) break;
                        if (code == 9 && size >= 1) res = (d[p + 4] & 0x80) != 0 ? Math.Pow(2, -(d[p + 4] & 0x7F)) : Math.Pow(10, -d[p + 4]);
                        p += 4 + (size + 3) / 4 * 4;
                    }
                    ticks.Add(res);
                }
                else if (type == 6 && len >= 32)
                {
                    int iface = (int)Math.Min(int.MaxValue, U32(d, o + 8, big));
                    double t = (U32(d, o + 12, big) * 4294967296.0 + U32(d, o + 16, big));
                    long n = U32(d, o + 20, big);
                    if (iface < links.Count && n <= end - (o + 28)) Add(t * ticks[iface], d, o + 28, (int)n, links[iface]);
                }
                o += (int)len;
            }
        }

        static string Mac(byte[] d, int o) { return string.Join("-", Enumerable.Range(o, 6).Select(i => d[i].ToString("X2")).ToArray()); }
        static string Ip(byte[] d, int o) { return d[o] + "." + d[o + 1] + "." + d[o + 2] + "." + d[o + 3]; }

        void Add(double t, byte[] d, int o, int n, int link)
        {
            if (first == null) first = t;
            var p = new Packet { Time = t - first.Value };
            int end = o + n, q = o, ether;
            if (link == 1)
            {
                if (n < 14) return;
                p.To = Mac(d, o); p.From = Mac(d, o + 6);
                ether = U16(d, o + 12, true); q = o + 14;
                if (ether == 0x8100 && n >= 18) { ether = U16(d, o + 16, true); q = o + 18; }
            }
            else if (link == 101) ether = 0x0800;
            else return;
            p.Protocol = "Ethernet type " + ether.ToString("X4");
            int payload = q;
            if (ether == 0x0806 && end - q >= 28)
            {
                p.Protocol = "ARP"; p.From = Ip(d, q + 14); p.To = Ip(d, q + 24);
                p.Note = U16(d, q + 6, true) == 1 ? "who has " + p.To + "?" : p.From + " is here";
                payload = end;
            }
            else if (ether == 0x0800 && end - q >= 20 && d[q] >> 4 == 4)
            {
                int head = (d[q] & 15) * 4;
                int total = U16(d, q + 2, true);
                if (total >= head && q + total <= end) end = q + total;   // drops Ethernet padding
                p.From = Ip(d, q + 12); p.To = Ip(d, q + 16);
                int proto = d[q + 9], h = q + head;
                payload = Math.Min(h, end);
                p.Protocol = proto == 1 ? "ICMP" : proto == 6 ? "TCP" : proto == 17 ? "UDP" : "IP protocol " + proto;
                if ((U16(d, q + 6, true) & 0x1FFF) != 0) p.Note = "fragment";
                else if (proto == 6 && end - h >= 20)
                {
                    p.FromPort = U16(d, h, true); p.ToPort = U16(d, h + 2, true); p.Sequence = U32(d, h + 4, true);
                    payload = Math.Min(end, h + (d[h + 12] >> 4) * 4);
                    int fl = d[h + 13];
                    p.Note = ((fl & 2) != 0 ? "open " : "") + ((fl & 1) != 0 ? "close " : "") + ((fl & 4) != 0 ? "reset " : "");
                }
                else if (proto == 17 && end - h >= 8)
                {
                    p.FromPort = U16(d, h, true); p.ToPort = U16(d, h + 2, true); payload = h + 8;
                }
            }
            p.Payload = new byte[Math.Max(0, end - payload)];
            Array.Copy(d, payload, p.Payload, 0, p.Payload.Length);
            p.Key = Convert.ToBase64String(d, o, n);
            Packets.Add(p);
        }

        void RemoveCopies()
        {
            // Windows records a packet once for each layer it passes, a few microseconds apart.
            var last = new Dictionary<string, double>();
            var keep = new List<Packet>();
            foreach (var p in Packets.OrderBy(x => x.Time))
            {
                double t;
                if (last.TryGetValue(p.Key, out t) && p.Time - t < 0.0005) { Duplicates++; continue; }
                last[p.Key] = p.Time;
                keep.Add(p);
            }
            Packets.Clear(); Packets.AddRange(keep);
        }

        static string End(string address, int port) { return port > 0 ? address + ":" + port : address; }

        public string Report()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Mill 55 recording report");
            sb.AppendLine(Packets.Count + " packets over " + (Packets.Count > 0 ? Packets[Packets.Count - 1].Time : 0).ToString("0.0") + " seconds" + (Duplicates > 0 ? " (" + Duplicates + " repeated copies removed)" : ""));
            sb.AppendLine();
            sb.AppendLine("WHO TALKED TO WHOM");
            foreach (var g in Packets.GroupBy(p => End(p.From, p.FromPort) + " -> " + End(p.To, p.ToPort) + "  " + p.Protocol).OrderByDescending(g => g.Count()))
                sb.AppendLine("  " + g.Key + "  " + g.Count() + " packets, " + g.Sum(p => (long)p.Payload.Length) + " bytes of content");
            var mill = Packets.Where(p => p.FromPort == MillNetwork.ControllerPort || p.ToPort == MillNetwork.ControllerPort).ToList();
            sb.AppendLine();
            sb.AppendLine(mill.Count == 0
                ? "Nothing used port " + MillNetwork.ControllerPort + ", the port other EMCO Concept machines use."
                : mill.Count + " packets used port " + MillNetwork.ControllerPort + ", the port other EMCO Concept machines use.");
            sb.AppendLine();
            sb.AppendLine("REPEATED MESSAGES (same content, seen 3 times or more)");
            foreach (var g in Packets.Where(p => p.Payload.Length > 0).GroupBy(p => p.From + ">" + p.To + BitConverter.ToString(p.Payload)).Where(g => g.Count() >= 3).OrderByDescending(g => g.Count()).Take(30))
            {
                var a = g.First();
                double gap = (g.Last().Time - a.Time) / (g.Count() - 1);
                sb.AppendLine("  " + g.Count() + " times, about every " + gap.ToString("0.000") + " s, " + End(a.From, a.FromPort) + " -> " + End(a.To, a.ToPort) + "  " + BitConverter.ToString(a.Payload, 0, Math.Min(40, a.Payload.Length)).Replace('-', ' '));
            }
            sb.AppendLine();
            sb.AppendLine("EVERY MESSAGE WITH CONTENT, IN ORDER");
            foreach (var p in Packets.Where(p => p.Payload.Length > 0 || p.Protocol == "ARP" || p.Note.Length > 0))
            {
                sb.AppendLine(p.Time.ToString("0.000000") + "  " + End(p.From, p.FromPort) + " -> " + End(p.To, p.ToPort) + "  " + p.Protocol + "  " + p.Payload.Length + " bytes  " + p.Note);
                if (p.Payload.Length > 0) sb.Append(ListenSession.Hex(p.Payload, p.Payload.Length));
            }
            return sb.ToString();
        }
    }
}
