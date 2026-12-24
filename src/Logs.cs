using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AbyssalLauncher
{
    // The log of UE4SS, to be read or sent to the author of a mod. UE4SS begins it anew whenever the game starts, so copies of the last runs lie in the data folder.
    // They do not name the player: the log is full of paths, and people post it where everybody can read it.
    static class Logs
    {
        const int Runs = 5, Half = 5 << 20; // how many are kept; what is taken of the beginning and of the end of a very long one
        const string Stamp = "yyyyMMdd-HHmmss";
        static readonly Regex name = new Regex(@"^UE4SS-(\d{8}-\d{6})[.]log$"), time = new Regex(@"^\W?(\d{4})-(\d\d)-(\d\d) (\d\d):(\d\d):(\d\d)"),
            joined = new Regex(@"(?<=[^\n])\[(?=\d{4}-\d\d-\d\d \d\d:\d\d:\d\d[.]\d+\] )"); // UE4SS does not end the line after what a mod prints

        static string Dir { get { return Path.Combine(App.DataDir, "logs"); } }

        // The copies, the newest first.
        public static List<string> Kept()
        {
            return !Directory.Exists(Dir) ? new List<string>() : Directory.GetFiles(Dir).Where(f => name.IsMatch(Path.GetFileName(f))).OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal).ToList();
        }
        // When the game was started.
        public static DateTime Start(string copy) { return DateTime.ParseExact(name.Match(Path.GetFileName(copy)).Groups[1].Value, Stamp, CultureInfo.InvariantCulture); }

        // Copies the log as it is now. Nothing depends on it, so it never stands in the way of what the player wants to do.
        public static void Keep(Engine e)
        {
            try
            {
                var f = new FileInfo(e.LogFile);
                if (!f.Exists || f.Length == 0) return;
                var text = Read(f.FullName).TrimStart('\uFEFF');
                var at = time.Match(text);
                DateTime start;
                if (!at.Success || !DateTime.TryParseExact(at.Groups[1].Value + at.Groups[2].Value + at.Groups[3].Value + "-" + at.Groups[4].Value + at.Groups[5].Value + at.Groups[6].Value, Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out start)) start = f.LastWriteTime;
                Directory.CreateDirectory(Dir);
                File.WriteAllText(Path.Combine(Dir, "UE4SS-" + start.ToString(Stamp, CultureInfo.InvariantCulture) + ".log"), joined.Replace(Nameless(text, e.Root), "\n[").Replace("\r\n", "\n").Replace("\n", "\r\n"), new UTF8Encoding(true)); // so that every Notepad shows it right
                foreach (var old in Kept().Skip(Runs)) File.Delete(old);
            }
            catch (IOException x) { App.Log("模组日志没有保存成功：{0}", x.Message); }
            catch (UnauthorizedAccessException x) { App.Log("模组日志没有保存成功：{0}", x.Message); }
        }

        // The whole file, or its beginning and its end when a mod has written far too much.
        static string Read(string path)
        {
            using (var s = Engine.Shared(path))
            {
                if (s.Length <= 2 * Half) return Part(s, 0, s.Length);
                string first = Part(s, 0, Half), last = Part(s, s.Length - Half, Half);
                return first.Substring(0, first.LastIndexOf('\n') + 1) + "[... " + (s.Length - 2 * Half >> 20) + " MB ...]\n" + last.Substring(last.IndexOf('\n') + 1);
            }
        }
        static string Part(Stream s, long from, long length)
        {
            var b = new byte[length];
            s.Position = from;
            var n = 0;
            for (int more; n < b.Length && (more = s.Read(b, n, b.Length - n)) > 0; ) n += more;
            return Encoding.UTF8.GetString(b, 0, n);
        }

        // Takes the name of the player out of the paths of a text. Elsewhere it stays, for it can be a word like any other.
        public static string Nameless(string text, string root) { return Nameless(text, root, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)); }
        // home: the folder of the player, C:\Users\Ann. root: the game, which can lie in another folder with that name.
        public static string Nameless(string text, string root, string home)
        {
            const string gap = @"[\\/]{1,4}", letter = @"[^\\/:*?""<>|\r\n]", end = @"(?![\w~-]|[.]\w)", hidden = "<user>";
            const RegexOptions loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
            var own = Path.GetFileName(home.TrimEnd('\\'));
            foreach (var path in new[] { home, root }.Where(p => own != "" && !string.IsNullOrEmpty(p)))
            {
                var parts = path.TrimEnd('\\').Split('\\');
                for (var i = parts.Length - 1; i > 0; i--)
                    if (App.Same(parts[i], own)) text = Regex.Replace(text, "(?<=" + string.Join(gap, parts.Take(i).Select(Regex.Escape)) + gap + ")" + Regex.Escape(own) + end, hidden, loose);
            }
            text = Regex.Replace(text, @"(?<=(?:[A-Za-z]:|HarddiskVolume\d+)" + gap + ")(Users" + gap + ")(?!(?:Public|Default|All Users)" + gap + ")" + letter + "+(?=" + gap + ")", "$1" + hidden, loose); // also of somebody else, and in the short form ANN~1
            text = Regex.Replace(text, @"([.]{3}(?:" + letter + @"*[\\/])*)" + letter + "+(?=" + gap + @"AppData[\\/])", "$1" + hidden, loose); // Lua leaves out the beginning of a long path
            return Regex.Replace(text, @"\b7656119\d{10}\b", "<steam id>");
        }
    }
}
