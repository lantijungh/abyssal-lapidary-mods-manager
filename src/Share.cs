using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace AbyssalLauncher
{
    // Packs a mod for other players: as a zip laid out like the game folder with a mod.json in it, or together with this manager and UE4SS. Then the zip
    // has one folder with the exe, everything else lies beside it as plain files, and the mod is in "mods", from where it is offered, or in "built-in",
    // from where it is installed at the start without a question, see Payload.
    static class Share
    {
        // The zip at the end of an exe that was made by the manager up to v2.2.0; null without one.
        public static byte[] Carried(Stream s)
        {
            const int last = 22; // the record that ends every zip
            if (s.Length < last) return null;
            var end = Read(s, s.Length - last, last);
            if (BitConverter.ToInt32(end, 0) != 0x06054B50 || BitConverter.ToUInt16(end, 20) != 0) return null;
            var size = (long)BitConverter.ToUInt32(end, 12) + BitConverter.ToUInt32(end, 16) + last;
            if (size == last || size > s.Length || size > int.MaxValue) return null;
            var zip = Read(s, s.Length - size, (int)size);
            return BitConverter.ToInt32(zip, 0) == 0x04034B50 ? zip : null;
        }
        static byte[] Read(Stream s, long from, int count)
        {
            var b = new byte[count];
            s.Position = from;
            for (int at = 0, n; at < count; at += n) if ((n = s.Read(b, at, count - at)) == 0) throw new EndOfStreamException();
            return b;
        }

        public static byte[] Zip(IEnumerable<KeyValuePair<string, byte[]>> files)
        {
            using (var ms = new MemoryStream())
            {
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
                    foreach (var f in files)
                        using (var s = zip.CreateEntry(f.Key, CompressionLevel.Optimal).Open()) s.Write(f.Value, 0, f.Value.Length);
                return ms.ToArray();
            }
        }

        // The manager and UE4SS with these mods. place: "mods/<name>" or "built-in"; name: of the folder in the zip.
        public static byte[] WithManager(string name, string place, IEnumerable<KeyValuePair<string, byte[]>> mods)
        {
            var files = new List<KeyValuePair<string, byte[]>>();
            Action<string, byte[]> add = (f, b) => files.Add(new KeyValuePair<string, byte[]>(name + "/" + f, b));
            add("AbyssalLapidaryModsManager.exe", File.ReadAllBytes(App.Exe));
            foreach (var t in new[] { new[] { "使用说明.txt", "manual.txt" }, new[] { "Manual.txt", "manual-en.txt" } })
                using (var s = new StreamReader(App.Resource(t[1])))
                    add(t[0], new UTF8Encoding(true).GetPreamble().Concat(new UTF8Encoding(false).GetBytes(s.ReadToEnd() + string.Concat(mods.Where(f => f.Key.EndsWith("/" + t[1])).Select(f => "\r\n\r\n" + Meta.Text(f.Value).Replace("\r\n", "\n").Replace("\n", "\r\n"))))).ToArray());
            foreach (var f in new[] { "LICENSE.txt", "linux.sh" }) if (File.Exists(Path.Combine(App.Dir, f))) add(f, File.ReadAllBytes(Path.Combine(App.Dir, f)));
            foreach (var f in Engine.RuntimeFiles()) add("UE4SS/" + f, Payload.Files[f]);
            foreach (var f in mods) add(place + "/" + f.Key, f.Value);
            return Zip(files);
        }

        public static void Save(string path, byte[] zip)
        {
            var tmp = path + ".new";
            try
            {
                File.WriteAllBytes(tmp, zip);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            finally { File.Delete(tmp); }
        }
    }

    partial class Engine
    {
        // The files of an installed mod for a package, by their path in the game folder. Also what its scripts need from the folder shared.
        public Dictionary<string, byte[]> FilesFor(Mod m, Meta meta)
        {
            var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            if (meta.Id == "" && KindOf(m.Id) == Kind.Files) meta.Id = Bare(m.Id); // nothing else in the package tells it
            files["mod.json"] = meta.Write();
            var icon = IconOf(m);
            if (icon != null) files["icon.png"] = icon;
            foreach (var part in m.Parts)
            {
                var kind = KindOf(part);
                foreach (var f in FilesOf(part, m.Note))
                {
                    var name = Path.GetFileName(f).ToLowerInvariant();
                    if (kind != Kind.Files && (name == "enabled.txt" || name.EndsWith(".log") || name.EndsWith(".bak") || name.EndsWith(".tmp"))) continue;
                    files[Packed(f)] = Bytes(Full(Now(f)));
                }
                if (kind != Kind.Ue4ss) continue;
                files[Packed(Flag(part))] = FlagText; // so that it also runs when somebody unpacks it by hand
                foreach (var f in ScriptOf(part).Needs.SelectMany(LibraryOf)) files[Packed(f)] = Bytes(Full(f));
            }
            return files;
        }
        // The files for the folder built-in. list: which released versions the mods may replace, see Payload.
        public static Dictionary<string, byte[]> BuiltInFiles(Package p, byte[] list)
        {
            var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase) { { Payload.List, list } };
            foreach (var m in p.Mods.Select(m => m.Parts[0]))
            {
                foreach (var f in m.Files) files[Packed(ModsRel + m.Id + "/" + f.Key)] = f.Value;
                files[Packed(Flag(m.Id))] = FlagText;
            }
            foreach (var f in p.Shared) files[Packed(ModsRel + "shared/" + f.Key)] = f.Value;
            return files;
        }
        static string Packed(string rel) { return rel.StartsWith("../../") ? "GCMC/" + rel.Substring(6) : "GCMC/Binaries/Win64/" + rel; }

        // The name a file has now, from the one it has while its mod is on.
        string Now(string rel)
        {
            return Has(rel) ? rel : rel.StartsWith(BaseMods, StringComparison.OrdinalIgnoreCase) ? BaseModsOff + rel.Substring(BaseMods.Length) : rel + Off;
        }

        // The files of a library beside the mods that does not belong to UE4SS itself.
        IEnumerable<string> LibraryOf(string name)
        {
            var n = name.Replace('.', '/');
            var found = new[] { n + ".lua", n + "/" + n + ".lua" }.Select(f => ModsRel + "shared/" + f).FirstOrDefault(Has);
            if (found == null || Payload.Files.ContainsKey(found)) return new string[0];
            var top = found.Substring((ModsRel + "shared/").Length).Split('/')[0];
            return top.EndsWith(".lua", StringComparison.OrdinalIgnoreCase) ? new[] { found } : FilesUnder(ModsRel + "shared/" + top + "/").Select(f => ModsRel + "shared/" + top + "/" + f);
        }

        // Keeps what the player wrote about a mod, so that the window shows it too.
        public void Describe(Mod m, Meta meta)
        {
            var n = m.Note ?? new Note();
            if (n.Parts.Count == 0) n.Parts.AddRange(m.Parts.Where(p => KindOf(p) != Kind.Loader));
            n.Json = meta.Write();
            n.Save();
        }
    }
}
