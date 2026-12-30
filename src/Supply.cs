using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace AbyssalLauncher
{
    // Looks on this computer for what a mod still needs: beside the mod, in the player's downloads, on the desktop, and among the items of the Steam Workshop.
    // It only reads, and what it finds is offered to the player like any other mod.
    static class Supply
    {
        public class Found { public string Path; public Package Package; public List<string> Names; } // Names: what it was looked for

        [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid folder, uint how, IntPtr user, out IntPtr path);
        static string Downloads()
        {
            IntPtr p;
            if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out p) != 0) return null;
            try { return Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); }
        }

        const long Large = 300000000;

        // from: the packages that need it. Tests name the places in a variable, and never see those of the player.
        static IEnumerable<string> Places(Engine e, IEnumerable<string> from)
        {
            var beside = from.Select(p => Path.GetDirectoryName(Path.GetFullPath(p).TrimEnd('\\')));
            var given = Environment.GetEnvironmentVariable("ABYSSAL_LAUNCHER_PLACES");
            IEnumerable<string> usual = !string.IsNullOrEmpty(given) ? given.Split(';') : !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ABYSSAL_LAUNCHER_DATA")) ? new string[0]
                : new[] { Downloads(), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) }.Concat(new[] { Wine.Own("DOWNLOAD", "Downloads"), Wine.Own("DESKTOP", "Desktop") });
            return beside.Concat(usual).Concat(new[] { Workshop.Folder(e.Root) }).Where(d => !string.IsNullOrEmpty(d) && Directory.Exists(d)).Select(d => Path.GetFullPath(d).TrimEnd('\\')).Distinct(StringComparer.OrdinalIgnoreCase);
        }

        static List<FileSystemInfo> In(string dir)
        {
            try { return new DirectoryInfo(dir).GetFileSystemInfos().Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.ReparsePoint)) == 0).ToList(); }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
            return new List<FileSystemInfo>();
        }

        // The packages that have what is lacking. Later downloads come first, and one package is enough for each name. Archives are also found one folder down.
        public static List<Found> Find(Engine e, IEnumerable<string> lacking, IEnumerable<string> from)
        {
            var found = new List<Found>();
            var left = lacking.ToList();
            var all = Places(e, from).SelectMany(In).ToList();
            all.AddRange(all.OfType<DirectoryInfo>().Take(300).SelectMany(d => In(d.FullName).OfType<FileInfo>()).ToList());
            var clock = Stopwatch.StartNew();
            foreach (var f in all.Where(f => !from.Any(p => App.Same(Path.GetFullPath(p).TrimEnd('\\'), f.FullName))).OrderByDescending(f => f.LastWriteTimeUtc))
            {
                if (left.Count == 0 || clock.Elapsed.TotalSeconds > 20) break;
                try
                {
                    if (!left.Any(n => Looks(f, n))) continue;
                    var p = new Package(f.FullName);
                    var has = left.Where(n => Has(p, n)).ToList();
                    if (has.Count == 0) continue;
                    found.Add(new Found { Path = f.FullName, Package = p, Names = has });
                    left.RemoveAll(has.Contains);
                }
                catch (Exception x) { App.Log("{0} 打不开：{1}", f.FullName, x.Message); } // a broken download is no reason to stop
            }
            return found;
        }

        // Is it worth opening? By its name, or by the names of the files in a zip or folder.
        static bool Looks(FileSystemInfo f, string need)
        {
            need = Engine.Bare(need);
            Func<string, string> plain = n => Regex.Replace(n, @"[\s._-]", "").ToLowerInvariant();
            var named = plain(f.Name).Contains(plain(need));
            var inside = new Regex(need == Engine.AsiLoader ? @"(^|/)(dinput8|version|winmm|winhttp|wininet|dsound)\.dll$" : "(^|/)" + Regex.Escape(need).Replace(@"\.", "[./]") + @"[^/]*(/|\.(lua|dll|pak|asi)$)", RegexOptions.IgnoreCase);
            var dir = f as DirectoryInfo;
            if (dir != null)
            {
                var files = Few(dir, 5000);
                named |= Known.Of("item").Any(l => l[1] == dir.Name && App.Same(l[2], need)); // the folder of an item has a number for its name
                return files != null && files.Sum(x => x.Length) < Large && (named && files.Count > 0 || files.Any(x => inside.IsMatch(x.FullName.Substring(dir.FullName.Length).Replace('\\', '/'))));
            }
            if (((FileInfo)f).Length > Large || f.Name.EndsWith(".crdownload", StringComparison.OrdinalIgnoreCase)) return false;
            var kind = f.Extension.ToLowerInvariant();
            if (kind != ".zip") return named && new[] { ".7z", ".rar" }.Contains(kind);
            using (var s = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var zip = Package.OpenZip(s))
                return named || zip.Entries.Any(x => inside.IsMatch(x.FullName.Replace('\\', '/')));
        }

        // The files in a folder; null when there are so many that it can be no mod.
        static List<FileInfo> Few(DirectoryInfo dir, int most)
        {
            var all = new List<FileInfo>();
            var open = new Stack<DirectoryInfo>(new[] { dir });
            while (open.Count > 0)
            {
                var d = open.Pop();
                all.AddRange(d.GetFiles());
                foreach (var x in d.GetDirectories()) if ((x.Attributes & FileAttributes.ReparsePoint) == 0) open.Push(x);
                if (all.Count + open.Count > most) return null;
            }
            return all;
        }

        // The mods of a package that are called so.
        public static IEnumerable<NewMod> Those(Package p, string need) { return p.Mods.Where(m => need == "BaseMod" && m.Parts.Any(x => Engine.IsBaseMod(x.Id)) || Check.Called(need, m.Meta, m.Parts.Select(x => x.Id))); }
        // Does a package bring one of them, or a Lua library of that name?
        static bool Has(Package p, string need)
        {
            if (need == Engine.AsiLoader) return Engine.HasLoader(p);
            var lib = need.Replace('.', '/');
            return Those(p, need).Any() || new[] { lib + ".lua", lib + "/" + lib + ".lua", lib + "/init.lua" }.Any(p.Shared.ContainsKey);
        }

        // The folder a package was found in, as the player knows it.
        public static string Where(string path) { return Workshop.Of(path) != null || Workshop.Of(Path.GetDirectoryName(path)) != null ? L.T("创意工坊") : Path.GetFileName(Path.GetDirectoryName(path)); }
    }
}
