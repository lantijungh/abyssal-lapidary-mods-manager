using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace AbyssalLauncher
{
    // Reads the Lua files of a mod without running them: which keys it registers, which functions of the game it hooks and which modules it needs.
    // It follows names, tables, joined texts and functions that pass their arguments on. What it cannot tell for sure it leaves out.
    class Script
    {
        public readonly HashSet<string> Keys = new HashSet<string>(), Hooks = new HashSet<string>(), Needs = new HashSet<string>();

        struct Token { public char Kind; public string Text; }                    // n: name, s: text, d: number, o: sign
        class Function { public string Name; public List<string> Takes = new List<string>(); public int Parent; public bool Guarded; }
        class Call { public Dictionary<string, int> Args = new Dictionary<string, int>(); public Call Outer; } // the first token of each argument
        struct Open { public string Table; public int Function; }

        readonly List<Token> t = new List<Token>();
        readonly List<int> around = new List<int>();                              // the innermost function around each token
        readonly List<Function> functions = new List<Function>();
        readonly Dictionary<string, List<int>> values = new Dictionary<string, List<int>>(), fields = new Dictionary<string, List<int>>(), calls = new Dictionary<string, List<int>>();
        int steps;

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
            var keys = new Dictionary<int, HashSet<string>>();
            foreach (var name in new[] { "RegisterKeyBind", "RegisterKeyBindAsync" })
                Follow(name, (site, args, call) =>
                {
                    int n;
                    var key = args.Count < 2 ? null : Known.Key(Value(args[0], call, 0, out n));
                    var with = args.Count < 3 ? "" : Modifiers(args[1], call, 0);
                    if (key == null || with == null) return false;
                    if (!keys.ContainsKey(site)) keys[site] = new HashSet<string>();
                    keys[site].Add(with + key);
                    return true;
                });
            // "if mods then RegisterKeyBind(key, mods, f) else RegisterKeyBind(key, f) end": the one with modifiers is meant
            var held = new Regex("^(Ctrl|Shift|Alt)[+]");
            foreach (var k in keys.Values) Keys.UnionWith(k.Any(held.IsMatch) ? k.Where(x => held.IsMatch(x)) : k);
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
        }

        bool Is(int i, string sign) { return i >= 0 && i < t.Count && t[i].Kind != 's' && t[i].Text == sign; }
        bool IsName(int i) { return i >= 0 && i < t.Count && t[i].Kind == 'n'; }

        // Is the token inside a pcall(function() … end)? Then the mod gets along without it.
        bool Guarded(int i) { for (var f = around[i]; f >= 0; f = functions[f].Parent) if (functions[f].Guarded) return true; return false; }

        // Notes where names get their values, where functions are called and which function each token belongs to.
        void Walk(int from)
        {
            var open = new Stack<Open>();
            var inside = -1;
            string target = null;
            for (int i = from; i < t.Count; i++)
            {
                around.Add(inside);
                if (t[i].Kind == 's' || t[i].Kind == 'd') continue;
                var x = t[i].Text;
                if (x == "=")
                {
                    target = Target(i, open.Count > 0 ? open.Peek().Table : null);
                    if (target == null) continue;
                    Note(values, target, i + 1);
                    Note(fields, target.Substring(target.LastIndexOf('.') + 1), i + 1);
                }
                else if (x == "{") open.Push(new Open { Table = Is(i - 1, "=") && target != null ? target : "#", Function = -1 });
                else if (x == "function")
                {
                    var f = new Function { Parent = inside, Guarded = Is(i - 1, "(") && (Is(i - 2, "pcall") || Is(i - 2, "xpcall")), Name = Is(i - 1, "=") ? target : null };
                    var j = i + 1;
                    for (; j < t.Count && !Is(j, "("); j++) if (IsName(j)) f.Name = t[j].Text;
                    for (j++; j < t.Count && !Is(j, ")"); j++) if (IsName(j)) f.Takes.Add(t[j].Text);
                    if (f.Name != null) f.Name = f.Name.Substring(f.Name.LastIndexOf('.') + 1);
                    inside = functions.Count;
                    functions.Add(f);
                    open.Push(new Open { Function = inside });
                }
                else if (x == "do" || x == "if" || x == "repeat") open.Push(new Open { Function = -1 });
                else if ((x == "}" || x == "end" || x == "until") && open.Count > 0)
                {
                    var o = open.Pop();
                    if (o.Function >= 0) inside = functions[o.Function].Parent;
                }
                else if (t[i].Kind == 'n' && Is(i + 1, "(") && !IsHeader(i)) Note(calls, x, i + 1);
            }
        }
        static void Note(Dictionary<string, List<int>> where, string name, int at)
        {
            List<int> l;
            if (!where.TryGetValue(name, out l)) where[name] = l = new List<int>();
            l.Add(at);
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

        // The first token of each argument of the call that opens at i.
        List<int> Args(int i)
        {
            var args = new List<int>();
            if (!Is(i + 1, ")")) args.Add(i + 1);
            for (int deep = 0, j = i + 1; j < t.Count; j++)
            {
                if (t[j].Kind != 'n' && t[j].Kind != 'o') continue;
                if (Opening.Contains(t[j].Text)) deep++;
                else if (Closing.Contains(t[j].Text)) { if (deep-- == 0) break; }
                else if (deep == 0 && t[j].Text == ",") args.Add(j + 1);
            }
            return args;
        }

        // Hands every call of a function to take, also as pcall(name, …) or hook(A.name, …). When take cannot tell its arguments because they come from
        // the function around the call, it gets them again for every call of that one.
        void Follow(string name, Func<int, List<int>, Call, bool> take)
        {
            for (int i = 0; i < t.Count; i++)
            {
                if (t[i].Kind != 'n' || t[i].Text != name || IsHeader(i)) continue;
                if (Is(i + 1, "(")) { Out(i, Args(i + 1), null, null, 3, take); continue; }
                var from = i;
                while (Is(from - 1, ".")) from -= 2;
                if (Is(i + 1, ",") && Is(from - 1, "(")) Out(i, Args(from - 1).Skip(1).ToList(), null, null, 3, take);
            }
        }
        void Out(int site, List<int> args, Call first, Call last, int more, Func<int, List<int>, Call, bool> take)
        {
            if (++steps > 20000 || take(site, args, first) || more == 0) return;
            for (var f = around[site]; f >= 0; f = functions[f].Parent)
            {
                List<int> from;
                if (functions[f].Name == null || functions[f].Takes.Count == 0 || !calls.TryGetValue(functions[f].Name, out from)) continue;
                foreach (var at in from)
                {
                    var given = Args(at);
                    var call = new Call();
                    for (int k = 0; k < functions[f].Takes.Count; k++) call.Args[functions[f].Takes[k]] = k < given.Count ? given[k] : -1;
                    if (last != null) last.Outer = call;
                    Out(at, args, first ?? call, call, more - 1, take);
                }
                return;
            }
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
            if (i < 0 || i >= t.Count || deep > 8) return null;
            if (t[i].Kind == 's') return t[i].Text;
            if (t[i].Kind == 'd') return Number(t[i].Text);
            if (Is(i, "(")) { var v = Value(i + 1, call, deep + 1, out next); if (!Is(next, ")")) return null; next++; return v; }
            var path = Path(i, call, deep, out next);
            if (path == null) return null;
            if (path[0] == "Key" && path.Count == 2) return path[1];
            bool sure;
            var found = Places(path, call, out sure).Select(p => { int n; return Value(p.Key, p.Value, deep + 1, out n); }).Where(v => v != null).Distinct().Take(2).ToList();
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
        IEnumerable<KeyValuePair<int, Call>> Places(List<string> path, Call call, out bool sure)
        {
            int arg;
            List<int> at;
            sure = true;
            for (var c = path.Count == 1 ? call : null; c != null; c = c.Outer)
                if (c.Args.TryGetValue(path[0], out arg)) return new[] { new KeyValuePair<int, Call>(arg, c.Outer) };
            if (values.TryGetValue(string.Join(".", path), out at)) return at.Select(i => new KeyValuePair<int, Call>(i, null));
            sure = false;
            return path.Count > 1 && fields.TryGetValue(path.Last(), out at) ? at.Select(i => new KeyValuePair<int, Call>(i, null)) : new KeyValuePair<int, Call>[0];
        }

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
            var found = Places(path, call, out sure).Select(p => Modifiers(p.Key, p.Value, deep + 1)).Distinct().Take(2).ToList();
            return found.Count == 1 ? found[0] : null;
        }
    }
}
