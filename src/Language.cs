using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AbyssalLauncher
{
    // The language of the window. The sources have the Simplified Chinese texts; en.txt, ru.txt, cs.txt, ko.txt and zh-Hant.txt have a translation of each of them.
    static class L
    {
        // As the game names them, and what they call themselves.
        public static readonly string[] Codes = { "zh", "zh-Hant", "en", "ru", "ko", "cs" }, Names = { "简体中文", "繁體中文", "English", "Русский", "한국어", "Čeština" };
        static readonly Dictionary<string, Dictionary<string, string>> all = Codes.Where(c => c != "zh").ToDictionary(c => c, c => Read(c + ".txt"));
        static string code;

        static Dictionary<string, string> Read(string file)
        {
            var texts = new Dictionary<string, string>();
            string zh = null;
            using (var r = new StreamReader(App.Resource(file), Encoding.UTF8))
                for (string line; (line = r.ReadLine()) != null; )
                    if (line == "" || line.StartsWith("#")) continue;
                    else if (zh == null) zh = line;
                    else { texts[zh] = line; zh = null; }
            return texts;
        }

        // What the player chose, else the language of the game, which its mods follow too, else the one of Windows.
        public static string Code
        {
            get
            {
                if (code != null) return code;
                var chosen = App.Chosen("Language");
                code = Known(chosen ?? Game.Language() ?? CultureInfo.CurrentUICulture.Name);
                if (chosen == null) code = Known(Game.Spoken(code)); // after that, as looking for the game may write to the log, in some language
                return code;
            }
            set { code = value; App.Choose("Language", value); }
        }
        // zh-Hans, zh-TW, ru-RU … as one of the codes. English for a language that is not here.
        static string Known(string name)
        {
            if (name.StartsWith("zh", StringComparison.OrdinalIgnoreCase)) return Regex.IsMatch(name, "[-_](Hant|TW|HK|MO)", RegexOptions.IgnoreCase) ? "zh-Hant" : "zh";
            return Codes.FirstOrDefault(c => App.Same(c, name.Split('-', '_')[0])) ?? "en";
        }
        public static bool English { get { return Code == "en"; } set { Code = value ? "en" : "zh"; } }
        public static bool Chinese { get { return Code.StartsWith("zh"); } }
        // What an author has written in several languages: which one to take, the best first.
        public static IEnumerable<string> Order { get { return new[] { Code }.Concat(Chinese ? new[] { "zh", "en" } : new[] { "en", "zh" }).Distinct(); } }

        // {0}, {1} … are filled in, ↵ stands for a new line. A text without a translation comes in English, or else as it is.
        public static string T(string zh, params object[] with) { return Say(zh, 0, with); }
        // For a narrow place: a translation may have a shorter form behind a ¦.
        public static string Short(string zh, params object[] with) { return Say(zh, 1, with); }
        static string Say(string zh, int form, object[] with)
        {
            string text = null, key = zh.Replace('\n', '↵');
            var found = Code != "zh" && (all[Code].TryGetValue(key, out text) || !Chinese && all["en"].TryGetValue(key, out text));
            text = (found ? text.Split('¦').Take(form + 1).Last() : key).Replace('↵', '\n');
            if (found && !Chinese) return Code == "ko" ? Particles(string.Format(text, with)) : string.Format(text, with);
            return Regex.Replace(text, "([\u4e00-\u9fff]?)( ?)[{]([0-9])[}]( ?)(?=([\u4e00-\u9fff]?))", m =>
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
        // Many Korean particles have a form of their own behind a consonant. ko.txt has both forms, such as 을(를), and the end of the name before it decides.
        // Behind a Latin letter both stay, as nobody can tell how the name is read.
        static string Particles(string text)
        {
            return Regex.Replace(text, @"([가-힣0-9])([)\]’”""']*)(?:(을|이|은|과)\((를|가|는|와)\)|\(으\)로)", m =>
            {
                var c = m.Groups[1].Value[0];
                if (c <= '9') c = "영일이삼사오육칠팔구"[c - '0'];
                var last = (c - '가') % 28; // the consonant at the end of the syllable: 0 is none, 8 is ㄹ
                return m.Groups[1].Value + m.Groups[2].Value + (m.Groups[3].Success ? m.Groups[last > 0 ? 3 : 4].Value : last == 0 || last == 8 ? "로" : "으로");
            });
        }

        // What a text says of the thing it begins with, for a place that shows the name already. What ties the two together goes with the name:
        // the space, the colon or dash in Russian and the particle in Korean.
        public static string Without(string name, string text)
        {
            if (name != "" && text.StartsWith(name)) text = Regex.Replace(text.Substring(name.Length), @"^(은\(는\)|이\(가\)|을\(를\)|에서|[은는이가을를])?[\s:—]+", "");
            return text == "" ? "" : char.ToUpper(text[0]) + text.Substring(1);
        }

        // Between two sentences, and between the parts of one.
        public static string Space { get { return Chinese ? "" : " "; } }
        public static string Comma { get { return Chinese ? "，" : ", "; } }
        public static string Semicolon { get { return Chinese ? "；" : "; "; } }
        public static string List(IEnumerable<string> parts) { return string.Join(Chinese ? "、" : ", ", parts); }
        public static string Sentences(IEnumerable<string> parts) { return Chinese ? string.Join("，", parts) + "。" : string.Join(". ", parts) + "."; }
    }
}
