using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AbyssalLauncher
{
    // Chinese or English. The sources have the Chinese texts, en.txt the English one for each of them.
    static class L
    {
        static readonly Dictionary<string, string> english = new Dictionary<string, string>();
        static bool? on;

        static L()
        {
            string zh = null;
            using (var r = new StreamReader(App.Resource("en.txt"), Encoding.UTF8))
                for (string line; (line = r.ReadLine()) != null; )
                    if (line == "" || line.StartsWith("#")) continue;
                    else if (zh == null) zh = line;
                    else { english[zh] = line; zh = null; }
        }

        // What the player chose, else the language of the game, which its mods follow too, else the one of Windows.
        public static bool English
        {
            get { return (on ?? (on = !(App.Chosen("Language") ?? Game.Language() ?? CultureInfo.CurrentUICulture.Name).StartsWith("zh", StringComparison.OrdinalIgnoreCase))).Value; }
            set { on = value; App.Choose("Language", value ? "en" : "zh"); }
        }

        // {0}, {1} … are filled in, ↵ stands for a new line.
        public static string T(string zh, params object[] with)
        {
            string text;
            var found = english.TryGetValue(zh.Replace('\n', '↵'), out text);
            if (English && found) return string.Format(text.Replace('↵', '\n'), with);
            return Regex.Replace(zh.Replace('↵', '\n'), "([\u4e00-\u9fff]?)( ?)[{]([0-9])[}]( ?)(?=([\u4e00-\u9fff]?))", m =>
            {
                var s = Convert.ToString(with[int.Parse(m.Groups[3].Value)]);
                return m.Groups[1].Value + Gap(m.Groups[1].Value + "|" + s, m.Groups[2].Value) + s + Gap(m.Groups[5].Value + "|" + new string(s.Reverse().Take(1).ToArray()), m.Groups[4].Value);
            });
        }
        // What stands between a Chinese character and a name: a space when the name has a letter or digit there, nothing when it has another character.
        static string Gap(string both, string was)
        {
            return both.Length < 3 || both[0] == '|' ? was : both[2] < 128 ? char.IsLetterOrDigit(both[2]) ? " " : was : "";
        }

        public static string List(IEnumerable<string> parts) { return string.Join(English ? ", " : "、", parts); }
        public static string Sentences(IEnumerable<string> parts) { return English ? string.Join(". ", parts) + "." : string.Join("，", parts) + "。"; }

    }
}
