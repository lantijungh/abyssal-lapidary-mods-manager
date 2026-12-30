using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace AbyssalLauncher
{
    // On Linux and on the Steam Deck the game runs in Wine, or in Proton, which is the Wine of Steam. Every game has a small Windows of its own there, its prefix,
    // in steamapps\compatdata. The manager may run in the same one or in another.
    // UE4SS and other loaders are dlls beside the game with the name of one of Windows. Wine has most of these itself and takes its own, unless it is told otherwise:
    // in the variable WINEDLLOVERRIDES, which players can put into the launch options in Steam, or in its registry, and that the manager can do for them.
    static class Wine
    {
        public enum Way { Done, New, Busy, Shut } // New: the game has never run here, so it has no prefix yet
        const string Exe = "GCMC-Win64-Shipping.exe", First = "native,builtin";
        const string Its = @"Software\Wine\AppDefaults\" + Exe + @"\DllOverrides", All = @"Software\Wine\DllOverrides";

        static string Said(string name) { return Environment.GetEnvironmentVariable(name) ?? ""; }
        static string Test { get { return Said("ABYSSAL_LAUNCHER_LINUX"); } } // for tests: the folder that stands for the root of Linux
        public static bool Here { get { return Test != "" || new[] { "WINEHOMEDIR", "WINECONFIGDIR", "WINELOADER" }.Any(n => Said(n) != ""); } }
        static string Root { get { return Test != "" ? Test.TrimEnd('\\') + "\\" : @"Z:\"; } }

        // Where the manager finds /home/deck, \??\unix\home\deck or \??\Z:\home\deck.
        public static string Seen(string linux) { return Root + Regex.Replace(linux.Replace('/', '\\'), @"^\\\?\?\\(unix|[A-Za-z]:)", "").Trim('\\'); }
        // The player's own folder, outside of every prefix; null on Windows.
        public static string Home { get { var h = new[] { "WINEHOMEDIR", "WINE_HOST_HOME" }.Select(Said).FirstOrDefault(s => s != ""); return Here && h != null ? Seen(h) : null; } }
        // The folder for downloads or for the desktop there. In other languages it has another name, and Linux keeps that in a file: XDG_DOWNLOAD_DIR="$HOME/Stažené"
        public static string Own(string what, string usual)
        {
            var home = Home;
            if (home == null) return null;
            var m = Regex.Match(Text(home + @"\.config\user-dirs.dirs"), "^\\s*XDG_" + what + "_DIR=\"(\\$HOME(?=/)|(?=/))([^\"]*)\"", RegexOptions.Multiline);
            var rest = m.Groups[2].Value.Replace('/', '\\').TrimEnd('\\');
            return rest == "" ? Path.Combine(home, usual) : m.Groups[1].Value == "" ? Seen(rest) : home + rest;
        }
        // Where Steam keeps its files: installed as usual, from Flatpak, from Snap.
        public static IEnumerable<string> Steam()
        {
            var home = Home;
            return home == null ? new string[0] : new[] { @".local\share\Steam", @".steam\steam", @".var\app\com.valvesoftware.Steam\.local\share\Steam", @"snap\steam\common\.local\share\Steam" }.Select(d => Path.Combine(home, d)).Where(Directory.Exists);
        }

        // The prefix of the game, or null when it is the one that the manager runs in.
        static string Other(string root)
        {
            var at = root.IndexOf(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase);
            var inside = Test != "" ? !root.StartsWith(Root, StringComparison.OrdinalIgnoreCase) : root.StartsWith(@"C:\", StringComparison.OrdinalIgnoreCase);
            var same = new[] { "WINEPREFIX", "WINECONFIGDIR", "STEAM_COMPAT_DATA_PATH" }.Any(n => Regex.IsMatch(Said(n), @"[/\\]compatdata[/\\]" + App.SteamAppId + @"([/\\]|$)"));
            return at < 0 || inside || same ? null : root.Substring(0, at) + @"\steamapps\compatdata\" + App.SteamAppId + @"\pfx";
        }
        static string FileOf(string prefix) { return prefix + @"\user.reg"; }
        public static bool IsNew(string root) { var p = Other(root); return p != null && !File.Exists(FileOf(p)); }

        // ---- the game in another prefix ----

        static string shown; // the folder of the game, "" when there is none
        public static void Shows(string root) { shown = root; }
        // The folder AppData\Local that the game uses; null when the manager has the same one.
        public static string Local()
        {
            if (!Here) return null;
            if (shown == null) { shown = ""; shown = Game.Find() ?? ""; }
            var p = shown == "" ? null : Other(shown);
            return p == null || !File.Exists(FileOf(p)) ? null : p + @"\drive_c\users\steamuser\AppData\Local";
        }

        // Programs do not see those in another prefix, but Linux shows all of them in /proc. file: cmdline, how it was started, or environ, its variables.
        static bool Any(string file, string pattern)
        {
            try { return Directory.Exists(Root + "proc") && Directory.GetDirectories(Root + "proc").Where(d => char.IsDigit(Path.GetFileName(d)[0])).Any(d => Regex.IsMatch(Text(Path.Combine(d, file)), pattern, RegexOptions.IgnoreCase)); }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
        static string Text(string path)
        {
            try { using (var r = new StreamReader(Engine.Shared(path), Encoding.UTF8)) return r.ReadToEnd(); }
            catch (IOException) { return ""; } // it has ended since
            catch (UnauthorizedAccessException) { return ""; } // of somebody else
        }
        public static bool Runs(string root) { return Here && Other(root) != null && Any("cmdline", @"[/\\]GCMC(-Win64-Shipping)?\.exe"); }
        static bool InUse() { return Any("environ", "/compatdata/" + App.SteamAppId + "(/|\0|$)"); }

        // ---- which dll the game gets ----

        // What the settings say, by key|name.
        static Dictionary<string, string> Settings(string root)
        {
            var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var other = Other(root);
            if (other == null)
            {
                foreach (var key in new[] { Its, All })
                    using (var k = Registry.CurrentUser.OpenSubKey(key))
                        if (k != null) foreach (var n in k.GetValueNames()) all[key + "|" + n] = Convert.ToString(k.GetValue(n), CultureInfo.InvariantCulture);
                return all;
            }
            if (!File.Exists(FileOf(other))) return all;
            var at = ""; // [Software\\Wine\\DllOverrides] 1700000000, then "name"="value" on lines of their own. A key can stand there twice, and the later value counts
            foreach (var l in App.Text(FileOf(other)).Split('\n').Select(l => l.Trim()))
            {
                if (l.StartsWith("[")) at = l.Substring(1, Math.Max(1, l.LastIndexOf(']')) - 1).Replace(@"\\", @"\");
                if (!App.Same(at, Its) && !App.Same(at, All)) continue;
                var m = Regex.Match(l, "^\"([^\"]+)\"=\"([^\"]*)\"$");
                if (m.Success) all[at + "|" + m.Groups[1].Value] = m.Groups[2].Value;
            }
            return all;
        }

        // Those of the dlls beside the game that it would not get. Wine looks in this order, and only the first letter of the answer counts.
        public static List<string> Passed(string root, IEnumerable<string> dlls)
        {
            var set = Settings(root);
            return dlls.Where(d => !new[] { Its + "|*", All + "|*", Its + "|", All + "|" }.Select(k => k + d).Where(set.ContainsKey).Select(k => set[k].Trim()).Take(1).Any(s => s.StartsWith("n", StringComparison.OrdinalIgnoreCase))).ToList();
        }

        // Makes the game get them, and nothing else in its prefix.
        public static Way Take(string root, List<string> dlls)
        {
            try
            {
                var set = Settings(root);
                var names = dlls.Concat(dlls.Select(d => "*" + d).Where(d => set.ContainsKey(Its + "|" + d) || set.ContainsKey(All + "|" + d))).ToList();
                var other = Other(root);
                if (other == null) using (var k = Registry.CurrentUser.CreateSubKey(Its)) foreach (var n in names) k.SetValue(n, First);
                else
                {
                    var file = FileOf(other);
                    if (!File.Exists(file)) return Way.New;
                    for (var n = 0; InUse(); n++) { if (n == 10) return Way.Busy; Thread.Sleep(1000); } // Wine has it all in memory and writes the file anew when it ends, some seconds after the game
                    if (!App.Text(file).StartsWith("WINE REGISTRY Version 2", StringComparison.Ordinal)) return Way.Shut;
                    Directory.CreateDirectory(App.BackupDir);
                    File.WriteAllBytes(Path.Combine(App.BackupDir, "user.reg"), File.ReadAllBytes(file));
                    var now = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
                    File.AppendAllText(file, "\n[" + Its.Replace(@"\", @"\\") + "] " + now + "\n" + string.Concat(names.Select(n => "\"" + n + "\"=\"" + First + "\"\n")), new UTF8Encoding(false));
                }
                App.Log("已设好 Linux 上的加载方式：{0}", string.Join(", ", names));
                return Passed(root, dlls).Count == 0 ? Way.Done : Way.Shut;
            }
            catch (IOException e) { App.Log("{0} 打不开：{1}", "user.reg", e.Message); }
            catch (UnauthorizedAccessException e) { App.Log("{0} 打不开：{1}", "user.reg", e.Message); }
            return Way.Shut;
        }

        public static string Why(Way way)
        {
            return way == Way.New ? "游戏还没有在这里启动过。先启动一次，退出以后再点“设好”。" : way == Way.Busy ? "游戏的后台程序还没有退出，等几秒再点一次。" : "没有设好。点“复制启动选项”，贴到 Steam 里也行。";
        }
        // What the player can put into the launch options in Steam instead.
        public static string Options(IEnumerable<string> dlls) { return "WINEDLLOVERRIDES=\"" + string.Join(",", dlls) + "=n,b\" %command%"; }
    }

    partial class Engine
    {
        // On Linux: the dlls that load the mods and that the game would not get, without .dll.
        public List<string> Passed() { return Wine.Here ? Wine.Passed(Root, new[] { Loader }.Concat(Proxies).Where(Has).Select(Path.GetFileNameWithoutExtension)) : new List<string>(); }
        // done: gets what has been set
        public Wine.Way ForWine(List<string> done)
        {
            var dlls = Passed();
            var way = dlls.Count == 0 ? Wine.Way.Done : Wine.Take(Root, dlls);
            if (dlls.Count > 0 && way == Wine.Way.Done) done.Add(L.T("已设好 Linux 上的加载方式，不用再加启动选项"));
            return way;
        }
    }
}