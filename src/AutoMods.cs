using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AbyssalLauncher
{
    // AutoModLoader runs the mods of the items from where Steam keeps them, and has a list with a switch for each: "123/Name : 1    ; title".
    // It leaves a mod alone that the game folder has under the same name, whether on or off. What it cannot see there goes into its list.
    partial class Engine
    {
        const string AutoMods = ModsRel + Auto + "/my_mods.txt";
        public bool RunsAuto() { return CanStart(Auto) && Enabled(Auto) && !RunsItems(); }

        // One of its switches. Seen: it finds our copy by itself, and the switch does nothing. Starter: the script only puts the mod in place. It leaves off what is off here, but when it is
        // off itself, the loader switches off all that it has put in place, also a pak that has to stay
        class AutoSwitch { public string Name; public bool Seen, Starter; }

        // The switches for what an installed mod was imported from: one for each script and dll of the item, or for the script at the top of it, and one for each folder with paks.
        List<AutoSwitch> AutoSwitches(Mod m, List<Item> items)
        {
            var all = new List<AutoSwitch>();
            var item = m.Note == null || m.Note.Item == "" ? null : items.FirstOrDefault(i => i.Id == m.Note.Item);
            if (item == null) return all;
            Func<string, bool> has = name => m.Parts.Contains(name, StringComparer.OrdinalIgnoreCase);
            var files = item.Files.Select(f => f.FullName.Substring(item.Dir.Length).TrimStart('\\').Replace('\\', '/')).ToList();
            var names = files.Select(f => Regex.Match(f, @"^(?:(?:ue4ss/)?Mods/)?([^/]+)/(?:(?:Scripts/)?main\.lua|dlls/[^/]+\.dll)$", RegexOptions.IgnoreCase).Groups[1].Value).Where(n => n != "" && !Same(n, "Scripts") && !IsBuiltIn(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            all.AddRange(names.Where(n => has(n) || m.Note.Started.Contains(n, StringComparer.OrdinalIgnoreCase)).Select(n => new AutoSwitch { Name = n, Seen = has(n) }));
            var top = names.Count > 0 ? null : files.FirstOrDefault(f => Same(f, "Scripts/main.lua")) ?? files.FirstOrDefault(f => Same(f, "main.lua"));
            if (top != null) all.Add(new AutoSwitch { Name = "item_" + item.Id, Starter = Package.OnlyStarts(Meta.Text(Bytes(Path.Combine(item.Dir, top.Replace('/', '\\'))))) });

            var paks = files.Where(f => f.EndsWith(".pak", StringComparison.OrdinalIgnoreCase)).ToLookup(f => f.Contains("/") ? f.Substring(0, f.LastIndexOf('/')) : "", f => Path.GetFileNameWithoutExtension(f), StringComparer.OrdinalIgnoreCase);
            var one = paks.Any(a => paks.Any(b => b.Key != a.Key && (a.Key == "" || b.Key.StartsWith(a.Key + "/", StringComparison.OrdinalIgnoreCase))) || !Regex.IsMatch(a.Key, @"^[A-Za-z0-9 _\-.~/()+,'\[\]]*$") || a.Key.Contains("..")); // it makes one switch for all of them then
            foreach (var folder in paks)
            {
                var its = m.Parts.Where(p => KindOf(p) == Kind.Pak && folder.Contains(Bare(p), StringComparer.OrdinalIgnoreCase)).ToList();
                if (its.Count > 0) all.Add(new AutoSwitch { Name = one || folder.Key == "" ? "pak" : folder.Key, Seen = its.Any(p => Regex.IsMatch(p, "^Paks/((~mods|LogicMods)/)?[^/]+$", RegexOptions.IgnoreCase)) });
            }
            foreach (var s in all) s.Name = item.Id + "/" + s.Name;
            return all;
        }

        // Switches off what would run beside our copy of another name, and what was just uninstalled here. gone: that mod
        void TellAuto(Mod gone = null)
        {
            if (!RunsAuto()) return;
            var set = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var items = Workshop.Items(Root);
                if (gone != null) foreach (var s in AutoSwitches(gone, items)) set[s.Name] = false;
                foreach (var m in Mods())
                    foreach (var s in AutoSwitches(m, items).Where(s => !s.Seen)) { bool on; set[s.Name] = s.Starter && (IsOn(m) || m.Parts.Any(p => p != m.Id && Stays(p)) || set.TryGetValue(s.Name, out on) && on); }
            }
            catch (IOException e) { App.Log("{0} 打不开：{1}", Auto, e.Message); return; } // Steam is changing an item: the next time will do
            catch (UnauthorizedAccessException e) { App.Log("{0} 打不开：{1}", Auto, e.Message); return; }
            if (set.Count == 0) return;

            var code = Encoding.GetEncoding(28591); // one character for every byte, whatever it means
            var lines = (Has(AutoMods) ? code.GetString(Bytes(Full(AutoMods))) : "").Split('\n').ToList();
            var before = string.Join("\n", lines);
            foreach (var s in set)
            {
                var name = code.GetString(Encoding.UTF8.GetBytes(s.Key));
                var line = new Regex(@"^(\s*" + Regex.Escape(name) + @"\s*:\s*)[01]", RegexOptions.IgnoreCase);
                var at = lines.FindIndex(l => line.IsMatch(l)); // the first one counts
                if (at >= 0) lines[at] = line.Replace(lines[at], "${1}" + (s.Value ? "1" : "0"));
                else if (!s.Value) lines.Insert(lines.Count - (lines.Last() == "" ? 1 : 0), name + " : 0\r");
            }
            if (lines.Last() != "") lines.Add("");
            var after = string.Join("\n", lines);
            if (after != before) Write(AutoMods, code.GetBytes(after));
        }
    }
}
