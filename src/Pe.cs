using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AbyssalLauncher
{
    // What a dll tells about itself: when it was linked, what it offers to others and what it needs from them.
    class Pe
    {
        public readonly DateTime Linked;
        public readonly bool Wide; // 64 bits
        public readonly HashSet<string> Offers = new HashSet<string>();
        public readonly Dictionary<string, List<string>> Needs = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        readonly byte[] b;
        readonly int sections, count;

        // null when it is no dll or a damaged one
        public static Pe Read(byte[] data)
        {
            try { return new Pe(data); }
            catch (ArgumentException) { return null; }
            catch (IndexOutOfRangeException) { return null; }
            catch (InvalidDataException) { return null; }
        }

        Pe(byte[] data)
        {
            b = data;
            var head = Int(0x3C);
            if (Int(head) != 0x4550) throw new InvalidDataException();
            Linked = new DateTime(1970, 1, 1).AddSeconds((uint)Int(head + 8));
            count = Short(head + 6);
            sections = head + 24 + Short(head + 20);
            var wide = Wide = Short(head + 24) == 0x20B;
            var tables = head + 24 + (wide ? 112 : 96);
            if (Int(tables) != 0)
            {
                var offers = At(Int(tables));
                for (int i = 0, n = Int(offers + 24), names = n == 0 ? 0 : At(Int(offers + 32)); i < n; i++) Offers.Add(Name(At(Int(names + 4 * i))));
            }
            if (Int(tables + 8) == 0) return;
            for (var d = At(Int(tables + 8)); Int(d + 12) != 0; d += 20)
            {
                var names = new List<string>();
                for (var e = At(Int(d) != 0 ? Int(d) : Int(d + 16)); Int(e) != 0 || wide && Int(e + 4) != 0; e += wide ? 8 : 4)
                    if (Int(wide ? e + 4 : e) >= 0) names.Add(Name(At(Int(e)) + 2)); // the top bit stands for a number instead of a name
                Needs[Name(At(Int(d + 12)))] = names;
            }
        }

        int Int(int at) { return BitConverter.ToInt32(b, at); }
        int Short(int at) { return BitConverter.ToUInt16(b, at); }
        string Name(int at) { return Encoding.ASCII.GetString(b, at, Array.IndexOf(b, (byte)0, at) - at); }

        // From an address in memory to the place in the file.
        int At(int address)
        {
            for (int i = 0; i < count; i++)
            {
                var s = sections + 40 * i;
                if (address >= Int(s + 12) && address < Int(s + 12) + Math.Max(Int(s + 8), Int(s + 16))) return address - Int(s + 12) + Int(s + 20);
            }
            throw new InvalidDataException();
        }
    }
}
