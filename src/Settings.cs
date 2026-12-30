using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AbyssalLauncher
{
    // A setting of a mod, for which the player otherwise needs the framework of another author: a switch or a number.
    class Setting
    {
        public string What, More = "";
        public bool Switch;
        public int Least, Most = 1, Usual, Now; // a switch is 0 or 1
        public Action<int> Save;
    }

    // Several authors have a framework of their own for the settings of mods: a page in the game, or a menu. The manager does the same for the mods that count on one, with its own code, so nobody has to
    // install them. Whoever has one all the same keeps it, and then the manager stays out of its way.
    partial class Engine
    {
        internal const string Studio = "GCMCModSettings"; // it runs the scripts of subscribed items as well, except for those that have a folder or a line in mods.txt here
        const string Cvars = "ModCVars", Menu = "ModMenu";
        static readonly string[] Frames = { Studio, "ModSettingsPage", Cvars, "MOD 配置器", Menu, "Mod Menu" };
        public static bool IsFrame(string name) { return Frames.Contains(name, StringComparer.OrdinalIgnoreCase); }
        bool Works(string id) { return CanStart(id) && Enabled(id); }
        // Does the manager do all that a mod wants from this one? With a framework only as long as the player has not installed it.
        public bool Covers(string name) { return Same(name, "UE4SS") || RunsAll(name) || IsFrame(name) && !Mods().Any(m => Check.Called(name, m.Meta, m.Parts)); }

        // After every change: what the mods that are on need of this, and no more. on: false takes everything away
        void Serve(bool on = true)
        {
            on &= Has(Dll);
            if (HasPage || !CanStart(Studio)) // else it is the framework itself
            {
                if (on && OtherMods().Any(m => !Same(m, Studio) && Enabled(m) && Names(m, Studio))) PutOwn(page.Value);
                else if (HasPage) TakeOwn(Studio, page.Value);
            }
            var numbers = Numbers;
            var said = !on || Works(Menu) ? new List<string>() : Known.Of("set").Where(l => Works(l[1])).Select(l => l[1] + "." + l[2].Split(',')[0]).Where(numbers.ContainsKey).ToList();
            ours.UnionWith(FilesUnder(ModsRel + Values).Select(f => Full(ModsRel + Values + "/" + f))); // no backups of what is made here
            if (said.Count > 0) PutOwn(new[] { Own(Values, "Scripts/main.lua", Encoding.ASCII.GetBytes("-- " + App.Home + ": what the player has chosen in the manager. Change it there, not here.\n"
                + string.Concat(said.Select(n => "ModRef:SetSharedVariable(\"ModMenu." + n + "\", " + numbers[n] + ")\n")))), Own(Values, "enabled.txt", FlagText) });
            else if (Directory.Exists(FolderOf(Values))) Remove(Values);
        }
        static KeyValuePair<string, byte[]> Own(string id, string file, byte[] data) { return new KeyValuePair<string, byte[]>(ModsRel + id + "/" + file, data); }

        // ---- a page in the settings of the game ----

        // Mods that have one with GCMCModSettings load two of its scripts, by their places. So ours have to lie in the same place, and main.lua says at its top whose they are. The last file starts them.
        static readonly Lazy<KeyValuePair<string, byte[]>[]> page = new Lazy<KeyValuePair<string, byte[]>[]>(() =>
            new[] { "main", "api", "theme" }.Select(n => Own(Studio, "Scripts/" + n + ".lua", Inside("settings-" + n + ".lua"))).Concat(new[] { Own(Studio, "enabled.txt", FlagText) }).ToArray());
        bool IsPage(string id)
        {
            const string main = ModsRel + Studio + "/Scripts/main.lua";
            return Same(id, Studio) && Has(main) && Once("page", main, b => Contains(b, App.Home));
        }
        public bool HasPage { get { return IsPage(Studio); } }
        public bool OnPage(Mod m) { return HasPage && m.Parts.Any(p => KindOf(p) == Kind.Ue4ss && Names(p, Studio)); }

        // ---- settings that can be changed in the window ----

        public List<Setting> SettingsFor(Mod m)
        {
            var all = new List<Setting>();
            foreach (var id in m.Parts.Where(p => KindOf(p) == Kind.Ue4ss))
            {
                var numbers = Known.Of("set").Where(l => Same(l[1], id)).ToList();
                if (numbers.Count > 0 && !Works(Menu)) all.AddRange(numbers.Select(Number));
                if (Has(ModsRel + id + "/settings_page.lua") && !Works(Cvars)) all.AddRange(Rows(id));
            }
            return all;
        }

        // Numbers that a mod asks the Mod Menu for, in variables that UE4SS shares between all scripts. The manager writes down what the player has chosen, and a script of its own puts it into them at every start.
        const string Values = "ManagerValues";
        static Dictionary<string, int> Numbers
        {
            get { return Regex.Matches(App.Chosen("Numbers") ?? "", @"([\w.]+)=(\d{1,9})(?:,|$)").Cast<Match>().GroupBy(m => m.Groups[1].Value).ToDictionary(g => g.Key, g => int.Parse(g.Last().Groups[2].Value)); }
        }
        static Setting Number(string[] line)
        {
            var name = line[1] + "." + line[2].Split(',')[0];
            var its = line[2].Split(',').Skip(1).Select(int.Parse).ToList();
            var s = new Setting { What = L.T(line[3]), Least = its[0], Most = its[1], Usual = its[2] };
            if (!Numbers.TryGetValue(name, out s.Now)) s.Now = s.Usual;
            s.Save = v =>
            {
                var all = Numbers;
                all[name] = v;
                if (v == s.Usual) all.Remove(name);
                App.Choose("Numbers", all.Count == 0 ? null : string.Join(",", all.Select(n => n.Key + "=" + n.Value)));
            };
            return s;
        }

        // What a mod has written down for MOD 配置器, in settings_page.lua beside its Scripts: its settings, and where it looks for them. That can be a list which the framework writes for all mods,
        // a file of the mod itself, or a file that only has to be there.
        List<Setting> Rows(string id)
        {
            string home = ModsRel + id + "/", file = home + "settings_page.lua";
            var all = new List<Setting>();
            var page = Once("rows", file, b => Script.Returned(Meta.Text(b)));
            var rows = page == null ? null : page.Inner("rows");
            for (var i = 1; rows != null && rows.ContainsKey(i.ToString()); i++)
            {
                var r = rows.Inner(i.ToString());
                if (r == null) continue;
                string key = r.Text("key"), kind = r.Text("kind", "bool"), way = page.Text("apply");
                var own = way == "flagfile" ? r.Text("flag") : way == "settings_txt" ? page.Text("settings_file", "settings.txt") : null;
                var name = way == "settings_txt" ? r.Text("settings_key", key) : page.Text("cvar_prefix", "gcmc.Mods." + id) + "." + key;
                if (key == "" || kind != "bool" && kind != "int" || !Regex.IsMatch(name, @"^[\w.-]+$") || own != null && (own == "" || InFolder(FolderOf(id), own) == null)) continue;
                var rel = own != null ? home + own.Replace('\\', '/') : ModsRel + Cvars + "/cvar_cache.txt";
                var words = L.Code == "zh" ? null : Known.Of("row").FirstOrDefault(l => Same(l[1], id) && l[2] == key); // the author's own are mostly in Chinese only
                var s = new Setting { Switch = kind == "bool", What = words != null ? L.T(words[3]) : r.Text("title", key), More = words != null ? "" : r.Text("detail") };
                if (!s.Switch) { s.Least = Whole(r.Text("min"), 0); s.Most = Whole(r.Text("max"), 999999999); }
                s.Usual = Whole(r.Text("default"), s.Switch ? 1 : s.Least);
                if (way == "flagfile")
                {
                    var off = r.Text("invert") != "false"; // the file is there while it is off
                    s.Now = Has(rel) != off ? 1 : 0;
                    s.Save = v => { if ((v == 1) != off) Write(rel, new byte[0]); else MoveToBackup(rel); };
                }
                else
                {
                    s.Now = Whole(ValueIn(rel, name), s.Usual);
                    s.Save = v => PutValue(rel, name, v.ToString());
                }
                all.Add(s);
            }
            return all;
        }
        static int Whole(string text, int other) { int n; return text == "true" ? 1 : text == "false" ? 0 : int.TryParse(Regex.Match(text ?? "", @"^-?\d{1,9}").Value, out n) ? n : other; }

        // The value behind a name in a file with lines such as name=value. The last one counts, as for the scripts that read them.
        string ValueIn(string rel, string name)
        {
            return !Has(rel) ? null : Meta.Text(Bytes(Full(rel))).Split('\n').Select(l => Regex.Match(l, @"^\s*([\w.-]+)\s*=\s*([^\s#;]*)")).Where(l => l.Success && l.Groups[1].Value == name).Select(l => l.Groups[2].Value).LastOrDefault();
        }
        // Everything else in the file stays, byte for byte.
        void PutValue(string rel, string name, string value)
        {
            var code = Encoding.GetEncoding(28591); // one character for every byte, whatever it means
            var text = Has(rel) ? code.GetString(Bytes(Full(rel))) : "";
            var line = new Regex(@"^([ \t]*" + Regex.Escape(name) + @"[ \t]*=[ \t]*)[^\s#;]*", RegexOptions.Multiline);
            var nl = text == "" || text.Contains("\r\n") ? "\r\n" : "\n";
            if (line.IsMatch(text)) text = line.Replace(text, m => m.Groups[1].Value + value);
            else text += (text == "" || text.EndsWith("\n", StringComparison.Ordinal) ? "" : nl) + name + "=" + value + nl;
            Write(rel, code.GetBytes(text));
        }
    }
}
