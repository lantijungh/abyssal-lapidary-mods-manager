using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace AbyssalLauncher
{
    // Packs a mod for other players: as a zip laid out like the game folder with a mod.json in it, or as a copy of this manager that carries
    // such a zip at its end and offers the mod when it is opened. With the file built-in.txt in the zip the mods belong to that copy: it installs
    // them at the start without a question, see Payload.
    static class Share
    {
        // The zip at the end of a file; null without one.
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

        // path ends with .exe for a copy of the manager with the mods in it, else it gets the zip alone.
        public static void Save(string path, byte[] zip)
        {
            var tmp = path + ".new";
            try
            {
                using (var to = File.Create(tmp))
                {
                    if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        using (var me = File.OpenRead(App.Exe))
                        {
                            var other = Carried(me); // the mods this copy itself was made for
                            to.Write(Read(me, 0, (int)me.Length - (other == null ? 0 : other.Length)), 0, (int)me.Length - (other == null ? 0 : other.Length));
                        }
                    to.Write(zip, 0, zip.Length);
                }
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
        // The zip for a copy of the manager with these mods built in. list: which released versions they may replace, see Payload.
        public static byte[] ZipBuiltIn(Package p, byte[] list)
        {
            var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase) { { Payload.List, list } };
            foreach (var m in p.Mods.Select(m => m.Parts[0]))
            {
                foreach (var f in m.Files) files[Packed(ModsRel + m.Id + "/" + f.Key)] = f.Value;
                files[Packed(Flag(m.Id))] = FlagText;
            }
            foreach (var f in p.Shared) files[Packed(ModsRel + "shared/" + f.Key)] = f.Value;
            return Share.Zip(files);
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
