using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AbyssalLauncher
{
    // The facts in known.txt.
    static class Known
    {
        static readonly List<string[]> lines = App.Lines("known.txt", 4).ToList();
        static readonly Dictionary<string, int> codes = new Dictionary<string, int>();
        static readonly Dictionary<int, string> shown = new Dictionary<int, string>();

        static Known()
        {
            for (var c = 'A'; c <= 'Z'; c++) Add(c, c.ToString(), c.ToString());
            for (int i = 1; i <= 24; i++) Add(0x6F + i, "F" + i, "F" + i);
            var digits = "ZERO ONE TWO THREE FOUR FIVE SIX SEVEN EIGHT NINE".Split(' ');
            for (int i = 0; i < 10; i++) { Add(0x30 + i, digits[i], i.ToString()); Add(0x60 + i, "NUM_" + digits[i], "小键盘 " + i); }
            foreach (var l in Of("vk")) Add(Convert.ToInt32(l[1], 16), l[2], l[3]);
        }
        static void Add(int code, string name, string show) { codes[name] = code; shown[code] = show; }

        public static IEnumerable<string[]> Of(string kind) { return lines.Where(l => l[0] == kind); }

        // What the file says about a part of a mod, "" when it says nothing.
        public static string Said(string kind, string part) { var l = Of(kind).FirstOrDefault(x => Means(x[1], part)); return l == null ? "" : l[3]; }
        // Does a name in the file mean this part? One that ends with a / means every pak in that folder.
        public static bool Means(string name, string part) { return App.Same(name, part) || name.EndsWith("/", StringComparison.Ordinal) && part.StartsWith(name, StringComparison.OrdinalIgnoreCase); }
        // The lines about any part of a mod.
        public static IEnumerable<string[]> Of(string kind, Mod m) { return Of(kind).Where(l => m.Parts.Any(p => Means(l[1], p))); }

        // How a key is shown that a script calls by its UE4SS name or by its number in Windows; null when it is none.
        public static string Key(string name)
        {
            int code;
            string show;
            return name != null && (codes.TryGetValue(name, out code) || int.TryParse(name, out code)) && shown.TryGetValue(code, out show) ? show : null;
        }

        // The name in UE4SS of the key with a number in Windows; null for one that is not known here.
        public static string NameOf(int code) { return codes.Where(c => c.Value == code).Select(c => c.Key).FirstOrDefault(); }
        // A key as people type it into a file where nothing but a key can stand: 1, q, F5. null when it is none.
        public static string Typed(string text) { return text.Length == 1 && char.IsDigit(text[0]) ? text : text.Length > 0 && char.IsLetter(text[0]) ? Chosen(text) : null; }

        // The same for what a settings file or a script has as the name of a key; null when it is none. A plain number can be anything.
        public static string Chosen(string text)
        {
            var last = text == null ? "" : text.Split('+').Last().Trim().Replace(' ', '_');
            return codes.Keys.Any(k => k.Equals(last, StringComparison.OrdinalIgnoreCase)) ? Written(text) : null;
        }

        // The same for a key as people write it in a mod.json: ctrl+f6, NUM_5, Space.
        public static string Written(string key)
        {
            var parts = Regex.Split(key.Trim(), @"\s*\+\s*(?=.)");
            var held = parts.Take(parts.Length - 1).Select(p => p.ToLowerInvariant()).ToList();
            var last = parts.Last();
            var name = codes.Keys.FirstOrDefault(k => k.Equals(last.Replace(' ', '_'), StringComparison.OrdinalIgnoreCase));
            var show = last.Length == 1 && last[0] < 128 && !char.IsDigit(last[0]) || name != null ? Key(name) ?? last : shown.Values.FirstOrDefault(s => s.Equals(last, StringComparison.OrdinalIgnoreCase)) ?? last;
            return (held.Any(h => h.StartsWith("ctrl") || h.StartsWith("control")) ? "Ctrl+" : "") + (held.Contains("shift") ? "Shift+" : "") + (held.Contains("alt") ? "Alt+" : "") + show;
        }
    }

    class Finding
    {
        public List<KeyChoice> Change = new List<KeyChoice>(); // keys that can be changed
        public Dictionary<string, string> To = new Dictionary<string, string>(); // a key that no mod uses, for each of these mods
        public bool Serious = true; // false: only a hint, nothing has to be done
        public string Title, Text, Said, Crash; // Said: an error in the words of the program; Crash: the crash that this is about
        public string Again;                    // the mod that may help when it is imported once more
        public bool Twice;                      // WorkshopLoader would start these mods as well
        public bool Anyway;                     // these mods are off and run all the same
        public bool Astray;                     // mods for BaseMod lie among those of UE4SS
        public List<string> Passed = new List<string>(); // on Linux: the dlls that the game would not get, see Wine.cs
        public List<string> Lacking = new List<string>(); // what has to be found and imported
        public List<string> Mods = new List<string>(), Enable = new List<string>(); // the player can switch these off, or on
        public Dictionary<string, string> Notes = new Dictionary<string, string>(); // what the card of a mod says about it
        public string What = "";                // the kind of problem and what else tells it from others, in no language

        // The same problem with the same mods has the same mark, however the window words it.
        public string Mark
        {
            get
            {
                var its = Mods.Union(Notes.Keys).Select(id => id.ToLowerInvariant()).OrderBy(id => id, StringComparer.Ordinal);
                return Payload.Hash(new MemoryStream(Encoding.UTF8.GetBytes(What.ToLowerInvariant() + "\n" + string.Join("\n", its)))).Substring(0, 12);
            }
        }
    }

    // The problems that the player does not want to hear of any more. One comes back when something about it changes.
    static class Ignored
    {
        const int Most = 300; // so that the file does not grow for ever
        public static List<string> All { get { return (App.Chosen("Ignored") ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList(); } }
        public static void Set(Finding f, bool on)
        {
            var all = All;
            all.Remove(f.Mark);
            if (on) all.Add(f.Mark);
            App.Choose("Ignored", all.Count == 0 ? null : string.Join(" ", all.Skip(all.Count - Most)));
        }
    }

    // Looks for mods that get in each other's way or cannot run.
    static class Check
    {
        // running: the game runs at the moment
        public static List<Finding> Run(Engine e, bool running = false)
        {
            var found = new List<Finding>();
            var every = e.Mods();
            var mods = every.Where(e.IsOn).ToList();
            var all = Active(e, every);

            // on Linux
            var passed = mods.All(m => m.Parts.All(p => Engine.KindOf(p) == Kind.Pak && !Engine.IsLogic(p))) ? new List<string>() : e.Passed();
            if (passed.Count > 0) found.Add(new Finding { What = "linux " + string.Join("|", passed), Passed = passed, Title = L.T("Linux 上还差一步，模组才会加载"),
                Text = Wine.IsNew(e.Root) ? L.T("要等游戏在这里启动过一次才能设好。从管理器启动一次游戏，退出以后会自动设好，再启动时模组就会加载。") : L.T("Linux 上的 Proton 默认不用游戏文件夹里的 {0}，模组却要靠它加载。点“设好”就行，从管理器启动游戏时也会自动设好。", L.List(passed.Select(d => d + ".dll"))) });

            // for BaseMod, but not where BaseMod looks for them: they do not run, so nothing else about them counts
            var astray = mods.Where(m => m.Parts.Any(e.Astray)).ToList();
            if (astray.Count > 0) found.Add(new Finding { What = "astray", Astray = true, Title = L.T("{0} 放错了文件夹", L.List(astray.Select(Name))), Text = L.T("给 BaseMod 用的模组要放在 BaseMod 的文件夹里，放在现在的位置不会运行。点一下就能移过去，设置也会一起带走。"), Notes = astray.ToDictionary(m => m.Id, m => L.T("放错了文件夹，不会运行")) });
            mods.RemoveAll(astray.Contains); all.RemoveAll(m => astray.Any(a => a.Id == m.Id));

            // cannot run
            foreach (var m in mods)
            {
                foreach (var part in m.Parts.Where(p => Engine.KindOf(p) == Kind.Ue4ss))
                {
                    var beside = e.Beside(part);
                    var names = beside.Where(n => !Directory.Exists(e.FolderOf(n))).Concat(e.ScriptOf(part).Needs.Where(n => !e.HasModule(part, n))).ToList();
                    var missing = L.List(names);
                    if (missing != "") One(found, m, L.T("{0} 缺少前置：{1}", Name(m), missing), L.T("没有找到它需要的 Lua 库，可能无法运行。请看看它的下载页面要求什么，把那个压缩包也导入。"), L.T("缺少前置 {0}", missing), "lacks " + string.Join("|", names), f => f.Lacking.AddRange(names));
                    var lacks = e.Lacks(part);
                    if (lacks > 0) One(found, m, L.T("{0} 和现在的 UE4SS 不匹配", Name(m)), L.T("它的 dll 需要的 {0} 个函数在现在的 UE4SS（{1}）里没有，加载不了。请找支持这个版本的 {2}。", lacks, e.RuntimeName(), Name(m)), L.T("和现在的 UE4SS 不匹配"), "runtime " + e.RuntimeName());
                    if (!e.CanStart(part)) One(found, m, L.T("{0} 的文件不全", Name(m)), L.T("文件夹里没有 Scripts\\main.lua 或 dlls\\main.dll，UE4SS 无法加载它。请重新导入。"), L.T("文件不全"), "no script", f => f.Again = m.Id);
                }
                var gone = e.Gone(m);
                if (gone.Count > 0) One(found, m, L.T("{0} 的文件不全", Name(m)), L.T("少了 {0}。请重新导入这个模组。", L.List(gone.Select(Engine.Shown))), L.T("文件不全"), "gone " + string.Join("|", gone), f => f.Again = m.Id);
                if (m.Has(Kind.Plugin) && !e.HasPluginLoader()) One(found, m, L.T("{0} 缺少前置：{1}", Name(m), Engine.AsiLoader), L.T("asi 插件要靠这个加载器才能运行。请从作者 ThirteenAG 的页面下载 Ultimate-ASI-Loader_x64.zip，不用解压，再点“帮我找”，或者拖进窗口。"), L.T("缺少前置 {0}", Engine.AsiLoader), "lacks " + Engine.AsiLoader, f => f.Lacking.Add(Engine.AsiLoader));
                foreach (var need in Needs(e, m))
                {
                    if (e.Covers(need) || need == "BaseMod" && e.HasBaseMod()) continue;
                    var other = every.FirstOrDefault(o => o.Id != m.Id && Called(need, o.Meta, o.Parts));
                    if (other != null ? e.IsOn(other) : m.Parts.SelectMany(e.Beside).Contains(need, StringComparer.OrdinalIgnoreCase)) continue; // that one is there or named above
                    One(found, m, L.T(other == null ? "{0} 缺少前置：{1}" : "{0} 需要 {1}，它现在是停用的", Name(m), other == null ? need : Name(other)),
                        other != null ? L.T("没有它，{0} 可能无法运行。", Name(m)) : need == "BaseMod" ? L.T("BaseMod 是另一位作者做的模组框架，要先装好它，这个模组才会运行。请下载 BaseMod，把它的压缩包也导入。") : L.T("它的作者写明需要这个模组。请把那个压缩包也导入。"), L.T("缺少前置 {0}", other == null ? need : Name(other)), (other == null ? "lacks " : "needs ") + need, f => { if (other != null) f.Enable.Add(other.Id); else f.Lacking.Add(need); });
                }
            }

            // known not to work as it should with this version of the game
            var game = Game.Version(e.Root);
            foreach (var m in mods) { var why = e.Stale(m, game); if (why != null) One(found, m, L.T("{0} 还没有适配现在的游戏版本", Name(m)), L.T(why), L.T("还没适配现在的游戏版本"), "stale " + game); }

            foreach (var m in mods.Where(m => m.Parts.Any(e.OffInGame))) One(found, m, L.T("{0} 在游戏里被关掉了", Name(m)), L.T("BaseMod 在游戏的主菜单里也有一份模组列表。它在那里是关着的，所以不会运行。不想用它的话，可以不管。"), L.T("在游戏里被关掉了，不会运行"), "off in the game", f => { f.Serious = false; f.Enable.Add(m.Id); });

            // started from the Workshop as well
            var doubled = e.Doubled(every);
            foreach (var g in doubled.GroupBy(e.IsOn))
                found.Add(new Finding { What = g.Key ? "twice" : "off but runs", Twice = true, Anyway = !g.Key, Title = L.T(g.Key ? "{0} 会运行两次" : "{0} 停用了，但还会运行", L.List(g.Select(Name))), Text = L.T("WorkshopLoader 会直接从创意工坊的文件夹里运行你订阅的模组，不管管理器有没有装它们。"), Notes = g.ToDictionary(m => m.Id, m => L.T("会运行两次")) });
            var back = e.Restored(every);
            if (back.Count > 0)
                found.Add(new Finding { What = "off but comes back", Anyway = true, Title = L.T("{0} 停用了，但还会运行", L.List(back.Select(Name))), Text = L.T("WorkshopLoader 会把创意工坊里的 pak 文件重新放进游戏。不想用这个模组，就到创意工坊取消订阅，或者停用 WorkshopLoader。"), Notes = back.ToDictionary(m => m.Id, m => ""), Mods = { Workshop.Loader } });

            // the same mod twice, and mods that are known not to get along
            foreach (var pair in Pairs(mods))
                if (Engine.SameName(pair[0].Id, pair[1].Id) || Lua(pair[0]).Any(p => Lua(pair[1]).Any(o => e.SameScript(p, o)))) Two(found, pair, "{0} 和 {1} 是同一个模组", "装了两份，两份都会运行。请停用其中一份。", "和 {0} 是同一个模组", "same");
                else if (SameMod(pair[0].Parts, pair[0].Meta, pair[1].Parts, pair[1].Meta)) Two(found, pair, "{0} 和 {1} 是同一个模组", "这是同一个模组的两种版本，一起开会互相干扰。请停用其中一个。", "和 {0} 是同一个模组", "same");
                else if (Apart(pair[0].Parts, pair[0].Meta, pair[1].Parts, pair[1].Meta))
                    Two(found, pair, "{0} 和 {1} 不能一起用", "两个模组会改动同样的内容，建议只开一个。", "和 {0} 不能一起用", "apart");
            var said = found.Where(f => f.Mods.Count == 2).Select(f => string.Join("|", f.Mods)).ToList();

            // paks with the same files in them
            foreach (var pair in Pairs(mods))
            {
                if (said.Contains(Key(pair))) continue;
                var both = Paks(e, pair[0]).Except(pair[1].Parts).SelectMany(e.PakNames).Intersect(Paks(e, pair[1]).Except(pair[0].Parts).SelectMany(e.PakNames)).Select(Last).ToList();
                if (both.Count == 0) continue;
                Two(found, pair, "{0} 和 {1} 替换了同样的游戏文件", "", "和 {0} 替换了同样的文件", "files");
                found.Last().Text = L.T("{0}。只有一个模组的文件会生效，建议只开一个。", Some(both));
                said.Add(Key(pair));
            }

            // the same key: grouped, so that two mods that share several keys give one finding
            var keys = all.ToDictionary(m => m.Id, m => KeysOf(e, m));
            foreach (var g in keys.SelectMany(k => k.Value).Distinct().SelectMany(k => Together(k, all.Where(m => keys[m.Id].Contains(k)).ToList()).Select(its => new { Key = k, Users = its }))
                .GroupBy(k => Key(k.Users) + (Quiet(k.Key, k.Users) == null ? "" : k.Key)))
            {
                var users = g.First().Users;
                if (said.Contains(Key(users)) || users.All(m => Engine.IsBuiltIn(m.Id))) continue; // said already, or not ours to judge
                var which = Shown(g.Select(k => k.Key));
                var quiet = Quiet(g.First().Key, users);
                var f = new Finding { What = "keys " + string.Join("|", Ordered(g.Select(k => k.Key))), Title = L.T("{0}：{1} 都在用", which, L.List(users.Select(Name))), Serious = quiet == null, Mods = users.Select(m => m.Id).ToList(),
                    Text = quiet ?? L.T("按下去，它们会同时有反应。可以停用其中一个；如果某个模组能换按键，换一个键也行。") };
                if (quiet == null) foreach (var m in users) f.Notes[m.Id] = L.T("和 {0} 都用 {1}", L.List(users.Where(u => u != m).Select(Name)), which);
                if (quiet == null) f.Change.AddRange(users.Select(m => e.ChoicesOf(m).FirstOrDefault(c => g.Any(k => k.Key == c.Now))).Where(c => c != null));
                foreach (var c in f.Change) { var free = Free(e, every.Union(all), c).FirstOrDefault(); if (free != null) f.To[c.Mod] = free; }
                if (f.Change.Count > 0) f.Text = L.T("按下去，它们会同时有反应。给其中一个换个键就行。想自己选键，就在列表里点开模组，再点按键旁边的“更改…”。");
                found.Add(f);
            }

            // the same function of the game: one line for all mods that share the same ones. BaseMod only lends a hand to its mods
            var hooks = all.Where(m => !m.Parts.Any(Engine.IsBaseMod)).ToDictionary(m => m.Id, m => Hooks(e, m).Where(h => !Everyday.IsMatch(h)).ToList());
            var hooked = hooks.Values.SelectMany(h => h).Distinct().ToList();
            foreach (var m in mods.Where(m => hooks.ContainsKey(m.Id) && m.Has(Kind.Pak))) // a pak brings another version of everything that is in it, also of the functions that a script hooks
            {
                var its = new HashSet<string>(Paks(e, m).SelectMany(e.PakNames));
                hooks[m.Id] = hooks[m.Id].Union(hooked.Where(h => its.Contains(AssetOf(h)))).ToList();
            }
            var same = hooks.SelectMany(h => h.Value).Distinct().Select(h => new { Name = Last(h), Users = all.Where(m => hooks.ContainsKey(m.Id) && hooks[m.Id].Contains(h)).ToList() })
                .Where(h => h.Users.Count > 1 && !said.Contains(Key(h.Users))).GroupBy(h => Key(h.Users)).Select(g => new { Users = g.First().Users, Names = g.Select(h => h.Name).Distinct().ToList() }).ToList();
            foreach (var s in same.Take(same.Count > 2 ? 0 : 2))
                found.Add(new Finding { What = "functions", Serious = false, Mods = s.Users.Select(m => m.Id).ToList(), Title = s.Users.Count == 2 ? L.T("{0} 和 {1} 改动同一处游戏功能", Name(s.Users[0]), Name(s.Users[1])) : L.T("{0} 改动同一处游戏功能", L.List(s.Users.Select(Name))),
                    Text = L.T(s.Users.Count(m => m.Has(Kind.Ue4ss)) > 1 ? "{0}。通常可以一起用。如果其中一个不起作用，换一下它们的加载顺序再试。" : "{0}。通常可以一起用。如果其中一个不起作用，先停用另一个再试。", Some(s.Names)) });
            if (same.Count > 2) found.Add(new Finding { What = "functions", Serious = false, Mods = same.SelectMany(s => s.Users).Select(m => m.Id).Distinct().ToList(), Title = L.T("有 {0} 组模组改动同一处游戏功能", same.Count),
                Text = L.T("通常可以一起用。如果其中一个不起作用，先停用另一个再试。") + "\n" + string.Join("\n", same.Select(s => L.T("· {0}：{1}", L.List(s.Users.Select(Name)), Some(s.Names)))) });
            var last = Trouble.LastRun(e, every, running);
            last.RemoveAll(f => f.Said != null && found.Any(o => o.Lacking.Count > 0 && f.Mods.Contains(o.Mods[0]))); // the reason is known
            found.InsertRange(0, last);
            return found.OrderBy(f => f.Serious ? 0 : 1).ToList();
        }

        // The mods that are on, with those that come with UE4SS.
        public static List<Mod> Active(Engine e, IEnumerable<Mod> mods) { return mods.Where(e.IsOn).Concat(Engine.BuiltIn.Where(e.Enabled).Select(id => new Mod { Parts = { id } })).ToList(); }

        // ---- what a mod needs, uses and is called ----

        // What its mod.json asks for, without the version, the framework it is made for, and the mods whose files it loads.
        public static IEnumerable<string> Needs(Engine e, Mod m) { return Needs(m.Meta, m.Has(Kind.BaseMod)).Union(m.Parts.SelectMany(e.Beside), StringComparer.OrdinalIgnoreCase); }
        public static IEnumerable<string> Needs(Meta meta, bool forBaseMod)
        {
            var asked = meta.Requires.Select(r => Regex.Replace(r, @"\s*([<>=~^@].*|v?\d+(\.\d+)*[+x]?)$", "").Trim()).Where(r => r != "").Select(r => r.Equals("BaseMod", StringComparison.OrdinalIgnoreCase) ? "BaseMod" : r);
            return (forBaseMod ? new[] { "BaseMod" } : new string[0]).Union(asked, StringComparer.OrdinalIgnoreCase);
        }
        // Does a name in a mod.json mean this mod? It can be its id, its title, or the name of one of its folders or files.
        public static bool Called(string name, Meta meta, IEnumerable<string> parts)
        {
            var its = parts.Where(p => Engine.KindOf(p) != Kind.Loader).ToList();
            return new[] { meta.Id }.Concat(meta.Titles).Concat(its).Concat(its.Select(Engine.Bare)).Concat(its.Take(1).Select(p => Engine.NameOf(p, meta, ""))).Any(n => n != "" && n.Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        public static bool NeedsIt(Engine e, Mod m, Mod other) { return Needs(e, m).Any(n => Called(n, other.Meta, other.Parts)) || m.Has(Kind.BaseMod) && other.Parts.Any(Engine.IsBaseMod); }

        // Two forms of one mod, and two that their authors or known.txt say not to use together. a, b: the names of their parts
        public static bool SameMod(IEnumerable<string> a, Meta metaA, IEnumerable<string> b, Meta metaB) { return metaA.Id != "" && metaA.Id.Equals(metaB.Id, StringComparison.OrdinalIgnoreCase) || Known.Of("same").Any(l => Both(l, a, b)); }
        public static bool Apart(IEnumerable<string> a, Meta metaA, IEnumerable<string> b, Meta metaB) { return Known.Of("apart").Any(l => Both(l, a, b)) || metaA.Conflicts.Any(c => Called(c, metaB, b)) || metaB.Conflicts.Any(c => Called(c, metaA, a)); }
        static bool Both(string[] line, IEnumerable<string> a, IEnumerable<string> b) { return a.Contains(line[1]) && b.Contains(line[2]) || a.Contains(line[2]) && b.Contains(line[1]); }

        static IEnumerable<string> Lua(Mod m) { return m.Parts.Where(p => Engine.KindOf(p) == Kind.Ue4ss || Engine.KindOf(p) == Kind.BaseMod); }
        static IEnumerable<string> Hooks(Engine e, Mod m) { return Lua(m).SelectMany(p => e.ScriptOf(p).Hooks).Distinct(); }
        static IEnumerable<string> Paks(Engine e, Mod m) { return m.Parts.Where(p => Engine.KindOf(p) == Kind.Pak); }

        // The keys a mod uses, as far as its scripts, its settings, its mod.json and known.txt tell.
        public static HashSet<string> KeysOf(Engine e, Mod m)
        {
            var now = Changed(e, m);
            return new HashSet<string>(Lua(m).SelectMany(p => e.ScriptOf(p).Keys).Concat(Known.Of("key", m).Select(l => l[2])).Concat(m.Meta.Keys.Select(Known.Written)).Select(k => Now(k, now)).Concat(now.Values));
        }
        // Where in the game a mod listens to its keys, as known.txt tells; "" is everywhere.
        static string PlaceOf(Mod m) { return Known.Of("at", m).Select(l => l[2]).FirstOrDefault() ?? ""; }
        // How much it matters that two mods share a key: 2 both react, 1 only when what known.txt says of a quiet one is not so, 0 nobody ever notices.
        // Mods that listen at the same place always clash there, also a quiet one. Esc closes whatever is open, as it does in the game, so it can be shared.
        static int Matters(string key, Mod a, Mod b)
        {
            var there = PlaceOf(a) != "" && PlaceOf(b) != "";
            return a == b || key == "Esc" || there && PlaceOf(a) != PlaceOf(b) ? 0 : there ? 2 : 2 - new[] { a, b }.Count(m => QuietOf(key, m).Any());
        }
        // Those of them for which it matters most: groups of mods that react together. None when it does not matter at all.
        static IEnumerable<List<Mod>> Together(string key, List<Mod> users)
        {
            var most = users.SelectMany(a => users.Select(b => Matters(key, a, b))).DefaultIfEmpty().Max();
            var groups = new List<List<Mod>>();
            foreach (var m in most == 0 ? new List<Mod>() : users)
            {
                var its = groups.Where(g => g.Any(o => Matters(key, m, o) == most)).ToList();
                groups = groups.Except(its).Concat(new[] { its.SelectMany(g => g).Concat(new[] { m }).ToList() }).ToList();
            }
            return groups.Where(g => g.Count > 1).Select(g => users.Where(g.Contains).ToList());
        }
        // The keys that are worth showing, with what they do.
        public static List<KeyValuePair<string, string>> Uses(Engine e, Mod m)
        {
            var now = Changed(e, m);
            return Known.Of("use", m).Select(l => new KeyValuePair<string, string>(Now(l[2], now), l[3])).ToList();
        }
        // The keys in the settings of a mod, by the ones it uses without them: "key_sort=F9" in its settings, and "F7" under the same name in its script.
        static Dictionary<string, string> Changed(Engine e, Mod m)
        {
            var now = new Dictionary<string, string>();
            foreach (var c in e.ChoicesOf(m)) now[c.Usual] = c.Now;
            foreach (var l in Known.Of("keyat", m)) { var k = e.KeyAt(l[3], l[2]); if (k != null) now[l[2]] = k; }
            return now;
        }
        // F keys that no mod uses, also not together with Ctrl; the nearest ones to the present key come first.
        public static IEnumerable<string> Free(Engine e, IEnumerable<Mod> mods, KeyChoice c)
        {
            var taken = new HashSet<string>(mods.SelectMany(m => KeysOf(e, m)).Select(KeyOnly));
            int at;
            if (!int.TryParse(KeyOnly(c.Now).TrimStart('F'), out at)) at = 0;
            return Enumerable.Range(1, 9).OrderBy(n => Math.Abs(n - at)).Select(n => "F" + n).Where(k => !taken.Contains(k));
        }
        // The keys a mod would have with another one for a choice: Ctrl+F7 goes along with F7.
        public static IEnumerable<string> With(Engine e, Mod m, KeyChoice c, string key)
        {
            return KeysOf(e, m).Where(k => KeyOnly(k) == c.Now).Select(k => k.Substring(0, k.Length - c.Now.Length) + key).Union(new[] { c.With(key) });
        }
        // A key without Ctrl and the like.
        public static string KeyOnly(string key) { return key.Substring(key.LastIndexOf('+', Math.Max(0, key.Length - 2)) + 1); }
        static string Now(string key, Dictionary<string, string> now)
        {
            string other;
            if (now.TryGetValue(key, out other)) return other;
            var at = key.LastIndexOf('+', Math.Max(0, key.Length - 2)) + 1; // Ctrl+F7 goes along with F7
            return at > 0 && now.TryGetValue(key.Substring(at), out other) ? key.Substring(0, at) + other : key;
        }
        // Can it use keys that nobody knows about? Code in a dll does not tell.
        public static bool Hides(Engine e, Mod m) { return m.Meta.Keys.Count == 0 && m.Parts.Any(p => (Engine.KindOf(p) == Kind.Plugin || Engine.KindOf(p) == Kind.Ue4ss && e.IsCpp(p)) && Known.Of("key").All(k => k[1] != p) && Known.Of("nokey").All(k => k[1] != p)); }

        // Keys in the language of the manager: "F8、Ctrl+小键盘 5".
        public static string Shown(IEnumerable<string> keys) { return L.List(Ordered(keys).Select(Shown)); }
        public static IEnumerable<string> Ordered(IEnumerable<string> keys) { return keys.OrderBy(k => k.Length).ThenBy(k => k, StringComparer.Ordinal); }
        public static string Shown(string key)
        {
            var at = key.LastIndexOf('+', Math.Max(0, key.Length - 2)) + 1;
            return key.Substring(0, at) + (key.IndexOf("小键盘 ", StringComparison.Ordinal) == at ? L.T("小键盘 {0}", key.Substring(at + 4)) : L.T(key.Substring(at)));
        }

        public static string Name(Mod m) { return Engine.IsBuiltIn(m.Id) ? L.T("UE4SS 自带的 {0}", m.Id) : m.Name; }

        // ---- helpers ----

        static string Key(IEnumerable<Mod> mods) { return string.Join("|", mods.Select(m => m.Id)); }
        // Functions that many mods hook without harm: those of the engine, the clock tick, the click on any button, and the click on things in the house.
        static readonly Regex Everyday = new Regex("^/Script/(Engine|UMG|CoreUObject|SlateCore)[.]|:(Receive)?Tick$|/(WBP_GCMCButton|BP_Button_InputInteract_Master)[.]", RegexOptions.Compiled);
        // The file in a pak that has a function of the game in it: /Game/A/BP_X.BP_X_C:F lies in GCMC/Content/A/BP_X.uasset.
        static string AssetOf(string function) { var m = Regex.Match(function, "^/Game/([^.:]+)[.]"); return m.Success ? "gcmc/content/" + m.Groups[1].Value.ToLowerInvariant() + ".uasset" : ""; }
        // The name of a function or file without its path. The events of buttons have long names of their own, and some names say nothing without the window.
        static string Last(string path)
        {
            var name = path.Substring(path.LastIndexOfAny(path.Contains(":") ? new[] { ':' } : new[] { '/' }) + 1);
            var window = Regex.Match(path, @"/(\w+)[.]\w+:(Construct|Destruct|Initialize|CustomDestroy|OnInitialized)$");
            if (window.Success) return window.Groups[1].Value + " " + name;
            return Regex.Replace(name, @"^BndEvt__(.+?)_K2Node_ComponentBoundEvent_\d+_(.+?)__DelegateSignature$", "$1 $2");
        }
        static string Some(List<string> names) { var which = L.List(names.Take(3)); return names.Count > 3 ? L.T("{0} 等 {1} 处", which, names.Count) : which; }

        // Why it is no problem that these mods share a key, null when it is one.
        static string Quiet(string key, List<Mod> users) { return users.Any(a => users.Any(b => Matters(key, a, b) == 2)) ? null : string.Join("\n", users.SelectMany(m => QuietOf(key, m)).Distinct().Select(q => L.T(q))); }
        static IEnumerable<string> QuietOf(string key, Mod m) { return Known.Of("quiet", m).Where(l => l[2] == key).Select(l => l[3]); }

        static IEnumerable<Mod[]> Pairs(List<Mod> mods) { return mods.SelectMany((a, i) => mods.Skip(i + 1).Select(b => new[] { a, b })); }

        static void One(List<Finding> found, Mod m, string title, string text, string note, string what, Action<Finding> more = null)
        {
            found.Add(new Finding { What = what, Title = title, Text = text, Mods = { m.Id }, Notes = { { m.Id, note } } });
            if (more != null) more(found.Last());
        }
        static void Two(List<Finding> found, Mod[] pair, string title, string text, string note, string what)
        {
            string a = Name(pair[0]), b = Name(pair[1]);
            found.Add(new Finding { What = what, Title = L.T(title, a, b), Text = text == "" ? "" : L.T(text), Mods = pair.Select(m => m.Id).ToList(), Notes = { { pair[0].Id, L.T(note, b) }, { pair[1].Id, L.T(note, a) } } });
        }
    }
}
