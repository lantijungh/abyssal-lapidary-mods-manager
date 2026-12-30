using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AbyssalLauncher
{
    enum RuntimeState { Missing, Broken, Ready, Older, Newer, Unknown }
    enum ModState { Missing, Broken, Current, Outdated, Different }

    // Reads and changes the mod files of one game folder: here the files as such, UE4SS and its mods; every other kind of mod is in Mods.cs.
    // Paths are relative to GCMC\Binaries\Win64 and use '/', so ../../Content leads to the paks. Never looks at save files.
    partial class Engine
    {
        public const string Dll = "ue4ss/UE4SS.dll";
        const string ModsRel = "ue4ss/Mods/", List = ModsRel + "mods.txt", Loader = "dwmapi.dll";
        static readonly string[] Core = { Loader, Dll, "ue4ss/UE4SS-settings.ini", List };
        // The player's own lists: written when missing, never replaced.
        static readonly string[] UserLists = { List, ModsRel + "BPModLoaderMod/load_order.txt" };
        // UE4SS.dll and dwmapi.dll of build 560411f1, which the installer of DailyAuction brings: shortly before v4.0.0, and mods run on it as well.
        static readonly string[] AlsoGood = { "5b50eff7680de1e33487d0a8dd2f0c7f4b42d4ee2da3946b52c6c2233a93de5e", "ee1d0722c8f9be01a56ac6cb9d87f11b2ce7f404971ff1b4685144b4ace3df94" };
        // Where a second UE4SS may lie that is not used: the old layout beside the game exe, or one unpacked into itself.
        static readonly string[] Spare = { "", "ue4ss/ue4ss/" };
        // What UE4SS itself puts under Mods, and at the end what the manager does, see Mend.
        const string Fix = "ManagerWorkshopFix";
        public static readonly string[] BuiltIn = { "shared", "ActorDumperMod", "BPML_GenericFunctions", "BPModLoaderMod", "CheatManagerEnablerMod", "ConsoleCommandsMod", "ConsoleEnablerMod",
            "EventViewerMod", "jsbLuaProfilerMod", "Keybinds", "KismetDebuggerMod", "LineTraceMod", "SplitScreenMod", Fix, Values };
        public static bool IsBuiltIn(string name) { return BuiltIn.Contains(name, StringComparer.OrdinalIgnoreCase); }
        static readonly Lazy<Pe> Ours = new Lazy<Pe>(() => Pe.Read(Payload.Files[Dll]));

        public readonly string Root, Win64;
        string backup;
        readonly HashSet<string> ours = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // files as this action has written them, so there is nothing to keep
        readonly List<string[]> moves = new List<string[]>(); // from where to where this action has moved files and folders of the player

        public Engine(string root) { Root = root; Win64 = Path.Combine(root, @"GCMC\Binaries\Win64"); Wine.Shows(root); }

        readonly Dictionary<string, string> full = new Dictionary<string, string>(); // Windows looks on the disk for the long name of a path with a ~ in it, which takes a while for all files of a large mod
        string Full(string rel)
        {
            string path;
            lock (full) if (full.TryGetValue(rel, out path)) return path;
            path = Path.GetFullPath(Path.Combine(Win64, rel.Replace('/', '\\')));
            lock (full) full[rel] = path;
            return path;
        }
        bool Has(string rel) { return File.Exists(Full(rel)); }
        public static FileStream Shared(string path) { return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); }
        static byte[] Bytes(string path) { using (var f = Shared(path)) using (var ms = new MemoryStream()) { f.CopyTo(ms); return ms.ToArray(); } }

        // What was found out about files, until one of them changes.
        readonly Dictionary<string, KeyValuePair<string, object>> kept = new Dictionary<string, KeyValuePair<string, object>>();
        T Once<T>(string what, IEnumerable<FileInfo> files, Func<T> find)
        {
            var stamp = string.Join("|", files.Select(f => f.FullName + "," + f.Length + "," + f.LastWriteTimeUtc.Ticks));
            KeyValuePair<string, object> known;
            lock (kept) if (kept.TryGetValue(what, out known) && known.Key == stamp) return (T)known.Value;
            var now = find();
            lock (kept) kept[what] = new KeyValuePair<string, object>(stamp, now);
            return now;
        }
        T Once<T>(string what, string rel, Func<byte[], T> find) { return Once(what + "|" + rel, new[] { new FileInfo(Full(rel)) }, () => find(Bytes(Full(rel)))); }
        string HashAt(string rel) { return Once("hash", rel, b => Payload.Hash(new MemoryStream(b))); }
        bool Same(string rel) { return Has(rel) && Payload.IsOurs(rel, HashAt(rel)); }

        static bool In(string folder, string rel) { return rel.StartsWith(ModsRel + folder, StringComparison.OrdinalIgnoreCase); }
        public static IEnumerable<string> RuntimeFiles() { return Payload.Files.Keys.Where(f => !Payload.Mods.Any(m => In(m + "/", f))); }
        // The player's settings in the folder of a mod, never overwritten.
        static List<string> OwnFiles(string id) { return Known.Of("settings").Where(l => App.Same(l[1], id)).Select(l => ModsRel + id + "/" + l[2]).ToList(); }
        // The same for a mod that belongs to this copy: also what its mod.json names, and settings files with a usual name.
        static List<string> OwnBuiltIn(string id) { return OwnFiles(id).Concat(Payload.MetaOf(id).Settings.Concat(UsualSettings.Where(f => !f.EndsWith(".lua"))).Select(f => ModsRel + id + "/" + f.Replace('\\', '/'))).ToList(); }
        static List<string> ModFiles(string id)
        {
            var own = OwnBuiltIn(id);
            return Payload.Files.Keys.Where(f => In(id + "/", f) && !In(id + "/enabled.txt", f) && !own.Contains(f, StringComparer.OrdinalIgnoreCase)).ToList();
        }
        static bool IsCode(string rel) { return Regex.IsMatch(rel, "[.](lua|dll)$", RegexOptions.IgnoreCase); }

        // ---- UE4SS ----

        static bool Believable(DateTime linked) { return linked.Year >= 2022 && linked < DateTime.UtcNow.AddDays(2); }

        // Every dll of UE4SS has its name in it.
        static bool IsUe4ss(byte[] dll)
        {
            for (var at = Array.IndexOf(dll, (byte)'U'); at >= 0 && at + 5 <= dll.Length; at = Array.IndexOf(dll, (byte)'U', at + 1))
                if (dll[at + 1] == 'E' && dll[at + 2] == '4' && dll[at + 3] == 'S' && dll[at + 4] == 'S') return true;
            return false;
        }
        // The dll that loads UE4SS takes the place of one of Windows, as other tools do too.
        public bool StrangeLoader() { return Has(Loader) && !Once("ue4ss", Loader, IsUe4ss); }

        // When a part of UE4SS was linked; null for a dll that is something else or does not tell.
        static DateTime? Built(byte[] dll)
        {
            var pe = Pe.Read(dll);
            return pe == null || !IsUe4ss(dll) || !Believable(pe.Linked) ? (DateTime?)null : pe.Linked;
        }

        // How a part of UE4SS compares with ours.
        RuntimeState Age(string rel)
        {
            if (Same(rel) || AlsoGood.Contains(HashAt(rel))) return RuntimeState.Ready;
            var built = Once("built", rel, Built);
            return built == null ? RuntimeState.Unknown : built < Ours.Value.Linked ? RuntimeState.Older : RuntimeState.Newer;
        }

        public RuntimeState Runtime()
        {
            var n = Core.Count(Has);
            var old = !Has(Dll) && Has("UE4SS.dll");
            if (n == 0 && !old) return RuntimeState.Missing;
            var ages = new[] { Loader, Dll }.Where(Has).Select(Age).ToList();
            if (ages.Contains(RuntimeState.Unknown)) return RuntimeState.Unknown;
            if (ages.Contains(RuntimeState.Older) || old) return RuntimeState.Older; // no build for this game uses the old layout
            return n < Core.Length ? RuntimeState.Broken : ages.Contains(RuntimeState.Newer) ? RuntimeState.Newer : RuntimeState.Ready;
        }

        // The UE4SS that the mods run on, or will run on: a release, or the build between releases by its number.
        public string RuntimeName()
        {
            var f = Has(Dll) ? Dll : "UE4SS.dll";
            if (!Has(f) || f == Dll && Same(f)) return "v4.0.0";
            var name = FileVersionInfo.GetVersionInfo(Full(f)).ProductVersion ?? "";
            return Regex.IsMatch(name, "^[0-9a-f]{7,40}$") ? "#" + name.Substring(0, Math.Min(8, name.Length)) : name.Trim() == "" ? L.T("版本不明") : name.Trim();
        }
        public DateTime? RuntimeBuilt()
        {
            var f = Has(Dll) ? Dll : "UE4SS.dll";
            return Has(f) ? Once("built", f, Built) : Ours.Value.Linked;
        }

        bool IsSpare(string at) { return Has(at + "UE4SS.dll") || Has(at + "Mods/mods.txt") || ModFolders(at + "Mods").Any(); }
        public bool HasSpare() { return Spare.Any(IsSpare); }

        // The functions a dll wants from UE4SS and how many of them are missing there.
        static List<string> Wants(byte[] dll)
        {
            var pe = Pe.Read(dll);
            List<string> names;
            return pe != null && pe.Needs.TryGetValue("UE4SS.dll", out names) ? names : new List<string>();
        }
        HashSet<string> Offers() { return !Has(Dll) ? Ours.Value.Offers : Once("offers", Dll, b => { var pe = Pe.Read(b); return pe == null ? null : pe.Offers; }); }
        string DllOf(string id) { return new[] { "main", Stem(id) }.Select(n => ModsRel + id + "/dlls/" + n + ".dll").FirstOrDefault(Has); }
        int Lacks(string id, HashSet<string> offers)
        {
            var dll = DllOf(id);
            return dll == null || offers == null ? 0 : Once("wants", dll, Wants).Count(n => !offers.Contains(n));
        }
        public int Lacks(string id) { return Lacks(id, Offers()); }

        // C++ mods that run on the UE4SS in the game folder, but would not run on ours.
        public List<string> NeedPresent() { return OtherMods().Where(m => Enabled(m) && Lacks(m) == 0 && Lacks(m, Ours.Value.Offers) > 0).ToList(); }

        // Does a package bring a newer UE4SS than the mods run on now, and does one of its C++ mods need that?
        public bool BringsNewer(Package p)
        {
            byte[] dll;
            var built = p.Ue4ss.TryGetValue(Dll, out dll) ? Built(dll) : null;
            return built != null && built > Ours.Value.Linked && (Runtime() != RuntimeState.Newer || built > (Once("built", Dll, Built) ?? DateTime.MinValue));
        }
        public bool NeedsIts(Package p)
        {
            var offers = Offers();
            return offers != null && p.Parts.Any(m => KindOf(m.Id) == Kind.Ue4ss && m.Files.Any(f => Regex.IsMatch(f.Key, "^dlls/[^/]+[.]dll$", RegexOptions.IgnoreCase) && Wants(f.Value).Any(n => !offers.Contains(n))));
        }

        // ---- mods ----

        // The version a mod gives: in its mod.json, in main.lua, behind its name in the first line, or in config.lua. "" when it gives none.
        static string VersionIn(string id, Func<string, byte[]> file)
        {
            var said = new Meta(file("mod.json")).Version;
            if (said == "") said = Meta.Studio(file(Meta.StudioFile)).Version;
            if (said != "") return said;
            Func<string, string> head = f => { var b = file("Scripts/" + f); return b == null ? "" : Encoding.UTF8.GetString(b, 0, Math.Min(b.Length, 8192)); };
            var m = Regex.Match(head("main.lua"), "^\\s*(?:local +)?(?:MOD_?)?VERSION *= *[\"']v?([^\"'\\r\\n]{1,20})[\"']", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            if (!m.Success) m = Regex.Match(head("main.lua"), "\\A[\\s\\-]*" + Regex.Escape(id) + " +v?(\\d+(?:[.]\\d+)+)", RegexOptions.IgnoreCase);
            if (!m.Success) m = Regex.Match(head("config.lua"), "\\bversion *= *[\"']v?([^\"'\\r\\n]{1,20})[\"']", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : "";
        }
        public string VersionOf(string id)
        {
            var files = new[] { "Scripts\\main.lua", "Scripts\\config.lua", "mod.json", Meta.StudioFile }.Select(f => new FileInfo(FolderOf(id) + "\\" + f)).Where(f => f.Exists).ToList();
            return Once("version|" + id, files, () => VersionIn(id, f => Has(ModsRel + id + "/" + f) ? Bytes(Full(ModsRel + id + "/" + f)) : null));
        }
        public static string BundledVersion(string id) { return VersionIn(id, f => Payload.Of(id, f)); }
        public static string VersionOf(string id, Dictionary<string, byte[]> files) { return VersionIn(id, f => { byte[] b; return files.TryGetValue(f, out b) ? b : null; }); }
        // The later one of two versions, of which one can be missing.
        public static string Later(string a, string b) { return a == "" || IsOlder(a, b) ? b : a; }
        public static bool IsOlder(string a, string than) { Version x = Number(a), y = Number(than); return x != null && y != null && x < y; }
        // 1.2 and 1.2.0 are the same, and what follows the numbers, as in 1.2-beta, does not count.
        static Version Number(string version)
        {
            var m = Regex.Match(version ?? "", @"^\d{1,9}(\.\d{1,9}){0,3}(?!\d)");
            if (!m.Success) return null;
            var n = m.Value.Split('.').Select(int.Parse).Concat(new[] { 0, 0, 0 }).ToArray();
            return new Version(n[0], n[1], n[2], n[3]);
        }

        // How an installed mod compares with the one that belongs to this copy.
        public ModState Mod(string id)
        {
            var files = ModFiles(id);
            if (!files.Any(f => Has(f) && IsCode(f))) return ModState.Missing;
            var main = files.FirstOrDefault(f => In(id + "/Scripts/main.lua", f)) ?? files.First(IsCode); // tells the versions apart
            if (!Has(main)) return ModState.Broken;
            if (IsOlder(VersionOf(id), BundledVersion(id))) return ModState.Outdated;
            if (!Same(main)) return Payload.IsKnownOld(main, HashAt(main)) ? ModState.Outdated : ModState.Different;
            var lost = files.Where(f => !Has(f)).ToList();
            if (lost.Any(IsCode)) return ModState.Broken;
            var changed = files.Where(f => Has(f) && !Same(f)).ToList();
            return changed.Any(f => !Payload.IsKnownOld(f, HashAt(f))) ? ModState.Different : changed.Count + lost.Count > 0 ? ModState.Outdated : ModState.Current;
        }

        IEnumerable<DirectoryInfo> ModFolders(string rel)
        {
            var dir = new DirectoryInfo(Full(rel));
            return !dir.Exists ? new DirectoryInfo[0] : dir.GetDirectories().Where(d => !IsBuiltIn(d.Name) && !IsPage(d.Name) && !IsAuto(d.FullName) && (Directory.Exists(Path.Combine(d.FullName, "Scripts")) || Directory.Exists(Path.Combine(d.FullName, "dlls"))));
        }
        // Mods in the folder that do not belong to this copy.
        public List<string> OtherMods() { return ModFolders(ModsRel).Select(d => d.Name).Where(n => !Payload.Has(n)).ToList(); }
        public string FolderOf(string id) { return Full(ModsRel + id); }

        // UE4SS knows a mod by its folder up to the last dot, and drops the spaces from the lines of mods.txt.
        public static string Stem(string id) { var dot = id.LastIndexOf('.'); return dot > 0 ? id.Substring(0, dot) : id; }
        static bool FitsList(string id) { return Stem(id).IndexOfAny(new[] { ' ', ';' }) < 0; }
        static string Flag(string id) { return ModsRel + id + "/enabled.txt"; }
        static readonly byte[] FlagText = Encoding.ASCII.GetBytes("UE4SS loads this mod because this file exists.\n");
        // Switched by its line in mods.txt alone, the way its own installer does it.
        static bool ListOnly(string id) { return Known.Of("list").Any(l => App.Same(l[1], id)); }
        ModList ReadList() { return new ModList(Has(List) ? Bytes(Full(List)) : new byte[0]); }
        void SaveList(ModList list) { if (list.Changed) Write(List, list.Bytes); }

        public bool Enabled(string id) { return Has(Flag(id)) || ReadList().On(Stem(id)); }

        // The player's installed mods in the order UE4SS starts them: C++ before Lua, then the lines of mods.txt, then by name what only has an enabled.txt.
        public List<string> InOrder()
        {
            var list = ReadList();
            return Payload.Mods.Where(id => Mod(id) != ModState.Missing).Concat(OtherMods()).OrderBy(id => IsCpp(id) ? 0 : 1)
                .ThenBy(id => { var at = list.At(Stem(id)); return at < 0 || !FitsList(id) || Has(Flag(id)) && !list.On(Stem(id)) ? int.MaxValue : at; }).ThenBy(id => id, StringComparer.OrdinalIgnoreCase).ToList();
        }
        public bool IsCpp(string id) { return !Directory.Exists(FolderOf(id) + "\\Scripts"); }

        // How they start when nobody has changed anything: by name, but what only has a line in mods.txt before the others.
        public List<string> UsualOrder()
        {
            return InTurn(InOrder().OrderBy(id => IsCpp(id) ? 0 : 1).ThenBy(id => FitsList(id) ? 0 : 1).ThenBy(id => ListOnly(id) ? 0 : 1).ThenBy(id => id, StringComparer.OrdinalIgnoreCase).ToList());
        }

        // The other mods whose files a mod loads when it starts. What the manager does in their place does not count.
        public List<string> Beside(string id) { return KindOf(id) != Kind.Ue4ss ? new List<string>() : Beside(id, ScriptOf(id), dir => Directory.Exists(FolderOf(id) + "\\" + dir)); }
        List<string> Beside(string id, Script script, Func<string, bool> own)
        {
            return script.Beside.Where(n => !n.StartsWith("../", StringComparison.Ordinal) || !own(n.Substring(3))).Select(n => n.Substring(n.LastIndexOf('/') + 1)).Where(n => !Same(n, id) && !Covers(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        // The same order, but each mod behind those whose files it loads. Two that load files of each other stay as they are.
        List<string> InTurn(List<string> order)
        {
            var beside = order.ToDictionary(id => id, Beside);
            Func<string, string, bool> loads = (a, b) => beside[a].Contains(b, StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>();
            var turn = new List<string>();
            Action<string> put = null;
            put = id =>
            {
                if (!seen.Add(id)) return;
                foreach (var o in order.Where(o => FitsList(o) && loads(id, o) && !loads(o, id))) put(o);
                turn.Add(id);
            };
            order.ForEach(put);
            return turn;
        }
        // After every change: a mod that starts too late for another one gets a line in mods.txt, right above that one. Nothing else moves.
        void Arrange()
        {
            if (busy) return;
            var row = InOrder().Where(Enabled).ToList();
            var turn = InTurn(row);
            if (turn.SequenceEqual(row)) return;
            var list = ReadList();
            for (int i = turn.Count - 2; i >= 0; i--)
                if (turn.Skip(i + 1).Any(o => row.IndexOf(o) < row.IndexOf(turn[i]))) list.Above(Stem(turn[i]), Stem(turn[i + 1]));
            SaveList(list);
            App.Log("加载顺序：{0}", L.List(InOrder()));
        }

        // Switches several mods one after the other. The order is seen to once, after the last one, as this takes a moment with many mods.
        public void AtOnce(Action switches)
        {
            busy = true;
            try { switches(); }
            finally { busy = false; }
            Arrange();
        }
        bool busy;

        // ---- for the check ----

        public Script ScriptOf(string id)
        {
            var dir = new DirectoryInfo(KindOf(id) == Kind.BaseMod ? PathOf(id) : FolderOf(id) + "\\Scripts");
            var files = dir.Exists ? dir.GetFiles("*.lua", SearchOption.AllDirectories).Where(f => f.Length < 4000000).ToArray() : new FileInfo[0];
            return Once("script|" + id, files, () => new Script(files.Select(f => Encoding.UTF8.GetString(Bytes(f.FullName)))));
        }
        public bool CanStart(string id) { return Has(ModsRel + id + "/Scripts/main.lua") || DllOf(id) != null; }
        public bool SameScript(string a, string b)
        {
            a = ModsRel + a + "/Scripts/main.lua"; b = ModsRel + b + "/Scripts/main.lua";
            return Has(a) && Has(b) && new FileInfo(Full(a)).Length > 0 && HashAt(a) == HashAt(b);
        }

        // Can require(name) of this mod find something? Looks where UE4SS and Lua look, and gives a strange name the benefit of the doubt.
        public bool HasModule(string id, string name)
        {
            if ("string table math io os debug coroutine package utf8".Split(' ').Contains(name) || name.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return true;
            var n = name.Replace('.', '/');
            return new[] { id + "/Scripts/" + n, id + "/Scripts/" + n + "/init", id + "/" + n, "shared/" + n, "shared/" + n + "/" + n, n, "../../" + n }.Any(f => Has(ModsRel + f + ".lua"))
                || new[] { id + "/Scripts/" + n, id + "/" + n, id + "/" + n + "/" + n }.Any(f => Has(ModsRel + f + ".dll"));
        }
        // The same for the UE4SS mods of a package, before they are installed: what they need and will not find. only: just one of them
        public List<string> Missing(Package p, NewMod only = null)
        {
            return (only == null ? p.Parts : only.Parts).Where(x => KindOf(x.Id) == Kind.Ue4ss).SelectMany(part =>
            {
                var files = part.Files;
                var script = new Script(files.Where(f => f.Key.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)).Select(f => Encoding.UTF8.GetString(f.Value)));
                return Beside(part.Id, script, dir => files.Keys.Any(f => f.StartsWith(dir + "/", StringComparison.OrdinalIgnoreCase))).Where(n => !Directory.Exists(FolderOf(n)) && !p.Parts.Any(x => Same(x.Id, n))).Concat(script.Needs.Where(n => { var f = n.Replace('.', '/'); return !new[] { "Scripts/" + f, "Scripts/" + f + "/init", f }.Any(x => files.ContainsKey(x + ".lua") || files.ContainsKey(x + ".dll"))
                    && !new[] { f, f + "/" + f }.Any(x => p.Shared.ContainsKey(x + ".lua") || Payload.Files.ContainsKey(ModsRel + "shared/" + x + ".lua")) && !HasModule(part.Id, n); }));
            }).Distinct().ToList();
        }

        // This mod sets the consumables in the save to 999, and keeps the real numbers in a file as long as they are.
        public const string Stacks = "DailyAuction";
        public bool StacksLocked() { var f = ModsRel + Stacks + "/infinite_stacks.txt"; return Has(f) && new FileInfo(Full(f)).Length > 2; }
        // It puts the real numbers back only from inside the game.
        public static string StacksWarning(bool remove)
        {
            return L.T("综合模组的“无限消耗品”还开着。想恢复原来的数量，请先进游戏，按 C 打开图鉴，点宝石双锤图标，关掉“无限消耗品”并保存进度，再回来{0}。\n现在{0}的话，存档里的消耗品会停在 999。", L.T(remove ? "卸载" : "停用").ToLowerInvariant());
        }

        // ---- changes ----

        // Each action of the player gets its own backup folder.
        public void NewBackup() { backup = null; ours.Clear(); moves.Clear(); }

        static bool Under(string path, string top) { return App.Same(path, top) || path.StartsWith(top + "\\", StringComparison.OrdinalIgnoreCase); }

        // The backup is laid out like the game folder.
        string InBackup(string dir, string file) { return Path.Combine(dir, file.Substring(Path.GetFullPath(Root).TrimEnd('\\').Length + 1)); }

        // Copies a file there as it was before the action, and under the name it had then.
        void Keep(string rel)
        {
            var file = Full(rel);
            if (ours.Contains(file)) return;
            var was = file;
            foreach (var m in Enumerable.Reverse(moves)) if (Under(was, m[1])) was = m[0] + was.Substring(m[1].Length);
            if (backup == null)
            {
                backup = App.NewFolder(App.BackupDir);
                App.Log("备份到 {0}", backup);
            }
            var first = InBackup(backup, was);
            var p = first;
            for (var i = 2; File.Exists(p); i++) { if (Equal(file, p)) return; p = first + "." + i; } // never takes another file for this one
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.Copy(file, p);
        }
        static bool Equal(string a, string b)
        {
            if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
            using (var x = Shared(a)) using (var y = Shared(b)) return Payload.Hash(x) == Payload.Hash(y);
        }

        // Renames a file or a folder. There must be nothing under the new name.
        void Move(string from, string to)
        {
            from = Full(from).TrimEnd('\\'); to = Full(to).TrimEnd('\\');
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            if (Directory.Exists(from)) Directory.Move(from, to); else File.Move(from, to);
            moves.Add(new[] { from, to });
            foreach (var f in ours.Where(f => Under(f, from)).ToList()) { ours.Remove(f); ours.Add(to + f.Substring(from.Length)); }
        }

        void Write(string rel, byte[] data)
        {
            var path = Full(rel);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (File.Exists(path)) Keep(rel);
            var tmp = path + ".launcher-new";
            File.WriteAllBytes(tmp, data);
            try
            {
                if (!File.Exists(path)) File.Move(tmp, path);
                else
                    try { File.Replace(tmp, path, null); }
                    catch (IOException) { File.Copy(tmp, path, true); File.Delete(tmp); } // not every drive can swap files
            }
            catch { File.Delete(tmp); throw; }
            ours.Add(path);
            App.Log("写入 {0}", rel);
        }

        void MoveToBackup(string rel)
        {
            if (!Has(rel)) return;
            Keep(rel);
            File.Delete(Full(rel));
            ours.Remove(Full(rel));
            App.Log("移到备份 {0}", rel);
        }
        void MoveAllToBackup(string dir)
        {
            if (!Directory.Exists(Full(dir))) return;
            foreach (var f in FilesUnder(dir).ToList()) MoveToBackup(dir.TrimEnd('/') + "/" + f);
            RemoveEmpty(Full(dir));
        }

        void InstallRuntime(bool replace)
        {
            foreach (var f in RuntimeFiles().ToList())
                if (!Has(f) || replace && !Same(f) && !UserLists.Contains(f, StringComparer.OrdinalIgnoreCase)) Write(f, Payload.Files[f]);
        }

        // Brings UE4SS in place: adds what is missing, replaces an older build by ours and clears a second copy away.
        // swap: true replaces every build but ours, false keeps the one that is there, null decides by its age and by what the C++ mods need.
        public List<string> Prepare(bool? swap)
        {
            var done = new List<string>();
            if (Unhooked) { Hook(true); done.Add(L.T("已启用 UE4SS")); }
            var st = Runtime();
            if (st == RuntimeState.Older && swap == null) swap = NeedPresent().Count == 0;
            if ((st == RuntimeState.Older || st == RuntimeState.Newer || st == RuntimeState.Unknown) && swap == true) { InstallRuntime(true); done.Add(L.T(st == RuntimeState.Older ? "已把 UE4SS 更新到 v4.0.0" : "已换成 UE4SS v4.0.0")); }
            else if (st == RuntimeState.Older || st == RuntimeState.Unknown) return done; // it stays as it is, wherever it lies
            else if (st == RuntimeState.Missing || st == RuntimeState.Broken) { InstallRuntime(false); done.Add(L.T(st == RuntimeState.Missing ? "已安装 UE4SS" : "已补全 UE4SS")); }
            else foreach (var f in RuntimeFiles().Where(f => In("shared/", f) && !Has(f)).ToList()) Write(f, Payload.Files[f]); // libraries that mods count on
            if (!HasSpare()) return done;
            var twice = new List<string>();
            var found = Tidy(twice);
            done.Add(found.Count == 0 ? L.T("已清理重复的 UE4SS") : L.T("已清理重复的 UE4SS，里面的 {0} 已移到正确的位置", L.List(found)));
            if (twice.Count > 0) done.Add(L.T("{0} 有两份，保留了正在用的，另一份在备份里", L.List(twice)));
            return done;
        }

        // Takes the player's mods out of a second UE4SS and moves the rest of it to the backup. twice: gets the mods that the first one has as well
        List<string> Tidy(List<string> twice)
        {
            var found = new List<string>();
            foreach (var at in Spare.Where(IsSpare).ToList())
            {
                var list = new ModList(Has(at + "Mods/mods.txt") ? Bytes(Full(at + "Mods/mods.txt")) : new byte[0]);
                foreach (var name in ModFolders(at + "Mods").Select(d => d.Name).ToList())
                {
                    if (Directory.Exists(FolderOf(name))) { twice.Add(name); continue; }
                    Move(at + "Mods/" + name, ModsRel + name);
                    App.Log("移动 {0}", at + "Mods/" + name);
                    if (list.On(Stem(name))) SetEnabled(name, true);
                    found.Add(name);
                }
                if (at != "") { MoveAllToBackup(at); MoveToBackup("ue4ss/" + Loader); continue; }
                foreach (var f in new[] { "UE4SS.dll", "UE4SS-settings.ini", "UE4SS.log" }) MoveToBackup(f);
                MoveAllToBackup("Mods");
            }
            return found;
        }

        // Returns whether it has got back the settings it had before it was uninstalled.
        public bool InstallMod(string id)
        {
            var own = OwnBuiltIn(id);
            var files = Payload.Files.Where(f => In(id + "/", f.Key)).ToDictionary(f => f.Key.Substring((ModsRel + id + "/").Length), f => f.Value, StringComparer.OrdinalIgnoreCase);
            var before = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            MakeRoom(id);
            if (!Directory.Exists(FolderOf(id))) Before(new Part { Id = id, Files = files }, Payload.MetaOf(id), before);
            foreach (var f in own.Where(Has)) Keep(f); // another version may rewrite them
            foreach (var f in ModFiles(id)) if (!Same(f)) Write(f, Payload.Files[f]);
            foreach (var f in own) if (!Has(f) && Payload.Files.ContainsKey(f)) Write(f, Payload.Files[f]);
            foreach (var n in Note.All().Where(n => n.Parts.Count == 1 && App.Same(n.Parts[0], id))) n.Delete(); // it tells about the version that was imported before
            Came.Forget(id);
            return PutBack(before);
        }

        public void SetEnabled(string id, bool on)
        {
            if (Enabled(id) == on) return;
            var list = ReadList();
            list.Set(Stem(id), on, on && ListOnly(id));
            SaveList(list);
            if (on && !Enabled(id)) Write(Flag(id), FlagText);
            if (!on) MoveToBackup(Flag(id));
            App.Log(on ? "启用 {0}" : "停用 {0}", id);
        }

        // Makes UE4SS start the mods in this order. A name that cannot stand in mods.txt stays behind the others, and a mod behind those whose files it loads.
        public void SetOrder(IEnumerable<string> ids)
        {
            var list = ReadList();
            list.Order(InTurn(ids.ToList()).Where(FitsList).Select(id => new KeyValuePair<string, bool>(Stem(id), Enabled(id))));
            SaveList(list);
            App.Log("加载顺序：{0}", L.List(InOrder()));
        }

        // Brings UE4SS and the wanted mods in place. swap: see Prepare. force also replaces versions of the mods this manager does not know.
        public List<string> Apply(ICollection<string> wanted, bool? swap, bool force)
        {
            var others = Mods().Where(m => !m.BuiltIn && NeedsUe4ss(m) && IsOn(m)).ToList();
            var done = wanted.Count > 0 || HasSpare() || others.Count > 0 ? Prepare(swap) : new List<string>(); // nothing to load, nothing to install
            if (others.Any(m => m.Parts.Any(IsLogic))) LetPaksRun();
            Point();
            var did = new List<string[]>(); // what with which mod
            var again = false;
            foreach (var id in Payload.Mods.Where(wanted.Contains))
            {
                var st = Mod(id);
                if (st == ModState.Missing || st == ModState.Broken || st == ModState.Outdated || st == ModState.Different && force)
                {
                    again |= InstallMod(id);
                    did.Add(new[] { st == ModState.Missing ? "已安装{0}" : st == ModState.Outdated ? "已更新{0}" : "已修复{0}", NameOf(id) });
                }
                if (Enabled(id)) continue;
                SetEnabled(id, true);
                if (st != ModState.Missing) did.Add(new[] { "已启用{0}", NameOf(id) });
            }
            Guard();
            done.AddRange(did.GroupBy(d => d[0]).Select(g => L.T(g.Key, L.List(g.Select(d => d[1])))));
            if (again) done.Add(L.T(Again));
            foreach (var d in done) App.Log(d);
            return done;
        }

        // Below the Workshop designs at the Jewellery Bench the game complains about every mod that the player has subscribed to, and with a dozen of them no room is left for the designs.
        // workshop.lua, the same file as in our own mods, makes one line of that. It is not one of the player's mods: it does not stand among them, and its switch is on the page with the subscriptions.
        static readonly Lazy<KeyValuePair<string, byte[]>[]> fix = new Lazy<KeyValuePair<string, byte[]>[]>(() => new[]
        {
            new KeyValuePair<string, byte[]>(ModsRel + Fix + "/Scripts/workshop.lua", Inside("workshop.lua")),
            new KeyValuePair<string, byte[]>(ModsRel + Fix + "/Scripts/main.lua", Inside("workshop-main.lua")),
            new KeyValuePair<string, byte[]>(Flag(Fix), FlagText) // the last one, so that UE4SS never starts half of it
        });
        static byte[] Inside(string name) { using (var s = App.Resource(name)) using (var ms = new MemoryStream()) { s.CopyTo(ms); return ms.ToArray(); } }
        public void Mend(bool on)
        {
            if (!on) TakeOwn(Fix, fix.Value);
            else if (Has(Dll)) PutOwn(fix.Value); // by itself it is no reason to install UE4SS
        }
        // What the manager itself puts into the game, here and in Settings.cs, and how it goes again.
        void PutOwn(IEnumerable<KeyValuePair<string, byte[]>> files) { foreach (var f in files) if (!Holds(f.Key, f.Value)) Write(f.Key, f.Value); }
        void TakeOwn(string id, IEnumerable<KeyValuePair<string, byte[]>> files)
        {
            if (!Directory.Exists(FolderOf(id))) return;
            ours.UnionWith(files.Where(f => Holds(f.Key, f.Value)).Select(f => Full(f.Key))); // nobody needs a backup of it
            Remove(id);
        }

        // The files go to the backup folder; nothing is deleted for good.
        public void Remove(string id)
        {
            var dir = FolderOf(id);
            if (Directory.Exists(dir) && (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) Directory.Delete(dir); // a link: the files behind it are not ours
            else MoveAllToBackup(ModsRel + id);
            var list = ReadList();
            list.Remove(Stem(id));
            SaveList(list);
            // what earlier releases of these two put beside them
            var pair = new[] { "StorageArranger", "FacetPlanner" };
            if (pair.Contains(id) && !pair.Any(p => Directory.Exists(FolderOf(p)))) foreach (var f in new[] { "LICENSE.txt", "README.md" }) MoveToBackup(ModsRel + "SmartSort-FacetPlanner-" + f);
            App.Log("移除 {0}", id);
        }

        // The mods that belong to this copy; all other mods and UE4SS only if wanted. One of them may belong to another copy of the manager as well, so the choice is written down.
        public void Uninstall(bool alsoOthers, bool alsoRuntime)
        {
            foreach (var id in Payload.Mods) { App.Want(id, false); Remove(id); }
            if (alsoOthers) foreach (var m in Mods()) Remove(m);
            if (alsoOthers || alsoRuntime) { Mend(false); Serve(false); }
            if (!alsoRuntime) return;
            var others = OtherMods().Count > 0; // they need their lists when UE4SS comes back
            foreach (var f in RuntimeFiles().Concat(new[] { "UE4SS.dll", "ue4ss/UE4SS.log", Loader + Off }).ToList())
                if (!others || !UserLists.Contains(f, StringComparer.OrdinalIgnoreCase)) MoveToBackup(f);
            if (alsoOthers) MoveRest("ue4ss");
            RemoveEmpty(Full("ue4ss"));
        }
        // What the mods have written there themselves, such as reports. A link leads to files that are not ours.
        void MoveRest(string dir)
        {
            if (!Directory.Exists(Full(dir)) || (File.GetAttributes(Full(dir)) & FileAttributes.ReparsePoint) != 0) return;
            foreach (var f in Directory.GetFiles(Full(dir))) MoveToBackup(dir + "/" + Path.GetFileName(f));
            foreach (var d in Directory.GetDirectories(Full(dir))) MoveRest(dir + "/" + Path.GetFileName(d));
        }

        static void RemoveEmpty(string dir)
        {
            if (!Directory.Exists(dir)) return;
            foreach (var d in Directory.GetDirectories(dir)) if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0) RemoveEmpty(d);
            if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
        }

        // ---- after the start ----

        // The enabled mods that tell in UE4SS.log when they run.
        public List<string> Reporting() { return Known.Of("ready").Select(l => l[1]).Where(id => CanStart(id) && Enabled(id)).ToList(); }
        // Which of them have done so, in a log written after the given time.
        public List<string> ReadyMods(DateTime sinceUtc)
        {
            var log = LogFile;
            if (!File.Exists(log) || File.GetLastWriteTimeUtc(log) < sinceUtc) return new List<string>();
            string text;
            try { text = Encoding.UTF8.GetString(Bytes(log)); }
            catch (IOException) { return new List<string>(); }
            return Known.Of("ready").Where(l => text.Contains("[" + l[1] + "] " + l[3])).Select(l => l[1]).ToList();
        }
    }
}
