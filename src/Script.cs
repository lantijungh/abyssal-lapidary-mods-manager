using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace AbyssalLauncher
{
    // A table as a script writes it. Numbers, true and false are text in it, and what has no name there goes by 1, 2, 3 and so on.
    class Table : Dictionary<string, object>
    {
        public string Text(string name, string other = "") { object v; return TryGetValue(name, out v) && v is string ? (string)v : other; }
        public Table Inner(string name) { object v; return TryGetValue(name, out v) ? v as Table : null; }
    }

    // Reads the Lua files of a mod without running them: which keys it registers, which functions of the game it hooks and which modules it needs.
    // It follows names, tables, joined texts and functions that pass their arguments on. What it cannot tell for sure it leaves out.
    class Script
    {
        public readonly HashSet<string> Keys = new HashSet<string>(), Hooks = new HashSet<string>(), Needs = new HashSet<string>();
        public readonly HashSet<string> Beside = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // the folders of other mods that it loads files from: it stops without them. ../Name can also be a folder of its own
        public readonly bool Binds;                                               // does it register keys at all?
        public readonly Dictionary<string, string> Choices = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // names such as key_sort that stand for a key: a settings file can have another one for them

        struct Token { public char Kind; public string Text; }                    // n: name, s: text, d: number, o: sign
        class Function { public string Name; public List<string> Takes = new List<string>(); public int Parent; public bool Guarded; }
        class Loop { public List<string> Names = new List<string>(); public int At, Over = -1, First = -1, Last = -1, Parent; public bool Listed; } // Over: the table it goes through, Listed: only what has no name in it; First and Last: the numbers of "for i = 1, 6"
        // What is known where a call stands: the arguments of the function around it (their first tokens), or the names of a loop in one of its turns. Outer: what is known around that; From: where the values of a loop come from.
        class Call { public Dictionary<string, int> Args = new Dictionary<string, int>(); public Dictionary<string, string> Texts = new Dictionary<string, string>(); public Call Outer, From; public int Of = -1, Loop = -1; }
        struct Open { public string Table; public int Function, Loop; }
        struct Entry { public string Name; public int Key, Value; public bool Listed; } // of a table: Key is the first token between [ and ], or -1

        readonly List<Token> t = new List<Token>();
        readonly List<int> around = new List<int>();                              // the innermost function around each token
        readonly List<int> turning = new List<int>();                             // and the innermost loop
        readonly List<Function> functions = new List<Function>();
        readonly List<Loop> loops = new List<Loop>();
        readonly List<int> returned = new List<int>();                            // what a file hands to the one that requires it
        readonly List<int> atOnce = new List<int>();                              // the calls that every start of the file comes to: in no function, and under no condition
        readonly Dictionary<string, List<int>> values = new Dictionary<string, List<int>>(), fields = new Dictionary<string, List<int>>(), calls = new Dictionary<string, List<int>>();
        int steps, looks, ends;

        static readonly Regex Lexer = new Regex(@"--\[(=*)\[.*?\]\1\]|--[^\n]*|\[(=*)\[(?<s>.*?)\]\2\]|""(?<s>(?:\\.|[^""\\\n])*)""|'(?<s>(?:\\.|[^'\\\n])*)'"
            + @"|(?<n>[A-Za-z_]\w*)|(?<d>0[xX][0-9a-fA-F]+|\d+(?:\.\d+)?)|(?<o>\.\.\.|\.\.|::|[=~<>]=|[^\s\w])", RegexOptions.Singleline | RegexOptions.Compiled);
        static readonly Regex FunctionPath = new Regex(@"^/(Script|Game)/[^\s:]+:\w+$");
        static readonly string[] Opening = { "(", "[", "{", "function", "do", "if", "repeat" }, Closing = { ")", "]", "}", "end", "until" };

        public Script(IEnumerable<string> files)
        {
            foreach (var f in files)
            {
                var from = t.Count;
                foreach (Match m in Lexer.Matches(f))
                    foreach (var kind in "sndo")
                        if (m.Groups[kind.ToString()].Success) { t.Add(new Token { Kind = kind, Text = m.Groups[kind.ToString()].Value }); break; }
                t.Add(new Token { Kind = 'o', Text = ";" });
                Walk(from);
            }
            var keys = new Dictionary<string, HashSet<string>>();
            foreach (var name in new[] { "RegisterKeyBind", "RegisterKeyBindAsync" })
                Follow(name, (site, args, call) =>
                {
                    int n;
                    var key = args.Count < 2 ? null : Known.Key(Value(args[0], call, 0, out n));
                    var with = args.Count < 3 ? "" : Modifiers(args[1], call, 0);
                    if (key == null || with == null) return false;
                    if (site.Contains("/") && !(args.Count > 2 && Is(args[1], "{"))) site = site.Substring(site.IndexOf('/')); // the same turn of a loop
                    if (!keys.ContainsKey(site)) keys[site] = new HashSet<string>();
                    keys[site].Add(with + key);
                    return true;
                });
            // "if mods then RegisterKeyBind(key, mods, f) else RegisterKeyBind(key, f) end": the one with modifiers is meant
            var held = new Regex("^(Ctrl|Shift|Alt)[+]");
            foreach (var k in keys.Values) Keys.UnionWith(k.Where(x => held.IsMatch(x) || !k.Any(y => held.IsMatch(y) && y.EndsWith("+" + x))));
            Binds = t.Any(x => x.Kind == 'n' && x.Text.StartsWith("RegisterKeyBind"));
            foreach (var f in fields.Where(f => Binds && f.Key.IndexOf("key", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                var said = f.Value.Select(i => { int n; return Known.Chosen(Value(i, null, 0, out n)); }).Where(k => k != null).Distinct().Take(2).ToList();
                if (said.Count == 1) Choices[f.Key] = said[0];
            }
            foreach (var name in new[] { "RegisterHook", "Prefix", "Postfix" }) // the last two belong to BaseMod
                Follow(name, (site, args, call) =>
                {
                    int n;
                    var path = args.Count == 0 ? null : Value(args[0], call, 0, out n);
                    if (path != null && FunctionPath.IsMatch(path)) Hooks.Add(path);
                    return path != null;
                });
            if (t.Any(x => x.Kind == 'n' && (x.Text == "RegisterHook" || x.Text == "BaseMod"))) Hooks.UnionWith(t.Where(x => x.Kind == 's' && FunctionPath.IsMatch(x.Text)).Select(x => x.Text));
            for (int i = 0; i < t.Count - 2; i++)
                if (t[i].Kind == 'n' && t[i].Text == "require" && !Guarded(i))
                    if (t[i + 1].Kind == 's') Needs.Add(t[i + 1].Text);
                    else if (Is(i + 1, "(") && t[i + 2].Kind == 's' && Is(i + 3, ")")) Needs.Add(t[i + 2].Text);
            foreach (var m in atOnce.Where(Must).Select(i => Neighbour.Match(Regex.Replace(End(i + 2, 0), @"[\\/]+", "/"))).Where(m => m.Success)) Beside.Add(m.Groups["near"].Value + m.Groups["name"].Value);
        }

        // The other mod in dofile(folder .. "../../Other/keys.lua"), and in the same with ue4ss/Mods/Other/keys.lua or, from the folder of the mod itself, ../Other/keys.lua. All mods share the folder shared.
        static readonly Regex Neighbour = new Regex(@"^(?:.*/)?(?:(?:Mods|\.\./\.\.)/|(?<near>(?<!\.\./)\.\./))(?!shared/)(?<name>\w[^/<>:""|?*\x00-\x1f]*)/", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        // Does it load a file here that has to be there? dofile stops without it, the others only when their result is called or asserted.
        bool Must(int i)
        {
            var start = i;
            while (Is(start - 1, ".")) start -= 2;
            if (Is(start - 1, "and") || Is(start - 1, "or")) return false;
            return Is(i, "dofile") || (Is(i, "loadfile") || Is(i, "loadlib")) && (Is(start - 1, "(") && Is(start - 2, "assert") || Is(Behind(i + 1), "("));
        }
        // The first token behind the bracket that opens at i.
        int Behind(int i)
        {
            for (int deep = 0; i < t.Count; i++)
                if (Is(i, "(") || Is(i, "[") || Is(i, "{")) deep++;
                else if ((Is(i, ")") || Is(i, "]") || Is(i, "}")) && --deep == 0) return i + 1;
            return i;
        }
        // The end of a joined text, as far as it can be told: "../../Other/keys.lua" of here() .. "../../Other/keys.lua".
        string End(int i, int deep)
        {
            for (var text = ""; ; i++)
            {
                if (deep > 0 && ++ends > 3000) return "";
                int next, end = Is(i, "(") ? Behind(i) : i + 1;
                while (true)
                    if ((Is(end, ".") || Is(end, ":")) && IsName(end + 1)) end += 2;
                    else if (Is(end, "(") || Is(end, "[")) end = Behind(end);
                    else break;
                next = end;
                var part = i < t.Count && t[i].Kind == 's' ? t[i].Text : Part(i, null, 0, out next);
                bool sure;
                if (part != null && next == end) text += part;
                else
                {
                    var from = IsName(i) && end == i + 1 && deep < 6 ? Places(new List<string> { t[i].Text }, null, 0, out sure).Select(p => End(p.Key, deep + 1)).Distinct().Take(2).ToList() : new List<string>();
                    text = from.Count == 1 ? from[0] : "";
                }
                if (!Is(end, "..")) return text;
                i = end;
            }
        }

        // Does this code use BaseMod, which hands its mods a table of that name? A remark does not count.
        // only: and it never asks whether the table is there, so without BaseMod it stops at once.
        public static bool UsesBaseMod(string code, bool only)
        {
            var words = Lexer.Matches(code).Cast<Match>().Where(m => "sndo".Any(k => m.Groups[k.ToString()].Success)).Select(m => m.Groups["s"].Success ? "\"" + m.Groups["s"].Value : m.Value).ToList();
            Func<int, string, bool> at = (i, any) => i >= 0 && i < words.Count && any.Split(' ').Contains(words[i]);
            var all = Enumerable.Range(0, words.Count).Where(i => words[i] == "BaseMod").ToList();
            Func<int, bool> asks = i => at(i + 1, "== ~= and or then =") || at(i - 1, "if elseif while not and or == ~= .") && !at(i + 1, ". :") || at(i - 1, "(") && at(i - 2, "type tostring");
            return all.Any(i => at(i + 1, ". :")) && !(only && (all.Any(asks) || words.Contains("\"BaseMod")));
        }

        // The table that a file returns, when there is nothing else in it. null for one that would have to be run to know it.
        public static Table Returned(string code)
        {
            var words = new Script(new[] { code }).t;
            var at = 0;
            Func<string, bool> sees = sign => at < words.Count && words[at].Kind != 's' && words[at].Text == sign, next = sign => { if (!sees(sign)) return false; at++; return true; };
            Action<string> must = sign => { if (!next(sign)) throw new FormatException(); };
            Func<int, object> value = null;
            value = deep =>
            {
                var less = next("-");
                if (at >= words.Count || deep > 20) throw new FormatException();
                var x = words[at++];
                if (x.Kind == 'd') return (less ? "-" : "") + x.Text;
                if (less) throw new FormatException();
                if (x.Kind == 's') return Regex.Replace(x.Text, @"\\(\r?\n|.)", m => m.Value == "\\n" ? "\n" : m.Value == "\\t" ? "\t" : m.Groups[1].Value, RegexOptions.Singleline);
                if (x.Text == "true" || x.Text == "false") return x.Text;
                if (x.Text == "nil") return null;
                if (x.Kind != 'o' || x.Text != "{") throw new FormatException();
                var all = new Table();
                for (var n = 0; !next("}"); )
                {
                    string name = null;
                    if (next("[")) { name = value(deep + 1) as string; must("]"); must("="); }
                    else if (at + 1 < words.Count && words[at].Kind == 'n' && words[at + 1].Kind == 'o' && words[at + 1].Text == "=") { name = words[at].Text; at += 2; }
                    all[name ?? (++n).ToString()] = value(deep + 1);
                    if (!next(",") && !next(";") && !sees("}")) throw new FormatException();
                }
                return all;
            };
            try { return next("return") ? value(0) as Table : null; }
            catch (FormatException) { return null; }
        }

        bool Is(int i, string sign) { return i >= 0 && i < t.Count && t[i].Kind != 's' && t[i].Text == sign; }
        bool IsName(int i) { return i >= 0 && i < t.Count && t[i].Kind == 'n'; }

        // Is the token inside a pcall(function() … end)? Then the mod gets along without it.
        bool Guarded(int i) { for (var f = around[i]; f >= 0; f = functions[f].Parent) if (functions[f].Guarded) return true; return false; }

        // Notes where names get their values, where functions are called and which function each token belongs to.
        void Walk(int from)
        {
            var open = new Stack<Open>();
            int inside = -1, loop = -1, next = -1; // next: a loop whose "do" is still to come
            string target = null;
            for (int i = from; i < t.Count; i++)
            {
                around.Add(inside); turning.Add(loop);
                if (t[i].Kind == 's' || t[i].Kind == 'd') continue;
                var x = t[i].Text;
                if (x == "=")
                {
                    target = Target(i, open.Count > 0 ? open.Peek().Table : null);
                    if (target == null) continue;
                    Note(values, target, i + 1);
                    Note(fields, target.Substring(target.LastIndexOf('.') + 1), i + 1);
                }
                else if (x == "{") open.Push(new Open { Table = Is(i - 1, "=") && target != null ? target : "#", Function = -1, Loop = loop });
                else if (x == "function")
                {
                    var f = new Function { Parent = inside, Guarded = Is(i - 1, "(") && (Is(i - 2, "pcall") || Is(i - 2, "xpcall")), Name = Is(i - 1, "=") ? target : null };
                    var j = i + 1;
                    for (; j < t.Count && !Is(j, "("); j++) if (IsName(j)) f.Name = t[j].Text;
                    for (j++; j < t.Count && !Is(j, ")"); j++) if (IsName(j)) f.Takes.Add(t[j].Text);
                    if (f.Name != null) f.Name = f.Name.Substring(f.Name.LastIndexOf('.') + 1);
                    inside = functions.Count;
                    functions.Add(f);
                    open.Push(new Open { Function = inside, Loop = loop });
                }
                else if (x == "for") { loops.Add(Head(i, loop)); next = loops.Count - 1; }
                else if (x == "do" || x == "if" || x == "repeat")
                {
                    open.Push(new Open { Function = -1, Loop = loop });
                    if (x == "do" && next >= 0) { loop = next; next = -1; }
                }
                else if ((x == "}" || x == "end" || x == "until") && open.Count > 0)
                {
                    var o = open.Pop();
                    if (o.Function >= 0) inside = functions[o.Function].Parent;
                    loop = o.Loop;
                }
                else if (x == "return" && inside < 0) returned.Add(i + 1);
                else if (t[i].Kind == 'n' && Is(i + 1, "(") && !IsHeader(i)) { Note(calls, x, i + 1); if (open.Count == 0) atOnce.Add(i); }
            }
        }
        static void Note(Dictionary<string, List<int>> where, string name, int at)
        {
            List<int> l;
            if (!where.TryGetValue(name, out l)) where[name] = l = new List<int>();
            l.Add(at);
        }

        // "for a, b in pairs(T) do", "for i = 1, #T do" or "for i = 1, 6 do"
        Loop Head(int i, int parent)
        {
            var l = new Loop { At = i, Parent = parent };
            var j = i + 1;
            while (IsName(j)) { l.Names.Add(t[j].Text); if (!Is(++j, ",")) break; j++; }
            if (Is(j, "="))
            {
                l.First = j + 1;
                for (int k = j + 1, deep = 0; k < t.Count && k < j + 60 && !Is(k, "do"); k++)
                    if (Is(k, "(") || Is(k, "[") || Is(k, "{")) deep++;
                    else if (Is(k, ")") || Is(k, "]") || Is(k, "}")) deep--;
                    else if (deep == 0 && Is(k, ",")) { l.Last = k + 1; break; }
            }
            else if (Is(j, "in") && (Is(j + 1, "pairs") || Is(j + 1, "ipairs")) && Is(j + 2, "(")) { l.Listed = Is(j + 1, "ipairs"); l.Over = j + 3; }
            else if (Is(j, "in") && Is(j + 1, "next") && Is(j + 2, ",")) l.Over = j + 3;
            return l;
        }

        // "function A.B:name(" is no call
        bool IsHeader(int i) { while (Is(i - 1, ".") || Is(i - 1, ":")) i -= 2; return Is(i - 1, "function"); }

        // The full name of what is assigned at a '=': A.B.C, or the field of the table around it. null for "a, b = …" and the like.
        string Target(int eq, string table)
        {
            var i = eq - 1;
            string name;
            if (Is(i, "]") && i > 1 && t[i - 1].Kind == 's' && Is(i - 2, "[")) { name = t[i - 1].Text; i -= 3; }
            else if (IsName(i)) { name = t[i].Text; i--; }
            else return null;
            if (table != null) return table + "." + name;
            if (Is(eq - 1, "]")) { if (!IsName(i)) return null; name = t[i].Text + "." + name; i--; }
            for (; Is(i, ".") && IsName(i - 1); i -= 2) name = t[i - 1].Text + "." + name;
            return Is(i, ",") || Is(i, ".") || Is(i, "]") ? null : name;
        }

        // The first token of each argument of the call that opens at i, or of each value in the table that does.
        List<int> Args(int i)
        {
            var args = new List<int>();
            if (!Is(i + 1, ")") && !Is(i + 1, "}")) args.Add(i + 1);
            for (int deep = 0, j = i + 1; j < t.Count; j++)
            {
                if (t[j].Kind != 'n' && t[j].Kind != 'o') continue;
                if (Opening.Contains(t[j].Text)) deep++;
                else if (Closing.Contains(t[j].Text)) { if (deep-- == 0) break; }
                else if (deep == 0 && (t[j].Text == "," || t[j].Text == ";" && Is(i, "{"))) args.Add(j + 1);
            }
            return args;
        }

        // What stands in the table that opens at i. Without a name it has its number.
        List<Entry> Entries(int i)
        {
            var all = new List<Entry>();
            var n = 0;
            foreach (var at in Args(i).Where(a => !Is(a, "}")))
                if (Is(at, "["))
                {
                    var end = at + 1;
                    for (int deep = 0; end < t.Count && !(deep == 0 && Is(end, "]")); end++) if (Is(end, "[") || Is(end, "(")) deep++; else if (Is(end, "]") || Is(end, ")")) deep--;
                    int next;
                    if (Is(end + 1, "=")) all.Add(new Entry { Name = Value(at + 1, null, 0, out next), Key = at + 1, Value = end + 2 });
                }
                else if (IsName(at) && Is(at + 1, "=")) all.Add(new Entry { Name = t[at].Text, Key = -1, Value = at + 2 });
                else all.Add(new Entry { Name = (++n).ToString(), Key = -1, Value = at, Listed = true });
            return all;
        }

        // Hands every call of a function to take, also as pcall(name, …) or hook(A.name, …). When take cannot tell its arguments because they come from
        // a loop or the function around the call, it gets them again for every turn of the loop and every call of the function.
        void Follow(string name, Func<string, List<int>, Call, bool> take)
        {
            for (int i = 0; i < t.Count; i++)
            {
                if (t[i].Kind != 'n' || t[i].Text != name || IsHeader(i)) continue;
                if (Is(i + 1, "(")) { Out(i, Args(i + 1), new List<Call>(), 3, take); continue; }
                var from = i;
                while (Is(from - 1, ".")) from -= 2;
                if (Is(i + 1, ",") && Is(from - 1, "(")) Out(i, Args(from - 1).Skip(1).ToList(), new List<Call>(), 3, take);
            }
        }
        // chain: the loops and calls that lead here, the innermost first.
        void Out(int site, List<int> args, List<Call> chain, int more, Func<string, List<int>, Call, bool> take)
        {
            if (++steps > 20000) return;
            int before = chain.Count, f = around[site];
            List<int> from = null;
            while (f >= 0 && (functions[f].Name == null || functions[f].Takes.Count == 0 || !calls.TryGetValue(functions[f].Name, out from))) f = functions[f].Parent;
            for (var l = turning[site]; l >= 0 && (f < 0 || Within(loops[l].At, f)); l = loops[l].Parent) Link(chain, new Call { Loop = l });
            if (!take(site + "", args, chain.FirstOrDefault()) && !Turn(chain, chain.Count - 1, site + "", args, take) && more > 0 && f >= 0)
                foreach (var at in from)
                {
                    var given = Args(at);
                    var call = new Call { Of = f };
                    for (int k = 0; k < functions[f].Takes.Count; k++) call.Args[functions[f].Takes[k]] = k < given.Count ? given[k] : -1;
                    Link(chain, call);
                    Out(at, args, chain, more - 1, take);
                    chain.RemoveAt(chain.Count - 1);
                }
            chain.RemoveRange(before, chain.Count - before);
            if (before > 0) chain[before - 1].Outer = null;
        }
        static void Link(List<Call> chain, Call call) { if (chain.Count > 0) chain[chain.Count - 1].Outer = call; chain.Add(call); }

        // Goes through the turns of the loops, those of the outermost first. A loop whose table cannot be told is passed over. Was take content in any of them?
        bool Turn(List<Call> chain, int k, string site, List<int> args, Func<string, List<int>, Call, bool> take)
        {
            if (++steps > 20000) return true;
            while (k >= 0 && chain[k].Loop < 0) k--;
            if (k < 0) return chain.Any(c => c.Loop >= 0) && take(site, args, chain[0]);
            var here = chain[k];
            var turns = Turns(loops[here.Loop], here.Outer);
            var any = false;
            for (int n = 0; n < turns.Count; n++)
            {
                here.Args = turns[n].Args; here.Texts = turns[n].Texts; here.From = turns[n].From;
                any |= Turn(chain, k - 1, site + "/" + here.Loop + ":" + n, args, take);
            }
            here.Args = new Dictionary<string, int>(); here.Texts = new Dictionary<string, string>(); here.From = null;
            return turns.Count > 0 ? any : Turn(chain, k - 1, site, args, take);
        }

        // What the names of a loop stand for in each of its turns.
        List<Call> Turns(Loop l, Call call)
        {
            const int most = 60;
            var turns = new List<Call>();
            if (l.Names.Count == 0) return turns;
            if (l.First >= 0)
            {
                int next, first, last;
                var table = Is(l.Last, "#") ? Table(l.Last + 1, call, 0) : null;
                if (!int.TryParse(Value(l.First, call, 0, out next), out first)) return turns;
                if (table != null) last = Entries(table.Value.Key).Count(e => e.Listed);
                else if (!int.TryParse(Value(l.Last, call, 0, out next), out last)) return turns;
                for (int i = first; i <= last && turns.Count < most; i++) { var c = new Call(); c.Texts[l.Names[0]] = i + ""; turns.Add(c); }
                return turns;
            }
            var over = l.Over < 0 ? null : Table(l.Over, call, 0);
            if (over == null) return turns;
            foreach (var e in Entries(over.Value.Key).Where(e => e.Listed || !l.Listed).Take(most))
            {
                var c = new Call { From = over.Value.Value };
                if (e.Key >= 0) c.Args[l.Names[0]] = e.Key; else c.Texts[l.Names[0]] = e.Name;
                if (l.Names.Count > 1) c.Args[l.Names[1]] = e.Value;
                turns.Add(c);
            }
            return turns;
        }

        // The table an expression stands for: where it opens, and what is known there. null when it cannot be told.
        KeyValuePair<int, Call>? Table(int i, Call call, int deep)
        {
            while (Is(i, "(")) i++;
            if (i < 0 || i >= t.Count || deep > 8 || ++looks > 40000) return null;
            if (Is(i, "{")) return new KeyValuePair<int, Call>(i, call);
            int next;
            bool sure;
            IEnumerable<KeyValuePair<int, Call>> from;
            if (Is(i, "require")) from = returned.Select(r => new KeyValuePair<int, Call>(r, null));
            else
            {
                var path = Path(i, call, deep, out next);
                if (path == null || Is(next, "(")) return null;
                from = Places(path, call, deep, out sure);
            }
            var found = from.Select(p => Table(p.Key, p.Value, deep + 1)).Where(p => p != null && !Is(p.Value.Key + 1, "}")).GroupBy(p => p.Value.Key).Select(g => g.First()).Take(2).ToList();
            return found.Count == 1 ? found[0] : null;
        }

        // The text or number an expression stands for, or null. next is the first token behind it.
        string Value(int i, Call call, int deep, out int next)
        {
            var v = Part(i, call, deep, out next);
            while (Is(next, "..")) { int n; var more = Part(next + 1, call, deep, out n); v = v == null || more == null ? null : v + more; next = n; }
            if (Is(next, "or")) { var other = Value(next + 1, call, deep + 1, out next); return v ?? other; }
            return next < t.Count && t[next].Kind == 'o' && "+-*/%^(:<>~=".IndexOf(t[next].Text[0]) >= 0 || Is(next, "and") ? null : v;
        }

        string Part(int i, Call call, int deep, out int next)
        {
            next = i + 1;
            if (i < 0 || i >= t.Count || deep > 8 || ++looks > 40000) return null;
            if (t[i].Kind == 's') return t[i].Text;
            if (t[i].Kind == 'd') return Number(t[i].Text);
            if (Is(i, "(")) { var v = Value(i + 1, call, deep + 1, out next); if (!Is(next, ")")) return null; next++; return v; }
            var path = Path(i, call, deep, out next);
            if (path == null) return null;
            if (path[0] == "Key" && path.Count == 2) return path[1];
            for (var c = path.Count == 1 ? call : null; c != null && !c.Args.ContainsKey(path[0]); c = c.Outer) if (c.Texts.ContainsKey(path[0])) return c.Texts[path[0]];
            bool sure;
            var found = Places(path, call, deep, out sure).Select(p => { int n; return Value(p.Key, p.Value, deep + 1, out n); }).Where(v => v != null).Distinct().Take(2).ToList();
            return found.Count == 0 || found.Count > 1 && !sure ? null : found[0];
        }

        static string Number(string s)
        {
            long hex;
            return s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && long.TryParse(s.Substring(2), NumberStyles.HexNumber, null, out hex) ? hex.ToString() : s;
        }

        // A name with the fields behind it: A.b["c"][d]. null when one of them cannot be told.
        List<string> Path(int i, Call call, int deep, out int next)
        {
            next = i + 1;
            if (!IsName(i)) return null;
            var path = new List<string> { t[i].Text };
            while (true)
            {
                if (Is(next, ".") && IsName(next + 1)) { path.Add(t[next + 1].Text); next += 2; continue; }
                if (!Is(next, "[")) return path.Contains(null) ? null : path;
                int n;
                path.Add(Value(next + 1, call, deep + 1, out n));
                if (!Is(n, "]")) return null;
                next = n + 1;
            }
        }

        // Where the value of a name stands: the argument of a call, or what was assigned to it. Without the full name its last part has to do.
        // sure: when there is none, the name stands for nothing.
        IEnumerable<KeyValuePair<int, Call>> Places(List<string> path, Call call, int deep, out bool sure)
        {
            int arg;
            List<int> at;
            var none = new KeyValuePair<int, Call>[0];
            sure = true;
            for (var c = call; c != null; c = c.Outer)
            {
                var its = c.Loop >= 0 && loops[c.Loop].Names.Contains(path[0]);
                if (!c.Args.TryGetValue(path[0], out arg)) { if (!its) continue; sure = false; if (path.Count == 1) return none; break; } // a loop that is not in one of its turns
                var place = new KeyValuePair<int, Call>(arg, c.Loop >= 0 ? c.From : c.Outer);
                if (path.Count == 1) return new[] { place };
                var known = false;
                var inner = Inside(Table(place.Key, place.Value, deep + 1), path, 1, deep + 1, ref known);
                if (known) return inner;
                break;
            }
            sure = true;
            if (values.TryGetValue(string.Join(".", path), out at))
            {
                // a name of the function that is called or of the loop, as in "local key = Key[name]": there its arguments are known
                for (var c = call; c != null; c = c.Loop < 0 ? null : c.Outer)
                {
                    var here = at.Where(i => c.Loop < 0 ? Within(i, c.Of) : Turning(i, c.Loop)).Select(i => new KeyValuePair<int, Call>(i, c)).ToList();
                    if (here.Count > 0) return here;
                }
                return at.Select(i => new KeyValuePair<int, Call>(i, null));
            }
            if (path.Count > 1 && deep < 8)
            {
                bool all, known = false;
                var tables = Places(path.Take(path.Count - 1).ToList(), call, deep + 1, out all).Select(p => Table(p.Key, p.Value, deep + 1)).Where(p => p != null).GroupBy(p => p.Value.Key).Select(g => g.First()).Take(2).ToList();
                var inner = tables.Count == 1 ? Inside(tables[0], path, path.Count - 1, deep + 1, ref known).ToList() : null;
                if (inner != null && inner.Count > 0) return inner;
            }
            sure = false;
            return path.Count > 1 && fields.TryGetValue(path.Last(), out at) ? at.Select(i => new KeyValuePair<int, Call>(i, null)) : none;
        }

        // What the rest of a path, from its part n on, stands for in a table. known: the table around it could be told.
        IEnumerable<KeyValuePair<int, Call>> Inside(KeyValuePair<int, Call>? table, List<string> path, int n, int deep, ref bool known)
        {
            for (; table != null && deep <= 9; n++)
            {
                var its = Entries(table.Value.Key).Where(e => e.Name == path[n]).Select(e => new KeyValuePair<int, Call>(e.Value, table.Value.Value)).ToList();
                if (n == path.Count - 1 || its.Count == 0) { known = true; return its; }
                table = Table(its[0].Key, its[0].Value, deep + 1);
            }
            return new KeyValuePair<int, Call>[0];
        }

        bool Within(int i, int function) { for (var f = around[i]; f >= 0; f = functions[f].Parent) if (f == function) return true; return false; }
        bool Turning(int i, int loop) { for (var l = turning[i]; l >= 0; l = loops[l].Parent) if (l == loop) return true; return false; }

        // "Ctrl+Shift+" for { ModifierKey.CONTROL, ModifierKey.SHIFT }, "" for none, null when it cannot be told.
        string Modifiers(int i, Call call, int deep)
        {
            if (i < 0 || Is(i, "nil")) return "";
            if (Is(i, "{"))
            {
                var names = new List<string>();
                for (i++; i < t.Count && !Is(i, "}"); i++) if (t[i].Kind == 's' || IsName(i)) names.Add(t[i].Text);
                return string.Concat(new[] { "CONTROL", "SHIFT", "ALT" }.Where(names.Contains).Select(m => m == "CONTROL" ? "Ctrl+" : m == "SHIFT" ? "Shift+" : "Alt+"));
            }
            int next;
            var path = Path(i, call, deep, out next);
            if (path == null || deep > 8) return null;
            bool sure;
            var found = Places(path, call, deep, out sure).Select(p => Modifiers(p.Key, p.Value, deep + 1)).Distinct().Take(2).ToList();
            return found.Count == 1 ? found[0] : found.Count == 0 && sure ? "" : null;
        }
    }
}
