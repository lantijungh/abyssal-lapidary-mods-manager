using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AbyssalLauncher
{
    // An item of the Steam Workshop that Steam keeps on this computer, because the player has subscribed to it.
    class Item
    {
        public string Id, Dir;
        public long Time;    // when its author last changed it, in seconds since 1970; the date of its newest file where Steam's list does not tell
        public bool Waiting; // there is a newer version that Steam has not downloaded yet
        public List<FileInfo> Files = new List<FileInfo>();

        string[] Line { get { return Known.Of("item").FirstOrDefault(l => l[1] == Id); } }
        public string Title { get { return Line == null ? L.T("工坊物品 {0}", Id) : L.T(Line[3]); } }
        public string Folder { get { return Line == null || Line[2] == "-" ? "item_" + Id : Line[2]; } } // for a script that lies in no folder with a name
        public string Page { get { return Workshop.Page(Id); } }
        public string Stamp { get { return Id + ":" + Time; } }
    }

    // Reads what Steam has downloaded for this game. It never goes online, runs nothing and changes none of these files.
    static class Workshop
    {
        public const string Loader = "WorkshopLoader"; // a mod that runs the scripts of all items from where Steam keeps them
        const RegexOptions I = RegexOptions.IgnoreCase;
        static readonly Regex one = new Regex(@"[\\/]" + App.SteamAppId + @"[\\/]\d{6,20}$");

        public static string Page(string id) { return "https://steamcommunity.com/sharedfiles/filedetails/?id=" + id; }

        // Where the items of this game are; null for a game that lies outside a Steam library.
        public static string Folder(string root)
        {
            var common = Path.GetDirectoryName(Path.GetFullPath(root).TrimEnd('\\'));
            return common == null || !App.Same(Path.GetFileName(common), "common") ? null : Path.Combine(Path.GetDirectoryName(common), "workshop", "content", App.SteamAppId);
        }
        // The folder with all items in it, for a player who drags it into the window.
        public static bool IsAll(string path) { return App.Same(Path.GetFileName(path), App.SteamAppId) && Directory.Exists(path) && Directory.GetDirectories(path).Any(d => one.IsMatch(d)); }
        // The item in this folder; null when it is another folder.
        public static Item Of(string path)
        {
            path = Path.GetFullPath(path).TrimEnd('\\');
            return one.IsMatch(path) && Directory.Exists(path) ? Make(new DirectoryInfo(path), Read(ListOf(Path.GetDirectoryName(path)))) : null;
        }

        // When Steam last wrote its list, which it does after every download.
        public static DateTime Changed(string root) { var all = Folder(root); return all == null ? DateTime.MinValue : ListOf(all).LastWriteTimeUtc; }

        // The items with something in them that can be a mod, the latest first. The game itself takes care of the designs that most items are.
        public static List<Item> Items(string root)
        {
            var found = new List<Item>();
            var all = Folder(root);
            if (all == null || !Directory.Exists(all)) return found;
            var list = ListOf(all);
            var said = Read(list);
            foreach (var dir in new DirectoryInfo(all).GetDirectories().Where(d => one.IsMatch(d.FullName) && !IsManager(d.Name)))
                try
                {
                    if (Package.HasLinks(dir.FullName)) continue;
                    var item = Make(dir, said);
                    if (!item.Files.Any(f => Regex.IsMatch(f.Name, @"\.(lua|dll|pak|asi|zip|7z|rar|exe|msi|bat|cmd|ps1)$", I))) continue;
                    // not in the list and older than it: no longer subscribed, and Steam has not cleared it away yet
                    if (list.Exists && !Listed(said, item.Id) && item.Files.Max(f => f.LastWriteTimeUtc) <= list.LastWriteTimeUtc) continue;
                    found.Add(item);
                }
                catch (IOException) { } // Steam is changing it
                catch (UnauthorizedAccessException) { }
            return found.OrderByDescending(i => i.Time).ThenBy(i => i.Id, StringComparer.Ordinal).ToList();
        }
        // The item that this manager itself comes in.
        static bool IsManager(string id) { return Known.Of("page").Any(l => l[1] == "Manager" && l[2] == "workshop" && l[3] == Page(id)); }

        static Item Make(DirectoryInfo dir, Dictionary<string, string> said)
        {
            Func<string, long> number = name => { string s; long n; return said.TryGetValue("AppWorkshop/" + name, out s) && long.TryParse(s, out n) ? n : 0; };
            long have = number("WorkshopItemsInstalled/" + dir.Name + "/timeupdated"), latest = number("WorkshopItemDetails/" + dir.Name + "/latest_timeupdated");
            var files = dir.GetFiles("*", SearchOption.AllDirectories).ToList();
            if (have == 0 && files.Count > 0) have = (long)(files.Max(f => f.LastWriteTimeUtc) - new DateTime(1970, 1, 1)).TotalSeconds;
            return new Item { Id = dir.Name, Dir = dir.FullName, Time = have, Waiting = latest > have, Files = files };
        }

        // ---- Steam's list of what it has downloaded ----

        static FileInfo ListOf(string all) { return new FileInfo(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(all)), "appworkshop_" + App.SteamAppId + ".acf")); }
        static bool Listed(Dictionary<string, string> said, string id) { return said.Keys.Any(k => k.StartsWith("AppWorkshop/WorkshopItemsInstalled/" + id + "/", StringComparison.OrdinalIgnoreCase)); }
        static Dictionary<string, string> Read(FileInfo list) { return Read(TextOf(list)); }
        static string TextOf(FileInfo list)
        {
            try { if (list.Exists) using (var f = new StreamReader(new FileStream(list.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Encoding.UTF8)) return f.ReadToEnd(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return "";
        }

        // Which of these items does the player no longer subscribe to? Steam takes them out of its list then. None at all while that list is not there, is not
        // complete or is about something else, or while Steam has yet to download something: the items may only be missing for a moment.
        public static List<string> Dropped(string root, IEnumerable<string> ids)
        {
            var all = Folder(root);
            var list = all == null ? null : ListOf(all);
            var text = list == null ? "" : TextOf(list);
            var said = Read(text);
            var bare = Regex.Replace(text, "\"(?:\\\\.|[^\"\\\\])*\"", "");
            Func<string, string> value = name => { string s; return said.TryGetValue("AppWorkshop/" + name, out s) ? s : ""; };
            if (value("appid") != App.SteamAppId || value("NeedsUpdate") != "0" || value("NeedsDownload") != "0" || bare.Count(c => c == '{') != bare.Count(c => c == '}')) return new List<string>();
            return ids.Distinct().Where(id => !Listed(said, id) && !said.Keys.Any(k => k.StartsWith("AppWorkshop/WorkshopItemDetails/" + id + "/", StringComparison.OrdinalIgnoreCase)) && !IsNewer(new DirectoryInfo(Path.Combine(all, id)), list)).ToList();
        }
        // Has something been downloaded into this folder since Steam wrote its list?
        static bool IsNewer(DirectoryInfo dir, FileInfo list) { return dir.Exists && dir.GetFiles("*", SearchOption.AllDirectories).Any(f => f.LastWriteTimeUtc > list.LastWriteTimeUtc); }
        // "name" "value" and "name" { … } within each other: the values by their path, such as AppWorkshop/WorkshopItemsInstalled/3856670940/timeupdated.
        public static Dictionary<string, string> Read(string text)
        {
            var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var above = new Stack<string>();
            above.Push("");
            string name = null;
            foreach (Match m in Regex.Matches(text, "\"((?:\\\\.|[^\"\\\\])*)\"|([{}])"))
            {
                var mark = m.Groups[2].Value;
                if (mark == "{") above.Push(above.Peek() + name + "/");
                else if (mark == "}") { if (above.Count > 1) above.Pop(); }
                else if (name == null) { name = m.Groups[1].Value; continue; }
                else all[above.Peek() + name] = m.Groups[1].Value;
                name = null;
            }
            return all;
        }

        // ---- what WorkshopLoader makes of an item ----

        // A script it runs: the name it has there, its folder in the item (empty, or with a / at the end), and whether it lies there without a Scripts folder.
        public class Start { public string Name, At; public bool Lone; }

        // The mods that the lists of an item name, and a script at the top of it. It skips every name that has a line in the mods.txt of the game, whatever this line says.
        public static List<Start> Starts(string dir)
        {
            var all = new List<Start>();
            Action<string, string> add = (name, at) =>
            {
                Func<string, bool> has = f => File.Exists(Path.Combine(dir, (at + f).Replace('/', '\\')));
                if ((has("Scripts/main.lua") || has("main.lua")) && !all.Any(s => App.Same(s.Name, name))) all.Add(new Start { Name = name, At = at, Lone = !has("Scripts/main.lua") });
            };
            foreach (var at in new[] { "ue4ss/Mods/", "Mods/", "" })
                foreach (var list in new[] { "mods.txt", "enabled.txt" })
                    foreach (var name in Names(Path.Combine(dir, (at + list).Replace('/', '\\')))) add(name, at + name + "/");
            add("item_" + Path.GetFileName(dir), "");
            return all;
        }
        static List<string> Names(string file)
        {
            var on = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in Lines(file).Select(l => Regex.Match(l, @"^([A-Za-z0-9_.-]+)\s*(?::\s*([01])|$)")).Where(m => m.Success)) on[m.Groups[1].Value] = m.Groups[2].Value != "0";
            return on.Where(n => n.Value).Select(n => n.Key).ToList();
        }
        // The paks it copies to Content\Paks: their paths in the item.
        public static List<string> Paks(string dir) { return Lines(Path.Combine(dir, "paks.txt")); }

        static List<string> Lines(string file) { return File.Exists(file) ? Lines(File.ReadAllBytes(file)) : new List<string>(); }
        public static List<string> Lines(byte[] text) { return Meta.Text(text).Split('\n').Select(l => l.Trim()).Where(l => l != "" && l[0] != ';' && l[0] != '#').ToList(); }
    }

    enum Fresh { New, Update, Current, Other } // Other: not the same files, and nothing tells which are newer; or one that is not needed

    // A mod in an item of the Workshop, beside what is installed of it.
    class Held
    {
        public Item Item;
        public NewMod Mod;  // without the contents of its files; null when the item has nothing to import
        public Mod Old;     // the installed mod it would replace
        public List<Installer> Programs = new List<Installer>(); // what the player can run instead of importing it
        public Fresh State;
        public string Why = ""; // why there is nothing to import, what to do instead, or why the player does not need it
        public bool Fine { get { return State == Fresh.Current && !Item.Waiting; } }
        public string Name { get { return Mod != null ? Mod.Name : Item.Title; } }
    }

    partial class Engine
    {
        const long LargeItem = 400000000;
        class Look { public List<NewMod> Mods = new List<NewMod>(); public List<Installer> Programs = new List<Installer>(); public List<Dictionary<string, string>> Hashes = new List<Dictionary<string, string>>(); public string Why = ""; }

        // The mods the player has subscribed to. Each item is looked into once, until Steam changes it.
        public List<Held> Shop()
        {
            var held = new List<Held>();
            var items = Workshop.Items(Root);
            if (items.Count == 0) return held;
            var all = Mods();
            foreach (var item in items)
            {
                var look = Once("item|" + item.Id, item.Files, () => LookInto(item));
                foreach (var p in look.Programs) p.Item = item;
                if (look.Mods.Count == 0) held.Add(look.Programs.Count > 0 ? Told(item, look.Programs, MadeBy(look.Programs, all)) : new Held { Item = item, Why = look.Why });
                for (var i = 0; i < look.Mods.Count; i++)
                {
                    var m = look.Mods[i];
                    m.Item = item;
                    var old = Replaces(m, all);
                    var more = old == null || old.Note == null || old.Note.Item != item.Id ? new List<string>() : m.Started.Except(old.Note.Started, StringComparer.OrdinalIgnoreCase).ToList();
                    if (more.Count > 0) old.Note.Learn(more); // versions of the manager before this one did not know all of them
                    var why = Needless(m, old);
                    held.Add(why == null ? new Held { Item = item, Mod = m, Old = old, State = StateOf(m, look.Hashes[i], old, items) }
                        : IsFrame(m.Id) ? new Held { Item = item, Mod = m, Why = why, State = Fresh.Other } // whoever wants it all the same can have it
                        : look.Programs.Count > 0 && ByHand(m.Id) != null ? Told(item, look.Programs, old) : new Held { Item = item, Why = why });
                }
            }
            return held;
        }

        // What the installer of 渊光工坊 makes out of the files of the game: the names, with length and hash. Its patch says so near the beginning. null for anything else.
        static Dictionary<string, string> Makes(byte[] patch)
        {
            try
            {
                using (var r = new BinaryReader(new DeflateStream(new MemoryStream(patch), CompressionMode.Decompress)))
                {
                    Func<int, int> few = most => { var n = r.ReadInt32(); if (n < 1 || n > most) throw new InvalidDataException(); return n; };
                    if (Encoding.ASCII.GetString(r.ReadBytes(8)) != "LA100D01") return null;
                    r.ReadBytes(96);                                  // the hashes of a tool and of two files of the game
                    for (var n = few(100000); n > 0; n--) r.ReadBytes(52); // the places in the game it takes something from
                    var files = new Dictionary<string, string>();
                    for (var n = few(1000); n > 0; n--) { var name = Encoding.ASCII.GetString(r.ReadBytes(few(200))); files[name] = r.ReadInt32() + " " + BitConverter.ToString(r.ReadBytes(32)).Replace("-", "").ToLowerInvariant(); }
                    return files;
                }
            }
            catch (InvalidDataException) { return null; }
            catch (EndOfStreamException) { return null; }
        }

        static Look LookInto(Item item)
        {
            var look = new Look();
            if (item.Files.Where(f => !App.Same(f.Extension, ".exe")).Sum(f => f.Length) > LargeItem) { look.Why = L.T("文件太大，管理器没有自动打开它。要导入的话，把它的文件夹拖进来"); return look; }
            try
            {
                var p = new Package(item.Dir);
                look.Why = L.T(p.Why, item.Title);
                look.Programs = p.Programs;
                foreach (var m in p.Mods.GroupBy(m => m.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First()))
                {
                    look.Mods.Add(m.Light());
                    look.Hashes.Add(m.Parts.SelectMany(x => x.Files.Where(f => !IsChoice(x.Id, m.Meta, f.Key)).Select(f => new { Rel = Home(x.Id) + f.Key, Data = f.Value })).GroupBy(f => f.Rel, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(g => g.Key, g => g.First().Data.Length + " " + Payload.Hash(new MemoryStream(g.First().Data)), StringComparer.OrdinalIgnoreCase));
                }
            }
            catch (InvalidDataException e) { look.Why = L.T("打不开：{0}", e.Message); }
            catch (IOException e) { look.Why = L.T("打不开：{0}", e.Message); }
            catch (UnauthorizedAccessException e) { look.Why = L.T("打不开：{0}", e.Message); }
            return look;
        }

        // Is the installed mod the one from this item, or an earlier one?
        Fresh StateOf(NewMod m, Dictionary<string, string> hashes, Mod old, List<Item> items)
        {
            string brings = m.Given, have = old == null ? "" : VersionOf(old), from = old == null || old.Note == null ? "" : old.Note.Item;
            if (Payload.Has(m.Id) && !IsOlder(BundledVersion(m.Id), brings)) return Fresh.Current; // this copy of the manager installs its own
            if (old == null) return Fresh.New;
            if (from == m.Item.Id && old.Parts.Any(p => !m.Parts.Any(x => Same(x.Id, p)) && OnlyStarts(p))) return Fresh.Update; // imported when the manager still took its starter for the mod
            if (hashes.All(h => IsHere(h.Key, h.Value))) return Fresh.Current;
            if (from == m.Item.Id) return m.Item.Time > old.Note.ItemTime ? Fresh.Update : Fresh.Current;
            if (from != "" && items.Any(i => i.Id == from)) return Fresh.Other; // two items with the same mod: the player has chosen one of them
            if (IsOlder(have, brings)) return Fresh.Update;
            if (IsOlder(brings, have)) return Fresh.Other;
            var code = hashes.Keys.Select(NowAt).Where(f => f != null).Select(f => File.GetLastWriteTimeUtc(Full(f))).DefaultIfEmpty(DateTime.MaxValue).Max();
            return new DateTime(1970, 1, 1).AddSeconds(m.Item.Time) > code ? Fresh.Update : Fresh.Other;
        }
        // The name a file has now: with another ending, or in another folder, while its mod is off. null when it is not there.
        string NowAt(string rel) { return new[] { rel, rel + Off, rel.StartsWith(BaseMods, StringComparison.OrdinalIgnoreCase) ? BaseModsOff + rel.Substring(BaseMods.Length) : rel }.FirstOrDefault(Has); }
        bool IsHere(string rel, string hash)
        {
            var now = NowAt(rel);
            return now != null && hash.StartsWith(new FileInfo(Full(now)).Length + " ", StringComparison.Ordinal) && hash.EndsWith(" " + HashAt(now), StringComparison.Ordinal);
        }

        // The settings of a mod, which stay as the player has them, see PutPart: they do not tell which version it is.
        static bool IsChoice(string part, Meta meta, string file)
        {
            var kind = KindOf(part);
            if (kind == Kind.Plugin) return !file.EndsWith(".asi", StringComparison.OrdinalIgnoreCase);
            if (kind == Kind.Files) return Same(file, Bare(part) + ".ini");
            if (kind != Kind.Ue4ss && kind != Kind.BaseMod) return false;
            return Same(file, "enabled.txt") || Same(file, Bare(part) + ".ini") || UsualSettings.Any(f => !f.EndsWith(".lua") && Same(f, file)) || meta.Settings.Any(f => Same(f.Replace('\\', '/'), file)) || OwnFiles(part).Any(f => Same(f, ModsRel + part + "/" + file));
        }

        // These run what the player has subscribed to by themselves.
        public static bool RunsAll(string id) { return Same(id, Workshop.Loader) || Same(id, Auto); }
        // Is it a script that only puts a mod in place, and that does nothing here?
        bool OnlyStarts(string part) { var f = ModsRel + part + "/Scripts/main.lua"; return KindOf(part) == Kind.Ue4ss && Has(f) && Once("starts", f, b => Package.OnlyStarts(Meta.Text(b))); }

        // Why the player does not need this mod, or has to install it in another way; null for all others.
        static string Needless(NewMod m, Mod old)
        {
            if (old == null && RunsAll(m.Id)) return L.T("不用装它，管理器自己就能导入你订阅的模组");
            if (old == null && IsFrame(m.Id) && !Same(m.Id, Menu)) return L.T("不用装它，需要它的模组没有它也能用"); // the menu is also there to switch the mods of its author while playing
            var hand = ByHand(m.Id);
            return hand == null ? null : L.T(hand);
        }

        // These mods with their files, as one package.
        public Package Open(IEnumerable<Held> which)
        {
            var all = new Package();
            foreach (var its in which.Where(h => h.Mod != null).GroupBy(h => h.Item.Dir))
            {
                var p = new Package(its.Key);
                all.Add(p.Only(p.Mods.Where(m => its.Any(h => Same(h.Mod.Id, m.Id)))));
            }
            return all;
        }

        // Before the game starts: mods that were imported from an item and are on get the version Steam has downloaded since.
        public List<string> UpdateItems()
        {
            List<string> names = new List<string>(), more = new List<string>();
            foreach (var its in Shop().Where(h => h.State == Fresh.Update && h.Mod != null && h.Old.Note != null && h.Old.Note.Item == h.Item.Id && IsOn(h.Old)).GroupBy(h => h.Item.Dir).ToList())
                try
                {
                    var p = Open(its);
                    Import(p, false);
                    names.AddRange(p.Mods.Select(m => m.Name));
                    more.AddRange(swaps);
                }
                catch (InvalidDataException e) { App.Log("{0} 打不开：{1}", its.Key, e.Message); }
            if (names.Count > 0) more.Insert(0, L.T("已更新{0}", L.List(names)));
            return more;
        }

        // Installed mods that came from an item which the player no longer subscribes to, except for those that are to stay and those that lie in another item.
        public List<Mod> Dropped(List<Mod> all, List<Held> shop)
        {
            try
            {
                foreach (var m in all.Where(m => m.Note != null && m.Note.Stays && shop.Any(h => h.Item.Id == m.Note.Item))) { m.Note.Stays = false; m.Note.Save(); } // subscribed to again, so it is a new question the next time
                var its = all.Where(m => m.Note != null && m.Note.Item != "" && !m.Note.Stays && !m.BuiltIn && !shop.Any(h => h.Old != null && Same(h.Old.Id, m.Id))).ToList();
                var gone = its.Count == 0 ? new List<string>() : Workshop.Dropped(Root, its.Select(m => m.Note.Item));
                return its.Where(m => gone.Contains(m.Note.Item)).ToList();
            }
            catch (IOException) { return new List<Mod>(); } // Steam is changing it
            catch (UnauthorizedAccessException) { return new List<Mod>(); }
        }
        public void LetStay(Mod m) { m.Note.Stays = true; m.Note.Save(); }
        // The other mods that are on and do not run without this one.
        public List<Mod> NeededBy(Mod m) { return Mods().Where(o => !Same(o.Id, m.Id) && IsOn(o) && Check.NeedsIt(o, m)).ToList(); }

        // ---- beside WorkshopLoader ----

        public bool RunsItems() { return CanStart(Workshop.Loader) && Enabled(Workshop.Loader); }

        // A mod that is installed here and subscribed to would run twice, and one that is off or uninstalled would run after all.
        // So every name gets a line in mods.txt: 1 or 0 for the installed mods, 0 for the other names that their items have for them.
        public void Guard()
        {
            DropLinks();
            TellAuto();
            Serve();
            if (!RunsItems() && !RunsAuto()) return;
            var list = ReadList();
            foreach (var id in InOrder().Where(id => FitsList(id) && list.At(Stem(id)) < 0).ToList()) list.Set(Stem(id), Enabled(id), true);
            foreach (var name in Note.All().SelectMany(n => n.Started).Where(n => !list.Names.Contains(n, StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList()) list.Set(name, false, true);
            SaveList(list);
        }
        // After a mod is gone: it was uninstalled here, so WorkshopLoader is not to run it from its item either.
        void Bar(IEnumerable<string> names)
        {
            var list = ReadList();
            foreach (var n in names.Where(FitsList).Distinct(StringComparer.OrdinalIgnoreCase)) list.Set(n, false, true);
            SaveList(list);
        }
        // The names under which WorkshopLoader runs something of the items there are now.
        List<string> StartedByItems() { return Workshop.Items(Root).SelectMany(i => Workshop.Starts(i.Dir)).Select(s => s.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); }
        // The installed mods it would run a second time, or although they are off.
        public List<Mod> Doubled(List<Mod> all)
        {
            if (!RunsItems()) return new List<Mod>();
            var lines = ReadList().Names.ToList();
            var open = StartedByItems().Where(n => !lines.Contains(n, StringComparer.OrdinalIgnoreCase)).ToList();
            return open.Count == 0 ? new List<Mod>() : all.Where(m => m.Parts.Concat(m.Note == null ? new List<string>() : m.Note.Started).Any(p => open.Contains(p, StringComparer.OrdinalIgnoreCase))).ToList();
        }
        // The installed mods that are off and whose pak it puts back into the game. No line in mods.txt keeps it from that.
        public List<Mod> Restored(List<Mod> all)
        {
            if (!RunsItems()) return new List<Mod>();
            var paks = Workshop.Items(Root).SelectMany(i => Workshop.Paks(i.Dir)).Select(p => "Paks/" + Regex.Match(p, @"([^\\/]+)\.pak$", RegexOptions.IgnoreCase).Groups[1].Value).ToList();
            return all.Where(m => !IsOn(m) && m.Parts.Any(p => paks.Contains(p, StringComparer.OrdinalIgnoreCase))).ToList();
        }
    }
}
