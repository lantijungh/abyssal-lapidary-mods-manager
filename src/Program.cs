using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Runtime.Versioning;
using System.Text;
using System.Threading;
using System.Windows;

[assembly: AssemblyTitle("地渊珠宝匠 Mods Manager (Abyssal Lapidary)")]
[assembly: AssemblyProduct("地渊珠宝匠 Mods Manager (Abyssal Lapidary)")]
[assembly: AssemblyCompany(AbyssalLauncher.Signature.Partner + " × " + AbyssalLauncher.Signature.Author)]
[assembly: AssemblyCopyright("© 2026 " + AbyssalLauncher.Signature.Partner + ", " + AbyssalLauncher.Signature.Author)]
[assembly: AssemblyDescription("Installs, updates and manages mods for Abyssal Lapidary and starts the game")]
[assembly: AssemblyVersion("2.11.1.0")]
[assembly: AssemblyFileVersion("2.11.1.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.6.2", FrameworkDisplayName = ".NET Framework 4.6.2")]

namespace AbyssalLauncher
{
    static class Program
    {
        [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);
        [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int n);

        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int how);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string kind, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr window, StringBuilder name, int max);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr window, out int process);
        [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr window, int message, IntPtr w, IntPtr l);

        const string Help =
@"  (no arguments)                    open the window
  <archive or folder> ...           open the window and offer these mods
  /play                             install or update the mods, start the game, close
  /detect                           print the game folder
  /status    [game folder]          print the state of UE4SS and the mods, in load order
  /check     [game folder]          look for mods that get in each other's way
  /install   [game folder] [/force]
                                    install or update UE4SS and the mods that belong to this copy; /force also replaces
                                    versions it does not know
  /import    <archive or folder> [game folder]
                                    add the mods in it: zip, 7z, rar, exe that can be read as an archive, pak, asi
  /workshop  [game folder] [/import]
                                    list the mods in the Steam Workshop items that Steam has downloaded; /import adds the new
                                    ones, except for those that change a save for good, and updates the others
  /uninstall [game folder] [/with-ue4ss] [/all] [/force]
                                    remove the mods that belong to this copy; /all removes every mod and UE4SS;
                                    /force also while the All-in-One Mod holds the consumables at 999
  /pack      <zip or folder> <new zip> [/one-click]
                                    for authors: make a zip of this manager, UE4SS and your mods, which are offered when it is
                                    opened; with /one-click they get installed when the player starts the game
  /version   /help
Exit code: 0 done, 1 failed, 2 game folder not found, 3 game is running";

        [STAThread]
        static int Main(string[] args)
        {
            var cmd = args.Length == 0 ? "" : args[0].ToLowerInvariant();
            if (cmd == "" || cmd == "/play" || !cmd.StartsWith("/")) return Window(cmd == "/play", cmd.StartsWith("/") ? new List<string>() : args.Where(a => System.IO.File.Exists(a) || System.IO.Directory.Exists(a)).Select(System.IO.Path.GetFullPath).ToList());
            if (GetStdHandle(-11) == IntPtr.Zero) AttachConsole(-1);
            try { return Command(cmd, args.Skip(1).ToArray()); }
            catch (Exception e) { App.Log("命令行失败：{0}", e); Console.WriteLine("failed: " + e.Message); return 1; }
        }

        // open: what was dropped on the exe
        static int Window(bool play, List<string> open)
        {
            if (Wine.Here) System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly; // in Proton the last picture often stayed away until the mouse moved
            if (Payload.Lost.Count > 0 && !Repair.Run()) return 1;
            bool first;
            using (var one = new Mutex(true, App.Single, out first))
            {
                if (!first && !Replaces(one))
                {
                    if (open.Count == 0) open = App.NotOffered();
                    if (open.Count == 0 && Needed()) open.Add(App.BuiltInDir);
                    if (open.Count > 0) App.Hand(open);
                    var other = Other();
                    if (other != IntPtr.Zero) { ShowWindow(other, 9); SetForegroundWindow(other); }
                    return 0;
                }
                try
                {
                    var app = new Application();
                    app.DispatcherUnhandledException += (s, e) => { e.Handled = true; Sorry(e.Exception); };
                    app.Run(new Manager(play, open).Window);
                    return 0;
                }
                catch (Exception e) { Sorry(e); return 1; }
            }
        }

        // Does the game still lack the mods that belong to this copy?
        static bool Needed()
        {
            var root = Payload.Mods.Count == 0 ? null : Game.Find();
            if (root == null) return false;
            var e = new Engine(root);
            return Payload.Mods.Where(id => App.IsNew || App.Wanted(id)).Select(e.Mod).Any(s => s != ModState.Current && s != ModState.Different);
        }

        // An older manager that is still open, or another build of this version, would only come to the front, and the player would go on with it without noticing. Offers to close it.
        static bool Replaces(Mutex one)
        {
            var other = Other();
            var old = other == IntPtr.Zero ? null : Older(other);
            if (old == null || MessageBox.Show(old == App.Version ? L.T("另一份管理器 v{0} 还开着。要关掉它，换成刚打开的这一份吗？", old) : L.T("旧版管理器 v{0} 还开着。要关掉它，换成这个 v{1} 吗？", old, App.Version), App.Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return false;
            PostMessageW(other, 0x10, IntPtr.Zero, IntPtr.Zero); // as if the player had closed it: it refuses while it works on files
            try { if (one.WaitOne(8000)) return true; }
            catch (AbandonedMutexException) { return true; }
            MessageBox.Show(L.T("它还没有关掉，可能正在处理文件。等它做完，关掉它，再打开这个。"), App.Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        }

        // The version of the manager with this window, if it is older than this one or another file
        static string Older(IntPtr window)
        {
            try
            {
                int id;
                GetWindowThreadProcessId(window, out id);
                using (var p = System.Diagnostics.Process.GetProcessById(id))
                {
                    var v = p.MainModule.FileVersionInfo;
                    var version = v.FileMajorPart + "." + v.FileMinorPart + "." + v.FileBuildPart;
                    var other = version == App.Version && !System.IO.File.ReadAllBytes(p.MainModule.FileName).SequenceEqual(System.IO.File.ReadAllBytes(typeof(Program).Assembly.Location));
                    return (v.ProductName ?? "").Contains("Abyssal Lapidary") && (other || Engine.IsOlder(version, App.Version)) ? version : null;
                }
            }
            catch (Exception) { return null; } // it runs as administrator, or has just been closed
        }

        // The window that is already open, or zero. Explorer can show a folder with the same name, so it has to be a window of WPF.
        static IntPtr Other()
        {
            foreach (var title in App.Titles)
                for (var w = FindWindowExW(IntPtr.Zero, IntPtr.Zero, null, title); w != IntPtr.Zero; w = FindWindowExW(IntPtr.Zero, w, null, title))
                {
                    var kind = new StringBuilder(256);
                    GetClassNameW(w, kind, kind.Capacity);
                    if (kind.ToString().StartsWith("HwndWrapper[")) return w;
                }
            return IntPtr.Zero;
        }

        static void Sorry(Exception e)
        {
            App.Log("出错：{0}", e);
            MessageBox.Show(L.T("出了问题：{0}\n\n详细信息在 {1}", e.Message, App.LogFile), App.Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        static int Command(string cmd, string[] rest)
        {
            if (cmd == "/version") { Console.WriteLine(App.Version + "  " + Signature.Partner + " x " + Signature.Author); return 0; }
            if (cmd == "/help") { Console.WriteLine(Help); return 0; }
            if (Payload.Lost.Count > 0) { Console.WriteLine("the folder UE4SS beside the manager is not complete: " + string.Join(", ", Payload.Lost)); return 1; }
            var given = rest.Where(a => !a.StartsWith("/")).ToList();
            if (cmd == "/pack" && given.Count == 2) return Pack(given[0], given[1], rest.Any(a => App.Same(a, "/one-click")));
            var flags = rest.Where(a => a.StartsWith("/")).Select(a => a.ToLowerInvariant()).ToList();
            var import = cmd == "/import" ? given.FirstOrDefault() : null;
            if (import != null) given.RemoveAt(0);
            if (!new[] { "/detect", "/status", "/check", "/install", "/uninstall", "/workshop" }.Contains(cmd) && import == null) { Console.WriteLine(Help); return 1; }
            var root = given.Count > 0 ? Game.Normalize(given[0]) : Game.Find();
            if (root == null) { Console.WriteLine("game folder not found"); return 2; }
            if (cmd == "/detect") { Console.WriteLine(root); return 0; }
            var e = new Engine(root);
            var shop = cmd == "/workshop" ? e.Shop() : new List<Held>();
            foreach (var h in shop) Console.WriteLine(h.Item.Id + " " + (h.Mod == null ? h.Item.Title + ": " + (h.Old != null && h.State == Fresh.Current ? "Current" : h.Why + (h.Programs.Count == 0 ? "" : " [" + string.Join(", ", h.Programs.Select(p => p.At)) + "]")) : h.Mod.Name + (h.Mod.Given == "" ? "" : " v" + h.Mod.Given) + ": " + h.State + (h.Item.Waiting ? ", Steam has a newer version to download" : "")));
            if (cmd == "/workshop") foreach (var m in e.Dropped(e.Mods(), shop)) Console.WriteLine(m.Note.Item + " " + m.Name + ": no longer subscribed to, but still installed");
            if (cmd == "/workshop" && !flags.Contains("/import")) return 0;
            if (cmd != "/status" && cmd != "/check")
            {
                if (Game.IsRunning(root)) { Console.WriteLine("the game is running"); return 3; }
                var force = flags.Contains("/force");
                var all = flags.Contains("/all");
                if (cmd == "/uninstall" && !force && e.StacksLocked() && (all || Payload.Has(Engine.Stacks)))
                {
                    Console.WriteLine(Engine.StacksWarning(true));
                    Console.WriteLine("nothing was removed; add /force to do it anyway");
                    return 1;
                }
                var fresh = shop.Where(h => h.State == Fresh.New || h.State == Fresh.Update).ToList();
                if (cmd == "/workshop" && !fresh.Any(h => h.Mod != null)) return 0;
                if (cmd == "/uninstall") e.Uninstall(all, all || flags.Contains("/with-ue4ss"));
                else if (cmd == "/workshop") Import(e, e.Open(fresh), "", fresh.Count > 1);
                else if (import == null)
                    // C++ mods made for the UE4SS that is there decide against replacing it, unless it is asked for
                    e.Apply(Payload.Mods, force ? true : (bool?)null, force);
                else if (!Import(e, new Package(import), System.IO.Path.GetFileName(import.TrimEnd('\\')))) return 1;
                var set = new List<string>();
                var way = e.ForWine(set);
                foreach (var s in set) Console.WriteLine(s);
                if (way != Wine.Way.Done) Console.WriteLine(L.T(Wine.Why(way)));
            }
            if (cmd == "/check") foreach (var f in Check.Run(e)) Console.WriteLine((f.Serious ? "! " : "- ") + f.Title + "\n  " + f.Text);
            else
            {
                Console.WriteLine("UE4SS " + e.Runtime() + (e.HasSpare() ? ", and a second copy" : ""));
                var mods = e.Mods();
                foreach (var m in mods)
                    Console.WriteLine((m.BuiltIn ? m.Id + " " + e.Mod(m.Id) : "other " + string.Join(" + ", m.Parts.Take(3)) + (m.Parts.Count > 3 ? " + " + (m.Parts.Count - 3) + " more" : "") + (m.Name == m.Id ? "" : " \"" + m.Name + "\"") + (e.VersionOf(m) == "" ? "" : " v" + e.VersionOf(m))) + (e.IsOn(m) ? " on" : " off"));
                foreach (var id in Payload.Mods.Where(id => !mods.Any(m => App.Same(m.Id, id)))) Console.WriteLine(id + " Missing off");
            }
            return 0;
        }

        static bool Import(Engine e, Package p, string name, bool careful = false)
        {
            if (p.Mods.Count == 0) { Console.WriteLine(L.T(p.Why, name)); return false; }
            var picks = e.Picks(p, careful);
            foreach (var k in picks.Where(k => !k.Take)) Console.WriteLine("not taken: " + k.Mod.Name + " " + k.Mod.Given + " (" + k.Note + ")");
            var skipped = new List<string>();
            if (picks.Any(k => k.Take)) foreach (var done in e.Import(p.Only(picks.Where(k => k.Take).Select(k => k.Mod)), false, skipped, true)) Console.WriteLine(done);
            foreach (var f in p.Left.Concat(skipped)) Console.WriteLine("left out: " + f);
            foreach (var f in p.Shut) Console.WriteLine("not opened: " + f);
            foreach (var w in p.Wrong) Console.WriteLine("mistake: " + w);
            return true;
        }

        static int Pack(string from, string to, bool builtIn)
        {
            if (!to.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) { Console.WriteLine("the name of the new file has to end with .zip"); return 1; }
            var p = new Package(from);
            if (p.Mods.Count == 0) { Console.WriteLine(L.T(p.Why, System.IO.Path.GetFileName(from.TrimEnd('\\')))); return 1; }
            var name = System.IO.Path.GetFileNameWithoutExtension(to);
            var files = Package.Unpacked(from);
            if (builtIn)
            {
                var not = p.Mods.FirstOrDefault(m => m.Parts.Count > 1 || Engine.KindOf(m.Id) != Kind.Ue4ss);
                if (not != null) { Console.WriteLine("only UE4SS mods can be built in, but not " + not.Name); return 1; }
                byte[] list;
                files = Engine.BuiltInFiles(p, files.TryGetValue(Payload.List, out list) ? list : new byte[0]);
            }
            Share.Save(System.IO.Path.GetFullPath(to), Share.WithManager(name, builtIn ? "built-in" : "mods/" + (System.IO.Directory.Exists(from) ? System.IO.Path.GetFileName(from.TrimEnd('\\')) : System.IO.Path.GetFileNameWithoutExtension(from)), files));
            foreach (var m in p.Mods) Console.WriteLine("mod: " + m.Name + (m.Given == "" ? "" : " v" + m.Given) + (m.Meta.Author == "" ? "" : " by " + m.Meta.Author) + "  -> " + string.Join(", ", m.Parts.Select(x => Engine.Shown(x.Id))));
            foreach (var f in p.Left) Console.WriteLine("no place for: " + f);
            foreach (var w in p.Wrong) Console.WriteLine("mistake: " + w);
            Console.WriteLine("made " + to);
            return 0;
        }
    }

    // A .lnk through the shell's Unicode interface; WScript.Shell cannot store Chinese paths on every system.
    static class Shortcut
    {
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr data, uint flags);
            void GetIDList(out IntPtr idl);
            void SetIDList(IntPtr idl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int max);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int max);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int max);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short key);
            void SetHotkey(short key);
            void GetShowCmd(out int cmd);
            void SetShowCmd(int cmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int max, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
            void Resolve(IntPtr window, uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }

        public static void Create(string link, string target, string args, string about)
        {
            var o = new ShellLink();
            var l = (IShellLinkW)o;
            l.SetPath(target); l.SetArguments(args); l.SetDescription(about);
            l.SetWorkingDirectory(System.IO.Path.GetDirectoryName(target));
            l.SetIconLocation(target, 0);
            ((IPersistFile)o).Save(link, true);
            Marshal.ReleaseComObject(o);
        }
    }
}
