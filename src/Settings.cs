using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Mill55
{
    /// <summary>
    /// Small choices the app remembers, one "name=value" on each line. Losing them does no harm,
    /// so a failure to read or save them is not worth a message.
    /// </summary>
    public class Settings
    {
        const int MostRecent = 8;
        readonly string file;
        readonly Dictionary<string, string> values = new Dictionary<string, string>();
        public readonly List<string> Recent = new List<string>();

        public Settings(string file)
        {
            this.file = file;
            try
            {
                if (!File.Exists(file)) return;
                foreach (string line in File.ReadAllLines(file))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    string name = line.Substring(0, i), value = line.Substring(i + 1);
                    if (name == "recent") { if (Recent.Count < MostRecent && value.Length > 0) Recent.Add(value); } else values[name] = value;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public string this[string name]
        {
            get { string v; return values.TryGetValue(name, out v) ? v : null; }
            set { values[name] = value; Save(); }
        }

        public void Opened(string path)
        {
            Recent.RemoveAll(r => string.Equals(r, path, StringComparison.OrdinalIgnoreCase));
            Recent.Insert(0, path);
            if (Recent.Count > MostRecent) Recent.RemoveRange(MostRecent, Recent.Count - MostRecent);
            Save();
        }

        // The stock typed for each recent program.
        static string StockName(string path) { return "stock " + path.ToLowerInvariant().Replace('=', '?'); }
        public string Stock(string path) { return this[StockName(path)]; }
        public void SetStock(string path, string stock)
        {
            if (stock == null) values.Remove(StockName(path)); else values[StockName(path)] = stock;
            Save();
        }

        public void Forget(string path) { Recent.Remove(path); Save(); }

        void Save()
        {
            try
            {
                var keep = new HashSet<string>(Recent.Select(StockName));
                foreach (string old in values.Keys.Where(k => k.StartsWith("stock ") && !keep.Contains(k)).ToList()) values.Remove(old);
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllLines(file, values.Select(v => v.Key + "=" + v.Value).Concat(Recent.Select(r => "recent=" + r)));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
