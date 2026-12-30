using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AbyssalLauncher
{
    // mods.txt, read the way UE4SS v4.0.0 does it: a line with a ';' in it or of up to 4 characters does not count, spaces mean nothing,
    // names are compared exactly, and a '1' behind the last ':' switches a mod on. What is not changed stays as it is, byte for byte.
    class ModList
    {
        readonly List<string> lines; // each still with its '\r', if it has one
        readonly string cr;
        readonly Encoding code;
        readonly byte[] was;

        public ModList(byte[] data)
        {
            was = data;
            var mark = data.Length > 2 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF ? 3 : 0;
            string text;
            code = new UTF8Encoding(mark > 0, true);
            try { text = code.GetString(data, mark, data.Length - mark); }
            catch (DecoderFallbackException) { code = Encoding.Default; text = code.GetString(data); }
            lines = text.Split('\n').ToList();
            cr = text.Contains("\r\n") || !text.Contains("\n") ? "\r" : "";
        }

        public byte[] Bytes { get { return code.GetPreamble().Concat(code.GetBytes(string.Join("\n", lines))).ToArray(); } }
        public bool Changed { get { return !Bytes.SequenceEqual(was); } }

        static string Name(string line)
        {
            line = line.TrimEnd('\r');
            if (line.Length <= 4 || line.Contains(";")) return null;
            line = line.Replace(" ", "");
            var colon = line.IndexOf(':');
            return colon < 1 ? null : line.Substring(0, colon);
        }
        static bool IsOn(string line) { line = line.Replace(" ", ""); return line.Substring(line.LastIndexOf(':') + 1).StartsWith("1", StringComparison.Ordinal); }
        static string With(string line, bool on) { return IsOn(line) == on ? line : Regex.Replace(line, @"(:[ ]*)[^:\s]*([ ]*\r?)$", "${1}" + (on ? "1" : "0") + "$2"); }

        public IEnumerable<string> Names { get { return lines.Select(Name).Where(n => n != null).Distinct(); } }
        public bool On(string name) { return lines.Any(l => Name(l) == name && IsOn(l)); }

        // The line that decides when a mod is started: the first that switches it on, else the first with its name; -1 without one.
        public int At(string name)
        {
            var i = lines.FindIndex(l => Name(l) == name && IsOn(l));
            return i >= 0 ? i : lines.FindIndex(l => Name(l) == name);
        }

        // Changes the lines a mod has. Without one, a new line is only added when asked for.
        public void Set(string name, bool on, bool add)
        {
            var at = At(name);
            if (at >= 0 && on) lines[at] = With(lines[at], true);
            else if (at >= 0) for (int i = 0; i < lines.Count; i++) { if (Name(lines[i]) == name) lines[i] = With(lines[i], false); }
            else if (add) Insert(Room(), name + " : " + (on ? "1" : "0"));
        }

        public void Remove(string name)
        {
            for (int i = lines.Count - 1; i >= 0; i--)
                if (Name(lines[i]) == name) { if (i == lines.Count - 1) lines[i] = ""; else lines.RemoveAt(i); }
        }

        // Gives these mods lines in this order. The places their lines have now are filled first; more lines follow behind the last of them.
        public void Order(IEnumerable<KeyValuePair<string, bool>> mods)
        {
            var want = mods.ToList();
            var places = want.Select(m => At(m.Key)).Where(i => i >= 0).ToList();
            var texts = want.Select(m => { var at = At(m.Key); return at < 0 ? m.Key + " : " + (m.Value ? "1" : "0") : With(lines[at], m.Value).TrimEnd('\r'); }).ToList();
            for (int i = lines.Count - 1; i >= 0; i--) // a name that is there twice
            {
                var name = Name(lines[i]);
                if (name == null || places.Contains(i) || !want.Any(m => m.Key == name)) continue;
                if (i == lines.Count - 1) lines[i] = ""; else lines.RemoveAt(i);
                places = places.Select(p => p > i ? p - 1 : p).ToList();
            }
            places.Sort();
            var next = places.Count > 0 ? places.Last() + 1 : Room();
            for (int k = 0; k < want.Count; k++)
                if (k < places.Count) lines[places[k]] = texts[k] + (lines[places[k]].EndsWith("\r", StringComparison.Ordinal) ? "\r" : "");
                else Insert(next++, texts[k]);
        }

        // Gives a mod that is on a line right above the one of another mod, or where new lines go when that one has none.
        public void Above(string name, string other) { Remove(name); var at = At(other); Insert(at < 0 ? Room() : at, name + " : 1"); }
        // Moves the line of a mod up if it stands below Keybinds.
        public void Lift(string name)
        {
            var at = At(name);
            if (at < Room()) return;
            var line = lines[at].TrimEnd('\r');
            Remove(name);
            Insert(Room(), line);
        }

        // New lines go above UE4SS's own Keybinds, which its list asks not to move up, else to the end.
        int Room()
        {
            var i = lines.FindIndex(l => Name(l) == "Keybinds");
            if (i < 0) return lines.Last() == "" ? lines.Count - 1 : lines.Count;
            while (i > 0 && lines[i - 1].StartsWith(";", StringComparison.Ordinal)) i--;
            return i;
        }
        void Insert(int at, string text)
        {
            if (at < lines.Count) { lines.Insert(at, text + cr); return; }
            lines[at - 1] = lines[at - 1].TrimEnd('\r') + cr; // the last line had no line break
            lines.Add(text + cr);
            lines.Add("");
        }
    }
}
