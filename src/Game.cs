using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace AbyssalLauncher
{
    // Finds the game, starts it and tells whether it runs.
    static class Game
    {
        const string Exe = @"GCMC\Binaries\Win64\GCMC-Win64-Shipping.exe";

        // Accepts the game folder, anything inside it, or GCMC.exe itself.
        public static string Normalize(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            try
            {
                path = Path.GetFullPath(path.Trim().Trim('"'));
                if (File.Exists(path)) path = Path.GetDirectoryName(path);
                for (var d = new DirectoryInfo(path); d != null; d = d.Parent)
                    if (File.Exists(Path.Combine(d.FullName, Exe))) return d.FullName.TrimEnd('\\');
            }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
            catch (IOException) { }
            return null;
        }

        static string SavedFile { get { return Path.Combine(App.DataDir, "game.txt"); } }
        public static void Remember(string root)
        {
            try { File.WriteAllText(SavedFile, root, new UTF8Encoding(false)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public static string Find()
        {
            var saved = Normalize(Text(SavedFile));
            if (saved != null) return saved;
            foreach (var lib in Libraries())
            {
                var apps = Path.Combine(lib, "steamapps");
                var m = Regex.Match(Text(Path.Combine(apps, "appmanifest_" + App.SteamAppId + ".acf")), "\"installdir\"\\s+\"([^\"]+)\"");
                var root = Path.Combine(apps, "common", m.Success ? m.Groups[1].Value : "Abyssal Lapidary");
                if (File.Exists(Path.Combine(root, Exe))) return root;
            }
            return null;
        }

        // Empty when it is not there or cannot be read: then the game is looked for elsewhere.
        static string Text(string path)
        {
            try { return File.Exists(path) ? App.Text(path) : ""; }
            catch (IOException e) { App.Log("{0} 打不开：{1}", path, e.Message); return ""; }
            catch (UnauthorizedAccessException e) { App.Log("{0} 打不开：{1}", path, e.Message); return ""; }
        }

        // When this manager was downloaded from the Workshop, the game is in the same library. That can be a whole drive, D:\, and D: alone would mean another folder there.
        public static string LibraryOf(string exe)
        {
            var m = Regex.Match(exe, @"^(.+?)\\steamapps\\workshop\\content\\", RegexOptions.IgnoreCase);
            return !m.Success ? null : m.Groups[1].Value.EndsWith(":", StringComparison.Ordinal) ? m.Groups[1].Value + "\\" : m.Groups[1].Value;
        }

        static IEnumerable<string> Libraries()
        {
            var steam = Wine.Steam().ToList();
            foreach (var kv in new[] {
                new[] { @"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath" },
                new[] { @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath" } })
            {
                var v = Registry.GetValue(kv[0], kv[1], null) as string;
                if (!string.IsNullOrEmpty(v)) steam.Add(v.Replace('/', '\\'));
            }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var here = LibraryOf(App.Exe);
            if (here != null && seen.Add(here)) yield return here;
            foreach (var s in steam)
            {
                if (seen.Add(s)) yield return s;
                foreach (Match m in Regex.Matches(Text(Path.Combine(s, @"steamapps\libraryfolders.vdf")), "\"path\"\\s+\"([^\"]+)\""))
                {
                    var p = m.Groups[1].Value.Replace(@"\\", @"\");
                    if (p.StartsWith("/", StringComparison.Ordinal)) p = Wine.Seen(p);
                    if (seen.Add(p)) yield return p;
                }
            }
        }

        public static string Version(string root)
        {
            try
            {
                var m = Regex.Match(File.ReadAllText(Path.Combine(root, @"GCMC\Announcements\catalog.json"), Encoding.UTF8), "\"gameVersions\"\\s*:\\s*\\[\\s*\"(\\d[^\"]{0,20})\""); // "1.0.8c"
                return m.Success ? m.Groups[1].Value : "";
            }
            catch (IOException) { return ""; }
            catch (UnauthorizedAccessException) { return ""; }
        }

        // A letter behind the numbers is a small repair of the same version: 1.0.8c is 1.0.8.
        public static string Number(string version) { return Regex.Match(version ?? "", @"^[0-9.]*[0-9]").Value; }
        public static bool IsTested(string version) { return Number(version) == App.TestedGame; }

        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr process, out int code);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr process, uint flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

        // Does the game of this folder run? Another copy does not count; one that cannot be told apart does.
        public static bool IsRunning(string root)
        {
            var running = false;
            foreach (var rel in new[] { Exe, "GCMC.exe" })
                foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(rel)))
                    using (p) running |= MayBe(p.Id, new FileInfo(Path.Combine(root, rel)));
            return running || Wine.Runs(root);
        }

        static bool MayBe(int pid, FileInfo ours)
        {
            var name = new StringBuilder(1024);
            var size = name.Capacity;
            var h = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (h == IntPtr.Zero) return Marshal.GetLastWin32Error() != 87; // ERROR_INVALID_PARAMETER: it has ended since
            var known = QueryFullProcessImageNameW(h, 0, name, ref size);
            int code;
            var ended = GetExitCodeProcess(h, out code) && code != 259; // STILL_ACTIVE
            CloseHandle(h);
            if (ended) return false;
            if (!known) return true;
            var theirs = new FileInfo(name.ToString()); // compared by content, so that a link to the folder makes no difference
            return !theirs.Exists || ours.Exists && theirs.Length == ours.Length && theirs.LastWriteTimeUtc == ours.LastWriteTimeUtc;
        }

        // The language that was chosen in the game, such as zh or en; null when it has never run.
        public static string Language()
        {
            try
            {
                var m = Regex.Match(File.ReadAllText(Path.Combine(App.GameData, @"Config\Windows\GameUserSettings.ini")), @"^\s*Culture\s*=\s*([A-Za-z][\w-]*)", RegexOptions.Multiline);
                return m.Success ? m.Groups[1].Value : null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        // A translation by players takes the place of a language that the game has, and the game goes on saying that it runs in that one. See "speaks" in known.txt.
        public static string Spoken(string code)
        {
            foreach (var l in Known.Of("speaks").Where(l => l[2] == code))
                if (App.Same(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, l[3]) || HasPak(Find(), l[1])) return l[3];
            return code;
        }
        static bool HasPak(string root, string name)
        {
            var paks = root == null ? null : Path.Combine(root, @"GCMC\Content\Paks");
            try { return paks != null && Directory.Exists(paks) && Directory.EnumerateFiles(paks, name + ".pak", SearchOption.AllDirectories).Any(); }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        // Through Steam when the folder is in a Steam library, otherwise directly.
        public static void Start(string root)
        {
            var steam = root.IndexOf(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase) >= 0;
            var what = steam ? "steam://rungameid/" + App.SteamAppId : Path.Combine(root, "GCMC.exe");
            try { Process.Start(new ProcessStartInfo(what) { UseShellExecute = true, WorkingDirectory = root }); }
            catch (Win32Exception) { if (!steam || !Wine.Here) throw; Process.Start(new ProcessStartInfo("winebrowser.exe", what) { UseShellExecute = false }); } // Wine by itself does not know the links of Steam, but Linux does
            App.Log(steam ? "通过 Steam 启动游戏" : "启动 GCMC.exe");
        }
    }
}
