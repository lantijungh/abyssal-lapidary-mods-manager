using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace AbyssalLauncher
{
    static class App
    {
        // Two names of files or mods, which do not tell capitals apart.
        public static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        public const string SteamAppId = "3797790", TestedGame = "1.0.8", Home = "https://github.com/lantijungh/abyssal-lapidary-mods-manager";
        // The title of the window and the file with the usage text, in the order of L.Codes. A manager that is already open is found by its title, whatever its language.
        public static readonly string[] Titles = { "地渊珠宝匠 Mods Manager", "地淵珠寶匠 Mods Manager", "Abyssal Lapidary Mods Manager", "Ювелир Бездны Mods Manager", "심연의 세공사 Mods Manager", "Abyssal Lapidary Mods Manager" };
        static readonly string[] Manuals = { "使用说明.txt", "使用說明.txt", "Manual.txt", "Руководство.txt", "사용 설명서.txt", "Příručka.txt" };
        public static string Title { get { return Titles[Array.IndexOf(L.Codes, L.Code)]; } }

        public static string Version
        {
            get { var v = Assembly.GetExecutingAssembly().GetName().Version; return v.Major + "." + v.Minor + "." + v.Build; }
        }

        // Backups, log, the remembered game folder and choices. The variables are there for tests.
        public static string DataDir { get { var d = Place("ABYSSAL_LAUNCHER_DATA", "AbyssalLapidaryLauncher"); Directory.CreateDirectory(d); return d; } }
        public static string GameData { get { return Place("ABYSSAL_LAUNCHER_SAVED", @"GCMC\Saved", Wine.Local()); } }
        // The name by which a second start finds the first. Tests with a data folder of their own do not mind a manager that is open.
        public static string Single { get { return "AbyssalLapidaryModsManager" + (Environment.GetEnvironmentVariable("ABYSSAL_LAUNCHER_DATA") ?? "").Replace('\\', '/'); } }
        static string Place(string variable, string usual, string local = null)
        {
            var d = Environment.GetEnvironmentVariable(variable);
            return string.IsNullOrEmpty(d) ? Path.Combine(local ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), usual) : d;
        }
        public static string BackupDir { get { return Path.Combine(DataDir, "backup"); } }
        public static string SavesDir { get { return Path.Combine(BackupDir, "saves"); } }
        public static string LogFile { get { return Path.Combine(DataDir, "launcher.log"); } }

        public static string Exe { get { return Assembly.GetExecutingAssembly().Location; } }
        // What comes with the manager lies beside it as plain files: UE4SS, the manual, and mods if somebody has added them, see Share.cs.
        public static string Dir { get { return Path.GetDirectoryName(Exe); } }
        // Has Steam downloaded it as an item of the Workshop?
        public static bool InWorkshop { get { return Regex.IsMatch(Exe, @"\\steamapps\\workshop\\content\\" + SteamAppId + @"\\", RegexOptions.IgnoreCase); } }
        // Tests with a data folder of their own have a desktop of their own too.
        public static string Desktop
        {
            get
            {
                if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ABYSSAL_LAUNCHER_DATA"))) return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                return Directory.CreateDirectory(Path.Combine(DataDir, "desktop")).FullName;
            }
        }
        public static string BuiltInDir { get { return Path.Combine(Dir, "built-in"); } }
        public static Stream Resource(string name) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(name); }

        // The parts of each line of a text in this exe; '#' starts a comment.
        public static IEnumerable<string[]> Lines(string resource, int parts)
        {
            using (var r = new StreamReader(Resource(resource), Encoding.UTF8))
                for (string line; (line = r.ReadLine()) != null; )
                    if (line.Trim() != "" && !line.StartsWith("#")) yield return line.Trim().Split(new[] { ' ', '\t' }, parts, StringSplitOptions.RemoveEmptyEntries);
        }

        // The usage text in the language of the window. The mods that belong to this copy may add their own.
        public static string WriteManual()
        {
            var names = L.Order.Select(c => c == "zh" ? "manual.txt" : "manual-" + c + ".txt").ToList();
            var p = Path.Combine(DataDir, Manuals[Array.IndexOf(L.Codes, L.Code)]);
            var its = Payload.Mods.Select(id => names.Select(n => Payload.Of(id, n)).FirstOrDefault(b => b != null)).Where(b => b != null);
            using (var r = new StreamReader(Resource(names[0]), Encoding.UTF8))
                File.WriteAllText(p, r.ReadToEnd() + string.Concat(its.Select(b => "\r\n\r\n" + Meta.Text(b).Replace("\r\n", "\n").Replace("\n", "\r\n"))), new UTF8Encoding(true));
            return p;
        }

        // The text of a file that another program may be using at this moment.
        public static string Text(string path) { return Patiently(() => { using (var r = new StreamReader(Engine.Shared(path), Encoding.UTF8)) return r.ReadToEnd(); }); }
        // Steam or an antivirus program can keep a file for a moment.
        static T Patiently<T>(Func<T> act)
        {
            for (int n = 0; ; n++)
            {
                try { return act(); }
                catch (IOException) { if (n == 9) throw; }
                catch (UnauthorizedAccessException) { if (n == 9) throw; }
                Thread.Sleep(50);
            }
        }

        public static void Log(string line, params object[] with)
        {
            try { File.AppendAllText(LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss  ") + Logs.Nameless(L.T(line, with), null) + Environment.NewLine, new UTF8Encoding(false)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // The backups, the newest first; the copies of the saves lie beside them.
        public static IEnumerable<string> Backups()
        {
            if (!Directory.Exists(BackupDir)) return new string[0];
            return Directory.GetDirectories(BackupDir).Where(d => Regex.IsMatch(Path.GetFileName(d), @"^\d{8}-\d{6}"))
                .OrderByDescending(d => Path.GetFileName(d).Substring(0, 15), StringComparer.Ordinal).ThenByDescending(d => d.Length).ThenByDescending(d => d, StringComparer.Ordinal);
        }

        // A folder name with the time in it that is not taken yet.
        public static string NewFolder(string parent)
        {
            var name = Path.Combine(parent, DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            var free = name;
            for (int i = 2; Directory.Exists(free); i++) free = name + "-" + i;
            return free;
        }

        public static bool HasSaves { get { var d = Path.Combine(GameData, "SaveGames"); return Directory.Exists(d) && Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Any(); } }

        // Copies the save files; the originals are only read. Returns the copy, or null when there are no saves. Saves that have not changed since the last copy are not copied again.
        public static string CopySaves()
        {
            var from = GameData;
            var saves = Path.Combine(from, "SaveGames");
            if (!Directory.Exists(saves)) return null;
            var files = Directory.GetFiles(saves, "*", SearchOption.AllDirectories).ToList();
            if (files.Count == 0) return null;
            files.AddRange(Directory.GetFiles(from, "DA_GuestHistory*.txt")); // the pack keeps its story here and asks to copy it with the saves
            Func<string, List<string>> look = dir => new DirectoryInfo(dir).GetFiles("*", SearchOption.AllDirectories).Select(f => f.FullName.Substring(dir.Length + 1) + "|" + f.Length + "|" + f.LastWriteTimeUtc.Ticks).OrderBy(f => f, StringComparer.Ordinal).ToList();
            var now = files.Select(f => new FileInfo(f)).Select(f => f.FullName.Substring(from.Length).TrimStart('\\') + "|" + f.Length + "|" + f.LastWriteTimeUtc.Ticks).OrderBy(f => f, StringComparer.Ordinal).ToList();
            var before = Directory.Exists(SavesDir) ? new DirectoryInfo(SavesDir).GetDirectories().OrderBy(d => d.CreationTimeUtc).LastOrDefault() : null;
            if (before != null && look(before.FullName).SequenceEqual(now)) return before.FullName;
            var to = NewFolder(SavesDir);
            foreach (var f in files)
            {
                var p = Path.Combine(to, f.Substring(from.Length).TrimStart('\\'));
                Directory.CreateDirectory(Path.GetDirectoryName(p));
                File.Copy(f, p);
            }
            Log("存档已复制到 {0}", to);
            return to;
        }

        // What the player chose, one name=value per line: the language, the size of the window, and which mods not to install.
        static string ChoiceFile { get { return Path.Combine(DataDir, "choices.txt"); } }
        static readonly object choosing = new object(); // the window writes while the folder is being read in the background
        static List<string> Choices() { lock (choosing) return File.Exists(ChoiceFile) ? Text(ChoiceFile).Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l != "").ToList() : new List<string>(); }
        public static string Chosen(string name)
        {
            var line = Choices().LastOrDefault(l => l.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase));
            return line == null ? null : line.Substring(name.Length + 1).Trim();
        }
        public static void Choose(string name, string value)
        {
            lock (choosing)
            {
                var lines = Choices().Where(l => !l.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase)).ToList();
                if (value != null) lines.Add(name + "=" + value);
                var whole = ChoiceFile + ".new"; // a full disk must not cost the player all the others
                File.WriteAllLines(whole, lines, new UTF8Encoding(false));
                Patiently(() => { if (File.Exists(ChoiceFile)) File.Replace(whole, ChoiceFile, null); else File.Move(whole, ChoiceFile); return true; });
            }
        }
        // Should a mod that belongs to this copy be installed at the next start? Every copy of the manager writes down what the player has uninstalled,
        // so that no other copy brings it back.
        public static bool Wanted(string id) { return Chosen(id) != "0"; }
        public static void Want(string id, bool on) { if (!new[] { "Crash", "Hunt", "Ignored", "Language", "Maximized", "Numbers", "Offered", "Paused", "Rate", "SavesFirst", "Shop", "ShopFix", "ShopShortcut", "ShopUpdate", "Window" }.Contains(id, StringComparer.OrdinalIgnoreCase)) Choose(id, on ? "1" : "0"); }
        // A one-click version that the player has not opened yet.
        public static bool IsNew { get { return Payload.Mods.Count > 0 && !Stamps().Contains(Stamp(BuiltInDir)); } }
        // Whoever opens a new one-click version wants these mods, even after uninstalling them some time ago. installed: is one of them still there?
        // Returns those that had been uninstalled, for the player to be told.
        public static List<string> Welcome(bool installed)
        {
            var back = new List<string>();
            if (!IsNew) return back;
            if (!installed) back.AddRange(Payload.Mods.Where(id => !Wanted(id)));
            foreach (var id in back) Choose(id, null);
            Offered(new[] { BuiltInDir });
            return back;
        }

        // The mods that came with this copy of the manager to be offered: what is in a folder "mods" beside it.
        static readonly Lazy<List<string>> brought = new Lazy<List<string>>(() =>
        {
            var all = new List<string>();
            try
            {
                var beside = Path.Combine(Dir, "mods");
                if (Directory.Exists(beside)) all.AddRange(Directory.GetDirectories(beside).Concat(Directory.GetFiles(beside).Where(f => new[] { ".zip", ".7z", ".rar", ".pak", ".asi", ".exe" }.Contains(Path.GetExtension(f).ToLowerInvariant()))).OrderBy(f => f, StringComparer.OrdinalIgnoreCase));
            }
            catch (IOException e) { Log("{0} 打不开：{1}", "mods", e.Message); }
            catch (UnauthorizedAccessException e) { Log("{0} 打不开：{1}", "mods", e.Message); }
            return all;
        });
        public static List<string> Brought { get { return brought.Value; } }

        // Each of them is offered once, and again when it has changed.
        static string Stamp(string path)
        {
            var files = Directory.Exists(path) ? new DirectoryInfo(path).GetFiles("*", SearchOption.AllDirectories) : new[] { new FileInfo(path) };
            return Payload.Hash(new MemoryStream(Encoding.UTF8.GetBytes(Path.GetFileName(path) + string.Join("|", files.Select(f => f.Length + "," + f.LastWriteTimeUtc.Ticks))))).Substring(0, 12);
        }
        static List<string> Stamps() { return (Chosen("Offered") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList(); }
        public static List<string> NotOffered() { var seen = Stamps(); return Brought.Where(p => !seen.Contains(Stamp(p))).ToList(); }
        public static void Offered(IEnumerable<string> paths) { var all = Stamps().Union(paths.Select(Stamp)).ToList(); Choose("Offered", string.Join(",", all.Skip(all.Count - 200))); }

        // What another start of the manager leaves for the window that is open already.
        static string HandOver { get { return Path.Combine(DataDir, "open.txt"); } }
        public static void Hand(IEnumerable<string> paths) { File.WriteAllLines(HandOver, paths, new UTF8Encoding(false)); }
        public static List<string> Handed()
        {
            var paths = new List<string>();
            if (!File.Exists(HandOver)) return paths;
            try { paths.AddRange(File.ReadAllLines(HandOver, Encoding.UTF8)); File.Delete(HandOver); }
            catch (IOException) { return new List<string>(); } // it is still being written; the next look finds it
            return paths.Where(p => File.Exists(p) || Directory.Exists(p)).ToList();
        }
    }

    // The files beside this exe: UE4SS, and the mods that belong to this copy if there are any. Paths are relative to GCMC\Binaries\Win64 and use '/'.
    static class Payload
    {
        // The folder built-in with this file in it holds mods that belong to this copy: they are installed at the start without a question.
        // The file lists the versions they may replace, one per line: file, start of its sha256.
        public const string List = "built-in.txt", Win64 = "GCMC/Binaries/Win64/", Mod = "ue4ss/Mods/";
        public static readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        public static readonly List<string> Mods = new List<string>(); // the mods by their folder
        public static readonly List<string> Lost = new List<string>(); // files of UE4SS that are not there, or a dll that is not the one this manager was made with
        static readonly Dictionary<string, string> hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly List<string[]> old = new List<string[]>();
        // The folder UE4SS lies in the first one. In the second there is only what was downloaded and could not be written into the first.
        static string[] Homes { get { return new[] { App.Dir, App.DataDir }.Select(d => Path.Combine(d, "UE4SS")).ToArray(); } }

        static Payload() { Load(); }
        static void Load()
        {
            Files.Clear(); hashes.Clear(); Mods.Clear(); Lost.Clear(); old.Clear();
            foreach (var l in App.Lines("ue4ss.txt", 2))
            {
                var b = Homes.Select(d => Read(Path.Combine(d, l[1].Replace('/', '\\')))).FirstOrDefault(x => Fits(l, x));
                if (b == null) Lost.Add(l[1]); else Add(l[1], b);
            }
            var list = Read(Path.Combine(App.BuiltInDir, List));
            if (list == null || Lost.Count > 0) return;
            old.AddRange(Meta.Text(list).Split('\n').Select(l => l.Trim().Split(' ')).Where(l => l.Length == 2 && l[0] != "#"));
            var root = Path.Combine(App.BuiltInDir, Win64.Replace('/', '\\'));
            if (!Directory.Exists(root)) return;
            foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                var rel = f.Substring(root.Length).Replace('\\', '/');
                var b = Files.ContainsKey(rel) ? null : Read(f); // or a library that UE4SS has itself
                if (b != null && Add(rel, b) && rel.StartsWith(Mod) && !rel.StartsWith(Mod + "shared/") && !Mods.Contains(rel.Split('/')[2])) Mods.Add(rel.Split('/')[2]);
            }
        }
        static bool Add(string rel, byte[] b) { Files[rel] = b; hashes[rel] = Hash(new MemoryStream(b)); return true; }
        // l: a line of ue4ss.txt, the sha256 and the name. The texts may have been changed by somebody, a dll has to be the right one.
        static bool Fits(string[] l, byte[] b) { return b != null && (!l[1].EndsWith(".dll") || Hash(new MemoryStream(b)) == l[0]); }

        // Uses the dlls of a download from now on. its: the files by their paths. False when they are not the ones this manager was made with.
        public static bool Take(Dictionary<string, byte[]> its)
        {
            var dlls = App.Lines("ue4ss.txt", 2).Where(l => l[1].EndsWith(".dll")).ToList();
            if (!dlls.All(l => its.ContainsKey(l[1]) && Fits(l, its[l[1]]))) return false;
            foreach (var l in dlls) Add(l[1], its[l[1]]);
            return true;
        }
        // Writes what is lost from a download beside this exe, or into the data folder when that must not be, and reads everything again. Returns what went wrong, or null.
        public static string Keep(Dictionary<string, byte[]> its)
        {
            string wrong = null;
            foreach (var home in Homes)
                try
                {
                    foreach (var rel in Lost.Where(its.ContainsKey))
                    {
                        var f = Path.Combine(home, rel.Replace('/', '\\'));
                        Directory.CreateDirectory(Path.GetDirectoryName(f));
                        File.WriteAllBytes(f, its[rel]);
                    }
                    wrong = null;
                    break;
                }
                catch (IOException e) { wrong = e.Message; }
                catch (UnauthorizedAccessException e) { wrong = e.Message; }
            Load();
            return wrong;
        }
        static byte[] Read(string path)
        {
            try { return File.Exists(path) ? File.ReadAllBytes(path) : null; }
            catch (IOException e) { App.Log("{0} 打不开：{1}", path, e.Message); return null; } // also when an antivirus program holds it
            catch (UnauthorizedAccessException e) { App.Log("{0} 打不开：{1}", path, e.Message); return null; }
        }
        public static bool Has(string id) { return Mods.Contains(id, StringComparer.OrdinalIgnoreCase); }
        public static byte[] Of(string id, string file) { byte[] b; return Files.TryGetValue(Mod + id + "/" + file, out b) ? b : null; }
        public static Meta MetaOf(string id) { return new Meta(Of(id, "mod.json")); }

        public static byte[] Bytes(ZipArchiveEntry e)
        {
            var all = new byte[e.Length];
            using (var s = e.Open()) for (int at = 0, n; at < all.Length; at += n) if ((n = s.Read(all, at, all.Length - at)) == 0) throw new InvalidDataException(e.FullName);
            return all;
        }
        public static bool Equal(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
        public static string Hash(Stream s) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(s)).Replace("-", "").ToLowerInvariant(); }
        public static bool IsOurs(string rel, string hash) { return hashes[rel] == hash; }
        public static bool IsKnownOld(string rel, string hash) { return old.Any(o => o[0].Equals(rel, StringComparison.OrdinalIgnoreCase) && hash.StartsWith(o[1])); }
    }
}
