using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AbyssalLauncher
{
    // A script that does nothing but put the mods below it in place: its name and its folder in the package.
    class Wrap { public string Name, At; }

    // A part of a mod in a package, with its files by their path in the place where they go. For the names of parts see Mods.cs.
    class Part
    {
        public string Id;
        public Dictionary<string, byte[]> Files;
        internal string At, From, Root; // where it lay; the folder it came from, without folders that only stand for a place in the game; its own folder
        internal Wrap Wrap; // what it was packed into
        internal int Rank { get { return Engine.Rank(Id, Files.ContainsKey("Scripts/main.lua")); } }
        internal bool HasCode { get { return Rank < 5 || Files.Keys.Any(Engine.IsLoaded); } }
    }

    // A mod in a package: its parts, the main one first, and what is said about it.
    class NewMod
    {
        public List<Part> Parts;
        public Meta Meta = new Meta();
        public byte[] Json, Icon;
        public string Why = ""; // it is offered although the player has not asked for it
        public string Title = "", Version = "", Source = ""; // from the name of the package, where the mod itself tells nothing
        public Item Item;                                      // the item of the Workshop it comes from
        public string Wrapper = "";                            // the name of its Wrap
        public List<string> Started = new List<string>();      // the names under which WorkshopLoader would run it from its item
        public string Id { get { return Parts[0].Id; } }
        public string Name { get { return Engine.NameOf(Id, Meta, Title); } }
        public string Given { get { return Meta.Version != "" ? Meta.Version : Engine.Later(Engine.KindOf(Id) == Kind.Ue4ss ? Engine.VersionOf(Id, Parts[0].Files) : "", Version); } }

        // The same without what is in its files, to be kept for long.
        public NewMod Light()
        {
            var m = (NewMod)MemberwiseClone();
            m.Version = Given;
            m.Parts = Parts.Select(p => new Part { Id = p.Id, Files = p.Files.Keys.ToDictionary(f => f, f => new byte[0], StringComparer.OrdinalIgnoreCase) }).ToList();
            return m;
        }

        public bool Same(NewMod m)
        {
            return Parts.Count == m.Parts.Count && Parts.All(p => m.Parts.Any(o => o.Id == p.Id && o.Files.Count == p.Files.Count && p.Files.All(f => o.Files.ContainsKey(f.Key) && Payload.Equal(f.Value, o.Files[f.Key]))));
        }
    }

    // What the player adds: an archive, a folder, or an installer that can be read like an archive, with mods somewhere in it. Reading it runs nothing; for the programs in it see Installers.cs.
    class Package
    {
        public List<NewMod> Mods = new List<NewMod>();
        // The libraries beside UE4SS mods, the UE4SS that many packages bring along, and a dll that loads .asi files.
        public readonly Dictionary<string, byte[]> Shared = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase), Ue4ss = new Dictionary<string, byte[]>();
        public string LoaderName;
        public byte[] Loader;
        public bool HasUe4ss;
        public readonly List<string> Left = new List<string>(), Wrong = new List<string>(), Shut = new List<string>(); // files with code in them that have no place; what is wrong with a mod.json; archives inside that cannot be opened
        public string Why = Nothing; // there is nothing to install; {0}: the name of the file
        readonly List<string> way = new List<string>();            // the file or folder, and the archives in it that are being read
        readonly List<Installer> programs = new List<Installer>(); // what a player could run of it
        public List<Installer> Programs { get { return Installer.Likely(programs); } }
        const string Nothing = "{0} 里没有认得出的模组。管理器能装 UE4SS、BaseMod、pak、asi 和 dll 模组", NoInstaller = "{0} 是安装程序或单独的工具，读不出里面的模组。把它单独拖进窗口，就能运行它",
            OwnInstaller = "{0} 要用它自带的安装程序来装。把它单独拖进窗口，就能运行它的安装程序", Itself = "{0} 是这个管理器，不用导入",
            Locked = "{0} 有密码。请先用密码解压，再把解压出来的文件夹拖进来", Broken = "{0} 可能没有下载完整。请重新下载，或者先自己解压，再把文件夹拖进来", Strange = "{0} 解压不了。请先用 7-Zip 之类的软件解压，再把文件夹拖进来";
        Item item; // when the package is an item of the Workshop

        class Entry { public string Name; public long Size; public Func<byte[]> Data; public bool Used; }
        static readonly string[] Ue4ssLibraries = { "Types.lua", "types", "UEHelpers", "jsbProfiler" };
        // Folders that stand for a place in the game, or for nothing at all, but not for a mod.
        static readonly string[] Places = "GCMC Binaries Win64 ue4ss Mods BaseMod BaseMods Content Paks ~mods LogicMods plugins scripts mod pak paks asi dll dlls lua script files ModFiles payload loader proxy".Split(' ');
        const RegexOptions I = RegexOptions.IgnoreCase;

        public Package() { }
        public Package(string path)
        {
            path = path.TrimEnd('\\');
            var name = Path.GetFileNameWithoutExtension(path);
            var bare = Regex.IsMatch(path, @"\.(pak|utoc|ucas|sig|asi)$", I) && File.Exists(path); // one file of a mod: the others lie beside it
            if (!bare) way.Add(Path.GetFullPath(path));
            if (Workshop.IsAll(path)) foreach (var dir in Directory.GetDirectories(path).Where(d => Workshop.Of(d) != null)) Add(new Package(dir)); // each of them is a package of its own
            else if ((item = Workshop.Of(path)) != null) TakeItem();
            else if (Directory.Exists(path)) Take(Files(path), Path.GetFileName(path), 2, true);
            else if (bare)
                Take(new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(path))).GetFiles(name + ".*").Select(f => new Entry { Name = f.Name, Size = f.Length, Data = () => File.ReadAllBytes(f.FullName) }).ToList(), name, 0, false);
            else if (Regex.IsMatch(path, @"\.(zip|7z|rar|tar|tgz|gz|xz|exe)$", I)) using (var f = File.OpenRead(path)) Open(f, name, 2);
            else if (Installer.Is(path)) Why = NoInstaller;
            else Why = "{0} 不是压缩包，也不是文件夹。如果它是模组里的一个文件，请把装着它的整个文件夹拖进来";
            if (Mods.Count == 0 && Why != Itself && Installer.Is(path) && File.Exists(path)) programs.Add(new Installer { Way = way.ToArray() });
            else if (Mods.Count == 0 && (Why == Nothing || Why == NoInstaller) && Programs.Count > 0) Why = Programs.Any(p => p.Sure) ? OwnInstaller : NoInstaller;
        }

        // An item can be packed for WorkshopLoader, which also runs a main.lua that lies in no Scripts folder. UE4SS does not, so it gets one, with what lies beside it.
        void TakeItem()
        {
            var files = Files(item.Dir);
            starts = Workshop.Starts(item.Dir);
            foreach (var lone in starts.Where(s => s.Lone)) IntoScripts(files.Where(f => !starts.Any(o => o.At.Length > lone.At.Length && In(f, o.At))), lone.At);
            Take(files, item.Folder, 2, false);
            var own = Known.Of("own").FirstOrDefault(l => l[2] == item.Id);
            if (own != null) foreach (var p in programs) p.Named = p.Name.StartsWith(own[3], StringComparison.OrdinalIgnoreCase);
            else if (Mods.Count == 0) foreach (var f in files.Where(f => !f.Name.Contains("/") && f.Size < Large && f.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && new Installer { Way = new[] { f.Name } }.Sure).ToList()) Carried(f);
        }
        // An installer that carries its mod as a zip, which can be read without running it.
        void Carried(Entry exe)
        {
            way.Add(exe.Name);
            try { foreach (var zip in Zips(exe.Data())) Unzip(new MemoryStream(zip), Path.GetFileNameWithoutExtension(exe.Name), 0); }
            catch (InvalidDataException e) { App.Log("{0} 打不开：{1}", exe.Name, e.Message); }
            finally { way.RemoveAt(way.Count - 1); }
        }
        const long Large = 300000000;
        const string BesideScripts = @"^(mods|enabled|paks)\.txt$|^mod\.json$|^[^/]*(read[-_ ]?me|licen[sc]e|preview|说明)[^/]*$|\.(pak|utoc|ucas|sig|asi|dll|exe|msi|bat|cmd|ps1|zip|7z|rar|png|jpe?g|gif|webp|gcmdesign)$";
        List<Workshop.Start> starts = new List<Workshop.Start>();
        static void IntoScripts(IEnumerable<Entry> files, string at)
        {
            foreach (var f in files.Where(f => In(f, at) && !Regex.IsMatch(f.Name.Substring(at.Length), BesideScripts, I)).ToList()) f.Name = at + "Scripts/" + f.Name.Substring(at.Length);
        }

        // Several packages at once.
        public void Add(Package p)
        {
            foreach (var m in p.Mods) Add(m);
            foreach (var f in p.Shared) Shared[f.Key] = f.Value;
            if (Ue4ss.Count == 0) foreach (var f in p.Ue4ss) Ue4ss[f.Key] = f.Value;
            if (Loader == null) { Loader = p.Loader; LoaderName = p.LoaderName; }
            HasUe4ss |= p.HasUe4ss;
            Left.AddRange(p.Left); Wrong.AddRange(p.Wrong); Shut.AddRange(p.Shut);
        }
        // Only these mods of another package, with the libraries and the loader beside them.
        public void Add(Package p, IEnumerable<NewMod> mods)
        {
            foreach (var m in mods) Add(m);
            foreach (var f in p.Shared.Where(f => !Shared.ContainsKey(f.Key))) Shared[f.Key] = f.Value;
            if (p.Loader != null && (Loader == null || Engine.IsUltimate(p.Loader) && !Engine.IsUltimate(Loader))) { Loader = p.Loader; LoaderName = p.LoaderName; }
        }
        void Add(NewMod m) { if (!Mods.Any(o => o.Id == m.Id && o.Same(m))) Mods.Add(m); }
        // The same package with only some of its mods.
        public Package Only(IEnumerable<NewMod> mods) { var p = (Package)MemberwiseClone(); p.Mods = mods.ToList(); return p; }

        // The files of a part.
        public Dictionary<string, byte[]> this[string part] { get { return Mods.SelectMany(m => m.Parts).Where(p => p.Id == part).Select(p => p.Files).FirstOrDefault(); } }
        public IEnumerable<Part> Parts { get { return Mods.SelectMany(m => m.Parts); } }

        // ---- opening ----

        static List<Entry> Files(string dir)
        {
            dir = Path.GetFullPath(dir).TrimEnd('\\');
            return new DirectoryInfo(dir).GetFiles("*", SearchOption.AllDirectories).Select(f => new Entry { Name = f.FullName.Substring(dir.Length + 1).Replace('\\', '/'), Size = f.Length, Data = () => File.ReadAllBytes(f.FullName) }).ToList();
        }

        // Zips are read here, everything else by the tar of Windows 11, which knows 7z and rar and also finds them inside an installer.
        void Open(Stream s, string name, int more)
        {
            var head = new byte[4];
            if (s.Read(head, 0, 4) == 0 || head[0] == '<') { Why = Broken; return; } // nothing, or a web page that came instead of it
            s.Position = 0;
            if (Encoding.ASCII.GetString(head) == "PK\x3\x4")
            {
                bool locked, rare;
                Look(s, out locked, out rare);
                if (locked) Why = Locked;
                else if (!(rare ? Untar(s, name, more) : Unzip(s, name, more))) Why = rare ? Strange : Broken;
                return;
            }
            var exe = head[0] == 'M' && head[1] == 'Z';
            if (exe)
            {
                var all = new byte[s.Length];
                for (int at = 0, n; at < all.Length && (n = s.Read(all, at, all.Length - at)) > 0; at += n) { }
                s.Position = 0;
                if (Engine.Contains(all, "AbyssalLauncher") && Engine.Contains(all, "known.txt")) // this manager, or a copy of it that brings mods along
                {
                    s.Position = 0;
                    var carried = Share.Carried(s);
                    if (carried == null) Why = Itself; else if (!Unzip(new MemoryStream(carried), name, more)) Why = Broken;
                    return;
                }
                var before = Mods.Count;
                foreach (var zip in Zips(all)) Unzip(new MemoryStream(zip), name, 0);
                if (Mods.Count > before) return;
            }
            if (!Untar(s, name, more)) Why = exe ? NoInstaller : Strange;
        }

        class Damaged : IOException { }
        bool Unzip(Stream s, string name, int more)
        {
            try { using (var zip = OpenZip(s)) Take(Files(zip), name, more, false); return true; }
            catch (Damaged) { return false; }
        }
        public static ZipArchive OpenZip(Stream s) { return Zipped(() => new ZipArchive(s, ZipArchiveMode.Read, false, Names(s))); }
        static List<Entry> Files(ZipArchive zip) { return Zipped(() => zip.Entries).Select(e => new Entry { Name = e.FullName.Replace('\\', '/'), Size = e.Length, Data = () => Zipped(() => Payload.Bytes(e)) }).Where(f => !f.Name.EndsWith("/")).ToList(); }
        static T Zipped<T>(Func<T> read) { try { return read(); } catch (InvalidDataException) { throw new Damaged(); } }

        // Is a file in the zip locked with a password, or packed in a way that only tar knows?
        static void Look(Stream s, out bool locked, out bool rare)
        {
            locked = rare = false;
            foreach (var h in Listed(s).Select(l => l.Key))
            {
                locked |= (h[8] & 1) != 0;
                rare |= h[10] != 0 && h[10] != 8 && h[10] != 9;
            }
            s.Position = 0;
        }

        // Names without the mark for UTF-8 come from Chinese Windows, but the zip of Linux and of the Mac writes UTF-8 without it. The byte before the mark says where a zip was made: 3 is Unix, 19 the Mac.
        static Encoding Names(Stream s)
        {
            var old = Encoding.GetEncoding("GB18030");
            var bare = Listed(s).Where(l => (l.Key[9] & 8) == 0 && (l.Key[5] == 3 || l.Key[5] == 19) && l.Value.Any(b => b > 127)).Select(l => l.Value).ToList();
            s.Position = 0;
            var strict = new UTF8Encoding(false, true);
            try { foreach (var b in bare) strict.GetString(b); }
            catch (DecoderFallbackException) { return old; }
            return bare.Count > 0 ? Encoding.UTF8 : old;
        }

        // The list at the end of a zip: what it says about each file, and the bytes of the name.
        static IEnumerable<KeyValuePair<byte[], byte[]>> Listed(Stream s)
        {
            var r = new BinaryReader(s);
            var tail = (int)Math.Min(s.Length, 65557);
            s.Position = s.Length - tail;
            var b = r.ReadBytes(tail);
            var end = tail - 22;
            while (end >= 0 && BitConverter.ToInt32(b, end) != 0x06054B50) end--;
            for (long n = end < 0 ? 0 : BitConverter.ToUInt16(b, end + 10), at = end < 0 ? 0 : BitConverter.ToUInt32(b, end + 16); n > 0 && at + 46 <= s.Length; n--)
            {
                s.Position = at;
                var h = r.ReadBytes(46);
                if (BitConverter.ToInt32(h, 0) != 0x02014B50) break;
                yield return new KeyValuePair<byte[], byte[]>(h, r.ReadBytes(BitConverter.ToUInt16(h, 28)));
                at += 46 + BitConverter.ToUInt16(h, 28) + BitConverter.ToUInt16(h, 30) + BitConverter.ToUInt16(h, 32);
            }
        }

        // The files in a zip or a folder.
        public static Dictionary<string, byte[]> Unpacked(string path)
        {
            Func<List<Entry>, Dictionary<string, byte[]>> read = files => files.GroupBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Last().Data(), StringComparer.OrdinalIgnoreCase);
            if (Directory.Exists(path)) return read(Files(path));
            using (var f = File.OpenRead(path)) using (var zip = OpenZip(f)) return read(Files(zip));
        }

        // The zips inside another file, found by the list of names each of them has at its end.
        static IEnumerable<byte[]> Zips(byte[] b)
        {
            for (var end = b.Length - 22; end >= 0; end--)
            {
                if (b[end] != 'P' || b[end + 1] != 'K' || b[end + 2] != 5 || b[end + 3] != 6) continue;
                long size = BitConverter.ToUInt32(b, end + 12), offset = BitConverter.ToUInt32(b, end + 16), start = end - size - offset, stop = end + 22 + BitConverter.ToUInt16(b, end + 20);
                if (stop > b.Length || size == 0 || start < 0) continue;
                if (start > 0 && BitConverter.ToInt32(b, (int)start) != 0x04034B50) continue; // 0: counted from the start of the whole file
                var zip = new byte[stop - start];
                Buffer.BlockCopy(b, (int)start, zip, 0, zip.Length);
                yield return zip;
                end = (int)Math.Min(end, start);
            }
        }

        bool Untar(Stream s, string name, int more)
        {
            var dir = App.NewFolder(Path.Combine(App.DataDir, "unpack"));
            Directory.CreateDirectory(dir);
            try
            {
                string to;
                var wrong = Extract(s, dir, out to);
                if (wrong == null) Take(Files(to), name, more, false);
                else if (wrong == Locked) Why = Locked;
                return wrong != Strange;
            }
            finally { Clear(new DirectoryInfo(dir)); }
        }
        // Lets tar unpack it into this folder. Returns what is wrong with it, or null. It gets plain names, as it does not take every path.
        static string Extract(Stream s, string dir, out string to)
        {
            to = Path.Combine(dir, "out");
            var tar = Path.Combine(Environment.SystemDirectory, "tar.exe");
            if (!File.Exists(tar)) return Strange;
            Directory.CreateDirectory(to);
            using (var f = File.Create(Path.Combine(dir, "in"))) s.CopyTo(f);
            using (var p = Process.Start(new ProcessStartInfo(tar, "-xf in -C out") { WorkingDirectory = dir, UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardError = true }))
            {
                p.StandardInput.Close(); // or it waits for a password there
                var said = p.StandardError.ReadToEnd();
                p.WaitForExit();
                if (Regex.IsMatch(said, "passphrase|encrypt(ed|ion)", I)) return Locked;
                if (p.ExitCode != 0) return Strange;
            }
            return HasLinks(to) ? Strange : null; // they could lead out of this folder
        }
        // Unpacks an archive with everything in it, as a player would do it by hand. Returns what is wrong with it, or null. to: the folder with the files
        public static string Unpack(string file, string dir, out string to)
        {
            using (var s = File.OpenRead(file))
            {
                var head = new byte[4];
                var n = s.Read(head, 0, 4);
                s.Position = 0;
                bool locked = false, rare = true;
                if (n == 4 && Encoding.ASCII.GetString(head) == "PK\x3\x4") Look(s, out locked, out rare);
                to = Path.Combine(dir, "out");
                if (locked) return Locked;
                if (rare) return Extract(s, dir, out to);
                Directory.CreateDirectory(to);
                try
                {
                    using (var zip = OpenZip(s))
                        foreach (var f in Files(zip))
                        {
                            var at = Path.Combine(to, Safe(f.Name).Replace('/', '\\'));
                            Directory.CreateDirectory(Path.GetDirectoryName(at));
                            File.WriteAllBytes(at, f.Data());
                        }
                    return null;
                }
                catch (Damaged) { return Broken; }
                catch (InvalidDataException) { return Strange; } // a name that leads out of the folder
            }
        }
        public static bool HasLinks(string dir) { return new DirectoryInfo(dir).GetFileSystemInfos().Any(f => (f.Attributes & FileAttributes.ReparsePoint) != 0 || f is DirectoryInfo && HasLinks(f.FullName)); }
        // Deletes a folder with everything in it, but nothing that a link leads to.
        public static void Clear(DirectoryInfo dir)
        {
            foreach (var f in dir.GetFileSystemInfos())
                if (f is DirectoryInfo && (f.Attributes & FileAttributes.ReparsePoint) == 0) Clear((DirectoryInfo)f);
                else { f.Attributes = FileAttributes.Normal; f.Delete(); }
            dir.Delete();
        }

        // Takes the mods out of these files. Archives among them are opened when there are no mods, in a folder of the player always.
        void Take(List<Entry> files, string name, int more, bool all)
        {
            var before = Mods.Count;
            files = files.Where(f => !Regex.IsMatch(f.Name, @"(^|/)(__MACOSX/|\.git/|\._|\.DS_Store$|Thumbs\.db$|desktop\.ini$)", I)).ToList();
            // the UE4SS that lies beside a copy of this manager is not part of the mods it brings
            foreach (var own in files.Select(f => Regex.Match(f.Name, @"^(.*/)?UE4SS/(?=ue4ss/UE4SS\.dll$)", I)).Where(m => m.Success && files.Any(f => f.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && Above(f.Name) == m.Groups[1].Value)).Select(m => m.Value).ToList())
                files.RemoveAll(f => In(f, own));
            if (way.Count > 0 && !way.Any(Installer.Is)) programs.AddRange(files.Where(f => Installer.Is(f.Name)).Select(f => new Installer { Way = way.Concat(new[] { f.Name }).ToArray(), Item = item }));
            Sort(files, name);
            if (more > 0 && (all || Mods.Count == before))
            {
                var inner = files.Where(f => !f.Used && f.Size < Large && Regex.IsMatch(f.Name, item == null ? @"\.(zip|7z|rar|exe)$" : @"\.(zip|7z|rar)$", I)).Take(80).ToList(); // the program in an item is its own installer
                var shut = Shut.Count;
                foreach (var f in inner)
                {
                    var had = Mods.Count;
                    Why = Nothing;
                    way.Add(f.Name);
                    try { Open(new MemoryStream(f.Data()), Path.GetFileNameWithoutExtension(f.Name), more - 1); }
                    catch (Damaged) { throw; } // the archive around it
                    catch (InvalidDataException e) { App.Log("{0} 打不开：{1}", f.Name, e.Message); }
                    catch (IOException e) { App.Log("{0} 打不开：{1}", f.Name, e.Message); }
                    finally { way.RemoveAt(way.Count - 1); }
                    if (Mods.Count == had && (Why == Locked || Why == Broken || Why == Strange)) { Shut.Add(Last(f.Name)); App.Log(Why, f.Name); }
                }
                if (inner.Count > 1 && Shut.Count - shut < inner.Count) Why = Nothing; // what is wrong with one of them says little about the whole
            }
            if (Mods.Count == 0 && HasUe4ss) Why = "{0} 里只有 UE4SS，不用导入，管理器会自己装好 UE4SS";
            else if (Mods.Count == 0 && Loader != null) Why = "{0} 里只有加载 asi 的 dll，还没有模组需要它。导入 asi 模组时，管理器会自己来找它";
        }

        // ---- finding the mods ----

        static readonly Regex Folder = new Regex(@"^(?:.*/)?BaseMods/[^/]+/(?=.)|^(?:.*/)?(?=(?:Scripts/main\.lua|dlls/main\.dll)$)|^(?:.*/)?([^/]+)/(?=dlls/\1\.dll$)", I);

        void Sort(List<Entry> files, string ownName)
        {
            var parts = new List<Part>();

            // folders with a mod in them, but no copy inside another mod
            var roots = files.Select(f => Folder.Match(f.Name)).Where(m => m.Success).Select(m => m.Value).Where(r => !Regex.IsMatch(r, "(^|/)ue4ss/BaseMod/$", I)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            // nothing but a main.lua that lies in no Scripts folder, where UE4SS would not find it
            if (roots.Count == 0 && item == null)
                foreach (var at in files.Where(f => Regex.IsMatch(f.Name, @"^(?!(.*/)?(shared|BaseMod)/)(.*/)?main\.lua$", I)).Select(f => Above(f.Name)).OrderBy(a => a.Length).ToList())
                {
                    if (roots.Any(r => at.StartsWith(r, StringComparison.OrdinalIgnoreCase))) continue;
                    if (!UsesBase(files, at, false)) IntoScripts(files, at);
                    roots.Add(at);
                }
            // a script that only puts what lies below it in place, most often a payload: the mods are taken out of it
            var wraps = new List<Wrap>();
            foreach (var r in roots.ToList())
            {
                var code = files.Where(f => f.Name.Equals(r + "Scripts/main.lua", StringComparison.OrdinalIgnoreCase)).Select(f => Meta.Text(f.Data())).FirstOrDefault() ?? "";
                var inner = roots.Where(o => o.Length > r.Length && o.StartsWith(r, StringComparison.OrdinalIgnoreCase) && !Engine.IsBuiltIn(Last(o))).ToList();
                if (OnlyStarts(code) ? inner.Count == 0 && !files.Any(f => In(f, r) && IsPak(f.Name)) : !inner.Any(o => o.StartsWith(r + "payload/", StringComparison.OrdinalIgnoreCase)) || !code.Contains("payload") || !code.Contains("mods.txt")) continue;
                roots.Remove(r);
                foreach (var f in files.Where(f => In(f, r) && !inner.Any(i => In(f, i)))) f.Used = true;
                wraps.Add(new Wrap { Name = r == "" ? Plain(ownName, true) : Last(r), At = r });
            }
            Func<string, Wrap> wrap = at => wraps.Where(w => at.StartsWith(w.At, StringComparison.OrdinalIgnoreCase)).OrderBy(w => w.At.Length).LastOrDefault();
            roots = roots.Where(r => starts.Any(s => App.Same(s.At, r)) || !roots.Any(o => o.Length < r.Length && r.StartsWith(o, StringComparison.OrdinalIgnoreCase))).ToList();
            foreach (var root in roots)
            {
                var name = root == "" ? Plain(ownName, true) : Plain(Last(root), false);
                var within = files.Where(f => In(f, root) && !roots.Any(o => o.Length > root.Length && o.StartsWith(root, StringComparison.OrdinalIgnoreCase) && In(f, o))).ToList(); // an item can have a script at its top and other mods in folders
                var bare = root != "" && !Regex.IsMatch(root, "(^|/)(Base)?Mods/[^/]+/$", I) && Places.Contains(Last(root), StringComparer.OrdinalIgnoreCase); // payload/mod: only its installer knows the name
                if (bare || root == "" && (name.Any(c => c > 127) || IsNumber(name)))
                {
                    var code = files.Where(f => f.Name.Equals(root + "Scripts/main.lua", StringComparison.OrdinalIgnoreCase)).Select(f => f.Data()).FirstOrDefault();
                    name = OwnName(code) ?? (item == null ? null : OwnFolder(code)) ?? (bare ? Plain(ownName, true) : name);
                }
                var based = Regex.IsMatch(root, "(^|/)BaseMods/[^/]+/$", I) || !Engine.IsBaseMod(name) && UsesBase(files, root, Regex.IsMatch(root, "(^|/)(ue4ss|Win64)/Mods/[^/]+/$", I)); // the installer of BaseMod has its mods in a folder "mods" of its own
                foreach (var f in within) f.Used = true;
                if (!based && Engine.IsBuiltIn(name)) continue;
                var ours = based ? null : Payload.Mods.FirstOrDefault(m => App.Same(m, name));
                parts.Add(new Part { Id = Safe((based ? "BaseMods/" : "") + (ours ?? name)), Files = Under(within.Where(f => !IsPak(f.Name) && !Regex.IsMatch(f.Name, root == "" && item != null ? @"\.(asi|exe|bat|cmd|ps1|zip|7z|rar)$|^(mods|enabled|paks)\.txt$|^preview\.\w+$" : @"\.asi$", I)), root), At = root, Root = root, From = Home(Above(root)), Wrap = wrap(root) });
                if (root == "" || based) continue;
                if (bare) Beside(files, root, parts.Last());
                var beside = Above(root) + "shared/";
                foreach (var f in Under(files, beside)) if (!Ue4ssLibraries.Contains(f.Key.Split('/')[0], StringComparer.OrdinalIgnoreCase)) Shared[f.Key] = f.Value;
                foreach (var f in files.Where(f => In(f, beside))) f.Used = true;
            }
            Func<string, Part> around = at => parts.FirstOrDefault(p => p.Root != null && at.StartsWith(p.Root, StringComparison.OrdinalIgnoreCase));

            // paks with the files that go with them; those named in a paks.txt go beside the paks of the game, where WorkshopLoader puts them too
            var direct = files.Where(f => Last(f.Name).Equals("paks.txt", StringComparison.OrdinalIgnoreCase)).SelectMany(f => Workshop.Lines(f.Data()).Select(l => Above(f.Name) + l.Replace('\\', '/'))).ToList();
            foreach (var pak in files.Where(f => f.Name.EndsWith(".pak", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                var stem = pak.Name.Substring(0, pak.Name.Length - 4);
                var m = Regex.Match(stem, @"^(?<pre>(?:.*/)?)(?:Content/Paks/(?<sub>(?:[^/]+/)*)|(?<sub>(?:~mods|LogicMods)/(?:[^/]+/)*))[^/]+$", I);
                var sub = m.Success ? m.Groups["sub"].Value : direct.Contains(pak.Name, StringComparer.OrdinalIgnoreCase) ? "" : "~mods/";
                if (Engine.IsGamePak(sub + Last(stem))) continue;
                var its = files.Where(f => IsPak(f.Name) && f.Name.StartsWith(stem + ".", StringComparison.OrdinalIgnoreCase) || sub.StartsWith("LogicMods/", StringComparison.OrdinalIgnoreCase) && f.Name.Equals(Above(stem) + "config.lua", StringComparison.OrdinalIgnoreCase)).ToList();
                var mod = around(pak.Name);
                parts.Add(new Part { Id = Safe("Paks/" + sub + Last(stem)), Files = Under(its, Above(stem)), At = pak.Name, From = mod != null ? mod.From : Home(m.Success ? m.Groups["pre"].Value : Above(stem)), Wrap = wrap(pak.Name) });
                foreach (var f in its) f.Used = true;
            }

            // plugins that another dll loads, and that dll
            foreach (var asi in files.Where(f => f.Name.EndsWith(".asi", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                var stem = asi.Name.Substring(0, asi.Name.Length - 4);
                var its = files.Where(f => Regex.IsMatch(f.Name, "^" + Regex.Escape(stem) + @"\.(asi|ini|cfg|json|toml|xml)$", I)).ToList();
                var mod = around(asi.Name);
                parts.Add(new Part { Id = Safe("plugins/" + Last(stem)), Files = Under(its, Above(stem)), At = asi.Name, From = mod != null ? mod.From : Home(Above(stem)) });
                foreach (var f in its) f.Used = true;
            }
            foreach (var f in files.Where(f => !f.Used && Engine.IsProxy(Last(f.Name))))
            {
                var dll = f.Data();
                if (!Engine.LoadsPlugins(dll)) continue;
                f.Used = true;
                var pe = Pe.Read(dll);
                if (pe != null && !pe.Wide) continue; // for games of 32 bits
                if (Loader == null || Engine.IsNewer(dll, Loader)) { Loader = dll; LoaderName = Last(f.Name).ToLowerInvariant(); }
            }

            // UE4SS itself
            var ue = files.Where(f => Regex.IsMatch(f.Name, "(^|/)UE4SS\\.dll$", I)).OrderBy(f => f.Name.Length).ToList();
            HasUe4ss |= ue.Count > 0;
            foreach (var f in ue.Where(f => f.Name.EndsWith(Engine.Dll, StringComparison.OrdinalIgnoreCase)).Take(1))
            {
                var loader = files.FirstOrDefault(l => l.Name.Equals(f.Name.Substring(0, f.Name.Length - Engine.Dll.Length) + "dwmapi.dll", StringComparison.OrdinalIgnoreCase));
                if (loader != null) { Ue4ss[Engine.Dll] = f.Data(); Ue4ss["dwmapi.dll"] = loader.Data(); }
            }

            // BaseMod itself, and anything else that is packed the way it lies in the game folder
            var programs = files.Where(f => f.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)).Select(f => Above(f.Name)).ToList(); // their dlls are not for the game
            var dlls = files.Where(f => !f.Used && Engine.IsLoaded(Last(f.Name)) && !programs.Contains(Above(f.Name))).ToList(); // a mod can take the place of such a dll
            var id = Plain(ownName, true);
            var top = files.FirstOrDefault(f => f.Name.Equals("mod.json", StringComparison.OrdinalIgnoreCase));
            var said = top == null ? "" : new Meta(top.Data()).Id;
            var own = dlls.Count == 0 ? null : OwnName(dlls[0].Data());
            if (own != null && Known.Of("folder").Any(l => App.Same(l[1], own))) id = own; // the names of downloads change, this one stays
            else if (Regex.IsMatch(said, @"^[\w .()+-]{1,60}$")) id = said;
            else if (own != null && (id.Any(c => c > 127) || IsNumber(id))) id = own;
            Loose(files, parts, @"^(?<pre>(?:.*/)?)(?<rel>ue4ss/BaseMod/(?!BaseMods(\.off)?/).+)$", "files/BaseMod");
            Loose(files, parts, @"^(?<pre>(?:.*/)?)(?<rel>ue4ss/Mods/(?!(?:shared|" + string.Join("|", Engine.BuiltIn) + @")/)[^/]+/.+)$", "files/" + id); // more for a mod that is not in the package itself
            foreach (var f in files.Where(f => Regex.IsMatch(f.Name, @"(^|/)(ue4ss/|dwmapi\.dll$|UE4SS[^/]*$)", I))) f.Used = true;
            Loose(files, parts, @"^(?<pre>(?:.*/)?)(?:(?:GCMC/)?Binaries/Win64/(?<rel>(?![^/]+\.(?:txt|md|html?|url|lnk|pdf)$).+(?<!\.exe))|GCMC/(?<rel>Content/(?!Paks/)[^/]+/.+))$", "files/" + id);
            foreach (var dll in dlls.Where(f => !f.Used)) Loose(files, parts, "^(?<pre>" + Regex.Escape(Above(dll.Name)) + ")(?<rel>" + Regex.Escape(Last(dll.Name)) + @"|[^/]+\.ini)$", "files/" + id);

            Left.AddRange(files.Where(f => !f.Used && Regex.IsMatch(f.Name, @"\.(lua|dll|asi|pak|utoc|ucas)$", I) && !programs.Contains(Above(f.Name))).Select(f => f.Name));
            Group(files, parts, ownName);
        }

        // Files that keep their place, as one part. rel is their path from Win64, or from GCMC when it begins with Content.
        static void Loose(List<Entry> files, List<Part> parts, string pattern, string id)
        {
            foreach (var g in files.Where(f => !f.Used).Select(f => new { File = f, Is = Regex.Match(f.Name, pattern, I) }).Where(f => f.Is.Success).GroupBy(f => f.Is.Groups["pre"].Value, StringComparer.OrdinalIgnoreCase).ToList())
            {
                var from = Home(g.Key);
                var part = parts.FirstOrDefault(p => p.Id == id && p.From == from);
                if (part == null) parts.Add(part = new Part { Id = Safe(id), Files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase), At = g.Key, From = from });
                foreach (var f in g)
                {
                    var rel = Safe(f.Is.Groups["rel"].Value);
                    part.Files[rel.StartsWith("Content/", StringComparison.OrdinalIgnoreCase) ? "../../" + rel : rel] = f.File.Data();
                    f.File.Used = true;
                }
            }
        }

        // Which parts make one mod: those that a mod.json lies above, else those from the same folder that fit together.
        void Group(List<Entry> files, List<Part> parts, string ownName)
        {
            foreach (var json in files.Where(f => Last(f.Name).Equals("mod.json", StringComparison.OrdinalIgnoreCase) && !parts.Any(p => p.Root != null && In(f, p.Root))).OrderByDescending(f => f.Name.Count(c => c == '/')))
            {
                var above = Above(json.Name);
                var its = parts.Where(p => p.At.StartsWith(above, StringComparison.OrdinalIgnoreCase)).ToList();
                if (its.Count == 0) continue;
                parts = parts.Except(its).ToList();
                var icon = files.FirstOrDefault(f => f.Name.Equals(above + "icon.png", StringComparison.OrdinalIgnoreCase));
                Make(its, json.Data(), icon == null ? null : icon.Data(), above == "" ? ownName : Last(above), true);
            }
            foreach (var from in parts.GroupBy(p => p.From, StringComparer.OrdinalIgnoreCase))
            {
                var mods = new List<List<Part>>();
                foreach (var p in from.OrderBy(p => p.Rank))
                {
                    var with = mods.FirstOrDefault(m => p.Wrap != null && m[0].Wrap == p.Wrap) ?? mods.FirstOrDefault(m => m[0].Root != null && p.Root == null && p.At.StartsWith(m[0].Root, StringComparison.OrdinalIgnoreCase)) ?? mods.FirstOrDefault(m => m.Any(o => Engine.Kin(o.Id, o.Rank, p.Id, p.Rank)));
                    if (with == null && p.Rank > 4 && mods.Count(m => m[0].HasCode) == 1) with = mods.First(m => m[0].HasCode); // paks and files beside the only mod with code
                    if (with == null) mods.Add(new List<Part> { p }); else with.Add(p);
                }
                foreach (var m in mods) Make(m, null, null, from.Key == "" ? ownName : Last(from.Key), mods.Count == 1);
            }
        }

        void Make(List<Part> parts, byte[] json, byte[] icon, string source, bool alone)
        {
            var m = new NewMod { Parts = parts.OrderBy(p => p.Rank).GroupBy(p => p.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList(), Json = json, Icon = icon, Source = source };
            byte[] own;
            m.Parts[0].Files.TryGetValue("mod.json", out own);
            foreach (var j in new[] { json, own })
            {
                var meta = new Meta(j);
                if (meta.Wrong != null) Wrong.Add("mod.json " + meta.Wrong);
                m.Meta = m.Meta.Or(meta);
            }
            m.Parts[0].Files.TryGetValue(Meta.StudioFile, out own);
            m.Meta = m.Meta.Or(Meta.Studio(own, n => m.Parts[0].Files.Any(f => f.Key.EndsWith(".lua", StringComparison.OrdinalIgnoreCase) && Engine.Contains(f.Value, n))));
            if (alone && m.Meta.Title == "") m.Title = Title(source);
            var form = Known.Of("form").FirstOrDefault(l => App.Same(l[1], m.Id) && App.Same(l[2], source));
            if (form != null) m.Title = L.T(form[3]);
            // The version in the name of the package counts more than an older one that was forgotten in the script. A number without a v can be the version of the game.
            // Beside other mods it counts for the one whose name it follows.
            if ((alone || Regex.IsMatch(source, "^" + Regex.Escape(Engine.Bare(m.Id)) + "[-_ ]*v?[0-9]", I)) && m.Meta.Version == "") m.Version = VersionIn(source);
            if (m.Version != "" && !Regex.IsMatch(source, "(?<![a-z0-9])v" + Regex.Escape(m.Version), I) && Engine.IsOlder(m.Given, m.Version)) m.Version = "";
            m.Item = item;
            var wrap = parts.Select(p => p.Wrap).FirstOrDefault(w => w != null);
            if (wrap != null) m.Wrapper = wrap.Name;
            m.Started = starts.Where(s => wrap != null && App.Same(wrap.At, s.At) || parts.Any(p => App.Same(p.Id, s.Name) || p.Root != null && App.Same(p.Root, s.At))).Select(s => s.Name).ToList();
            if (m.Title == "" && m.Name == Engine.Bare(m.Id) && !IsNumber(m.Wrapper)) m.Title = m.Wrapper; // a name of its own is better than none
            Add(m);
        }

        // ---- names and paths ----

        static bool In(Entry f, string root) { return f.Name.StartsWith(root, StringComparison.OrdinalIgnoreCase); }
        static bool IsPak(string name) { return Regex.IsMatch(name, @"\.(pak|utoc|ucas|sig)$", I); }
        static string Last(string path) { path = path.TrimEnd('/'); return path.Substring(path.LastIndexOf('/') + 1); }
        static string Above(string path) { return path.Substring(0, path.TrimEnd('/').LastIndexOf('/') + 1); }
        static string Home(string dir) { while (dir != "" && Places.Contains(Last(dir), StringComparer.OrdinalIgnoreCase)) dir = Above(dir); return dir; }

        // A mod for BaseMod that does not lie in BaseMods: its mod.json names a script that uses BaseMod, or it is the usual one, which cannot do without it.
        // only: its folder is one of UE4SS, so it has to be one that cannot do without BaseMod in any case.
        static bool UsesBase(List<Entry> files, string root, bool only) { return ForBase(n => files.Where(f => f.Name.Equals(root + n, StringComparison.OrdinalIgnoreCase)).Select(f => f.Data()).FirstOrDefault(), only); }
        public static bool ForBase(Func<string, byte[]> get, bool only)
        {
            var json = get("mod.json");
            if (json == null) return false;
            var entry = new Meta(json).Entry.Replace('\\', '/');
            var main = entry.Contains("..") || entry.Contains(":") ? null : get(entry == "" ? "Scripts/main.lua" : entry);
            return main != null && Script.UsesBaseMod(Meta.Text(main), only || entry == "");
        }

        static string Safe(string path)
        {
            if (path.Split('/').Any(p => p.Trim(' ', '.') == "" || p.EndsWith(".") || p.EndsWith(" ") || p.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)) throw new InvalidDataException(L.T("里面有不能使用的文件名：{0}", path));
            return path;
        }
        static Dictionary<string, byte[]> Under(IEnumerable<Entry> files, string root)
        {
            var found = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in files.Where(f => In(f, root))) found[Safe(f.Name.Substring(root.Length))] = f.Data();
            return found;
        }

        // The name of a mod without what downloads add to it: -main, (1), - 副本; from the name of a file also the version and the numbers of Nexus Mods.
        public static string Plain(string name, bool file)
        {
            var more = @"[-_ ]+(main|master|副本|copy)$|[-_ ]*\(\d+\)$" + (file ? @"|-\d+(-\d+)*-\d{9,}$|[-_ ]+v\d+(\.\d+)*$|[-_ ]+\d+(\.\d+)+$" : "");
            while (true)
            {
                var less = Regex.Replace(name, more, "", I);
                if (less == name || less == "") return name;
                name = less;
            }
        }

        // The name of a package when it reads like the name of a mod: 首饰属性无上限（适配正式版） -> 首饰属性无上限. "" for names that say nothing.
        public static string Title(string name)
        {
            const string aside = @"[（(\[【][^（()）\[\]【】]*[)）\]】]";
            name = Regex.Replace(name, "^\\s*(" + aside + "\\s*)+|(\\s*" + aside + ")+\\s*$", "");
            name = Regex.Replace(name, @"^\s*(作者[:：]\s*\S+\s+)?(地渊珠宝匠[-_ ]+)?|[-_ ]+(测试|正式|最终)版$", "");
            name = Regex.Replace(Plain(name, true), @"[-_ ]*(mods?|模组)$", "", I).Trim(' ', '-', '_');
            return name.Count(c => c >= 0x4e00 && c <= 0x9fff) < 2 || name.Length > 40 || Regex.IsMatch(name, "^(新建|下载|桌面|模组|压缩|文件夹|游戏)") ? "" : name;
        }
        // How the code of a mod calls itself, for a package that does not say how its folder is to be named: by known.txt, by the mark it prints, or by its log. null when it does not tell.
        public static string OwnName(byte[] code)
        {
            if (code == null) return null;
            var known = Known.Of("folder").FirstOrDefault(l => Engine.Contains(code, l[2]));
            if (known != null) return known[1];
            var text = Encoding.GetEncoding(28591).GetString(code);
            foreach (var t in new[] { text, Encoding.Unicode.GetString(code) })
            {
                var name = Regex.Matches(t, @"\bprint\s*\(\s*[""']\[([A-Za-z][\w -]{1,38}\w)\]").Cast<Match>().Concat(Regex.Matches(t, @"(?<![\w-])([A-Za-z][\w-]{2,39})\.log(?![\w])").Cast<Match>())
                    .Select(m => m.Groups[1].Value.Replace(" ", "")).FirstOrDefault(n => !Regex.IsMatch(n, "^(error|warn(ing)?|info|debug|trace|fatal|log|test|lua|mods?|ue4ss)$", I));
                if (name != null) return name;
            }
            return null;
        }

        // Does a script end at once when it does not lie in the folder of the Workshop? Then it is no mod itself, it only puts one into the game.
        public static bool OnlyStarts(string code) { return Regex.IsMatch(code, @"^if\b[^\n]*\bworkshop[\\/]+content[\\/]+" + App.SteamAppId + @"[^\n]*\bthen\s+return\b", I | RegexOptions.Multiline); }

        // The folder under Mods where a script looks for its own files, when it names only one. The one of a framework is none of its own.
        static string OwnFolder(byte[] code)
        {
            var names = code == null ? new List<string>() : Regex.Matches(Meta.Text(code), @"\bMods[\\/]+(\w[\w .-]*?)[\\/]", I).Cast<Match>().Select(m => m.Groups[1].Value).Where(n => !Engine.IsBuiltIn(n) && !Engine.IsFrame(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return names.Count == 1 ? names[0] : null;
        }
        // The name for an item that nobody knows, see Item.Folder.
        static bool IsNumber(string name) { return Regex.IsMatch(name, @"^item_\d+$"); }

        // The folders beside a mod that lies in a folder without a name of its own: its installer would put them somewhere too, here they go into the folder of the mod.
        static void Beside(List<Entry> files, string root, Part part)
        {
            var above = Above(root);
            var more = files.Where(f => !f.Used && In(f, above)).GroupBy(f => f.Name.Substring(above.Length).Split('/')[0], StringComparer.OrdinalIgnoreCase)
                .Where(g => g.All(f => f.Name.Length > above.Length + g.Key.Length) && !Places.Contains(g.Key, StringComparer.OrdinalIgnoreCase) && !Regex.IsMatch(g.Key, "^(shared|src|docs?)$", I) && g.All(f => !Regex.IsMatch(f.Name, @"\.(dll|exe|pak|utoc|ucas|asi)$", I))).SelectMany(g => g).ToList();
            foreach (var f in more) { part.Files[Safe(f.Name.Substring(above.Length))] = f.Data(); f.Used = true; }
        }

        static string VersionIn(string name)
        {
            var m = Regex.Match(name, @"(?<![a-z0-9.])v?(\d+(?:\.\d+)+)(?![\d.]*\d)|(?<![a-z0-9])v(\d+)(?![\d.])", I);
            return m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
        }
    }
}
