using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AbyssalLauncher
{
    // The names of the files in a pak and in the .utoc beside it. Two mods that bring the same file do not get along: only one of them is used.
    // Reads the versions that Unreal Engine 5 writes; an encrypted or damaged pak gives no names.
    class Pak
    {
        readonly byte[] b;
        int at;
        Pak(byte[] data, int from) { b = data; at = from; }

        public static List<string> Names(string file)
        {
            try
            {
                var names = file.EndsWith(".utoc", StringComparison.OrdinalIgnoreCase) ? new Pak(File.ReadAllBytes(file), 0).Utoc() : Index(file);
                // what every pak brings along, or what no one looks at
                return names.Select(n => n.Replace("../", "").TrimStart('/').ToLowerInvariant()).Where(n => !Regex.IsMatch(n, @"(^|/)(assetregistry\.bin|shader(archive|assetinfo)[^/]*|[^/]+\.(txt|md|upluginmanifest|uproject))$")).Distinct().ToList();
            }
            catch (ArgumentException) { }
            catch (IndexOutOfRangeException) { }
            catch (OverflowException) { }
            catch (InvalidDataException) { }
            catch (EndOfStreamException) { }
            return new List<string>();
        }

        int Int() { at += 4; return BitConverter.ToInt32(b, at - 4); }
        long Long() { at += 8; return BitConverter.ToInt64(b, at - 8); }
        int Count(int size) { var n = Int(); if (n < 0 || (long)n * size > b.Length - at) throw new InvalidDataException(); return n; }
        string String()
        {
            var n = Int();
            var size = n < 0 ? -(long)n * 2 : n;
            if (size > b.Length - at) throw new InvalidDataException();
            at += (int)size;
            return (n < 0 ? Encoding.Unicode : Encoding.UTF8).GetString(b, at - (int)size, (int)size).TrimEnd('\0');
        }

        List<string> Utoc()
        {
            if (b.Length < 144 || Encoding.ASCII.GetString(b, 0, 16) != "-==--==--==--==-") throw new InvalidDataException();
            Func<int, int> field = i => BitConverter.ToInt32(b, i);
            int entries = field(24), blocks = field(28), flags = b[80];
            if ((flags & 2) != 0 || field(48) == 0) return new List<string>(); // encrypted, or without names
            var place = (long)field(20) + entries * 22L + field(84) * 4L + field(96) * 4L + blocks * (long)field(32) + field(36) * (long)field(40);
            if ((flags & 4) != 0) place += 4 + 2L * field(checked((int)place)) + blocks * 20L; // signatures
            at = checked((int)place);
            var mount = String();
            var folders = new int[Count(16)][];
            for (int i = 0; i < folders.Length; i++) folders[i] = new[] { Int(), Int(), Int(), Int() }; // name, first folder in it, next folder, first file
            var files = new int[Count(12)][];
            for (int i = 0; i < files.Length; i++) files[i] = new[] { Int(), Int(), Int() };             // name, next file, number
            var names = new string[Count(4)];
            for (int i = 0; i < names.Length; i++) names[i] = String();

            var found = new List<string>();
            var open = new Stack<KeyValuePair<int, string>>();
            open.Push(new KeyValuePair<int, string>(0, mount));
            for (var steps = 0; open.Count > 0 && steps <= folders.Length; steps++)
            {
                var o = open.Pop();
                var f = folders[o.Key];
                var path = o.Value + (f[0] == -1 ? "" : names[f[0]] + "/");
                for (var i = f[3]; i != -1 && found.Count <= files.Length; i = files[i][1]) found.Add(path + names[files[i][0]]);
                if (f[2] != -1) open.Push(new KeyValuePair<int, string>(f[2], o.Value));
                if (f[1] != -1) open.Push(new KeyValuePair<int, string>(f[1], path));
            }
            return found;
        }

        // The index at the end of a pak, as Unreal has written it since version 10.
        static List<string> Index(string file)
        {
            using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                Func<long, long, byte[]> read = (from, size) =>
                {
                    if (from < 0 || size < 0 || size > 200000000 || from + size > s.Length) throw new InvalidDataException();
                    s.Position = from;
                    return new BinaryReader(s).ReadBytes((int)size);
                };
                var end = read(Math.Max(0, s.Length - 256), Math.Min(256, s.Length));
                var magic = Enumerable.Range(0, Math.Max(0, end.Length - 24)).LastOrDefault(i => BitConverter.ToUInt32(end, i) == 0x5A6F12E1);
                if (magic == 0 || end[magic - 1] != 0) return new List<string>(); // no pak, or an encrypted one
                var foot = new Pak(end, magic + 4);
                if (foot.Int() < 10) return new List<string>();
                var index = new Pak(read(foot.Long(), foot.Long()), 0);
                var mount = index.String();
                index.at += 12; // how many files, seed
                if (index.Int() != 0) index.at += 36;
                if (index.Int() == 0) return new List<string>();
                var list = new Pak(read(index.Long(), index.Long()), 0);
                var found = new List<string>();
                for (var folders = list.Count(8); folders > 0; folders--)
                {
                    var folder = list.String();
                    for (var files = list.Count(8); files > 0; files--) { found.Add(mount.TrimEnd('/') + "/" + folder.TrimStart('/') + list.String()); list.at += 4; }
                }
                return found;
            }
        }
    }
}
