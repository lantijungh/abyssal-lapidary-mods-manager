using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace AbyssalLauncher
{
    // Folders among those of the mods that are only links (junctions) to an item of the Workshop. A loader makes them, so that the game finds paks and C++ mods where Steam keeps them.
    // What lies behind such a link is Steam's: it is no installed mod, and nothing there may be changed, get another name or be moved away.
    partial class Engine
    {
        // This loader writes down its links, one in a line: "Binaries\Win64\ue4ss\Mods\Name|123\folder", from the folder GCMC and from the one with all items.
        const string Auto = "AutoModLoader", AutoList = ModsRel + Auto + "/links.txt";
        static readonly Regex autoPaks = new Regex(@"^aml_\d+(_\d+)?$", RegexOptions.IgnoreCase); // its names for links to paks
        static readonly Regex inItem = new Regex(@"\\" + App.SteamAppId + @"\\\d{6,20}(\\|$)");

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr like);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, StringBuilder path, uint size, uint flags);

        static bool IsLink(string dir) { return Directory.Exists(dir) && (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0; }
        // Where a link leads in the end: "" when Windows does not say, null when nothing is there any more.
        static string Behind(string link)
        {
            using (var there = CreateFileW(link, 0, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero)) // it only asks, shares it with everybody, creates nothing and takes a folder, too
            {
                if (there.IsInvalid) return null;
                var path = new StringBuilder(32768);
                return GetFinalPathNameByHandleW(there, path, (uint)path.Capacity, 0) == 0 ? "" : path.ToString();
            }
        }

        string PlaceOf(string line) { return Path.GetFullPath(Root).TrimEnd('\\') + "\\GCMC\\" + line.Split('|')[0]; }
        // The links that AutoModLoader has written down, with their whole paths.
        HashSet<string> AutoLinks()
        {
            return !Has(AutoList) ? new HashSet<string>() : Once("links", AutoList, b => new HashSet<string>(Encoding.GetEncoding(28591).GetString(b).Split('\n').Where(l => l.Contains("|")).Select(PlaceOf), StringComparer.OrdinalIgnoreCase));
        }
        bool IsAuto(string dir) { return AutoLinks().Contains(dir) && IsLink(dir); }

        // Does a folder with paks belong to the game folder? The player's own links count, too: they may keep their mods on another drive.
        bool Belongs(DirectoryInfo d)
        {
            if ((d.Attributes & FileAttributes.ReparsePoint) == 0) return true;
            if (autoPaks.IsMatch(d.Name) || AutoLinks().Contains(d.FullName)) return false;
            var to = Behind(d.FullName);
            return to != null && !inItem.IsMatch(to);
        }
        IEnumerable<string> FilesIn(string dir, SearchOption deep)
        {
            return Directory.GetFiles(dir).Concat(deep == SearchOption.TopDirectoryOnly ? new string[0] : new DirectoryInfo(dir).GetDirectories().Where(Belongs).SelectMany(d => FilesIn(d.FullName, deep)));
        }

        // While that loader does not run, its links have to go as well: the game itself would still load what lies behind them. gone: it is about to be uninstalled
        void DropLinks(bool gone = false)
        {
            if (!gone && CanStart(Auto) && Enabled(Auto) && !RunsItems()) return; // it does nothing beside WorkshopLoader
            var paks = new[] { "~mods", "LogicMods" }.Select(d => Full(Paks + d)).Where(Directory.Exists).SelectMany(Directory.GetDirectories).Where(d => autoPaks.IsMatch(Path.GetFileName(d)));
            foreach (var link in AutoLinks().Union(paks, StringComparer.OrdinalIgnoreCase).Where(IsLink).ToList())
                try { DropLink(link); }
                catch (IOException e) { App.Log("{0}：{1}", link, e.Message); }
                catch (UnauthorizedAccessException e) { App.Log("{0}：{1}", link, e.Message); }
            TidyLinks();
        }
        // Takes the link away, and nothing of what is behind it.
        static void DropLink(string link)
        {
            Directory.Delete(link);
            App.Log("移除 {0}", link);
        }
        // Takes the links that are gone out of its list, or it would take our copy of a mod for its link, and a link it makes anew for one that the game has loaded already.
        void TidyLinks()
        {
            if (!Has(AutoList)) return;
            var code = Encoding.GetEncoding(28591); // one character for every byte, whatever it means
            var lines = code.GetString(Bytes(Full(AutoList))).Split('\n');
            var left = lines.Where(l => !l.Contains("|") || IsLink(PlaceOf(l))).ToList();
            if (left.Count < lines.Length) Write(AutoList, code.GetBytes(string.Join("\n", left)));
        }

        // Before the files of a mod are written: a link to an item that has its place goes, or they would land among those that Steam keeps.
        void MakeRoom(string id)
        {
            if (IsPage(id)) TakeOwn(id, page.Value); // the framework itself comes in its place
            var dir = FolderOf(id);
            if (!IsLink(dir) || !IsAuto(dir) && !inItem.IsMatch(Behind(dir) ?? "")) return;
            DropLink(dir);
            TidyLinks();
        }
    }
}
