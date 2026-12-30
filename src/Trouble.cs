using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace AbyssalLauncher
{
    // An error of a mod in the log of UE4SS.
    class Fault
    {
        public string Folder, Said;    // the folder of the mod; what is wrong, without the path of the script
        public bool Cut, Load;         // Lua has left out the beginning of the name; the mod did not start because of it
        public bool Based;             // BaseMod tells it, and calls the mod by the id in its mod.json
        public int Count = 1;
    }

    // What UE4SS wrote the last time the game ran.
    class RunLog
    {
        public DateTime From, To;
        public bool Began, Ended;      // the game got as far as running mods; it was closed in the usual way
        public string Fatal;           // why UE4SS itself did not start
        public readonly HashSet<string> Seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // the mods that UE4SS started, or found switched off
        public readonly List<Fault> Faults = new List<Fault>();
        string now;                    // the mod that is being started

        static readonly Regex time = new Regex(@"^\[(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)[.]\d+\] "), script = new Regex(@"([^\\/:""'\r\n]+)[\\/]Scripts[\\/][^:""\r\n]*?[.]lua:(\d+: .*)$", RegexOptions.IgnoreCase),
            start = new Regex(@"^(?:Starting (?:Lua|C\+\+) mod '(.+)'|Mod '(.+)' has enabled[.]txt, starting mod[.])"), off = new Regex(@"^Mod '(.+)' disabled in mods[.]txt"),
            dll = new Regex(@"^(?:Failed to load dll <.*> for mod (?<mod>.+?), (?:error|because): (?<said>.*)|Failed to load C\+\+ mod (?<mod>.+?), dlls folder must|Failed to find exported mod lifecycle functions for mod (?<mod>.+))"),
            load = new Regex(@"^(?:Error (?:loading|executing) script|Exception in load_and_execute_script|Exception during mod (?:startup|preparation)): (.*)"),
            main = new Regex(@"^(?:Failed to execute main script: |Main script 'main[.]lua' not found).*[\\/]([^\\/]+)[\\/]Scripts\b"), fatal = new Regex(@"^(?:Fatal Error: (.*)|(PS scan timed out.*))"),
            based = new Regex(@"^\[Lua\] \[BaseMod\]\[(?:(?<load>ERROR)\] \[(?<mod>[^\]]+)\] (?:.*? load failed: |.*? — (?:(?:error|missing_dependency|cycle): )?)?|WARN\] \[(?<mod>[^\]]+)\] errors: (?:gameVersion_mismatch: [^;]*; )?(?=patch_))(?<said>.*)$"),
            path = new Regex(@"(?:[A-Za-z]:(?=[\\/])|[.]{3})[^:""'\r\n]*[\\/]|[^:""'\s]*[\\/](?=[^\\/:""'\s]+[.]lua\b)"),
            elsewhere = new Regex("^(?:missing_dependency|unavailable_dependency|duplicate_id)"), // the check finds these in the mods as they are now
            next = new Regex(@"(?!^)(?=\[\d{4}-\d\d-\d\d \d\d:\d\d:\d\d[.]\d+\] )");

        public static RunLog Read(TextReader text)
        {
            var log = new RunLog();
            for (string all; (all = text.ReadLine()) != null; )
            foreach (var line in all.IndexOf("[20", Math.Min(1, all.Length), StringComparison.Ordinal) > 0 ? next.Split(all) : new[] { all }) // UE4SS does not end the line after what a mod prints
            {
                var m = time.Match(line);
                if (!m.Success) continue; // where in the script an error came from
                log.To = DateTime.ParseExact(m.Groups[1].Value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                if (log.From == default(DateTime)) log.From = log.To;
                log.Take(line.Substring(m.Length).TrimEnd());
            }
            return log;
        }

        void Take(string text)
        {
            Match m;
            if (text.StartsWith("[Lua] ", StringComparison.Ordinal)) // a mod speaks for itself, and BaseMod for those that it starts
            {
                if ((m = based.Match(text)).Success && !elsewhere.IsMatch(m.Groups["said"].Value)) Add(m.Groups["mod"].Value, path.Replace(m.Groups["said"].Value, ""), m.Groups["load"].Success, true);
                return;
            }
            if (text == "Event loop start") Began = true;
            else if (text == "Event loop end") Ended = true;
            else if ((m = start.Match(text)).Success) Seen.Add(now = m.Groups[1].Value + m.Groups[2].Value);
            else if ((m = off.Match(text)).Success) Seen.Add(m.Groups[1].Value);
            else if ((m = dll.Match(text)).Success) Add(m.Groups["mod"].Value, m.Groups["said"].Value, true);
            else if ((m = fatal.Match(text)).Success) Fatal = m.Groups[1].Value + m.Groups[2].Value;
            else if ((m = load.Match(text)).Success) { if (!At(text, true) && now != null) Add(now, m.Groups[1].Value, true); }
            else if ((m = main.Match(text)).Success) { if (!Faults.Any(f => f.Load && App.Same(f.Folder, m.Groups[1].Value))) Add(m.Groups[1].Value, "", true); }
            else if (text.IndexOf(".lua:", StringComparison.OrdinalIgnoreCase) >= 0) At(text, false);
        }
        bool At(string text, bool atStart)
        {
            var m = script.Match(text);
            if (m.Success) Add(m.Groups[1].Value, m.Groups[2].Value, atStart);
            return m.Success;
        }
        void Add(string folder, string said, bool atStart, bool byBaseMod = false)
        {
            folder = folder.Trim();
            var cut = folder.StartsWith("...", StringComparison.Ordinal);
            if (cut) folder = folder.Substring(3);
            if (folder == "") return;
            var same = Faults.FirstOrDefault(f => f.Load == atStart && App.Same(f.Folder, folder));
            if (same == null) Faults.Add(new Fault { Folder = folder, Said = said, Cut = cut, Load = atStart, Based = byBaseMod }); else same.Count++;
        }
    }

    // A crash record of the game. It also holds names and numbers of the player and the computer. Nothing but what stands here is read from it, and none of that leaves the window.
    class CrashRecord
    {
        public string Name;
        public DateTime Time;
        public bool Memory, Graphics;  // there was not enough memory; the driver of the graphics card gave up
        public int Minutes;            // how long the game had run
        public List<KeyValuePair<string, ulong>> Frames = new List<KeyValuePair<string, ulong>>(); // the dlls that were running, the last one first, and where they lay
        string dump;
        Dictionary<ulong, string> files;

        static CrashRecord last;
        // The newest one; null without one.
        public static CrashRecord Last()
        {
            var dir = new DirectoryInfo(Path.Combine(App.GameData, "Crashes"));
            if (!dir.Exists) return null;
            foreach (var f in dir.GetDirectories("UECC-*").Select(d => new FileInfo(Path.Combine(d.FullName, "CrashContext.runtime-xml"))).Where(f => f.Exists && f.Length < 4000000).OrderByDescending(f => f.LastWriteTime).Take(5))
            {
                if (last != null && last.Name == f.Directory.Name && last.Time == f.LastWriteTime) return last;
                try
                {
                    var c = Read(f);
                    if (c != null) return last = c;
                }
                catch (XmlException) { } // not written to the end
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return null;
        }

        static CrashRecord Read(FileInfo f)
        {
            var xml = new XmlDocument { XmlResolver = null };
            using (var s = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CheckCharacters = false })) xml.Load(r);
            Func<string, string> said = n => { var x = xml.SelectSingleNode("/FGenericCrashContext/RuntimeProperties/" + n); return x == null ? "" : x.InnerText.Trim(); };
            if (App.Same(said("IsEnsure"), "true")) return null; // the game went on
            string kind = said("CrashType"), text = said("ErrorMessage");
            int seconds;
            int.TryParse(said("SecondsSinceStart"), out seconds);
            var c = new CrashRecord { Name = f.Directory.Name, Time = f.LastWriteTime, Minutes = seconds / 60, dump = Path.Combine(f.DirectoryName, "UEMinidump.dmp"),
                Memory = kind == "OutOfMemory" || Regex.IsMatch(text, "out of (video )?memory", RegexOptions.IgnoreCase), Graphics = kind == "GPUCrash" || Regex.IsMatch(text, "D3D device|DXGI_ERROR|GPU crash", RegexOptions.IgnoreCase) };
            foreach (Match m in Regex.Matches(said("PCallStack"), @"^[ \t]*(\S.*?)[ \t]+0x([0-9a-fA-F]{1,16}) \+ [0-9a-fA-F]+", RegexOptions.Multiline))
                c.Frames.Add(new KeyValuePair<string, ulong>(m.Groups[1].Value, ulong.Parse(m.Groups[2].Value, NumberStyles.HexNumber)));
            return c;
        }

        // The file of a dll: many mods call theirs main.dll, so the name alone does not tell. null when the record does not say.
        public string FileAt(ulong address)
        {
            if (files == null) files = Files(dump);
            string file;
            return files.TryGetValue(address, out file) ? file : null;
        }

        // The list of dlls in a minidump, see MINIDUMP_MODULE_LIST.
        static Dictionary<ulong, string> Files(string dump)
        {
            var all = new Dictionary<ulong, string>();
            if (!File.Exists(dump)) return all;
            try
            {
                using (var s = new FileStream(dump, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new BinaryReader(s))
                {
                    if (r.ReadUInt32() != 0x504D444D) return all; // MDMP
                    r.ReadUInt32();
                    var streams = Math.Min(r.ReadUInt32(), 100);
                    s.Position = r.ReadUInt32();
                    uint at = 0;
                    for (var i = 0; i < streams; i++) { var kind = r.ReadUInt32(); r.ReadUInt32(); var where = r.ReadUInt32(); if (kind == 4) at = where; }
                    if (at == 0) return all;
                    s.Position = at;
                    var count = Math.Min(r.ReadUInt32(), 4000);
                    for (var i = 0; i < count; i++)
                    {
                        s.Position = at + 4 + i * 108L;
                        var address = r.ReadUInt64();
                        s.Position += 12;
                        s.Position = r.ReadUInt32();
                        var length = r.ReadInt32();
                        if (length > 0 && length < 4000) all[address] = Encoding.Unicode.GetString(r.ReadBytes(length));
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return all;
        }
    }

    partial class Engine
    {
        public string LogFile { get { return Full("ue4ss/UE4SS.log"); } }
        // null when UE4SS has never run
        public RunLog LastLog()
        {
            var f = new FileInfo(LogFile);
            if (!f.Exists || f.Length == 0) return null;
            return Once("log", new[] { f }, () => { using (var r = new StreamReader(Shared(f.FullName), Encoding.UTF8)) return RunLog.Read(r); });
        }

        // Has a mod been installed anew or switched on since then? Then what the log says about it is out of date.
        public bool ChangedSince(Mod m, DateTime time)
        {
            var files = m.Parts.Where(p => KindOf(p) == Kind.Ue4ss).SelectMany(p => new[] { List, Flag(p) }).Concat(m.Parts.Where(p => KindOf(p) != Kind.Loader).SelectMany(p => FilesOf(p, m.Note)).Where(IsCode));
            return files.Any(f => Has(f) && (File.GetLastWriteTime(Full(f)) > time || File.GetCreationTime(Full(f)) > time));
        }

        // The mod that a file belongs to.
        public Mod OwnerOf(string file, List<Mod> mods)
        {
            var top = Win64.TrimEnd('\\') + "\\";
            if (file == null || !file.StartsWith(top, StringComparison.OrdinalIgnoreCase)) return null;
            var rel = file.Substring(top.Length).Replace('\\', '/');
            return mods.FirstOrDefault(m => m.Parts.Any(p => KindOf(p) != Kind.Loader && FilesOf(p, m.Note).Contains(rel, StringComparer.OrdinalIgnoreCase)));
        }

        // Takes UE4SS out of the game for a while, or puts it back: the game loads it through this dll.
        public bool Unhooked { get { return Has(Loader + Off) && !Has(Loader); } }
        public bool CanUnhook { get { return Has(Loader) && !StrangeLoader(); } }
        public void Hook(bool on)
        {
            if (on && Unhooked) Move(Loader + Off, Loader);
            if (on || !CanUnhook) return;
            MoveToBackup(Loader + Off);
            Move(Loader, Loader + Off);
        }
    }

    // How the mods get on while the game starts, by their ids.
    class Launch
    {
        public bool Dead;              // UE4SS itself did not start
        public readonly List<string> Fine = new List<string>(), Failed = new List<string>(), Late = new List<string>(); // Late: the log does not tell yet
    }

    // What the last run of the game tells about the mods.
    static class Trouble
    {
        // What the log of UE4SS tells about the mods that are on, once the game was started at the given time. UE4SS has been through all of its mods when its event loop starts.
        public static Launch Started(Engine e, List<Mod> on, DateTime sinceUtc)
        {
            var now = new Launch();
            RunLog log = null;
            try { if (File.Exists(e.LogFile) && File.GetLastWriteTimeUtc(e.LogFile) >= sinceUtc) using (var r = new StreamReader(Engine.Shared(e.LogFile), Encoding.UTF8)) log = RunLog.Read(r); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            now.Dead = log != null && log.Fatal != null;
            List<string> tell = e.Reporting(), told = log == null ? new List<string>() : e.ReadyMods(sinceUtc);
            foreach (var m in on)
            {
                bool its = Engine.KindOf(m.Id) == Kind.Ue4ss && e.CanStart(m.Id), all = log != null && log.Began;
                if (log != null && log.Faults.Any(f => f.Load && Owner(e, f, on) == m) || its && all && !Named(log, m)) now.Failed.Add(m.Id);
                else if (its) (told.Contains(m.Id) || all && !tell.Contains(m.Id) ? now.Fine : now.Late).Add(m.Id);
            }
            return now;
        }
        // UE4SS names each mod that it finds.
        static bool Named(RunLog log, Mod m) { return log.Seen.Contains(Engine.Stem(m.Id)) || log.Seen.Contains(m.Id); }

        // every: all mods, also those that are off. running: the game runs, so its log is not finished
        public static List<Finding> LastRun(Engine e, List<Mod> every, bool running)
        {
            var found = new List<Finding>();
            var on = every.Where(e.IsOn).ToList();
            var log = e.LastLog();
            if (log != null)
            {
                if (log.Fatal != null && on.Any(e.NeedsUe4ss)) found.Add(new Finding { What = "UE4SS " + Bare(log.Fatal), Title = L.T("UE4SS 上次没有启动成功"), Said = log.Fatal,
                    Text = L.T("所以需要它的模组都不会起作用。这种情况常见于游戏更新以后：管理器带的 UE4SS 还不认识新版本。看看管理器有没有新版本；想先玩，就停用全部模组。") });
                foreach (var g in log.Faults.Select(f => new { Fault = f, Mod = Owner(e, f, on) }).Where(f => f.Mod != null && !e.ChangedSince(f.Mod, log.To)).GroupBy(f => f.Mod))
                {
                    var worst = g.OrderBy(f => f.Fault.Load ? 0 : 1).First().Fault;
                    var name = Check.Name(g.Key);
                    var f1 = new Finding { What = (worst.Load ? "load " : "fault ") + Bare(worst.Said), Serious = worst.Load, Mods = { g.Key.Id }, Said = worst.Said, Again = worst.Load && Broken(worst.Said) ? g.Key.Id : null };
                    f1.Title = worst.Load ? L.T("{0} 上次没有加载成功", name) : L.T(worst.Count == 1 ? "{0} 上次运行时报错" : "{0} 上次运行时报错 {1} 次", name, worst.Count);
                    f1.Text = (worst.Load ? "" : L.T("如果它一切正常，可以不管。") + L.Space) + Plain(worst.Said) + (worst.Said == "" ? "" : "\n" + L.T("日志里写的是：{0}", worst.Said));
                    if (worst.Load) f1.Notes[g.Key.Id] = L.T("上次没有加载成功");
                    found.Add(f1);
                }
                if (log.Began && log.Fatal == null)
                    foreach (var m in on.Where(m => Engine.KindOf(m.Id) == Kind.Ue4ss && e.CanStart(m.Id) && !Named(log, m) && !log.Faults.Any(f => Owner(e, f, on) == m) && !e.ChangedSince(m, log.From)))
                        found.Add(new Finding { What = "not loaded", Title = L.T("上次启动时没有加载 {0}", Check.Name(m)), Text = L.T("UE4SS 的日志里没有它的名字。先停用再启用一次，还不行就重新导入。"), Mods = { m.Id }, Again = m.Id, Notes = { { m.Id, L.T("上次没有加载") } } });
            }
            if (!running) Crashed(e, every, log, found);
            return found;
        }

        static void Crashed(Engine e, List<Mod> every, RunLog log, List<Finding> found)
        {
            var c = CrashRecord.Last();
            if (c != null && (log == null ? c.Time < DateTime.Now.AddDays(-2) : c.Time < log.From)) c = null; // the game has run again since
            if (c != null && c.Name == App.Chosen("Crash")) return; // the player has seen it
            if (c == null)
            {
                if (log == null || !log.Began || log.Ended || App.Chosen("Crash") == Mark(log)) return;
                found.Add(new Finding { What = "crash " + Mark(log), Serious = false, Crash = Mark(log), Title = L.T("游戏上次没有正常退出"), Text = L.T("日志没有写完。如果是你自己强行关掉的，可以不管。如果是闪退，可以逐个排查是哪个模组。") });
                return;
            }
            Mod owner = null;
            var top = true;
            foreach (var f in c.Frames.Take(60))
            {
                owner = e.OwnerOf(c.FileAt(f.Value), every);
                if (owner != null) break;
                top = false;
            }
            if (owner != null && !e.IsOn(owner)) return; // it is off already
            var lua = c.Frames.Take(8).Any(f => App.Same(f.Key, "UE4SS"));
            var x = new Finding { What = "crash " + c.Name, Crash = c.Name, Title = owner != null ? L.T("游戏上次闪退了，可能是 {0}", Check.Name(owner)) : L.T("游戏上次闪退了") };
            x.Text = L.T(c.Minutes < 2 ? "刚启动就闪退了。" : "玩了 {0} 分钟后闪退。", c.Minutes) + L.Space
                + (owner != null ? L.T(top ? "闪退就发生在 {0} 的代码里。先停用它试试。" : "闪退时 {0} 的代码正在运行。先停用它试试。", Check.Name(owner))
                : c.Memory ? L.T("记录里写着内存或显存不够，不一定是模组的问题。关掉别的程序，或者调低画质再试。")
                : c.Graphics ? L.T("记录里写着显卡没有响应，不一定是模组的问题。更新显卡驱动，或者调低画质再试。")
                : lua ? L.T("当时正在运行某个 Lua 模组的代码，但是记录里没有写是哪一个。") : L.T("记录里没有看到模组的代码，也可能和模组无关。"));
            if (owner != null) { x.Mods.Add(owner.Id); x.Notes[owner.Id] = L.T("上次闪退时正在运行"); }
            found.Add(x);
        }
        // The player knows about it now.
        public static void Seen(Engine e)
        {
            var c = CrashRecord.Last();
            var log = e.LastLog();
            if (c != null && (log == null || c.Time >= log.From)) App.Choose("Crash", c.Name); else if (log != null) App.Choose("Crash", Mark(log));
        }
        // An error without its numbers: the line, an address and the like are others when the mod has a new version or the game runs again.
        static string Bare(string said) { return Regex.Replace(said, "0x[0-9A-Fa-f]+|[0-9A-Fa-f]{8,}|[0-9]+", "#"); }
        static string Mark(RunLog log) { return "log-" + log.From.ToString("yyyyMMddHHmmss"); }

        static Mod Owner(Engine e, Fault f, List<Mod> mods)
        {
            Func<string, bool> its = n => f.Cut ? n.EndsWith(f.Folder, StringComparison.OrdinalIgnoreCase) : App.Same(n, f.Folder) || App.Same(Engine.Stem(n), f.Folder);
            var fit = mods.Where(m => m.Parts.Any(p => f.Based ? Engine.KindOf(p) == Kind.BaseMod && (e.IdInGame(p) == f.Folder || App.Same(Engine.Bare(p), f.Folder)) : (Engine.KindOf(p) == Kind.Ue4ss || Engine.KindOf(p) == Kind.BaseMod) && its(Engine.Bare(p)))).ToList();
            return fit.Count == 1 ? fit[0] : null;
        }

        // Can the script itself not be read?
        static bool Broken(string said) { return said == "" || Regex.IsMatch(said, "^(?:invalid_|missing_manifest|missing_entry|entry_load_error)") || Regex.IsMatch(said, @"\b(near|expected|malformed|unfinished|truncated|bad binary format)\b") && !said.Contains("bad argument"); }

        // The usual errors for somebody who does not write mods.
        static string Plain(string said)
        {
            var m = Regex.Match(said, "module '([^']+)' not found");
            if (m.Success) return L.T("它需要的 {0} 没有装。看看它的下载页面要求什么，把那个压缩包也导入。", m.Groups[1].Value);
            if (Broken(said)) return L.T("它的脚本读不出来，可能下载时坏了。重新下载，再导入一次。");
            if (Regex.IsMatch(said, @"attempt to |nil value|UObject|UFunction|bad argument")) return L.T("它要用的东西在游戏里没有找到，多半是还没有适配现在的游戏版本。看看作者有没有更新。");
            // what BaseMod says begins with a word of its own: entry_runtime_error
            if (!Regex.IsMatch(said, "^[a-z]+(?:_[a-z]+)+") && (!said.Contains(": ") || said.Contains("0x"))) return L.T("它的 dll 加载不了，可能缺少别的前置，也可能不支持现在的 UE4SS。看看它的下载页面要求什么。");
            return L.T("可以把这条告诉它的作者。");
        }
    }

    // Finds the mod behind a problem. The mods that were on stand in a row, each behind those that it needs, and UE4SS in front of them all.
    // With the first Good of them on the game is all right, with the first Bad of them it is not; each try halves what lies between. What is found
    // is the mod with which the trouble begins, also when it takes another one in front of it to cause it.
    class Hunt
    {
        public const string Ue4ss = "*";
        public List<string> Row;
        public int Good = -1, Bad, Now, Tries = 1; // Good is -1 as long as it is not certain that the game runs without mods
        public DateTime Since;                     // when the mods were switched for this try

        public bool Over { get { return Bad - Good == 1; } }
        public string Guilty { get { return Bad == 0 ? null : Row[Bad - 1]; } } // null: it is not the mods. Only when it is over
        public int Left { get { return (int)Math.Ceiling(Math.Log(Math.Max(1, Bad - Good), 2)); } } // how many tries at most

        public Hunt(IEnumerable<string> row) { Row = row.ToList(); Bad = Row.Count; Next(); }
        Hunt() { }
        void Next() { Now = (Good + Bad + 1) / 2; Since = DateTime.Now; }
        // The player has tried the mods that are on now.
        public void Tell(bool fine) { if (fine) Good = Now; else Bad = Now; if (Over) return; Tries++; Next(); }

        // Each mod behind the mods that it needs.
        public static List<string> Sort(Engine e, List<Mod> mods)
        {
            var row = new List<string>();
            var left = mods.ToList();

            while (left.Count > 0)
            {
                var m = left.FirstOrDefault(x => !left.Any(o => o != x && Check.NeedsIt(e, x, o))) ?? left[0];
                row.Add(m.Id);
                left.Remove(m);
            }
            if (e.CanUnhook) row.Insert(0, Ue4ss);
            return row;
        }

        // It is written down, as the player may close the manager while trying.
        public static Hunt Saved
        {
            get
            {
                var said = (App.Chosen("Hunt") ?? "").Split('|');
                int n;
                long since;
                if (said.Length < 7 || !said.Take(4).All(s => int.TryParse(s, out n)) || !long.TryParse(said[4], out since)) return null;
                var h = new Hunt { Good = int.Parse(said[0]), Bad = int.Parse(said[1]), Now = int.Parse(said[2]), Tries = int.Parse(said[3]), Since = new DateTime(since), Row = said.Skip(6).ToList() };
                return h.Good < -1 || h.Bad > h.Row.Count || h.Good >= h.Bad || h.Now < 0 || h.Now > h.Row.Count ? null : h;
            }
            set { App.Choose("Hunt", value == null ? null : string.Join("|", new[] { value.Good, value.Bad, value.Now, value.Tries }) + "|" + value.Since.Ticks + "||" + string.Join("|", value.Row)); }
        }
    }
}
