using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AbyssalLauncher
{
    // JSON as people write it: comments and a comma too many do no harm. Numbers, true and false come back as text.
    class Json
    {
        static readonly Regex Token = new Regex(@"\G(?>(?:\s|//[^\n]*|/\*.*?\*/)*)(?:""(?<s>(?:\\.|[^""\\\r\n])*)""|(?<o>[{}\[\]:,])|(?<w>[^\s{}\[\]:,""]+)|\z)", RegexOptions.Singleline | RegexOptions.Compiled);
        readonly string text;
        int at, deep;
        Match now;

        Json(string text) { this.text = text; Next(); }
        public static object Read(string text)
        {
            var j = new Json(text);
            var all = j.Value();
            if (j.Has("s") || j.Has("o") || j.Has("w")) throw j.Wrong();
            return all;
        }

        void Next()
        {
            if (now != null) at = now.Index + now.Length;
            now = Token.Match(text, at);
            if (!now.Success) throw Wrong();
        }
        bool Has(string group) { return now.Groups[group].Success; }
        bool Is(string sign) { return Has("o") && now.Groups["o"].Value == sign; }

        FormatException Wrong()
        {
            var place = now.Success ? new[] { "s", "o", "w" }.Where(Has).Select(g => now.Groups[g].Index).DefaultIfEmpty(text.Length).First() : at + text.Skip(at).TakeWhile(char.IsWhiteSpace).Count();
            return new FormatException(L.T("第 {0} 行写错了", text.Take(place).Count(c => c == '\n') + 1));
        }

        object Value()
        {
            if (++deep > 40) throw Wrong();
            object value;
            if (Has("s")) value = Plain(now.Groups["s"].Value);
            else if (Has("w")) value = now.Groups["w"].Value == "null" ? null : now.Groups["w"].Value;
            else if (Is("["))
            {
                var list = new List<object>();
                for (Next(); !Is("]"); ) { list.Add(Value()); if (Is(",")) Next(); else if (!Is("]")) throw Wrong(); }
                value = list;
            }
            else if (Is("{"))
            {
                var all = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                for (Next(); !Is("}"); )
                {
                    if (!Has("s")) throw Wrong();
                    var name = Plain(now.Groups["s"].Value);
                    Next();
                    if (!Is(":")) throw Wrong();
                    Next();
                    all[name] = Value();
                    if (Is(",")) Next(); else if (!Is("}")) throw Wrong();
                }
                value = all;
            }
            else throw Wrong();
            Next();
            deep--;
            return value;
        }

        static string Plain(string s)
        {
            return Regex.Replace(s, @"\\(?:u([0-9a-fA-F]{4})|(.))", m => m.Groups[1].Success ? ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString()
                : m.Groups[2].Value == "n" ? "\n" : m.Groups[2].Value == "t" ? "\t" : "rbfu".Contains(m.Groups[2].Value) ? "" : m.Groups[2].Value);
        }

        public static string Quote(string s) { return "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "\\n").Replace("\t", " ") + "\""; }
    }

    // A text of an author in several languages, by the endings that the fields of mod.json have: "" for title, "en" for title_en. The plain one is mostly Chinese.
    class Words
    {
        readonly Dictionary<string, string> all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public Words(params KeyValuePair<string, string>[] texts) { foreach (var t in texts) if (t.Value != "" && !all.ContainsKey(t.Key)) all[t.Key] = t.Value; } // the first one counts
        static IEnumerable<string> Order { get { return L.Chinese ? new[] { L.Code, "zh", "", "en" } : new[] { L.Code, "en", "", "zh" }; } }

        public IEnumerable<KeyValuePair<string, string>> All { get { return all; } }
        // Is there one in the language of the window? A plain one without a Chinese character counts as English.
        public bool Here { get { string plain; return all.ContainsKey(L.Code) || all.TryGetValue("", out plain) && L.Code == (Regex.IsMatch(plain, "[\u4e00-\u9fff]") ? "zh" : "en"); } }
        // For the language of the window.
        public string Best { get { return Order.Where(all.ContainsKey).Select(o => all[o]).Concat(all.Values).FirstOrDefault() ?? ""; } }
        public Words Or(Words other) { return new Words(all.Concat(other.all).ToArray()); }
        // The same after the player has typed another text in place of the best one.
        public Words With(string text)
        {
            var at = Order.Take(2).FirstOrDefault(all.ContainsKey) ?? "";
            return new Words(new[] { new KeyValuePair<string, string>(at, text) }.Concat(all.Where(t => !App.Same(t.Key, at))).ToArray());
        }
    }

    // What the author says about a mod in mod.json. BaseMod reads a file with the same name; its fields mean the same here.
    class Meta
    {
        public string Id = "", Version = "", Author = "", Entry = "", Wrong; // Wrong: why the file could not be read
        public bool Off; // BaseMod does not start it until the player switches it on in the game
        string home = "";
        Words title = new Words(), about = new Words();
        public List<string> Requires = new List<string>(), Conflicts = new List<string>(), Keys = new List<string>(), Settings = new List<string>();

        public string Title { get { return title.Best; } }
        public string About { get { return about.Best; } }
        public bool Named { get { return title.Here; } } // the author has written it in the language of the window
        public bool Told { get { return about.Here; } }
        public IEnumerable<string> Titles { get { return title.All.Select(t => t.Value); } }
        public string Home { get { return Regex.IsMatch(home, @"^https?://[^\s""<>]+$", RegexOptions.IgnoreCase) ? home : ""; } } // it is opened with a click, so nothing but a web page

        public Meta() { }
        public Meta(byte[] json)
        {
            if (json == null) return;
            Dictionary<string, object> all;
            try { all = Json.Read(Text(json)) as Dictionary<string, object>; }
            catch (FormatException e) { Wrong = e.Message; return; }
            if (all == null) { Wrong = L.T("第 {0} 行写错了", 1); return; }
            Id = One(all, 80, "id"); Version = One(all, 24, "version").TrimStart('v', 'V'); Author = One(all, 60, "author", "authors"); Entry = One(all, 200, "entry");
            var ends = all.Keys.Select(k => Regex.Match(k, "^(?:title|name|description)(_.+)?$", RegexOptions.IgnoreCase)).Where(m => m.Success).Select(m => m.Groups[1].Value).ToList();
            title = new Words(ends.Select(e => new KeyValuePair<string, string>(e.TrimStart('_'), One(all, 60, "title" + e, "name" + e))).ToArray());
            about = new Words(ends.Select(e => new KeyValuePair<string, string>(e.TrimStart('_'), One(all, 1000, "description" + e))).ToArray());
            home = One(all, 500, "homepage", "url");
            Off = One(all, 10, "enabled") == "false";
            Requires = Many(all, "requires", "dependencies"); Conflicts = Many(all, "conflicts"); Keys = Many(all, "keys"); Settings = Many(all, "settings");
        }

        // The same from the file that mods for GCMCModSettings have beside their Scripts: lines name=value, such as requires=GCMCModSettings:2.1.8.
        // uses: do the scripts have the name of that mod in them? Many only name it as what starts them from the Workshop, and run without it here.
        public const string StudioFile = "GemStudioWorkshop.txt";
        public static Meta Studio(byte[] text, Func<string, bool> uses = null)
        {
            var m = new Meta();
            if (text == null) return m;
            var all = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (var l in Text(text).Split('\n').Select(l => l.Split(new[] { '=' }, 2)).Where(l => l.Length == 2)) all[l[0].Trim()] = l[1].Trim();
            m.Id = One(all, 80, "id"); m.Version = One(all, 24, "version").TrimStart('v', 'V');
            var name = Regex.Replace(One(all, 60, "title"), @"\s+v?\d+(\.\d+)+$", "", RegexOptions.IgnoreCase); // 背包饰品加成 InventoryBonuses v1.1.1
            m.title = new Words(new KeyValuePair<string, string>("", m.Id != "" && name.EndsWith(" " + m.Id, StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - m.Id.Length).TrimEnd() : name));
            m.about = new Words(new[] { "zh", "en" }.Select(l => new KeyValuePair<string, string>(l, One(all, 1000, "intro_" + l))).ToArray());
            m.Requires = One(all, 500, "requires").Split(',', ';').Select(r => r.Split(':')[0].Trim()).Where(r => r != "" && (uses == null || !App.Same(r, Engine.Studio) || uses(r))).ToList();
            return m;
        }

        // What this file does not say, another one may.
        public Meta Or(Meta other)
        {
            var m = (Meta)MemberwiseClone();
            foreach (var f in typeof(Meta).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
            {
                object mine = f.GetValue(m), its = f.GetValue(other);
                if (mine is Words) f.SetValue(m, ((Words)mine).Or((Words)its));
                else if (mine == null || mine is string && (string)mine == "" || mine is List<string> && ((List<string>)mine).Count == 0) f.SetValue(m, its);
            }
            return m;
        }

        static List<string> Many(Dictionary<string, object> all, params string[] names)
        {
            object v = null;
            foreach (var n in names) if (all.TryGetValue(n, out v) && v != null) break;
            var list = v as List<object>;
            var pairs = v as Dictionary<string, object>; // { "BaseMod": ">= 1.2" }
            var texts = pairs != null ? pairs.Select(p => (p.Key + " " + (p.Value as string)).Trim()) : list != null ? list.OfType<string>() : v is string ? new[] { (string)v } : new string[0];
            return texts.Select(t => t.Trim()).Where(t => t != "").Take(50).ToList();
        }
        static string One(Dictionary<string, object> all, int max, params string[] names)
        {
            var s = string.Join(", ", Many(all, names));
            if (max < 1000) s = Regex.Replace(s, @"\s+", " "); // only a description can have several lines
            return s.Length > max ? s.Substring(0, max) + "…" : s;
        }

        // Text files as people save them: UTF-8, UTF-16 with its mark, or the code page of a Chinese Windows.
        public static string Text(byte[] b)
        {
            if (b.Length > 1 && (b[0] == 0xFF && b[1] == 0xFE || b[0] == 0xFE && b[1] == 0xFF)) return (b[0] == 0xFF ? Encoding.Unicode : Encoding.BigEndianUnicode).GetString(b, 2, b.Length - 2);
            try { return new UTF8Encoding(false, true).GetString(b).TrimStart('\uFEFF'); }
            catch (DecoderFallbackException) { return Encoding.GetEncoding("GB18030").GetString(b); }
        }

        // The same with what the player has typed; what is not asked for stays.
        public Meta With(string name, string version, string author, string about, string home)
        {
            var m = (Meta)MemberwiseClone();
            m.title = title.With(name); m.about = this.about.With(about);
            m.Version = version.TrimStart('v', 'V'); m.Author = author; m.home = home;
            return m;
        }

        // As a mod.json; fields without a value are left out.
        public byte[] Write()
        {
            var lines = new[] { Line("id", Id) }.Concat(Lines("title", title)).Concat(new[] { Line("version", Version), Line("author", Author) }).Concat(Lines("description", about))
                .Concat(new[] { Line("homepage", home), Line("entry", Entry), Line("requires", Requires), Line("conflicts", Conflicts), Line("keys", Keys), Line("settings", Settings) });
            return new UTF8Encoding(false).GetBytes("{\r\n" + string.Join(",\r\n", lines.Where(l => l != null)) + "\r\n}\r\n");
        }
        static string Line(string name, string value) { return value == "" ? null : "  " + Json.Quote(name) + ": " + Json.Quote(value); }
        static IEnumerable<string> Lines(string name, Words values) { return values.All.Select(v => Line(v.Key == "" ? name : name + "_" + v.Key, v.Value)); }
        static string Line(string name, List<string> values) { return values.Count == 0 ? null : "  " + Json.Quote(name) + ": [" + string.Join(", ", values.Select(Json.Quote)) + "]"; }
    }

    // What the manager remembers about a mod it has put in place: which parts belong together, and what their files do not tell.
    class Note
    {
        static string Folder { get { return Path.Combine(App.DataDir, "mods"); } }
        public readonly List<string> Parts = new List<string>(), Files = new List<string>(); // the main part first; the files of a part that is nothing but files
        public readonly Dictionary<string, string> Given = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // settings files as they came with the mod: path and hash
        public string Title = "", Version = "";
        public string Item = ""; public long ItemTime; // the item of the Workshop it was imported from, and when its author had last changed it
        public readonly List<string> Started = new List<string>(); // the names under which WorkshopLoader would run it from there
        public bool Stays; // the player no longer subscribes to the item, but wants to keep the mod
        public byte[] Json, Icon;

        static string Place(string id) { return Path.Combine(Folder, Regex.Replace(id, "[\\\\/:*?\"<>|]", "+")); }

        static readonly object using_ = new object(); // the window looks at the mods while a job may be changing them

        public static List<Note> All()
        {
            if (!Directory.Exists(Folder)) return new List<Note>();
            return Directory.GetDirectories(Folder).OrderBy(d => d, StringComparer.OrdinalIgnoreCase).Select(Of).Where(n => n != null).ToList();
        }
        static Note Of(string dir)
        {
            lock (using_)
            {
                if (!File.Exists(dir + "\\note.txt")) return null;
                var n = new Note();
                foreach (var line in File.ReadAllLines(dir + "\\note.txt", Encoding.UTF8))
                {
                    var is_ = line.IndexOf('=');
                    if (is_ < 1) continue;
                    var value = line.Substring(is_ + 1);
                    switch (line.Substring(0, is_)) { case "part": n.Parts.Add(value); break; case "file": n.Files.Add(value); break; case "given": n.Given[value.Substring(0, value.LastIndexOf('|'))] = value.Substring(value.LastIndexOf('|') + 1); break; case "title": n.Title = value; break; case "version": n.Version = value; break;
                        case "item": var its = value.Split('|'); n.Item = its[0]; if (its.Length > 1) long.TryParse(its[1], out n.ItemTime); if (its.Length > 2) n.Started.AddRange(its[2].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)); n.Stays = its.Length > 3; break; }
                }
                n.Json = Maybe(dir + "\\mod.json"); n.Icon = Maybe(dir + "\\icon.png");
                return n.Parts.Count > 0 ? n : null;
            }
        }
        static byte[] Maybe(string file) { return File.Exists(file) ? File.ReadAllBytes(file) : null; }

        public void Save() { lock (using_) Write(); }
        void Write()
        {
            var dir = Place(Parts[0]);
            Directory.CreateDirectory(dir);
            var lines = new[] { "title=" + Title, "version=" + Version }.Concat(Item == "" ? new string[0] : new[] { "item=" + Item + "|" + ItemTime + "|" + string.Join(",", Started) + (Stays ? "|stays" : "") }).Concat(Parts.Select(p => "part=" + p)).Concat(Files.Select(f => "file=" + f)).Concat(Given.Select(g => "given=" + g.Key + "|" + g.Value));
            File.WriteAllLines(dir + "\\note.txt", lines, new UTF8Encoding(false));
            foreach (var f in new[] { new { Name = "\\mod.json", Data = Json }, new { Name = "\\icon.png", Data = Icon } })
                if (f.Data != null) File.WriteAllBytes(dir + f.Name, f.Data); else File.Delete(dir + f.Name);
        }
        public void Delete() { var dir = Place(Parts[0]); lock (using_) if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        // More names under which a loader would run it. Only they are added to what is written there now: a job may have changed or removed the note in the meantime.
        public void Learn(List<string> names)
        {
            Started.AddRange(names);
            lock (using_)
            {
                var now = Of(Place(Parts[0]));
                if (now == null || now.Item != Item) return;
                now.Started.AddRange(names.Except(now.Started, StringComparer.OrdinalIgnoreCase).ToList());
                now.Write();
            }
        }
        // A part has got another name and another folder.
        public void Rename(string part, string to, string home, string toHome)
        {
            Delete(); // its place goes by the name of the first part
            for (int i = 0; i < Parts.Count; i++) if (App.Same(Parts[i], part)) Parts[i] = to;
            foreach (var g in Given.Where(g => g.Key.StartsWith(home, StringComparison.OrdinalIgnoreCase)).ToList()) { Given.Remove(g.Key); Given[toHome + g.Key.Substring(home.Length)] = g.Value; }
            Save();
        }
    }

    // The files of a part of a mod as they came with it: path and hash. An update can tell by them what the player or the mod itself has changed or added since.
    // They stay when the mod is uninstalled: if it is installed again, they tell which settings in the backup are the player's.
    static class Came
    {
        static string Place(string part) { return Path.Combine(App.DataDir, "came", Regex.Replace(part, "[\\\\/:*?\"<>|]", "+") + ".txt"); }

        public static Dictionary<string, string> With(string part)
        {
            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (File.Exists(Place(part)))
                foreach (var line in File.ReadAllLines(Place(part), Encoding.UTF8).Where(l => l.IndexOf('|') > 0)) files[line.Substring(0, line.IndexOf('|'))] = line.Substring(line.IndexOf('|') + 1);
            return files;
        }
        public static void Save(string part, Dictionary<string, string> files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Place(part)));
            File.WriteAllLines(Place(part), files.OrderBy(f => f.Key, StringComparer.OrdinalIgnoreCase).Select(f => f.Key + "|" + f.Value), new UTF8Encoding(false));
        }
        public static void Forget(string part) { if (File.Exists(Place(part))) File.Delete(Place(part)); }
    }
}
