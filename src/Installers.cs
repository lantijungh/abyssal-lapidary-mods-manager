using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AbyssalLauncher
{
    // A program that came with a mod and puts it into the game by itself. The manager starts one only after the player has asked for it and has read what it is.
    class Installer
    {
        public string[] Way;  // a file or a folder on this computer, then what lies in it: an archive in the folder, the program in that archive
        public Item Item;     // the item of the Workshop it lies in
        public bool Named;    // known.txt says that this is the one

        const RegexOptions I = RegexOptions.IgnoreCase;
        static readonly Regex Runs = new Regex(@"\.(exe|msi|bat|cmd|ps1)$", I),
            Puts = new Regex(@"setup|install|安装|安裝|설치|установ", I),
            Takes = new Regex(@"unins(t(all(er)?)?|\d+)?|卸载|卸載|解除安[装裝]|移除|remover?|제거|삭제|удал", I),
            Other = new Regex(@"^(AbyssalLapidaryModsManager|GCMC|vc_?redist|dotnet|windowsdesktop|dxsetup|7za?\.|unrar|crashpad|UnityCrash)", I); // the game, this manager, and what many programs bring along

        public static bool Is(string name) { return Runs.IsMatch(name); }
        static bool IsScript(string name) { return name.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase); }
        static string Last(string path) { return path.Split('\\', '/').Last(); }
        public string Name { get { return Last(Way.Last()); } }
        // Where it lies in what the player has.
        public string At { get { return Way.Length == 1 ? Name : string.Join("\\", Way.Skip(1)).Replace('/', '\\'); } }
        // The same with the name of what the player has, for a list of several.
        public string From { get { return Way.Length == 1 ? Name : Last(Way[0]) + "\\" + At; } }
        // Is it certain that it installs something? By its name; another one can be a tool.
        public bool Sure { get { return Named || Puts.IsMatch(Takes.Replace(Name, "")); } }
        int Depth { get { return Way.Skip(1).Sum(w => w.Count(c => c == '/') + 1); } }

        // Those that can be the installer: by their names, and those on top before those in folders. More than one when nobody can tell.
        public static List<Installer> Likely(IEnumerable<Installer> all)
        {
            var those = all.Where(p => !Other.IsMatch(p.Name) && (p.Sure || !Takes.IsMatch(p.Name))).ToList();
            if (those.Any(p => p.Named)) those.RemoveAll(p => !p.Named);
            if (those.Any(p => !IsScript(p.Name))) those.RemoveAll(p => IsScript(p.Name)); // the others start it, or do without it
            if (those.Any(p => p.Sure)) those.RemoveAll(p => !p.Sure);
            return those.Where(p => p.Depth == those.Min(o => o.Depth)).OrderBy(p => p.At, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // Its own name, then that of the archive it lies in.
        IEnumerable<string> Names { get { return Enumerable.Reverse(Way).Take(Item == null ? Way.Length : Way.Length - 1).Select(Last).Select(n => Regex.Replace(n, @"\.\w{2,4}$", "")); } }
        // The version in these names. A number without a v can be the version of the game, except behind the word for an installer.
        public string Version
        {
            get
            {
                return Names.Select(n => Regex.Match(n, @"(?<![a-z\d.])v(\d+(\.\d+)+)", I).Groups[1].Value).Concat(Names.Select(n => Regex.Match(n, @"(?:setup|install(?:er)?|安装(?:程序|器|包)?)[-_ ]*(\d+(\.\d+)+)", I).Groups[1].Value)).FirstOrDefault(v => v != "") ?? "";
            }
        }
        // Is it named after this mod? AbyssalTeaCollection-Setup-1.0.2.exe brings AbyssalTeaCollection.
        public bool IsFor(string part)
        {
            Func<string, string> plain = n => Regex.Replace(Regex.Replace(n, "_P$", "", I), @"[\s._-]", "").ToLowerInvariant();
            var its = plain(Engine.Bare(part));
            return its.Length > 4 && Names.Any(n => Regex.IsMatch(plain(n), "^" + Regex.Escape(its) + @"(v?\d|setup|install|安装|$)|(安装程序|安装器|安装|setup|installer|install)" + Regex.Escape(its) + @"(v?\d|setup|$)"));
        }

        // ---- running it ----

        static string Folder { get { return Path.Combine(App.DataDir, "installers"); } }
        public static string NewFolder() { return Directory.CreateDirectory(App.NewFolder(Folder)).FullName; }
        // Clears away what earlier ones needed, except for one that still runs.
        public static void Tidy()
        {
            if (!Directory.Exists(Folder)) return;
            foreach (var dir in new DirectoryInfo(Folder).GetDirectories())
                try
                {
                    foreach (var f in dir.GetFiles("*.exe", SearchOption.AllDirectories)) using (f.Open(FileMode.Open, FileAccess.Read, FileShare.None)) { } // not while it runs
                    if (!dir.Name.EndsWith("-old", StringComparison.Ordinal)) dir.MoveTo(dir.FullName + "-old"); // nor while a script works in there
                    Package.Clear(dir);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
        }

        // The program as a file on this computer. An archive is unpacked with everything that lies beside the program. why: what is wrong with an archive that cannot be opened
        public string Ready(out string why)
        {
            why = null;
            var at = Way[0];
            foreach (var w in Way.Skip(1))
            {
                if (!Directory.Exists(at))
                {
                    string to;
                    var zone = Zone.Of(at);
                    var wrong = Package.Unpack(at, NewFolder(), out to);
                    if (wrong != null) { why = L.T(wrong, Last(at)); return null; }
                    // Windows warns of programs that came from the internet, and it can still do so with those out of an archive
                    if (zone > 2) foreach (var f in Directory.GetFiles(to, "*", SearchOption.AllDirectories)) Zone.Put(f, zone);
                    at = to;
                }
                at = Path.Combine(at, w.Replace('/', '\\'));
            }
            if (!File.Exists(at)) throw new FileNotFoundException(L.T("找不到 {0}", Last(at)));
            return at;
        }

        // As if the player had double-clicked it, and a PowerShell script as with "Run with PowerShell" in its menu: Windows asks what it wants to ask. null when it does not tell which process it is.
        public static Process Run(string file)
        {
            var how = new ProcessStartInfo(file) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(file) };
            if (IsScript(file)) how.Verb = "Windows.PowerShell.Run";
            return Process.Start(how);
        }

        // The note of Windows on a file about where it came from: 3 is the internet.
        public static class Zone
        {
            [ComImport, Guid("0968E258-16C7-4DBA-AA86-462DD61E31A3")] class PersistentZoneIdentifier { }
            [ComImport, Guid("CD45F185-1B21-48E2-967B-EAD743A8914E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IZoneIdentifier { int GetId(); void SetId(int zone); }

            // 0 when there is none.
            public static int Of(string file)
            {
                try { var z = new PersistentZoneIdentifier(); ((IPersistFile)z).Load(file, 0); return ((IZoneIdentifier)z).GetId(); }
                catch (IOException) { return 0; }
                catch (COMException) { return 0; }
                catch (UnauthorizedAccessException) { return 0; }
            }
            public static void Put(string file, int zone)
            {
                try { var z = new PersistentZoneIdentifier(); ((IZoneIdentifier)z).SetId(zone); ((IPersistFile)z).Save(file, true); }
                catch (IOException) { } // the drive cannot keep one
                catch (COMException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    partial class Engine
    {
        // ---- mods that only their own installer puts into the game ----

        // The text of known.txt for a mod that does not run with what an import can put in place; null for all others.
        static string ByHand(string id) { var hand = Known.Of("hand").FirstOrDefault(l => Same(l[1], id)); return hand == null ? null : hand[3]; }
        // Has a package nothing but such mods, or none at all?
        public static bool IsByHand(Package p) { return p.Mods.All(m => ByHand(m.Id) != null); }

        // The installed mod that one of these programs has put there: the manager has written it down, known.txt knows it, or their names tell. null when there is none
        public Mod MadeBy(List<Installer> programs, List<Mod> all)
        {
            var item = programs.Select(p => p.Item).FirstOrDefault(i => i != null);
            var own = item == null ? null : Known.Of("own").FirstOrDefault(l => l[2] == item.Id);
            return (own == null ? null : all.FirstOrDefault(m => Known.Means(own[1], m.Id))) ?? (item == null ? null : all.FirstOrDefault(m => m.Note != null && m.Note.Item == item.Id))
                ?? all.FirstOrDefault(m => !m.BuiltIn && (item == null || m.Note == null || m.Note.Item == "") && (item != null && Same(m.Id, item.Folder) || m.Parts.Any(p => programs.Any(x => x.IsFor(p)))));
        }

        // An item with nothing to import, but with a program that the player can run. old: the mod it has put into the game
        Held Told(Item item, List<Installer> programs, Mod old)
        {
            if (old == null) return new Held { Item = item, Programs = programs, Why = L.T(programs.Any(p => p.Sure) ? "要用它自带的安装程序来装。点“运行安装程序”，按它的提示装好以后，就能在这里开关和卸载" : "里面没有能直接导入的模组，只有程序。它可能是安装程序，也可能是单独的工具，先看看作者的说明") };
            return new Held { Item = item, Programs = programs, Old = old, State = IsLatest(item, programs, old) ? Fresh.Current : Fresh.Update, Why = L.T("和创意工坊里的版本不一样，要再运行一次它的安装程序") };
        }
        // Is what the installer has put into the game as new as the item?
        bool IsLatest(Item item, List<Installer> programs, Mod old)
        {
            if (old.Note != null && old.Note.Item == item.Id && item.Time <= old.Note.ItemTime) return true;
            // paks folder by folder: to ask for each file takes much longer, see Full
            var its = old.Parts.Where(p => KindOf(p) == Kind.Pak).GroupBy(Home, StringComparer.OrdinalIgnoreCase).SelectMany(g => new DirectoryInfo(Full(g.Key)).GetFiles().Where(f => g.Any(p => PakFiles.Any(e => Same(f.Name, Bare(p) + e) || Same(f.Name, Bare(p) + e + Off)))))
                .Concat(old.Parts.Where(p => KindOf(p) != Kind.Pak && KindOf(p) != Kind.Loader).SelectMany(p => FilesOf(p, old.Note)).Select(f => new FileInfo(Full(Has(f) ? f : f + Off)))).ToList();
            var same = Once("own|" + item.Stamp, item.Files.Concat(its), () =>
            {
                var makes = item.Files.Where(f => Same(f.Extension, ".delta") && f.Length < 50000000).Select(f => Makes(Bytes(f.FullName))).FirstOrDefault(m => m != null);
                if (makes == null) return "";
                var there = new DirectoryInfo(Full(Home(old.Id))).GetFiles("*", SearchOption.AllDirectories);
                return makes.All(m => there.Any(f => (Same(f.Name, m.Key) || Same(f.Name, m.Key + Off)) && m.Value == f.Length + " " + Payload.Hash(new MemoryStream(Bytes(f.FullName))))) ? "same" : "other";
            });
            if (same != "") return same == "same";
            // the names of its files have the version, or else: has it changed since they were put in?
            string brings = programs.Select(p => p.Version).Concat(item.Files.Select(f => Regex.Match(f.Name, @"(?<![a-z\d.])v(\d+(\.\d+)+)", RegexOptions.IgnoreCase).Groups[1].Value)).FirstOrDefault(v => v != "") ?? "", have = VersionOf(old);
            if (brings != "" && have != "") return !IsOlder(have, brings);
            return new DateTime(1970, 1, 1).AddSeconds(item.Time) <= its.Where(f => IsMod(f.Name)).Select(f => f.CreationTimeUtc > f.LastWriteTimeUtc ? f.CreationTimeUtc : f.LastWriteTimeUtc).DefaultIfEmpty(DateTime.MinValue).Max();
        }
        static bool IsMod(string file) { return Regex.IsMatch(file, @"\.(lua|dll|pak|utoc|ucas|asi)(\.off)?$", RegexOptions.IgnoreCase); }

        // ---- what an installer does to the game folder ----

        const long LargeCopy = 64000000, MostCopies = 600000000;

        // Every file in the game folder with its size and date. Logs do not count.
        public Dictionary<string, string> Sight()
        {
            return new DirectoryInfo(Path.GetFullPath(Root).TrimEnd('\\')).GetFiles("*", SearchOption.AllDirectories).Where(f => !Same(f.Extension, ".log")).ToDictionary(f => f.FullName, f => f.Length + " " + f.LastWriteTimeUtc.Ticks, StringComparer.OrdinalIgnoreCase);
        }

        // Copies what lies there of mods and UE4SS, as nobody knows beforehand what an installer replaces. Nothing of the game itself and no very large files.
        public string SetAside()
        {
            var to = Installer.NewFolder();
            long sum = 0;
            foreach (var f in new[] { "", Paks }.Select(d => new DirectoryInfo(Full(d).TrimEnd('\\'))).Where(d => d.Exists).SelectMany(d => d.GetFiles("*", SearchOption.AllDirectories)))
            {
                if (f.Length > LargeCopy || Same(f.Extension, ".log") || IsGamePak(Path.GetFileNameWithoutExtension(f.Name))) continue;
                if ((sum += f.Length) > MostCopies) break;
                var copy = InBackup(to, f.FullName);
                Directory.CreateDirectory(Path.GetDirectoryName(copy));
                f.CopyTo(copy);
            }
            return to;
        }

        // A program that has closed may have left another one that is still at it: waits until the folder stays as it is.
        Dictionary<string, string> SightAtRest()
        {
            var now = Sight();
            for (var n = 0; n < 20; n++)
            {
                Thread.Sleep(700);
                var next = Sight();
                if (next.Count == now.Count && next.All(f => { string was; return now.TryGetValue(f.Key, out was) && was == f.Value; })) return next;
                now = next;
            }
            return now;
        }

        // What an installer has done to the game folder. Changed: files that are new, different or no longer there
        public class Outcome { public List<string> Changed = new List<string>(), Done = new List<string>(); public List<Mod> Mods = new List<Mod>(), Gone = new List<Mod>(); }

        // After an installer has run: what it replaced goes to the backup, its mods remember where they came from, and they are switched on.
        // before, copies, had: the files, their copies and the mods from before
        public Outcome Installed(Installer by, Dictionary<string, string> before, string copies, List<Mod> had)
        {
            var o = new Outcome();
            var now = SightAtRest();
            string old;
            o.Changed.AddRange(now.Where(f => !before.TryGetValue(f.Key, out old) || old != f.Value).Select(f => f.Key).Concat(before.Keys.Where(f => !now.ContainsKey(f))).OrderBy(f => f, StringComparer.OrdinalIgnoreCase));
            if (o.Changed.Count == 0) return o;
            foreach (var f in o.Changed.Take(300)) App.Log("安装程序改了 {0}", InBackup("", f));
            foreach (var f in o.Changed) KeepOld(f, InBackup(copies, f));

            var files = new HashSet<string>(o.Changed, StringComparer.OrdinalIgnoreCase);
            var all = Mods();
            o.Gone = had.Where(m => !all.Any(n => Same(n.Id, m.Id) || n.Parts.Contains(m.Id, StringComparer.OrdinalIgnoreCase))).ToList();
            foreach (var m in o.Gone.Where(m => m.Note != null)) m.Note.Delete();
            var its = all.Where(m => m.Parts.Where(p => KindOf(p) != Kind.Loader).SelectMany(p => FilesOf(p, m.Note)).Any(f => IsMod(f) && new[] { f, f + Off }.Any(n => Has(n) && files.Contains(Full(n))))).ToList();
            foreach (var m in its.Where(m => !m.BuiltIn))
            {
                var note = m.Note ?? new Note();
                foreach (var p in m.Parts.Where(p => KindOf(p) != Kind.Loader && !note.Parts.Contains(p, StringComparer.OrdinalIgnoreCase))) note.Parts.Add(p);
                note.Version = its.Count == 1 ? by.Version : "";
                if (by.Item != null) { note.Item = by.Item.Id; note.ItemTime = by.Item.Time; note.Stays = false; }
                note.Save();
            }
            if (its.Any(NeedsUe4ss)) o.Done.AddRange(Prepare(null));
            AtOnce(() => { foreach (var m in its) { if (!IsOn(m)) Switch(m, true); LetRun(m); } });
            Guard();
            Point();
            o.Mods = Mods().Where(m => its.Any(i => Same(i.Id, m.Id))).ToList();
            if (o.Gone.Count > 0) o.Done.Insert(0, L.T("已卸载{0}", L.List(o.Gone.Select(m => m.Name))));
            if (o.Mods.Count > 0) o.Done.Insert(0, L.T("已装好{0}", L.List(o.Mods.Select(m => m.Name))));
            if (backup != null) o.Done.Add(L.T("它换掉或删掉的文件，原来的在备份里"));
            foreach (var d in o.Done) App.Log(d);
            return o;
        }
        // Puts the copy of a file that another program has replaced or deleted into the backup.
        void KeepOld(string file, string copy)
        {
            if (!File.Exists(copy) || File.Exists(file) && Equal(file, copy)) return;
            if (backup == null)
            {
                backup = App.NewFolder(App.BackupDir);
                App.Log("备份到 {0}", backup);
            }
            var to = InBackup(backup, file);
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            if (!File.Exists(to)) File.Move(copy, to);
        }
    }

    partial class Manager
    {
        Func<string, Process> runProgram; // a field for the tests, see savePath

        // Items with an installer that the player has not run or heard of yet.
        List<Held> Runnable() { var asked = Asked; return facts.Shop.Where(h => h.Mod == null && h.Old == null && h.Programs.Any(p => p.Sure) && !asked.Contains(h.Item.Id)).ToList(); }

        // Runs the installer of a mod, waits until it is done and looks at what it has put into the game.
        // programs: more than one when nobody can tell which it is. name: what they came in
        async Task RunInstaller(List<Installer> programs, string name)
        {
            var eng = engine;
            ShopPane(false);
            HaveAsked(programs.Where(p => p.Item != null).Select(p => p.Item.Id).Distinct().ToList());
            var one = programs[0];
            if (programs.Count > 1)
            {
                var which = programs.Take(8).Select(p => new Tick { Text = programs.All(o => o.Way[0] == one.Way[0]) ? p.At : p.From, On = p == one }).ToList();
                foreach (var t in which) t.Others = which;
                var choice = new Question { Title = T("运行哪一个程序？"), Buttons = new[] { "下一步", "取消" }, Ticks = which };
                choice.Text.Add(T("看不出哪一个是安装程序。拿不准的话，先看看作者的说明。"));
                if (await Ask(choice) != 0) { Say(""); return; }
                one = programs[which.FindIndex(t => t.On)];
            }
            var had = await Task.Run(() => eng.Mods());
            var old = eng.MadeBy(new List<Installer> { one }, had);
            var off = old != null && !eng.IsOn(old);

            var q = new Question { Title = T("运行“{0}”？", one.Name), Buttons = new[] { "运行", "取消" } };
            if (name != one.Name) q.Text.Add(T("它来自“{0}”。", name));
            q.Text.Add(T(one.Sure ? "这是模组作者做的程序，管理器不知道它会做什么。只运行你信任的。" : "这是别人做的程序，可能是安装程序，也可能是单独的工具。管理器不知道它会做什么，只运行你信任的。"));
            q.Text.Add(T("它会打开自己的窗口，按它的提示安装就行。要选游戏文件夹的话，选 {0}", eng.Root));
            if (off) q.Text.Add(T("{0}现在是停用的，会先启用它，这样安装程序才找得到它的文件。", old.Name));
            q.Text.AddRange(Known.Of("warn").Where(l => one.Item != null && App.Same(l[1], one.Item.Folder) || one.IsFor(l[1])).Select(l => T(l[3])));
            var tick = SaveTicks(true);
            q.Ticks.AddRange(tick);
            if (await Ask(q) != 0) { Say(""); return; }

            string file = null, wrong = null, copies = null;
            Dictionary<string, string> before = null;
            if (!await Work("正在准备安装程序…", () =>
            {
                var done = new List<string>();
                if (tick.Any(t => t.On)) done.Add(SavesDone());
                Installer.Tidy();
                file = one.Ready(out wrong);
                if (wrong != null) return done;
                if (off) eng.Switch(old, true);
                copies = eng.SetAside();
                before = eng.Sight();
                return done;
            }, "安装程序准备好了。")) return;
            if (wrong != null) { Say(L.Sentences(new[] { wrong }), Paint.Warn); return; }
            if (Game.IsRunning(eng.Root)) { Say(T("游戏正在运行。请先退出游戏，再更改模组。"), Paint.Warn); return; }

            Process program;
            try { program = runProgram(file); }
            catch (Win32Exception e)
            {
                App.Log("{0} 没有运行成功：{1}", one.Name, e.Message);
                Say(e.NativeErrorCode == 1223 ? T("没有运行它。") : L.Sentences(new[] { T("{0} 没有运行成功：{1}", one.Name, e.Message.Replace("%1", one.Name).Trim().TrimEnd((char)0x3002, '.')) }), Paint.Warn); // 1223: the player said no when Windows asked
                return;
            }
            App.Log("运行 {0}", one.Name);
            var over = new TaskCompletionSource<bool>();
            if (program != null) { var waits = Task.Run(() => { try { program.WaitForExit(); over.TrySetResult(true); } catch (Win32Exception) { } catch (InvalidOperationException) { } }); } // or else the player tells when it is done
            var wait = Ask(T("正在等“{0}”", one.Name), T("在它自己的窗口里安装。装完把它关掉，管理器就会接着检查。") + "\n" + T("装好了它却没有关掉的话，点“装好了”。"), "装好了");
            await Task.WhenAny(over.Task, wait);
            if (!wait.IsCompleted) Answer(-1);

            Engine.Outcome its = null;
            while (true)
            {
                if (!await Work("正在看它装了什么…", () => { its = eng.Installed(one, before, copies, had); return its.Done; }, "游戏文件夹没有变化。")) return;
                if (its.Changed.Count > 0) break;
                if (await Ask(T("游戏文件夹没有变化"), T("它还开着别的窗口的话，等它装完，再点“再看一次”。") + "\n" + T("也可能装到别的文件夹去了。管理器用的是 {0}", eng.Root), "再看一次", "不用了") != 0) { Say(""); break; }
            }
            var tidied = Task.Run(() => Installer.Tidy());
            if (its.Changed.Count == 0) return;
            if (its.Mods.Count == 0 && its.Gone.Count == 0) { Say(T("它改了游戏文件夹里的 {0} 个文件，但管理器认不出里面的模组。改了哪些，写在管理器自己的日志里。", its.Changed.Count), Paint.Warn); return; }
            Warn(its.Mods.Select(m => m.Id).ToList());
            if (its.Mods.Count == 1) ShowCard(its.Mods[0].Id);
        }
    }
}
