using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AbyssalLauncher
{
    // Where the parts of mods lie and how they are called here:
    //   X                    ue4ss\Mods\X                    a Lua or C++ mod for UE4SS
    //   BaseMods/X           ue4ss\BaseMod\BaseMods\X        a mod for BaseMod
    //   Paks/~mods/X         Content\Paks\~mods\X.pak        with .utoc and .ucas; also Paks/X and Paks/LogicMods/X
    //   plugins/X            Win64\plugins\X.asi
    //   loader/version.dll   Win64\version.dll               the dll that loads the plugins, under any name that works
    //   files/X              files of the game folder that belong to no other kind; the note about the mod lists them
    enum Kind { Ue4ss, BaseMod, Pak, Plugin, Loader, Files }

    // One mod as the player sees it. The first of its parts makes it run, the others go with it.
    class Mod
    {
        public List<string> Parts = new List<string>();
        public string Id { get { return Parts[0]; } }
        public bool BuiltIn { get { return Payload.Has(Id); } } // belongs to this copy, see Payload
        public Note Note;
        public Meta Meta = new Meta();
        public string Name { get { return Engine.NameOf(Id, Meta, Note == null ? "" : Note.Title); } }
        public bool Has(Kind kind) { return Parts.Any(p => Engine.KindOf(p) == kind); }
    }

    // A mod of a package as it is offered to the player.
    // A key of a mod that can be changed in a file: a line with its name such as key_sort=F7, or the left side of a line KEY=text.
    class KeyChoice
    {
        public string Mod, File, Name = "", What = "", Usual, Now; // File: with its whole path. Usual, Now: as keys are shown
        public bool Any;                       // takes letters and digits, too; else only F keys are offered
        public bool IsRow; public int At;      // the line of a label, KEY=name, and which one it is; What: the name
        public string With(string key) { return Now.Substring(0, Now.Length - Check.KeyOnly(Now).Length) + key; } // Ctrl+ stays
    }

    class Pick
    {
        public NewMod Mod;
        public bool Take = true, Old, There, New, Lasting; // Old: this copy itself brings a newer one; There: its files are there already; New: the player did not have it before; Lasting: left out as it changes a save for good
        public string Note = "";
        public void Leave(string why) { Take = false; Note = why; }
    }

    partial class Engine
    {
        const string Base = "ue4ss/BaseMod/", BaseMods = Base + "BaseMods/", BaseModsOff = Base + "BaseMods.off/", Paks = "../../Content/Paks/", Plugins = "plugins/", Off = ".off";
        static readonly string[] PakFiles = { ".pak", ".utoc", ".ucas", ".sig" };
        // Dlls of Windows whose place a loader of plugins or a mod can take. This game loads the first six at its start, the next three later, and the others not at all.
        static readonly string[] Proxies = "version winmm winhttp wininet dsound dxgi d3d11 d3d12 xinput1_4 dinput8 dinput d3d9 d3d10 xinput1_3 xinput9_1_0 msacm32 msvfw32 vorbisfile".Split(' ').Select(n => n + ".dll").ToArray();
        public static bool IsProxy(string name) { return Proxies.Contains(name, StringComparer.OrdinalIgnoreCase); }
        public static bool IsLoaded(string name) { return Proxies.Take(9).Contains(name, StringComparer.OrdinalIgnoreCase); }

        // ---- names ----

        public static Kind KindOf(string part)
        {
            var at = part.IndexOf('/');
            switch (at < 0 ? "" : part.Substring(0, at))
            {
                case "BaseMods": return Kind.BaseMod;
                case "Paks": return Kind.Pak;
                case "plugins": return Kind.Plugin;
                case "loader": return Kind.Loader;
                case "files": return Kind.Files;
                default: return Kind.Ue4ss;
            }
        }
        public static string Bare(string part) { return part.Substring(part.LastIndexOf('/') + 1); }
        static bool Same(string a, string b) { return a.Equals(b, StringComparison.OrdinalIgnoreCase); }

        static string NumberOf(string id) { return Regex.Match(id, @"^item_(\d+)$").Groups[1].Value; } // see Item.Folder
        // The line in known.txt with a name for this mod, or null.
        static string[] Listed(string id)
        {
            var number = NumberOf(id);
            return Known.Of("name").FirstOrDefault(l => Known.Means(l[1], id)) ?? Known.Of("item").FirstOrDefault(l => Same(l[2], id) || l[1] == number);
        }
        // Does its author call it what known.txt calls it? Then it is that mod, and what the author has not written in the language of the window can come from there.
        public static bool IsKnown(string id, Meta meta) { var known = Listed(id); return known != null && meta.Titles.Contains(known[3]); }

        public static string NameOf(string id, Meta meta, string title)
        {
            var was = Known.Of("was").Any(l => Same(l[1], id) && l[3] == meta.Title); // an older version, with the name that it had then
            if (meta.Title != "" && !was && (meta.Named || !IsKnown(id, meta))) return meta.Title;
            var number = NumberOf(id);
            var known = Listed(id);
            if (known != null && (meta.Title != "" || L.Code != "zh" || title == "" || title.Length > 20)) return L.T(known[3]);
            return title != "" ? title : number != "" ? L.T("工坊物品 {0}", number) : KindOf(id) == Kind.Pak && !id.StartsWith("Paks/GCMC-", StringComparison.OrdinalIgnoreCase) ? Plain(id) : Bare(id);
        }
        // Of a mod that belongs to this copy.
        public static string NameOf(string id) { return NameOf(id, Payload.MetaOf(id), ""); }

        // Which part of a mod makes it run: the lowest.
        public static int Rank(string part, bool lua)
        {
            switch (KindOf(part)) { case Kind.Ue4ss: return lua ? 0 : 1; case Kind.BaseMod: return 2; case Kind.Files: return part == "files/BaseMod" ? 3 : 5; case Kind.Plugin: return 4; case Kind.Pak: return 6; default: return 7; }
        }

        // The name of a pak without the ending that Unreal gives to patches.
        static string Plain(string part) { return Regex.Replace(Bare(part), "_P$", "", RegexOptions.IgnoreCase); }

        // Do two parts belong to one mod, going by their names? FiveGemRing and FiveGemRingCpp, AbyssalLathe and AbyssalLatheMod_P, Museum and zzz_Museum_P.
        // Two parts with code of the same kind are always two mods.
        public static bool Kin(string a, int rankA, string b, int rankB)
        {
            if (rankA == rankB && rankA < 5) return false;
            if (IsBaseMod(a) && IsBaseMod(b)) return true; // what loads it, and the rest of it
            if (Known.Of("with").Any(l => Known.Means(l[1], a) && Known.Means(l[2], b) || Known.Means(l[1], b) && Known.Means(l[2], a))) return true;
            Func<string, string> plain = p => Regex.Replace(Regex.Replace(Plain(p), @"^([zZ]+|\d+)_", ""), @"[\s._-]", "").ToLowerInvariant(); // zzz_ in front only makes a pak load last
            string x = plain(a), y = plain(b);
            if (x.Length > y.Length) { var z = x; x = y; y = z; }
            return x.Length > 3 && y.StartsWith(x, StringComparison.Ordinal) && Regex.IsMatch(y.Substring(x.Length), "^(cpp|native|dll|lua|core|helper|hook|ui|paks?|assets?|data|content|mod)?$");
        }

        // The same mod once more, under a name that differs only in its version or in what a download adds to it.
        public static bool SameName(string a, string b) { return KindOf(a) == KindOf(b) && Same(Package.Plain(Plain(a), true), Package.Plain(Plain(b), true)); }

        // The files of the game itself. A patch of its own would have a number before the _P, as in GCMC-Windows_0_P.
        public static bool IsGamePak(string name) { return Regex.IsMatch(name, @"^(GCMC-(?!.*\D_P$)|global$|pakchunk\d+-Windows$)", RegexOptions.IgnoreCase); }

        // ---- files ----

        public static bool Contains(byte[] data, string text) { return Find(data, Encoding.ASCII.GetBytes(text)) || Find(data, Encoding.Unicode.GetBytes(text)); }
        static bool Find(byte[] data, byte[] what)
        {
            for (var at = Array.IndexOf(data, what[0]); at >= 0 && at + what.Length <= data.Length; at = Array.IndexOf(data, what[0], at + 1))
            {
                var n = 1;
                while (n < what.Length && data[at + n] == what[n]) n++;
                if (n == what.Length) return true;
            }
            return false;
        }
        public static bool LoadsPlugins(byte[] dll) { return Contains(dll, ".asi"); }
        public static bool IsNewer(byte[] dll, byte[] than) { Pe a = Pe.Read(dll), b = Pe.Read(than); return a != null && (b == null || a.Linked > b.Linked && a.Linked < DateTime.UtcNow.AddDays(2)); }

        // The loader by ThirteenAG. It can stand in for each of the dlls that this game loads, whatever its own name was. It does not come with the manager.
        public const string AsiLoader = "Ultimate-ASI-Loader";
        public static bool IsUltimate(byte[] dll) { return dll != null && (Contains(dll, "Ultimate ASI Loader") || Contains(dll, AsiLoader)); }
        // Can the loader in this package work in this game?
        public static bool HasLoader(Package p) { return p.Loader != null && (IsLoaded(p.LoaderName) || IsUltimate(p.Loader)); }

        // The dll in the game folder that loads plugins; null without one.
        string PluginLoader() { return Proxies.Where(IsLoaded).FirstOrDefault(p => new[] { p, p + Off }.Any(f => Has(f) && Once("asi", f, LoadsPlugins))); }

        // Where the files of a part go.
        static string Home(string part)
        {
            switch (KindOf(part))
            {
                case Kind.BaseMod: return BaseMods + Bare(part) + "/";
                case Kind.Pak: return Paks + part.Substring(5, part.LastIndexOf('/') - 4);
                case Kind.Plugin: return Plugins;
                case Kind.Loader: case Kind.Files: return "";
                default: return ModsRel + part + "/";
            }
        }

        // The files without which a part does nothing. They get another name while it is off.
        List<string> Switches(string part, Note note)
        {
            var name = Home(part) + Bare(part);
            switch (KindOf(part))
            {
                case Kind.Pak: return new List<string> { name + ".pak" };
                case Kind.Plugin: return new List<string> { name + ".asi" };
                case Kind.Loader: return new List<string> { name };
                default:
                    var all = note == null ? new List<string>() : note.Files;
                    var dlls = all.Where(f => !f.Contains("/") && f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).ToList();
                    return dlls.Count > 0 ? dlls : all;
            }
        }

        // All files of a part that are there, by the names they have while it is on.
        List<string> FilesOf(string part, Note note)
        {
            var kind = KindOf(part);
            if (kind == Kind.Ue4ss || kind == Kind.BaseMod)
                return new[] { Home(part), BaseModsOff + Bare(part) + "/" }.Take(kind == Kind.BaseMod ? 2 : 1).SelectMany(h => FilesUnder(h).Select(f => Home(part) + f)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var names = kind == Kind.Pak ? PakFiles.Select(e => Home(part) + Bare(part) + e).ToList()
                : kind == Kind.Plugin && Directory.Exists(Full(Plugins)) ? Directory.GetFiles(Full(Plugins), Bare(part) + ".*").Select(Path.GetFileName).Where(f => !OfLonger(Bare(part), f)).Select(f => Plugins + f).Select(f => f.EndsWith(Off) ? f.Substring(0, f.Length - Off.Length) : f).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                : Switches(part, note).Union(kind == Kind.Files && note != null ? note.Files : new List<string>()).ToList();
            if (part.StartsWith("Paks/LogicMods/", StringComparison.OrdinalIgnoreCase)) names.Add(Home(part) + "config.lua");
            return names.Where(f => Has(f) || Has(f + Off)).ToList();
        }
        // Does a file of Foo.Bar only look like one of the plugin Foo?
        bool OfLonger(string plugin, string file) { return Named(Plugins, SearchOption.TopDirectoryOnly, ".asi").Any(n => n.StartsWith(plugin + ".", StringComparison.OrdinalIgnoreCase) && file.StartsWith(n + ".", StringComparison.OrdinalIgnoreCase)); }
        // The config.lua in a folder of blueprint mods, when a pak of another mod lies there too: nobody can tell whose it is.
        bool IsCommon(string part, string file) { return IsLogic(part) && Same(file, Home(part) + "config.lua") && Named(Home(part), SearchOption.TopDirectoryOnly, ".pak").Any(n => !Same(n, Bare(part))); }
        public List<string> CommonFiles(Mod m)
        {
            return m.Parts.Where(IsLogic).Where(p => Named(Home(p), SearchOption.TopDirectoryOnly, ".pak").Any(n => !m.Parts.Any(o => Same(Home(o) + Bare(o), Home(p) + n)))).SelectMany(p => FilesOf(p, m.Note).Where(f => IsCommon(p, f))).Select(InGame).Distinct().ToList();
        }
        IEnumerable<string> FilesUnder(string rel)
        {
            var dir = Full(rel).TrimEnd('\\');
            return Directory.Exists(dir) ? Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Select(f => f.Substring(dir.Length + 1).Replace('\\', '/')) : new string[0];
        }

        bool Exists(string part, Note note)
        {
            var kind = KindOf(part);
            return kind == Kind.Ue4ss ? (Directory.Exists(FolderOf(part) + "\\Scripts") || Directory.Exists(FolderOf(part) + "\\dlls")) && !IsAuto(FolderOf(part)) && !IsPage(part)
                : kind == Kind.BaseMod ? Directory.Exists(Full(BaseMods + Bare(part))) || Directory.Exists(Full(BaseModsOff + Bare(part)))
                : !part.Split('/').Any(autoPaks.IsMatch) && Switches(part, note).Any(f => (Has(f) || Has(f + Off)) && (kind != Kind.Files || !IsProxy(f) || !Same(f, PluginLoader()) && Its(f, part, note))); // a loader of plugins has taken the place of the mod
        }
        // Is the dll in the place of one of Windows still that of the mod? The player may have put another program there since.
        bool Its(string dll, string part, Note note)
        {
            string was;
            if (!note.Given.TryGetValue(dll, out was)) return true;
            var now = Has(dll) ? dll : dll + Off;
            return HashAt(now) == was || Same(Once("own", now, Package.OwnName) ?? "", Bare(part));
        }
        bool IsOn(string part, Note note)
        {
            var kind = KindOf(part);
            return kind == Kind.Ue4ss ? Enabled(part) : kind == Kind.BaseMod ? Directory.Exists(Full(BaseMods + Bare(part))) : Switches(part, note).Any(Has);
        }

        // ---- the mods in the game folder ----

        List<string> Folders(string rel) { return Directory.Exists(Full(rel)) ? new DirectoryInfo(Full(rel)).GetDirectories().Select(d => d.Name).ToList() : new List<string>(); }

        // Every part that can be seen, the UE4SS mods in the order in which they start.
        List<string> Seen()
        {
            var all = InOrder();
            all.AddRange(Folders(BaseMods).Union(Folders(BaseModsOff), StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).Select(n => "BaseMods/" + n));
            all.AddRange(Named(Plugins, SearchOption.TopDirectoryOnly, ".asi").Select(n => "plugins/" + n));
            all.AddRange(Named(Paks, SearchOption.AllDirectories, ".pak").Where(n => !IsGamePak(n)).Select(n => "Paks/" + n));
            return all;
        }
        IEnumerable<string> Named(string rel, SearchOption deep, string kind)
        {
            var dir = Full(rel).TrimEnd('\\');
            return !Directory.Exists(dir) ? new string[0] : FilesIn(dir, deep).Select(f => Regex.Match(f.Substring(dir.Length + 1).Replace('\\', '/'), "^(.+)" + Regex.Escape(kind) + "(\\.off)?$", RegexOptions.IgnoreCase))
                .Where(m => m.Success).Select(m => m.Groups[1].Value).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        // The installed mods in the order in which they start; those without a place in that order come last.
        public List<Mod> Mods()
        {
            var seen = Seen();
            var all = new List<Mod>();
            foreach (var n in Note.All())
            {
                var its = n.Parts.Where(p => Exists(p, n)).Select(p => seen.FirstOrDefault(s => Same(s, p)) ?? p).ToList();
                if (its.Count > 0 && Same(its[0], n.Parts[0])) all.Add(new Mod { Parts = its, Note = n });
            }
            // the others: one mod for each, or for those whose names belong together
            Func<string, int> rank = p => Rank(p, KindOf(p) == Kind.Ue4ss && !IsCpp(p));
            foreach (var part in seen.Where(p => !all.Any(m => m.Note != null && m.Parts.Contains(p, StringComparer.OrdinalIgnoreCase))).OrderBy(rank).ToList())
            {
                var with = all.FirstOrDefault(m => m.Note == null && m.Parts.Any(p => Kin(p, rank(p), part, rank(part))));
                if (with == null) all.Add(new Mod { Parts = { part } }); else with.Parts.Add(part);
            }
            var loader = PluginLoader();
            foreach (var m in all)
            {
                if (loader != null && m.Has(Kind.Plugin)) m.Parts.Add("loader/" + loader);
                var own = m.Parts.Where(p => KindOf(p) == Kind.Ue4ss || KindOf(p) == Kind.BaseMod).Select(p => PathOf(p) + "\\mod.json").FirstOrDefault(File.Exists);
                m.Meta = new Meta(m.Note == null ? null : m.Note.Json).Or(new Meta(own == null ? null : File.ReadAllBytes(own)));
                if (KindOf(m.Id) == Kind.Ue4ss && Has(ModsRel + m.Id + "/" + Meta.StudioFile)) m.Meta = m.Meta.Or(Meta.Studio(Bytes(Full(ModsRel + m.Id + "/" + Meta.StudioFile)), n => Names(m.Id, n)));
            }
            return all.OrderBy(m => KindOf(m.Id) == Kind.Ue4ss ? seen.IndexOf(m.Id) : int.MaxValue).ThenBy(m => KindOf(m.Id)).ThenBy(m => m.Name, StringComparer.CurrentCulture).ToList();
        }
        // Does a script of a mod have this name in it?
        bool Names(string id, string name)
        {
            var files = new DirectoryInfo(FolderOf(id)).GetFiles("*.lua", SearchOption.AllDirectories);
            return Once("names " + name + "|" + id, files, () => files.Any(f => Contains(Bytes(f.FullName), name)));
        }
        public Mod Find(string id) { return Mods().FirstOrDefault(m => Same(m.Id, id)); }

        public bool IsOn(Mod m) { return IsOn(m.Id, m.Note); }
        public bool NeedsUe4ss(Mod m) { return m.Has(Kind.Ue4ss) || m.Has(Kind.BaseMod) || m.Parts.Any(IsLogic); }
        public static bool IsLogic(string part) { return part.StartsWith("Paks/LogicMods/", StringComparison.OrdinalIgnoreCase); }
        // Parts that the note about the mod names, but that are gone.
        public List<string> Gone(Mod m) { return m.Note == null ? new List<string>() : m.Note.Parts.Where(p => !m.Parts.Contains(p, StringComparer.OrdinalIgnoreCase)).ToList(); }
        public bool HasBaseMod() { return Folders("ue4ss/Mods").Any(n => n.StartsWith("BaseMod", StringComparison.OrdinalIgnoreCase)) || FilesUnder(Base).Any(f => !f.StartsWith("BaseMods/", StringComparison.OrdinalIgnoreCase) && !f.StartsWith("BaseMods.off/", StringComparison.OrdinalIgnoreCase)); }
        public static bool IsBaseMod(string part) { return part == "files/BaseMod" || KindOf(part) == Kind.Ue4ss && part.StartsWith("BaseMod", StringComparison.OrdinalIgnoreCase); }
        static bool BringsBaseMod(Package p) { return p.Parts.Any(x => IsBaseMod(x.Id)); }
        public bool HasPluginLoader() { return PluginLoader() != null; }

        // The files in a pak, see Pak.cs.
        public List<string> PakNames(string part)
        {
            var files = new[] { ".pak", ".utoc" }.Select(x => new FileInfo(Full(Home(part) + Bare(part) + x))).Where(f => f.Exists).ToList();
            return Once("pak|" + part, files, () => files.SelectMany(f => Pak.Names(f.FullName)).Distinct().ToList());
        }

        // The folder of a part, or its main file. note: the one about its mod, for a part that is nothing but files
        public string PathOf(string part, Note note = null)
        {
            var kind = KindOf(part);
            if (kind == Kind.Ue4ss) return FolderOf(part);
            if (kind == Kind.BaseMod) return new[] { BaseMods, BaseModsOff }.Select(b => Full(b + Bare(part))).FirstOrDefault(Directory.Exists) ?? Full(BaseMods + Bare(part));
            var all = FilesOf(part, note);
            return all.Count == 0 ? Full(Home(part)) : Full(Has(all[0]) ? all[0] : all[0] + Off);
        }
        // Where a part goes, as the player finds it in the game folder.
        public static string Shown(string part)
        {
            var kind = KindOf(part);
            return InGame(Home(part) + (kind == Kind.Pak ? Bare(part) + ".pak" : kind == Kind.Plugin ? Bare(part) + ".asi" : kind == Kind.Loader || kind == Kind.Files ? Bare(part) : ""));
        }
        static string InGame(string rel) { return rel.Replace("../../", "").TrimEnd('/').Replace('/', '\\'); }
        public static List<string> PlacesOf(Mod m)
        {
            Func<string, bool> many = p => KindOf(p) == Kind.Pak && m.Parts.Count(o => KindOf(o) == Kind.Pak && Same(Home(o), Home(p))) > 3; // then their folder is enough
            return m.Parts.SelectMany(p => KindOf(p) != Kind.Files ? new[] { many(p) ? InGame(Home(p)) : Shown(p) } : m.Note == null ? new string[0]
                : FoldersOf(p, m.Note).Concat(m.Note.Files.Where(f => !f.Contains("/"))).Select(InGame)).Distinct().ToList();
        }

        public string VersionOf(Mod m)
        {
            if (m.Meta.Version != "") return m.Meta.Version;
            var v = m.Parts.Where(p => KindOf(p) == Kind.Ue4ss).Select(VersionOf).FirstOrDefault(x => x != "") ?? "";
            return m.Note == null ? v : Later(v, m.Note.Version);
        }

        // What known.txt says about a build that does not work as it should with this version of the game. null for all others. hash: that of a file of the part, or null
        static string Stale(string part, string game, Func<string, string> hash)
        {
            var l = Known.Of("stale").FirstOrDefault(x => Same(x[1], part));
            var build = Known.Of("build").FirstOrDefault(x => Same(x[1], part));
            game = Game.Number(game);
            return l == null || build == null || game == "" || IsOlder(game, l[2]) || !(hash(build[3]) ?? "").StartsWith(build[2], StringComparison.Ordinal) ? null : l[3];
        }
        public string Stale(Mod m, string game) { return m.Parts.Select(p => Stale(p, game, f => Has(Home(p) + f) ? HashAt(Home(p) + f) : null)).FirstOrDefault(t => t != null); }
        public static string Stale(NewMod m, string game) { return m.Parts.Select(p => Stale(p.Id, game, f => { byte[] b; return p.Files.TryGetValue(f, out b) ? Payload.Hash(new MemoryStream(b)) : null; })).FirstOrDefault(t => t != null); }

        // A picture that came with the mod.
        public byte[] IconOf(Mod m)
        {
            if (m.Note != null && m.Note.Icon != null) return m.Note.Icon;
            var f = m.Parts.Where(p => KindOf(p) == Kind.Ue4ss || KindOf(p) == Kind.BaseMod).Select(p => new FileInfo(PathOf(p) + "\\icon.png")).FirstOrDefault(x => x.Exists && x.Length < 4000000);
            return f == null ? null : File.ReadAllBytes(f.FullName);
        }

        static readonly string[] UsualSettings = "config.ini settings.ini config.lua Scripts/config.lua Scripts/settings.lua config.json settings.json config.txt settings.txt options.txt features.ini".Split(' ');
        // The file with the settings of a mod: the one its mod.json names, else one with a usual name. null without one.
        public string SettingsOf(Mod m)
        {
            foreach (var part in m.Parts.Where(p => KindOf(p) != Kind.Loader && KindOf(p) != Kind.Pak))
            {
                var kind = KindOf(part);
                var dir = kind == Kind.Ue4ss || kind == Kind.BaseMod ? PathOf(part) : kind == Kind.Plugin ? Full(Plugins).TrimEnd('\\') : Win64;
                var usual = kind == Kind.Files ? new[] { Bare(part) + ".ini" } : kind == Kind.Plugin ? new[] { ".ini", ".cfg", ".toml", ".json" }.Select(e => Bare(part) + e)
                    : UsualSettings.Concat(new[] { Bare(part) + ".ini" });
                var found = m.Meta.Settings.Concat(usual).Select(f => InFolder(dir, f)).FirstOrDefault(f => f != null && File.Exists(f));
                if (found != null) return found;
            }
            return null;
        }
        // The lines in it that name a key, such as key_sort=F7 or "hotkey": "Ctrl+F8",
        static readonly Regex KeyLine = new Regex(@"^\s*[""']?([A-Za-z_]\w*)[""']?\s*[=:]\s*[""']?([A-Za-z]\w*(?:\s*\+\s*\w+)*)[""']?\s*[,;]?\s*(?:(?:#|;|--|//).*)?$", RegexOptions.Compiled);
        public Dictionary<string, string> KeyLines(Mod m)
        {
            var file = SettingsOf(m);
            if (file == null || new FileInfo(file).Length > 1000000) return new Dictionary<string, string>();
            return Once("keys|" + file, new[] { new FileInfo(file) }, () => Meta.Text(Bytes(file)).Split('\n').Select(l => KeyLine.Match(l.TrimEnd('\r'))).Where(l => l.Success)
                .Select(l => new { Name = l.Groups[1].Value, Key = Known.Chosen(l.Groups[2].Value) }).Where(l => l.Key != null).GroupBy(l => l.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Last().Key, StringComparer.OrdinalIgnoreCase));
        }
        // The keys of a mod that can be changed in a file, see known.txt for the last two ways.
        public List<KeyChoice> ChoicesOf(Mod m)
        {
            var found = new List<KeyChoice>();
            var lua = m.Parts.Where(p => KindOf(p) == Kind.Ue4ss || KindOf(p) == Kind.BaseMod).ToList();
            foreach (var l in Known.Of("keyrow").Where(l => lua.Contains(l[1], StringComparer.OrdinalIgnoreCase)))
            {
                var file = PathOf(l[1]) + "\\" + l[2];
                var names = NamesIn(PathOf(l[1]) + "\\" + l[3].Split(' ')[0].Replace('/', '\\'), l[3].Split(' ')[1]);
                var rows = !File.Exists(file) ? new List<string[]>() : Once("keyrow|" + file, new[] { new FileInfo(file) }, () => Meta.Text(Bytes(file)).Split('\n').Select(x => KeyRowLine.Match(x.TrimEnd('\r'))).Where(x => x.Success).Select(x => new[] { x.Groups[1].Value, x.Groups[2].Value }).ToList());
                for (int i = 0; i < Math.Max(names.Count, Math.Min(rows.Count, 9)); i++)
                {
                    string first = Known.Typed((i + 1).ToString()), name = i < rows.Count ? rows[i][1] : "";
                    if (name == "" && i < names.Count) name = names[i];
                    if (name == "" && names.Count > 0) continue;
                    found.Add(new KeyChoice { Mod = m.Id, File = file, IsRow = true, At = i, Usual = first, Now = (i < rows.Count ? Known.Typed(rows[i][0]) : null) ?? first, What = name, Any = true });
                }
            }
            var lines = KeyLines(m);
            foreach (var part in lua)
            {
                var may = Known.Of("rebind").FirstOrDefault(l => Same(l[1], part));
                foreach (var c in ScriptOf(part).Choices)
                {
                    string now;
                    var ours = may != null && may[3].Split(' ').Contains(c.Key, StringComparer.OrdinalIgnoreCase);
                    if (!lines.TryGetValue(c.Key, out now) && !ours) continue;
                    var last = c.Value.Substring(c.Value.LastIndexOf('+', Math.Max(0, c.Value.Length - 2)) + 1);
                    found.Add(new KeyChoice { Mod = m.Id, File = SettingsOf(m) ?? PathOf(part) + "\\" + may[2], Name = c.Key, Usual = c.Value, Now = now ?? c.Value, Any = ours || last.Length == 1 });
                }
            }
            return found;
        }
        // The key that a mod keeps as a number in a line of a file, such as "4 Keys/bindings.ini": the one of Windows, with 256 for Ctrl, 512 for Alt and 1024 for Shift added.
        // The usual one when it is no key, null without the file.
        public string KeyAt(string at, string usual)
        {
            var rel = ModsRel + at.Substring(at.IndexOf(' ') + 1);
            if (!Has(rel)) return null;
            int n;
            var line = Once("keyat", rel, b => Meta.Text(b).Split('\n')).Skip(int.Parse(at.Substring(0, at.IndexOf(' '))) - 1).FirstOrDefault();
            if (line == null || !int.TryParse(line.Trim(), out n)) return usual;
            var held = n >= 16 && n <= 18;
            var key = held ? new[] { "Shift", "Ctrl", "Alt" }[n - 16] : Known.Key((n & 255).ToString());
            return key == null ? usual : held ? key : ((n & 256) > 0 ? "Ctrl+" : "") + ((n & 1024) > 0 ? "Shift+" : "") + ((n & 512) > 0 ? "Alt+" : "") + key;
        }
        static readonly Regex KeyRowLine = new Regex(@"^[ \t]*([0-9A-Za-z]+)[ \t]*=[ \t]*(.*?)[ \t]*$", RegexOptions.Compiled);
        // The names in a list of a script that has its texts by language: zh = { marks = { "...", "..." } }, or ["zh-Hant"] = { ... }
        List<string> NamesIn(string script, string list)
        {
            if (!File.Exists(script)) return new List<string>();
            return Once("names|" + L.Code + "|" + script, new[] { new FileInfo(script) }, () =>
            {
                var text = Meta.Text(Bytes(script));
                var found = L.Order.Select(c => Regex.Match(text, @"^\s*(?:" + c + @"|\[""" + c + @"""\])\s*=\s*\{.*?\b" + list + @"\s*=\s*\{([^{}]*)\}", RegexOptions.Multiline | RegexOptions.Singleline)).FirstOrDefault(m => m.Success) ?? Match.Empty;
                return Regex.Matches(found.Groups[1].Value, "\"([^\"\\\\]*)\"").Cast<Match>().Select(x => x.Groups[1].Value).ToList();
            });
        }

        // Puts another key into a line of a settings file. Everything else in it stays, byte for byte. name: as UE4SS calls the key
        public void SetKey(KeyChoice c, string name)
        {
            var b = File.Exists(c.File) ? Bytes(c.File) : new byte[0];
            var wide = b.Length > 1 && (b[0] == 0xFF && b[1] == 0xFE || b[0] == 0xFE && b[1] == 0xFF);
            var code = !wide ? Encoding.GetEncoding(28591) : b[0] == 0xFF ? Encoding.Unicode : Encoding.BigEndianUnicode; // the first has one character for every byte, whatever it means
            var text = code.GetString(b);
            int at = -1, size = 0, rows = 0;
            for (int i = text.StartsWith("\uFEFF", StringComparison.Ordinal) ? 1 : text.StartsWith("\u00EF\u00BB\u00BF", StringComparison.Ordinal) ? 3 : 0; i < text.Length; )
            {
                var end = text.IndexOf('\n', i);
                if (end < 0) end = text.Length;
                var l = (c.IsRow ? KeyRowLine : KeyLine).Match(text.Substring(i, end - i).TrimEnd('\r'));
                if (l.Success && (c.IsRow ? rows++ == c.At : Same(l.Groups[1].Value, c.Name) && Known.Chosen(l.Groups[2].Value) != null))
                {
                    var g = l.Groups[c.IsRow ? 1 : 2];
                    at = i + g.Index; size = g.Length; // the last one counts, as for the script that reads them
                }
                i = end + 1;
            }
            if (c.IsRow) name = Known.Key(name);
            if (at >= 0)
            {
                var old = text.Substring(at, size);
                var held = old.LastIndexOf('+') + 1; // Ctrl+ stays
                while (held < old.Length && old[held] == ' ') held++;
                var key = old.Substring(held);
                if (key.Any(char.IsLetter) && key == key.ToLowerInvariant()) name = name.ToLowerInvariant();
                text = text.Substring(0, at) + old.Substring(0, held) + name + text.Substring(at + size);
            }
            else
            {
                var nl = text == "" || text.Contains("\r\n") ? "\r\n" : "\n";
                if (text != "" && !text.EndsWith("\n", StringComparison.Ordinal)) text += nl;
                if (!c.IsRow) text += c.Name + "=" + name + nl;
                else for (int i = rows; i <= c.At; i++) text += (i == c.At ? name : (i + 1).ToString()) + "=" + nl;
            }
            Write(c.File.Substring(Win64.Length).TrimStart('\\').Replace('\\', '/'), code.GetBytes(text));
        }
        // A file in a folder; null when the name leads out of it or is none.
        static string InFolder(string dir, string name)
        {
            if (name.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || name.Contains(":")) return null;
            var f = Path.GetFullPath(Path.Combine(dir, name.Replace('/', '\\').TrimStart('\\')));
            return f.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase) ? f : null;
        }

        // ---- changing them ----

        // Is a part also needed by another mod? onlyOn: counts only mods that are on.
        bool Shared(string part, Mod than, List<Mod> all, bool onlyOn) { return all.Any(m => !Same(m.Id, than.Id) && m.Parts.Contains(part, StringComparer.OrdinalIgnoreCase) && (!onlyOn || IsOn(m))); }

        // Does it stay in the game while its mod is off?
        static bool Stays(string part) { return Known.Of("keep").Any(l => Known.Means(l[1], part)); }

        public void Switch(Mod m, bool on)
        {
            if (on && NeedsUe4ss(m)) Hook(true);
            var all = Mods();
            foreach (var part in m.Parts)
                if (KindOf(part) == Kind.Files && part != m.Id) continue; // files beside a mod do nothing without it
                else if (!on && part != m.Id && Stays(part)) continue;
                else if (on || !Shared(part, m, all, true)) Switch(part, m.Note, on);
            if (on && m.Parts.Any(IsLogic)) LetPaksRun();
            Guard();
            App.Log(on ? "启用 {0}" : "停用 {0}", m.Name);
        }
        void Switch(string part, Note note, bool on)
        {
            var kind = KindOf(part);
            if (kind == Kind.Ue4ss) { SetEnabled(part, on); return; }
            if (kind == Kind.BaseMod)
            {
                string from = (on ? BaseModsOff : BaseMods) + Bare(part), to = (on ? BaseMods : BaseModsOff) + Bare(part);
                if (!Directory.Exists(Full(from))) return;
                if (on && Directory.Exists(Full(to))) MoveAllToBackup(from); // it is on, and there is another copy that is off
                else { MoveAllToBackup(to); Move(from, to); }
                RemoveEmpty(Full(BaseModsOff));
                return;
            }
            foreach (var f in Switches(part, note))
            {
                string from = on ? f + Off : f, to = on ? f : f + Off;
                if (!Has(from) || on && Has(to)) continue;
                MoveToBackup(to);
                Move(from, to);
            }
        }

        // BaseMod has a list of its mods in the main menu of the game, with switches of its own. It keeps them here, each under the id in the mod.json.
        const string MenuFile = Base + "mod_states.json";
        Dictionary<string, object> StatesInGame()
        {
            object mods = null;
            try { var all = Has(MenuFile) ? Json.Read(Meta.Text(Bytes(Full(MenuFile)))) as Dictionary<string, object> : null; if (all != null) all.TryGetValue("mods", out mods); }
            catch (FormatException) { } // BaseMod does not take such a file either
            return mods as Dictionary<string, object> ?? new Dictionary<string, object>();
        }
        static string StateIn(object v) { var d = v as Dictionary<string, object>; if (d != null) d.TryGetValue("enabled", out v); return v as string; } // "true", "false" or anything else
        Meta MetaInGame(string part)
        {
            var f = BaseMods + Bare(part) + "/mod.json";
            return KindOf(part) == Kind.BaseMod && Has(f) ? Once("meta", f, b => new Meta(b)) : new Meta();
        }
        public string IdInGame(string part) { return MetaInGame(part).Id; }
        public bool OffInGame(string part)
        {
            var meta = MetaInGame(part);
            object v = null;
            var said = meta.Id != "" && StatesInGame().TryGetValue(meta.Id, out v) ? StateIn(v) : null;
            return said == "false" || said != "true" && meta.Off;
        }
        // The player wants it to run, so it is switched on there as well.
        public void LetRun(Mod m)
        {
            foreach (var part in m.Parts.Where(OffInGame))
            {
                var all = StatesInGame();
                all[IdInGame(part)] = "true";
                Write(MenuFile, new UTF8Encoding(false).GetBytes("{\"schemaVersion\":1,\"mods\":{" + string.Join(",", all.Where(p => StateIn(p.Value) == "true" || StateIn(p.Value) == "false").Select(p => Json.Quote(p.Key) + ":{\"enabled\":" + StateIn(p.Value) + "}")) + "}}"));
            }
        }

        // UE4SS starts blueprint mods in LogicMods with two mods of its own.
        void LetPaksRun()
        {
            var list = ReadList();
            foreach (var m in new[] { "BPML_GenericFunctions", "BPModLoaderMod" }) if (Has(ModsRel + m + "/Scripts/main.lua")) list.Set(m, true, true);
            SaveList(list);
        }

        // The files go to the backup folder; nothing is deleted for good.
        public void Remove(Mod m)
        {
            DropLinks(m.Parts.Contains(Auto, StringComparer.OrdinalIgnoreCase));
            var all = Mods();
            foreach (var part in m.Parts.Where(p => !Shared(p, m, all, false)).ToList())
            {
                if (KindOf(part) == Kind.Ue4ss) App.Want(part, false); // another copy of the manager may have it built in and would install it again
                Remove(part, m.Note);
            }
            if (m.Note != null) m.Note.Delete();
            TellAuto(m);
            if (RunsItems()) Bar(StartedByItems().Intersect(m.Parts.Concat(m.Note == null ? new List<string>() : m.Note.Started), StringComparer.OrdinalIgnoreCase));
            if (Works(Studio) && !HasPage && m.Note != null && m.Note.Item != "" && Workshop.Items(Root).Any(i => i.Id == m.Note.Item)) Bar(m.Parts.Where(p => KindOf(p) == Kind.Ue4ss));
            Serve();
            foreach (var l in Pointers(m.Id)) if (File.Exists(l.Key) && Payload.Equal(File.ReadAllBytes(l.Key), Encoding.Default.GetBytes(l.Value))) File.Delete(l.Key);
            App.Log("移除 {0}", m.Name);
        }
        void Remove(string part, Note note)
        {
            if (KindOf(part) == Kind.Ue4ss) { Remove(part); return; }
            if (KindOf(part) == Kind.BaseMod)
            {
                foreach (var b in new[] { BaseMods, BaseModsOff }) { MoveAllToBackup(b + Bare(part)); RemoveEmpty(Full(b)); RemoveEmpty(Full(Base)); }
                return;
            }
            foreach (var f in FilesOf(part, note).Where(f => !IsCommon(part, f))) { MoveToBackup(f); MoveToBackup(f + Off); }
            foreach (var dir in FoldersOf(part, note)) RemoveEmpty(Full(dir));
        }
        // Folders that may be empty once the files of a part are gone.
        static IEnumerable<string> FoldersOf(string part, Note note)
        {
            if (KindOf(part) == Kind.Loader) return new string[0];
            if (KindOf(part) == Kind.Files) return note.Files.Where(f => f.Contains("/")).Select(f => f.StartsWith(Base, StringComparison.OrdinalIgnoreCase) ? Base : f.StartsWith("../../Content/") ? "../../Content/" + f.Split('/')[3] : f.Split('/')[0]).Distinct().ToList();
            var home = Home(part);
            return home == Paks ? new string[0] : new[] { KindOf(part) == Kind.Pak ? Paks + part.Split('/')[1] : home };
        }

        // Is it a mod for BaseMod that lies among those of UE4SS? It cannot run there. Versions of this manager before 2.5.0 put the mods in the installer of BaseMod there.
        public bool Astray(string part)
        {
            if (KindOf(part) != Kind.Ue4ss || IsBaseMod(part)) return false;
            var home = ModsRel + part + "/";
            var files = new[] { "mod.json", "Scripts/main.lua" }.Where(f => Has(home + f)).Select(f => new FileInfo(Full(home + f))).ToList();
            return files.Count == 2 && Once("astray|" + part, files, () => Package.ForBase(f => Has(home + f) ? Bytes(Full(home + f)) : null, true));
        }
        // Moves such mods to where BaseMod looks for them, with everything in their folders. Returns their names. only: just this one
        public List<string> PutRight(Mod only = null)
        {
            var done = new List<string>();
            foreach (var m in only == null ? Mods() : new List<Mod> { only })
            {
                var parts = m.Parts.Where(Astray).ToList();
                foreach (var part in parts)
                {
                    var id = "BaseMods/" + part;
                    var there = Directory.Exists(Full(BaseMods + part)) || Directory.Exists(Full(BaseModsOff + part)); // BaseMod has a copy of it already, and that one stays
                    if (there && m.Parts.Count == 1) { Remove(m); continue; }
                    var came = Came.With(part);
                    if (!there)
                    {
                        var on = Enabled(part);
                        SetEnabled(part, false);
                        Move(ModsRel + part, (on ? BaseMods : BaseModsOff) + part);
                    }
                    Remove(part);
                    Came.Forget(part);
                    if (!there && came.Count > 0) Came.Save(id, came);
                    if (m.Note != null) m.Note.Rename(part, id, Home(part), Home(id));
                }
                if (parts.Count == 0) continue;
                App.Log("移到 BaseMod {0}", m.Name);
                done.Add(m.Name);
            }
            return done;
        }

        // The installed mod that one from a package takes the place of: the same main part, the same id, or a pak or plugin that differs only in the version in its name.
        public Mod Replaces(NewMod m) { return Replaces(m, Mods()); }
        static Mod Replaces(NewMod m, List<Mod> all)
        {
            return all.FirstOrDefault(x => Same(x.Id, m.Id)) ?? all.FirstOrDefault(x => m.Meta.Id != "" && Same(x.Meta.Id, m.Meta.Id))
                ?? all.FirstOrDefault(x => (KindOf(m.Id) == Kind.Pak || KindOf(m.Id) == Kind.Plugin) && SameName(m.Id, x.Id)) ?? all.FirstOrDefault(x => Clash(m, x) != null);
        }
        // Two mods that are a dll of the same name: there is room for one of them only. Returns the name, or null.
        static string Clash(NewMod m, Mod than) { return than.Note == null || KindOf(than.Id) != Kind.Files ? null : DllsOf(m).Intersect(than.Note.Files, StringComparer.OrdinalIgnoreCase).FirstOrDefault(); }
        public static string Clash(NewMod m, NewMod than) { return KindOf(than.Id) != Kind.Files ? null : DllsOf(m).Intersect(DllsOf(than), StringComparer.OrdinalIgnoreCase).FirstOrDefault(); }
        static IEnumerable<string> DllsOf(NewMod m) { return KindOf(m.Id) != Kind.Files ? new string[0] : m.Parts[0].Files.Keys.Where(IsProxy); }

        // Are the files of a new mod there already?
        bool IsThere(NewMod m)
        {
            Func<string, byte[], bool> there = (rel, data) => Holds(rel, data) || Holds(rel + Off, data);
            return m.Parts.All(x => x.Files.All(f => there(Home(x.Id) + f.Key, f.Value) || KindOf(x.Id) == Kind.BaseMod && Holds(BaseModsOff + Bare(x.Id) + "/" + f.Key, f.Value)));
        }

        // Is it a released version of a mod of this copy that the next start would replace? Every file is either ours or known to be old, and one of them is old.
        static bool IsKnownOld(NewMod m)
        {
            var old = m.Parts[0].Files.Where(f => f.Key.StartsWith("Scripts/", StringComparison.OrdinalIgnoreCase)).Select(f => new { Rel = ModsRel + m.Id + "/" + f.Key, Hash = Payload.Hash(new MemoryStream(f.Value)) })
                .Where(f => !Payload.Files.ContainsKey(f.Rel) || !Payload.IsOurs(f.Rel, f.Hash)).ToList();
            return old.Count > 0 && old.All(f => Payload.IsKnownOld(f.Rel, f.Hash));
        }

        // Which mods of a package to take when nobody decides otherwise, and why. careful: one click takes them all, so none that changes a save for good.
        public List<Pick> Picks(Package p, bool careful = false)
        {
            var all = Mods();
            var picks = new List<Pick>();
            foreach (var m in p.Mods)
            {
                var pick = new Pick { Mod = m, New = Replaces(m, all) == null };
                var old = Replaces(m, all);
                string brings = m.Given, have = old == null ? "" : VersionOf(old);
                if (Payload.Has(m.Id) && (IsOlder(brings, BundledVersion(m.Id)) || IsKnownOld(m))) { pick.Old = true; pick.Leave(L.T("管理器自带更新的版本")); }
                else if (old != null && !Same(old.Id, m.Id) && Clash(m, old) != null) pick.Note = L.T("会换掉 {0}：它们都要用 {1}，只能装一个", old.Name, Clash(m, old));
                else if (old != null)
                    pick.Note = (pick.There = IsThere(m)) ? L.T("和已装的相同") : have == "" || brings == "" || have == brings ? L.T("替换已装的版本") : L.T(IsOlder(brings, have) ? "从 v{0} 退回更旧的 v{1}" : "从 v{0} 换成 v{1}", have, brings);
                if (pick.Take && Needless(m, old) != null) pick.Leave(Needless(m, old));
                if (careful && pick.Take && pick.New && Known.Of("lasting").Any(l => Same(l[1], m.Id))) { pick.Lasting = true; pick.Leave(L.T("会永久改动存档")); }
                picks.Add(pick);
            }
            var hasBase = HasBaseMod() || BringsBaseMod(p);
            foreach (var a in picks)
                foreach (var b in picks.SkipWhile(x => x != a).Skip(1))
                {
                    if (!a.Take || !b.Take) continue;
                    if (Same(a.Mod.Id, b.Mod.Id))
                    {
                        if (IsOlder(a.Mod.Given, b.Mod.Given)) a.Leave(L.T("比 v{0} 旧，只能选一个", b.Mod.Given));
                        else b.Leave(IsOlder(b.Mod.Given, a.Mod.Given) ? L.T("比 v{0} 旧，只能选一个", a.Mod.Given) : L.T("同一个模组的另一种版本，只能选一个"));
                    }
                    else if (Clash(a.Mod, b.Mod) != null) b.Leave(L.T("和 {0} 都要用 {1}，只能装一个", a.Mod.Name, Clash(a.Mod, b.Mod)));
                    else if (Check.SameMod(a.Mod.Parts.Select(x => x.Id), a.Mod.Meta, b.Mod.Parts.Select(x => x.Id), b.Mod.Meta))
                    {
                        var less = !hasBase && KindOf(a.Mod.Id) == Kind.BaseMod ? a : b; // the one that lacks something
                        less.Leave(L.T("和 {0} 是同一个模组", (less == a ? b : a).Mod.Name));
                    }
                    else if (Check.Apart(a.Mod.Parts.Select(x => x.Id), a.Mod.Meta, b.Mod.Parts.Select(x => x.Id), b.Mod.Meta)) b.Leave(L.T("和 {0} 不能一起用", a.Mod.Name));
                }
            return picks;
        }

        // What the mods of a package need and will not find: libraries, other mods, and the dll that loads plugins.
        public List<string> Lacking(Package p, NewMod only = null)
        {
            var all = Mods();
            var lacking = Missing(p, only);
            foreach (var m in p.Mods.Where(m => only == null || m == only))
                lacking.AddRange(Check.Needs(m.Meta, KindOf(m.Id) == Kind.BaseMod).Where(n => !Covers(n) && !(n == "BaseMod" && (HasBaseMod() || BringsBaseMod(p)))
                    && !all.Any(o => Check.Called(n, o.Meta, o.Parts)) && !p.Mods.Any(o => Check.Called(n, o.Meta, o.Parts.Select(x => x.Id)))));
            if (p.Mods.Any(m => (only == null || m == only) && m.Parts.Any(x => KindOf(x.Id) == Kind.Plugin)) && !HasPluginLoader() && !HasLoader(p)) lacking.Add(AsiLoader);
            // one of the mods takes the place of the loader, and that one works under no other name
            var loader = HasPluginLoader() ? PluginLoader() : null;
            if (loader != null && p.Mods.Where(m => only == null || m == only).SelectMany(DllsOf).Contains(loader, StringComparer.OrdinalIgnoreCase) && !IsUltimate(p.Loader) && !IsUltimate(Bytes(Full(loader))) && all.Any(m => m.Has(Kind.Plugin) && IsOn(m))) lacking.Add(AsiLoader);
            return lacking.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        // Puts the mods of a package in place, switches them on and sees to UE4SS. itsUe4ss: also takes the UE4SS that came with it.
        // skipped: gets the files that would have replaced files of the game or of another program.
        // before: a mod that was here before also gets the settings back that it had then.
        public List<string> Import(Package p, bool itsUe4ss, List<string> skipped = null, bool before = false)
        {
            swaps.Clear();
            var again = false;
            foreach (var f in p.Ue4ss.Where(f => itsUe4ss && !Holds(f.Key, f.Value))) Write(f.Key, f.Value);
            foreach (var f in p.Shared.Where(f => !Holds(ModsRel + "shared/" + f.Key, f.Value))) Write(ModsRel + "shared/" + f.Key, f.Value);
            var names = new List<string>();
            var loader = PluginLoader();
            var room = loader == null ? null : Bytes(Full(Has(loader) ? loader : loader + Off));
            if (loader != null && p.Mods.SelectMany(DllsOf).Contains(loader, StringComparer.OrdinalIgnoreCase)) { MoveToBackup(loader); MoveToBackup(loader + Off); } // makes room; another one gets another name
            else loader = null;
            foreach (var m in p.Mods)
            {
                foreach (var x in m.Parts.Where(x => KindOf(x.Id) == Kind.Ue4ss)) MakeRoom(x.Id);
                var all = Mods();
                var old = Replaces(m, all);
                if (old != null && old.Parts.Any(Astray) && m.Parts.Any(x => KindOf(x.Id) == Kind.BaseMod)) { PutRight(old); all = Mods(); old = Replaces(m, all); } // so that its settings stay
                var note = new Note { Title = m.Title, Version = m.Version, Json = m.Json, Icon = m.Icon };
                if (m.Item != null) { note.Item = m.Item.Id; note.ItemTime = m.Item.Time; note.Started.AddRange(m.Started); }
                var lost = new List<string>();
                var mine = before && old == null ? Before(m) : new Dictionary<string, byte[]>();
                // one that is off goes to the backup as a whole, as its files get other names now
                if (old != null) foreach (var part in old.Parts.Where(o => KindOf(o) != Kind.Ue4ss && !IsOn(o, old.Note)))
                    foreach (var f in FilesOf(part, old.Note)) Keep(Now(f));
                foreach (var part in m.Parts)
                {
                    var id = PutPart(part, m.Meta, old == null ? null : old.Note, note, skipped ?? new List<string>(), lost);
                    note.Parts.Add(id);
                }
                again |= PutBack(mine);
                if (lost.Count > 0) swaps.Add(lost.Count > 3 ? L.T("{0} 有 {1} 个文件换成了新版，你原来的在备份里", m.Name, lost.Count) : L.T("{0} 的 {1} 换成了新版，你原来的在备份里", m.Name, L.List(lost)));
                if (old != null)
                {
                    foreach (var gone in old.Parts.Where(o => KindOf(o) != Kind.Loader && KindOf(o) != Kind.Files && !note.Parts.Contains(o, StringComparer.OrdinalIgnoreCase) && !Shared(o, old, all, false))) Remove(gone, old.Note);
                    foreach (var f in old.Note == null ? new List<string>() : old.Note.Files.Where(f => !note.Files.Contains(f, StringComparer.OrdinalIgnoreCase)).ToList())
                        if (note.Files.Count > 0 && LikeSettings.IsMatch(f) && !IsCode(f)) note.Files.Add(f); // the settings of the player stay, even if the new version comes without the file
                        else { MoveToBackup(f); MoveToBackup(f + Off); }
                    foreach (var dir in old.Parts.Where(o => KindOf(o) == Kind.Files).SelectMany(o => FoldersOf(o, old.Note))) RemoveEmpty(Full(dir));
                    if (old.Note != null) old.Note.Delete();
                }
                foreach (var o in all.Where(o => o != old && o.Note != null && o.Parts.All(x => KindOf(x) == Kind.Loader || note.Parts.Contains(x, StringComparer.OrdinalIgnoreCase)))) o.Note.Delete(); // it is a part of this mod now
                if (m.Wrapper != "" && !note.Parts.Contains(m.Wrapper, StringComparer.OrdinalIgnoreCase) && Directory.Exists(FolderOf(m.Wrapper)) && m.Parts.Any(x => Directory.GetFileSystemEntries(FolderOf(m.Wrapper), Bare(x.Id) + "*", SearchOption.AllDirectories).Length > 0)) Remove(m.Wrapper); // it would put its own copies in place again at every start. Without a copy in it, it is another mod with this name
                if (m.Item != null || m.Parts.Count > 1 || !Payload.Has(m.Id) && (m.Title != "" || m.Version != "" || m.Json != null || m.Icon != null || note.Files.Count > 0 || note.Given.Count > 0)) note.Save();
                names.Add(m.Name);
            }
            if (p.Loader != null && p.Mods.Count == 0 || p.Parts.Any(x => KindOf(x.Id) == Kind.Plugin) || loader != null && Named(Plugins, SearchOption.TopDirectoryOnly, ".asi").Any()) PutLoader(p, room, skipped ?? new List<string>());

            var installed = Mods().Where(m => p.Mods.Any(n => Same(n.Id, m.Id))).ToList();
            var done = installed.Any(NeedsUe4ss) || p.Mods.Count == 0 && itsUe4ss ? Prepare(null) : new List<string>(); // before switching them on, as it may bring mods.txt
            AtOnce(() => { foreach (var m in installed) { Switch(m, true); LetRun(m); } });
            var list = ReadList();
            foreach (var part in installed.SelectMany(m => m.Parts).Where(x => KindOf(x) == Kind.Ue4ss)) list.Lift(Stem(part)); // where players have put a new line at the end
            SaveList(list);
            Guard();
            Point();
            var twice = Mods().Where(o => IsOn(o) && !installed.Any(m => Same(m.Id, o.Id)) && installed.Any(m => Check.SameMod(m.Parts, m.Meta, o.Parts, o.Meta))).ToList();
            foreach (var o in twice) { Switch(o, false); done.Add(L.T("已停用{0}，它是同一个模组的另一种版本", o.Name)); }
            done.AddRange(swaps);
            if (again) done.Add(L.T(Again));
            if (itsUe4ss) done.Insert(0, L.T("已换成包里的 UE4SS"));
            if (installed.Count == 1 && OnPage(installed[0])) done.Insert(0, L.T("它的设置在游戏里改：按 Esc，点“设置”，再点“Mod设置”"));
            if (names.Count > 0) done.Insert(0, names.Count > 5 ? L.T("已导入并启用 {0} 个模组", names.Count) : L.T("已导入并启用{0}", L.List(names)));
            foreach (var d in done) App.Log(d);
            return done;
        }
        bool Holds(string rel, byte[] data) { return Has(rel) && new FileInfo(Full(rel)).Length == data.Length && Payload.Equal(Bytes(Full(rel)), data); }

        readonly List<string> swaps = new List<string>(); // what the last import tells about files that the player had changed, and that are in the backup now
        // Code that UE4SS runs as soon as it is there.
        static readonly string[] Starts = { "Scripts/main.lua", "dlls/main.dll" };
        // Files with settings, judged by their names.
        static readonly Regex LikeSettings = new Regex(@"(config|cfg|setting|option|hotkey|key_?bind|binding|preference)[^/]*$|\.(ini|cfg|conf|toml)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Those of a mod with a folder of its own that are settings by all appearances, even if nothing tells how they came: any .ini and the like in this folder or in Scripts, and config.json, keybinds.txt and so on. No .lua, which is code too.
        static readonly Regex Usual = new Regex(@"^(Scripts/)?(?![^/]*default)([^/]+\.(ini|cfg|conf|toml)|(config|settings?|options|features|hotkeys?|key_?binds?|(key_?)?bindings|preferences)\.(json|txt))$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // The files of a part that are known to be settings.
        static List<string> OwnOf(string id, Meta meta) { return (KindOf(id) == Kind.Ue4ss ? OwnFiles(id) : new List<string>()).Concat(meta.Settings.Select(f => Home(id) + f.Replace('\\', '/'))).ToList(); }
        // Is the record about the files that are there? Once the mod was updated without this manager, it tells nothing about them.
        static bool IsAbout(Dictionary<string, string> came, bool folder, Func<string, string> now)
        {
            var first = came.Keys.Where(f => folder ? Starts.Contains(f, StringComparer.OrdinalIgnoreCase) || Same(f, "mod.json") : IsCode(f)).ToList();
            return first.Count > 0 && first.All(f => now(f) == came[f]);
        }

        public const string Again = "已放回你上次用的设置";
        // The mods of a package that are not here, but were, and had other settings than those they come with.
        public List<string> HadSettings(Package p) { var all = Mods(); return p.Mods.Where(m => Replaces(m, all) == null && Before(m).Count > 0).Select(m => m.Id).ToList(); }
        Dictionary<string, byte[]> Before(NewMod m)
        {
            var mine = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in m.Parts) Before(part, m.Meta, mine);
            return mine;
        }
        // Adds the settings that a part had when it was uninstalled, by their places in the game folder.
        void Before(Part part, Meta meta, Dictionary<string, byte[]> mine)
        {
            if (KindOf(part.Id) == Kind.Pak || KindOf(part.Id) == Kind.Loader) return;
            try { FindBefore(part, meta, mine); }
            catch (IOException e) { App.Log("读不出备份里的设置：{0}", e.Message); } // the mod works without them
            catch (UnauthorizedAccessException e) { App.Log("读不出备份里的设置：{0}", e.Message); }
        }
        // The newest backup with code of the part has them, as all of it goes there when it is uninstalled.
        // If there are none in it, the player had not changed anything the last time, and older ones do not count.
        void FindBefore(Part part, Meta meta, Dictionary<string, byte[]> mine)
        {
            var kind = KindOf(part.Id);
            string home = Home(part.Id), name = Bare(part.Id);
            bool folder = kind == Kind.Ue4ss || kind == Kind.BaseMod;
            var homes = kind == Kind.BaseMod ? new[] { home, BaseModsOff + name + "/" } : new[] { home };
            var code = folder ? Starts : kind == Kind.Plugin ? new[] { name + ".asi" } : part.Files.Keys.Where(IsCode).ToArray();
            foreach (var dir in App.Backups())
            {
                if (!homes.Any(h => Directory.Exists(InBackup(dir, Full(h))))) continue;
                Func<string, string> at = f => homes.SelectMany(h => new[] { h + f, h + f + Off }).Select(x => InBackup(dir, Full(x))).FirstOrDefault(File.Exists);
                if (!code.Any(f => at(f) != null && (kind != Kind.Files || Package.OwnName(File.ReadAllBytes(at(f))) == Package.OwnName(part.Files[f])))) continue; // several mods are a version.dll
                Func<string, string> now = f => { var file = at(f); return file == null ? null : Payload.Hash(new MemoryStream(File.ReadAllBytes(file))); };
                var came = Came.With(part.Id);
                var sure = IsAbout(came, folder, now);
                var own = OwnOf(part.Id, meta);
                var names = kind == Kind.Files ? part.Files.Keys.ToList() : homes.Select(h => InBackup(dir, Full(h))).Where(Directory.Exists)
                    .SelectMany(d => Directory.GetFiles(d, folder ? "*" : name + ".*", folder ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly).Select(f => f.Substring(d.Length).Replace('\\', '/')))
                    .Select(f => f.EndsWith(Off) ? f.Substring(0, f.Length - Off.Length) : f).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                foreach (var f in names)
                {
                    var rel = home + f;
                    var usually = folder ? Usual.IsMatch(f) : kind == Kind.Plugin || f.EndsWith(".ini", StringComparison.OrdinalIgnoreCase);
                    if (at(f) == null || !own.Contains(rel, StringComparer.OrdinalIgnoreCase) && !(LikeSettings.IsMatch(f) && !IsCode(f) && (sure || usually))) continue;
                    string was;
                    byte[] its, data = File.ReadAllBytes(at(f));
                    if (Has(rel) || came.TryGetValue(f, out was) && was == now(f) || part.Files.TryGetValue(f, out its) && Payload.Equal(data, its)) continue; // as it came with it, then or now
                    mine[rel] = data;
                }
                return;
            }
        }
        bool PutBack(Dictionary<string, byte[]> mine)
        {
            foreach (var f in mine) { Write(f.Key, f.Value); App.Log("从备份放回 {0}", f.Key); }
            return mine.Count > 0;
        }

        // Writes the files of a part. Returns its name as it is written on the disk.
        // What the player or the mod itself has changed or added stays. Only code, and files other than settings that its author has changed as well, make way for the new version; lost gets their names.
        string PutPart(Part part, Meta meta, Note old, Note note, List<string> skipped, List<string> lost)
        {
            var kind = KindOf(part.Id);
            var id = part.Id;
            if (kind == Kind.Ue4ss) id = Folders(ModsRel).FirstOrDefault(n => Same(n, id)) ?? id;
            if (kind == Kind.BaseMod) { id = "BaseMods/" + (Folders(BaseMods).Concat(Folders(BaseModsOff)).FirstOrDefault(n => Same(n, Bare(id))) ?? Bare(id)); Switch(id, null, true); }
            var home = Home(id);
            var own = OwnOf(id, meta);
            bool folder = kind == Kind.Ue4ss || kind == Kind.BaseMod, known = folder || kind == Kind.Files;
            var from = kind == Kind.Files && old != null ? old.Parts.FirstOrDefault(o => KindOf(o) == kind) ?? id : id; // the name of its package can be all that these have, with the version in it
            Dictionary<string, string> came = Came.With(from), its = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (from != id) Came.Forget(from);
            Func<string, string> now = f => { var at = NowAt(home + f); return at == null ? null : HashAt(at); };
            var sure = IsAbout(came, folder, now);
            string was;
            if (folder) // code of the version before that the new one does not have any more, and code that would run beside it or in the place of a part of it
                foreach (var f in FilesUnder(home).Where(f => f.StartsWith("dlls/", StringComparison.OrdinalIgnoreCase) && f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || f.StartsWith("Scripts/", StringComparison.OrdinalIgnoreCase) && f.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)).ToList())
                    if (!part.Files.ContainsKey(f) && (Starts.Contains(f, StringComparer.OrdinalIgnoreCase) || part.Files.ContainsKey(f.Substring(0, f.Length - 4) + "/init.lua") || came.TryGetValue(f, out was) && now(f) == was)) MoveToBackup(home + f);
            foreach (var f in part.Files)
            {
                var rel = home + f.Key;
                if (kind == Kind.Files && !Has(rel) && LikeSettings.IsMatch(rel) && !IsCode(rel) && Has(rel + Off)) Move(rel + Off, rel); // the settings of the player
                if (kind == Kind.Pak || kind == Kind.Plugin || kind == Kind.Files) MoveToBackup(rel + Off); // from the version that was off
                if (kind == Kind.Files)
                {
                    if (Has(rel) && !Holds(rel, f.Value) && !(old != null && old.Files.Contains(rel, StringComparer.OrdinalIgnoreCase)) && !(IsProxy(rel) && Same(Package.OwnName(Bytes(Full(rel))) ?? "", Bare(id)))) { skipped.Add(Path.GetFileName(rel)); continue; } // a file of the game or of another program, and not an earlier version that the player has put there
                    note.Files.Add(rel);
                    if (IsProxy(rel)) note.Given[rel] = Payload.Hash(new MemoryStream(f.Value));
                }
                var settings = own.Contains(rel, StringComparer.OrdinalIgnoreCase) || kind == Kind.Plugin && !rel.EndsWith(".asi", StringComparison.OrdinalIgnoreCase) || kind == Kind.Files && Same(rel, Bare(id) + ".ini");
                if (known && !Same(f.Key, "enabled.txt"))
                {
                    string hash = its[f.Key] = Payload.Hash(new MemoryStream(f.Value)), here = now(f.Key);
                    if (!came.TryGetValue(f.Key, out was) && old != null) old.Given.TryGetValue(rel, out was);
                    bool like = LikeSettings.IsMatch(f.Key), code = IsCode(f.Key), changed = sure && here != was, usually = folder ? Usual.IsMatch(f.Key) : rel.EndsWith(".ini", StringComparison.OrdinalIgnoreCase);
                    if (folder && usually) note.Given[rel] = hash;
                    if (here == null || settings) { }
                    else if (like && !code && (sure || usually)) settings = here != was; // a file with a usual name stays unless it is known to be as it came with the mod
                    else if (changed && (like || !code) && (was == null || was == hash)) settings = true;
                    else if (here != hash && (changed || like && here != was)) lost.Add(Path.GetFileName(f.Key));
                }
                if (!(Has(rel) && settings) && !Holds(rel, f.Value)) Write(rel, f.Value);
            }
            if (!known) return id;
            foreach (var f in came.Where(f => !its.ContainsKey(f.Key) && now(f.Key) != null)) its[f.Key] = f.Value; // still there from an earlier version
            Came.Save(id, its);
            return id;
        }

        // Some mods find a part of theirs by a small file with its path in it, which their own installers write beside the saves: that file, and the path.
        IEnumerable<KeyValuePair<string, string>> Pointers(string id) { return Known.Of("point").Where(l => Same(l[1], id)).Select(l => new KeyValuePair<string, string>(Path.Combine(App.GameData, l[2]), Full(ModsRel + l[1] + "/" + l[3]))); }
        // Writes them anew where the game folder has moved. A mod that came with its own installer keeps its part elsewhere and is left alone.
        void Point()
        {
            foreach (var l in Known.Of("point").Select(l => l[1]).Distinct().SelectMany(Pointers).Where(l => File.Exists(l.Value)))
            {
                var path = Encoding.Default.GetBytes(l.Value);
                if (File.Exists(l.Key) && Payload.Equal(File.ReadAllBytes(l.Key), path)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(l.Key));
                File.WriteAllBytes(l.Key, path);
            }
        }

        // The dll that loads plugins: the one that is there stays, unless the package has a later one of the same name. The one of the package is of no use
        // when this game does not load it by its name, or when another mod or program has the place, unless it can take a free name.
        // before: the one that has just made room for a mod. Without any of them the check says what is missing.
        void PutLoader(Package p, byte[] before, List<string> skipped)
        {
            var now = PluginLoader();
            var its = p.Loader != null && IsLoaded(p.LoaderName) && (now == null ? !Has(p.LoaderName) && !Has(p.LoaderName + Off) : Same(now, p.LoaderName) && IsNewer(p.Loader, Bytes(Full(Has(now) ? now : now + Off))));
            if (now != null && !its) { Switch("loader/" + now, null, true); return; }
            var dll = its ? p.Loader : new[] { p.Loader, before }.FirstOrDefault(IsUltimate);
            if (dll == null) { if (p.Loader != null && now == null && IsLoaded(p.LoaderName)) skipped.Add(p.LoaderName); return; }
            var name = its ? p.LoaderName : Proxies.Take(5).FirstOrDefault(n => !Has(n) && !Has(n + Off));
            if (name == null) { skipped.Add(p.LoaderName ?? Proxies[0]); return; }
            MoveToBackup(name + Off);
            if (!Holds(name, dll)) Write(name, dll);
        }

        // Puts the dll in place that installed plugins need and do not have.
        public bool LacksLoader() { return !HasPluginLoader() && Mods().Any(m => m.Has(Kind.Plugin) && IsOn(m)); }
        public List<string> AddLoader(Package p)
        {
            var left = new List<string>();
            PutLoader(p, null, left);
            return new List<string> { left.Count == 0 ? L.T("已装好加载 asi 的 dll") : L.T("装不了加载 asi 的 dll，它能用的文件名都被别的程序占用了") };
        }
    }
}
