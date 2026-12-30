using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace AbyssalLauncher
{
    // What the player can do in the window.
    partial class Manager
    {
        // Runs one action of the player. changes: it changes files of the game, so the game must not run.
        async void Do(Func<Task> action, bool changes = true)
        {
            if (busy || asking != null || changes && engine == null) return;
            try
            {
                if (changes && Game.IsRunning(engine.Root)) { await Refresh(); Say(T("游戏正在运行。请先退出游戏，再更改模组。"), Paint.Warn); return; }
                if (changes) engine.NewBackup();
                await action();
            }
            catch (Exception e) { Fail("操作没有完成", e); }
            await Refresh();
        }

        // Does a job in the background and says what was done, or what to say when nothing was.
        async Task<bool> Work(string doing, Func<List<string>> job, string nothing)
        {
            busy = true; Say(T(doing)); Show();
            Exception error = null;
            List<string> done = null;
            var eng = engine;
            try { done = await Task.Run(() => { var all = job(); if (eng != null) wine = eng.ForWine(all); return all; }); }
            catch (Exception e) { error = e; }
            busy = false;
            await Refresh();
            if (error != null) { Fail("操作没有完成", error); return false; }
            Say(done.Count == 0 ? T(nothing) : L.Sentences(done), Paint.Good);
            return true;
        }
        static List<string> Done(params string[] what) { return what.ToList(); }

        Wine.Way wine; // what kept the last job from telling Wine to load the mods
        async Task SetWine() { if (await Work("正在处理…", () => new List<string>(), "") && wine != Wine.Way.Done) Say(T(Wine.Why(wine)), Paint.Warn); }
        Task CopyOptions(List<string> dlls)
        {
            try { copyText(Wine.Options(dlls)); Say(T("已复制。在 Steam 里右键点游戏，打开“属性”，贴到“启动选项”里。"), Paint.Good); } catch (ExternalException) { Say(T("没有复制成功，再点一次"), Paint.Warn); }
            return Task.FromResult(0);
        }

        // The keys of the window. typing: the focus is in a text box.
        bool Pressed(Key key, ModifierKeys with, bool typing)
        {
            var ctrl = with == ModifierKeys.Control;
            var edit = asking == null ? null : edited.FirstOrDefault(k => k.Waits);
            if (edit != null) { Catch(edit, key); return true; }
            if (key == Key.Escape)
            {
                if (asking != null) Answer(-1); else if (IsOpen("checks")) Panel(false); else if (IsOpen("pages")) Pages(false); else if (IsOpen("shopPane")) ShopPane(false); else if (search.Text != "") search.Text = ""; else if (selected != null) Select(null); else if (IsOpen("plead")) RateLater(); else return false;
                return true;
            }
            if (asking != null) return false;
            if (key == Key.F5) { Do(() => Task.FromResult(0), false); return true; }
            if (ctrl && key == Key.O) { Do(PickMod); return true; }
            if (ctrl && key == Key.F) { search.Focus(); search.SelectAll(); return true; }
            if (ctrl && key == Key.V && !typing) { Paste(); return true; }
            if (typing || !list.IsKeyboardFocusWithin) return false;
            var c = Selected;
            if (with == ModifierKeys.None && (key == Key.Up || key == Key.Down))
            {
                var seen = cards.Where(x => !x.Hidden).ToList();
                if (seen.Count == 0) return true;
                var to = c == null ? key == Key.Down ? 0 : seen.Count - 1 : Math.Max(0, Math.Min(seen.Count - 1, seen.IndexOf(c) + (key == Key.Down ? 1 : -1)));
                Select(seen[to].Id);
                Holder(cards.IndexOf(seen[to])).BringIntoView();
                return true;
            }
            if (c == null || !c.Free) return false;
            if (ctrl && (key == Key.Up || key == Key.Down)) { MoveBy(c, key == Key.Up ? -1 : 1); return true; }
            if (key == Key.Delete && c.Installed) { Do(() => Remove(c.Id)); return true; }
            if (key == Key.Space && list.IsKeyboardFocused) { Do(() => Switch(c.Id, !c.On)); return true; }
            if (key == Key.Apps || key == Key.F10 && with == ModifierKeys.Shift) { Menu(c, Holder(cards.IndexOf(c))); return true; }
            return false;
        }

        // ---- opening files, folders and pages ----

        static void Open(string p) { Process.Start(new ProcessStartInfo(p) { UseShellExecute = true }); }
        // Text files of any kind. Windows would run some of them when they are opened, such as .lua.
        void Edit(string file)
        {
            if (new[] { ".txt", ".ini", ".log" }.Contains(Path.GetExtension(file).ToLowerInvariant())) openPage(file);
            else Process.Start(new ProcessStartInfo("notepad.exe", "\"" + file + "\"") { UseShellExecute = false });
        }
        static void ShowFile(string file) { Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + file + "\"") { UseShellExecute = false }); }
        void OpenFolder(Card c)
        {
            var path = engine.PathOf(c.Id, c.Mod.Note);
            if (Directory.Exists(path)) Open(path); else ShowFile(path);
        }
        void OwnLog() { if (!File.Exists(App.LogFile)) App.Log("日志开始"); Edit(App.LogFile); }
        // What UE4SS and the mods wrote during the last runs of the game, and what the manager has done.
        async void ChooseLog()
        {
            try
            {
                var eng = engine;
                var runs = await Task.Run(() => { if (eng != null) Logs.Keep(eng); return Logs.Kept(); });
                if (runs.Count == 0) { OwnLog(); return; }
                var m = NewMenu(Get<Button>("log"), PlacementMode.Top);
                foreach (var f in runs) { var run = f; Item(m, T("模组日志 · {0}", Logs.Start(f).ToString("yyyy-MM-dd HH:mm")), true, () => Edit(run)); }
                Item(m, T("打开日志文件夹"), true, () => madeFile(runs[0]));
                Line(m);
                Item(m, T("管理器自己的日志"), true, OwnLog);
                m.IsOpen = true;
            }
            catch (Exception e) { Fail("操作没有完成", e); }
        }

        // ---- starting the game ----

        const string SaveTick = "先备份一份存档（只复制，不改动存档）";

        static List<Tick> SaveTicks(bool on) { return App.HasSaves ? new List<Tick> { new Tick { Text = T(SaveTick), On = on } } : new List<Tick>(); }
        static string SavesDone() { return T(App.CopySaves() == null ? "没有找到存档，所以没有备份存档" : "已备份存档"); }

        async Task BackUpSaves()
        {
            string to = null;
            if (await Work("正在备份存档…", () => { to = App.CopySaves(); return to == null ? new List<string>() : Done(T("存档已复制到 {0}", to)); }, "没有找到存档。") && to == null) Say(message.Text, Paint.Warn);
        }

        async Task Run(bool start)
        {
            var eng = engine;
            var wanted = cards.Where(c => c.BuiltIn && c.On).Select(c => c.Id).ToList();
            bool? swap = null;
            if (cards.Any(c => c.On && c.NeedsUe4ss))
            {
                var a = await AskSwap("保留现在的", "取消");
                if (a != null && a != 0 && a != 1) return;
                if (a != null) swap = a == 0;
            }
            var update = UpdatesItself;
            if (!await Work("正在检查并安装模组…", () =>
            {
                var done = eng.Apply(wanted, swap, false);
                if (update) done.AddRange(eng.UpdateItems());
                if (start) { ShowDesigns(eng); Logs.Keep(eng); } // UE4SS begins a new log
                return done;
            }, "模组都已就绪，没有需要改动的文件。") || !start) return;
            started = DateTime.UtcNow; sawGame = false; starting = true;
            startGame(eng.Root);
            Say(T("正在启动游戏…"), Paint.Good);
        }

        // Asks before our UE4SS takes the place of one that the manager does not know, or that a mod needs. Returns the button, 0 to switch, or null when there is nothing to ask.
        async Task<int?> AskSwap(params string[] others)
        {
            var eng = engine;
            var state = await Task.Run(() => eng.Runtime());
            var stuck = state == RuntimeState.Older ? await Task.Run(() => eng.NeedPresent()) : new List<string>();
            if (state != RuntimeState.Unknown && stuck.Count == 0) return null;
            var added = cards.Where(c => c.Installed && !c.BuiltIn && c.NeedsUe4ss).Select(c => c.Name).ToList();
            var text = new List<string>();
            if (stuck.Count > 0) text.Add(T("{0} 是为现在的 UE4SS（{1}）做的，换成 v4.0.0 后加载不了，要找支持 v4.0.0 的版本。\n别的模组在旧版本上可能无法加载。", L.List(stuck.Select(NameOf)), facts.RuntimeName));
            else if (eng.StrangeLoader()) text.Add(T("游戏文件夹里的 dwmapi.dll 不是 UE4SS 的，可能属于别的工具。UE4SS 也要用这个文件名，换掉以后那个工具就不能用了；不换，模组就不会加载。"));
            else
            {
                text.Add(T("认不出游戏里的 UE4SS（{0}），模组在它上面可能无法加载。管理器带的是 v4.0.0。", facts.RuntimeName));
                if (added.Count > 0) text.Add(T("你自己装的 {0} 可能需要现在这个版本。", L.List(added)));
            }
            text.Add(T("换掉的文件会先备份。"));
            return await Ask(T("换成 UE4SS v4.0.0？"), string.Join("\n", text), new[] { "换成 v4.0.0" }.Concat(others).ToArray());
        }

        // Installs or repairs UE4SS at once, also when no mod needs it yet. The files come from GitHub, or from beside the manager when that does not work.
        async Task FixRuntime()
        {
            var eng = engine;
            var a = await AskSwap("取消");
            if (a != null && a != 0) return;
            string from = null;
            if (Online.Address != null && !facts.Unhooked && facts.Runtime != RuntimeState.Ready && facts.Runtime != RuntimeState.Newer)
            {
                from = await Download();
                if (Game.IsRunning(eng.Root)) { await Refresh(); Say(T("游戏正在运行。请先退出游戏，再更改模组。"), Paint.Warn); return; }
            }
            await Work("正在处理 UE4SS…", () =>
            {
                var done = eng.Prepare(a == null ? (bool?)null : true);
                if (done.Count > 0 && from != null) done.Add(from);
                return done;
            }, "UE4SS 已就绪，没有需要改动的文件。");
        }

        Online fetching; // the download that is going on

        // Returns where the files come from now, to be said at the end.
        async Task<string> Download()
        {
            fetching = new Online();
            busy = reading = true; // it has not changed anything yet, so the window may be closed
            Show();
            try
            {
                var wrong = await fetching.Run((what, part) => Say(what));
                return T(wrong == null ? "文件是刚从 GitHub 下载的" : wrong == "" ? "用的是管理器自带的那份" : "下载没有成功，用的是管理器自带的那份");
            }
            finally { fetching = null; busy = reading = false; }
        }

        string ran; // the folder of the game that was seen running, until its end has been told
        async Task Tick()
        {
            if (busy || held != null) return;
            TakeHanded();
            if (engine == null) return;
            var running = Game.IsRunning(engine.Root);
            if (running) ran = engine.Root;
            if (starting)
            {
                await Watch(running);
                if (busy) return;
                if (running && !starting) await Refresh(); // the log tells the check something new
            }
            var ended = !running && !starting && ran == engine.Root; // not by the facts: whatever else has read them may have come first
            if (!ended && running == facts.Running) { Plead(); return; }
            if (ended) ran = null;
            await Refresh();
            if (!ended || facts.Running || starting) return;
            var eng = engine;
            await Task.Run(() => Logs.Keep(eng)); // the next start may come from Steam
            if (facts.Findings != null && facts.Findings.Any(f => f.Passed.Count > 0)) // the first start on Linux has made the place for this
            {
                await SetWine();
                if (wine == Wine.Way.Done) Say(T("已设好 Linux 上的加载方式。再启动一次游戏，模组就会加载。"), Paint.Good);
                return;
            }
            if (hunt != null && !hunt.Over && asking == null) { Say(T("游戏已退出，问题还在吗？"), Paint.Gold); Panel(true); }
            else if (hunt == null && facts.Findings != null && facts.Findings.Any(f => f.Crash != null && f.Serious)) Say(T("游戏刚才闪退了。点“检查”看看可能的原因。"), Paint.Warn);
            else Say(T("游戏已退出，可以更改模组了。"));
        }

        bool following; // the log is being read
        // Follows the start until the mods run, or until it is clear which of them do not.
        async Task Watch(bool running)
        {
            if (following) return;
            var waited = (DateTime.UtcNow - started).TotalSeconds;
            sawGame |= running;
            if (!sawGame)
            {
                if (waited > 120) Ended(T("还没有看到游戏启动。请看看 Steam 是否有更新或弹窗。"), Paint.Warn);
                return;
            }
            if (!running) { Ended(T("游戏已退出，没有等到模组的加载记录。"), Paint.Warn); return; }
            var eng = engine;
            var on = facts.Cards.Where(c => c.On && c.Installed).Select(c => c.Mod).ToList();
            Launch now;
            following = true;
            try { now = await Task.Run(() => Trouble.Started(eng, on, started)); }
            finally { following = false; }
            if (!starting || replaced || eng != engine) return;
            var late = now.Late.Intersect(eng.Reporting()).Select(NameOf).ToList(); // only of these is it certain that they would have told
            if (now.Dead) Ended(T("游戏已启动，但是 UE4SS 没有启动成功，模组都不会起作用。点“检查”看看怎么办。"), Paint.Warn);
            else if (now.Late.Count > 0 && waited <= 240) Say(T("游戏已启动，正在等模组加载…"), Paint.Good);
            else if (now.Failed.Count > 0)
            {
                var failed = Few(now.Failed.Select(NameOf).Concat(late).ToList());
                Ended(now.Fine.Count == 0 ? T("游戏已启动，{0} 没有加载成功。点“检查”看看原因。", failed) : T("游戏已启动，{0} 个模组已加载，{1} 没有加载成功。点“检查”看看原因。", now.Fine.Count, failed), Paint.Warn);
            }
            else if (late.Count > 0) Ended(T("游戏在运行，但没有看到这些模组的加载记录：{0}。点“查看日志”可以打开模组日志。", L.List(late)), Paint.Warn);
            else
            {
                Ended(now.Fine.Count == 0 ? T("游戏已启动。祝玩得开心！") : now.Fine.Count > 3 ? T("游戏已启动，{0} 个模组已加载。祝玩得开心！", now.Fine.Count) : T("游戏已启动，{0}已加载。祝玩得开心！", L.List(now.Fine.Select(NameOf))), Paint.Good);
                if (!autoPlay) return;
                var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                t.Tick += (s, e) => { t.Stop(); Window.Close(); };
                t.Start();
            }
        }
        void Ended(string text, Brush color) { starting = false; App.Log(text); Say(text, color); Moving(busy); }

        // ---- other keys for a mod ----

        List<KeyEdit> edited = new List<KeyEdit>(); // in the question that is open

        async Task ChangeKeys(string id)
        {
            var eng = engine;
            var q = new Question { Title = T("更改{0}的按键", NameOf(id)), Buttons = new[] { "保存", "取消" } };
            await Task.Run(() =>
            {
                var all = eng.Mods();
                var m = all.First(x => x.Id == id);
                var on = Check.Active(eng, all);
                var others = on.Where(o => o != m).Select(o => new { Name = Check.Name(o), Keys = Check.KeysOf(eng, o) }).ToList();
                foreach (var c in eng.ChoicesOf(m))
                {
                    var use = Known.Of("use").FirstOrDefault(l => m.Parts.Contains(l[1]) && l[2] == c.Usual);
                    var what = c.IsRow ? T("标签 {0}", c.At + 1) + (c.What == "" ? "" : "  " + c.What) : use != null ? T(use[3]) : c.Name;
                    var choice = c;
                    q.Keys.Add(new KeyEdit { Of = c, What = what, Others = key =>
                    {
                        var its = Check.With(eng, m, choice, Check.KeyOnly(key)).ToList();
                        return L.List(others.Where(o => o.Keys.Overlaps(its)).Select(o => o.Name).Concat(q.Keys.Where(o => o.Of != choice && o.Will == key).Select(o => o.What)));
                    } });
                }
                var free = q.Keys.Count == 0 ? new List<string>() : Check.Free(eng, all.Union(on), q.Keys[0].Of).OrderBy(k => k).ToList();
                q.Text.Add(T("点一下要换的键，再按想用的新键。") + (free.Count == 0 ? "" : L.Space + T("没有模组用的键：{0}。", L.List(free))));
            });
            foreach (var k in q.Keys) k.Tell();
            if (q.Keys.Count == 1) q.Keys[0].Wait(true);
            if (await Ask(q) != 0) return;
            var to = q.Keys.Where(k => k.New != null).ToList();
            await Work("正在更改…", () => { foreach (var k in to) eng.SetKey(k.Of, k.New); return Done(T("{0}的按键换好了：{1}", NameOf(id), string.Join(L.Comma, to.Select(k => Check.Shown(k.Of.Now) + " → " + Check.Shown(k.Will))))); }, "");
        }
        // The settings for which it otherwise needs a framework, see Settings.cs.
        async Task ChangeSettings(string id)
        {
            var eng = engine;
            var its = await Task.Run(() => eng.SettingsFor(eng.Find(id)));
            var q = new Question { Title = T("{0}的设置", NameOf(id)), Buttons = new[] { "保存", "取消" } };
            q.Text.Add(T("保存以后，下次启动游戏时生效。"));
            q.Tunings.AddRange(its.Select(s => new Tuning(s)));
            if (await Ask(q) != 0) return;
            var to = q.Tunings.Where(t => t.Will != t.Of.Now).ToList();
            await Work("正在更改…", () => { foreach (var t in to) t.Of.Save(t.Will.Value); eng.Guard(); return Done(T("{0}的设置改好了", NameOf(id))); }, "");
        }
        // The key that was pressed while a line waits for one.
        void Catch(KeyEdit edit, Key key)
        {
            if (key == Key.Escape) { edit.Wait(false); return; }
            if (new[] { Key.LeftCtrl, Key.RightCtrl, Key.LeftShift, Key.RightShift, Key.LeftAlt, Key.RightAlt, Key.LWin, Key.RWin }.Contains(key)) return;
            int code = KeyInterop.VirtualKeyFromKey(key);
            if (code >= 0x70 && code < 0x7C || edit.Of.Any && (code >= '0' && code <= '9' || code >= 'A' && code <= 'Z')) { edit.Take(Known.NameOf(code)); foreach (var k in edited) k.Tell(); }
            else edit.Refuse();
        }

        // ---- switching mods on and off ----

        async Task Switch(string id, bool on)
        {
            var paused = Paused();
            if (paused.Remove(id)) App.Choose("Paused", string.Join("|", paused));
            if (Payload.Has(id) && engine.Mod(id) == ModState.Missing)
            {
                App.Want(id, on);
                Say(T(on ? "已选上{0}。点“一键启动”或“只安装”就会装好。" : "不会安装{0}。", NameOf(id)));
                return;
            }
            if (!on && !await LeaveStacks(id, false)) return;
            var eng = engine;
            await Work("正在更改…", () => { Turn(eng, id, on); var m = on ? eng.Find(id) : null; if (m != null) eng.LetRun(m); return Done(T(on ? "已启用{0}" : "已停用{0}", NameOf(id))); }, "");
        }
        static void Turn(Engine e, string id, bool on)
        {
            var m = e.Find(id);
            if (m != null) e.Switch(m, on); else if (Payload.Has(id)) App.Want(id, on);
        }

        // The mods that were switched off all at once and are still off.
        List<string> Paused() { return (App.Chosen("Paused") ?? "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Where(id => cards.Any(c => c.Id == id && !c.On)).ToList(); }

        async Task Pause()
        {
            var on = cards.Where(c => c.On).Select(c => c.Id).ToList();
            if (cards.Any(c => c.Id == Engine.Stacks && c.On) && !await LeaveStacks(Engine.Stacks, false)) return;
            App.Choose("Paused", string.Join("|", Paused().Union(on)));
            var eng = engine;
            await Work("正在更改…", () => { eng.AtOnce(() => { foreach (var id in on) Turn(eng, id, false); }); return Done(T("已停用全部模组"), T("想再打开它们，点“恢复”")); }, "");
        }
        async Task Resume()
        {
            var off = Paused();
            var eng = engine;
            await Work("正在更改…", () => { eng.AtOnce(() => { foreach (var id in off) Turn(eng, id, true); }); App.Choose("Paused", ""); return Done(T("已恢复{0}", L.List(off.Select(NameOf)))); }, "");
        }

        // This mod puts the real numbers of the consumables back only from inside the game.
        async Task<bool> LeaveStacks(string id, bool remove)
        {
            if (id != Engine.Stacks || !engine.StacksLocked()) return true;
            return await Ask(T("消耗品还锁定在 999"), Engine.StacksWarning(remove), remove ? "先不卸载" : "先不停用", remove ? "仍然卸载" : "仍然停用") == 1;
        }

        // ---- repairing ----

        // Looks for what is missing in the places where players keep their downloads, and offers it.
        async Task Fetch(List<string> names)
        {
            var eng = engine;
            var found = new List<Supply.Found>();
            var what = L.List(names.Select(NameOf));
            Panel(false);
            busy = reading = true;
            Say(T("正在找 {0}…", what)); Show();
            try { found = await Task.Run(() => Supply.Find(eng, names, new string[0])); }
            finally { busy = reading = false; Say(""); Show(); }
            if (found.Count > 0) await Import(found.Select(f => f.Path).ToArray());
            else await Ask(T("没有找到 {0}", what), T("看过了下载文件夹、桌面和创意工坊文件夹。请先下载它的压缩包，再拖进窗口。"), "知道了");
        }

        string copied; // the title of the finding whose text was copied last
        async Task Copy(Finding f)
        {
            var eng = engine;
            var m = f.Mods.Count == 0 ? null : await Task.Run(() => eng.Find(f.Mods[0]));
            var text = new[] { m == null ? null : (m.Name + " " + Numbered(eng.VersionOf(m))).TrimEnd(), T("游戏：{0}", facts.GameVersion == "" ? "?" : "v" + facts.GameVersion), T("UE4SS：{0}", facts.RuntimeFull), f.Title, f.Said }.Where(l => l != null);
            try { copyText(Logs.Nameless(string.Join("\r\n", text), eng.Root)); copied = f.Title; } catch (ExternalException) { Say(T("没有复制成功，再点一次"), Paint.Warn); }
        }

        // ---- finding the mod behind a problem, see Trouble.cs ----

        Hunt hunt; // null when nothing is being looked for

        async Task StartHunt()
        {
            var eng = engine;
            var h = await Task.Run(() => new Hunt(Hunt.Sort(eng, eng.Mods().Where(eng.IsOn).ToList())));
            var q = new Question { Title = T("逐步排查"), Buttons = new[] { "开始", "取消" }, Ticks = SaveTicks(true) };
            q.Text.Add(T("游戏打不开、闪退或者不对劲，又不知道是哪个模组的时候用它。"));
            q.Text.Add(T("管理器每次只开一部分模组。你进游戏看看问题还在不在，退出后回来选一下。现在开着 {0} 个模组，最多试 {1} 次，最后可以恢复原样。", cards.Count(c => c.On && c.Installed), h.Left));
            q.Text.Add(T("排查时尽量不要保存进度：模组停用后，它加进存档的东西可能会消失。"));
            if (await Ask(q) != 0) return;
            if (cards.Any(c => c.Id == Engine.Stacks && c.On) && !await LeaveStacks(Engine.Stacks, false)) return;
            var copy = q.Ticked(0);
            Hunt.Saved = h; // first, so that everything can be put back even when switching fails half way
            hunt = h;
            await Work("正在更改…", () => { var done = new List<string>(); if (copy) done.Add(SavesDone()); SetOut(eng, h.Row, h.Now); return done; }, "");
            Panel(true);
        }

        // Switches the first mods of a row on and the others off.
        static void SetOut(Engine e, List<string> row, int first)
        {
            e.AtOnce(() =>
            {
                foreach (var id in row.Skip(first).Reverse().Where(id => id != Hunt.Ue4ss)) Turn(e, id, false);
                if (row.Contains(Hunt.Ue4ss)) e.Hook(first > 0);
                foreach (var id in row.Take(first).Where(id => id != Hunt.Ue4ss)) Turn(e, id, true);
            });
        }

        async Task Tell(bool fine)
        {
            var eng = engine;
            var h = hunt;
            h.Tell(fine);
            Hunt.Saved = h;
            await Work("正在更改…", () => { if (!h.Over) SetOut(eng, h.Row, h.Now); return new List<string>(); }, "");
        }

        // off: the mod that stays off. rest: all of them stay off
        async Task EndHunt(string off, bool rest = false)
        {
            var eng = engine;
            var h = hunt;
            Panel(false);
            if (!await Work("正在更改…", () =>
            {
                SetOut(eng, h.Row, rest ? 0 : h.Row.Count);
                if (off != null) Turn(eng, off, false);
                if (rest) App.Choose("Paused", string.Join("|", h.Row.Where(id => id != Hunt.Ue4ss)));
                Trouble.Seen(eng);
                Hunt.Saved = null;
                return Done(rest ? T("模组都停着，想再打开它们，点“恢复”") : off != null ? T("已停用{0}，其他模组已恢复", NameOf(off)) : T("已恢复原样"));
            }, "")) return;
            hunt = null;
            Show();
        }

        Row HuntRow()
        {
            var r = new Row { Color = Paint.Gold, Fixes = new List<Fix>() };
            if (!hunt.Over)
            {
                var on = hunt.Row.Take(hunt.Now).Where(id => id != Hunt.Ue4ss).Select(NameOf).ToList();
                var crash = CrashRecord.Last();
                r.Title = T("第 {0} 次，最多还要试 {1} 次", hunt.Tries, hunt.Left);
                r.Text = (on.Count > 0 ? T("现在只开着 {0}。", L.List(on)) : T(hunt.Now > 0 ? "现在一个模组都没开，只有 UE4SS。" : "现在模组和 UE4SS 都停着。")) + L.Space + T("进游戏，做出问题时做的事，退出后回来选。")
                    + (crash != null && crash.Time > hunt.Since ? L.Space + T("管理器看到刚才又闪退了。") : "");
                Add(r, T("启动游戏"), () => { Panel(false); return Run(true); });
                Add(r, T("问题还在"), () => Tell(false));
                Add(r, T("没有问题了"), () => Tell(true));
                Add(r, T("停止排查，恢复原样"), () => EndHunt(null));
                return r;
            }
            var guilty = hunt.Guilty;
            if (guilty == null)
            {
                r.Title = T("不是模组的问题");
                r.Text = T("模组全停用以后还是一样。可以让 Steam 检查一遍游戏文件，或者更新显卡驱动。");
                Add(r, T("让 Steam 检查游戏文件"), () => { openPage("steam://validate/" + App.SteamAppId); return Task.FromResult(0); }, false);
            }
            else if (guilty == Hunt.Ue4ss)
            {
                r.Title = T("问题出在 UE4SS");
                r.Text = T("只有 UE4SS、不开模组也有问题。可能是游戏更新后它还不认识新版本。看看管理器有没有新版本；想先玩，就让模组都停着。");
                Add(r, T("让模组都停着"), () => EndHunt(null, true));
            }
            else
            {
                var before = hunt.Row.Take(hunt.Bad - 1).Where(id => id != Hunt.Ue4ss).Select(NameOf).ToList();
                r.Title = T("找到了：{0}", NameOf(guilty));
                r.Text = T("不开它就正常，一开它就有问题。") + (before.Count > 0 ? L.Space + T("也可能是它和 {0} 一起开才会这样。", Few(before)) : "");
                Add(r, T("停用它，恢复其他模组"), () => EndHunt(guilty));
            }
            Add(r, T("恢复原样"), () => EndHunt(null));
            return r;
        }
        ContextMenu NewMenu(UIElement at, PlacementMode where) { return new ContextMenu { Style = (Style)Window.FindResource("Menu"), PlacementTarget = at, Placement = where }; }
        MenuItem Item(ContextMenu m, string text, bool can, Action action)
        {
            var i = new MenuItem { Header = text, IsEnabled = can, Style = (Style)Window.FindResource("MenuItem") };
            i.Click += (s, e) => { try { action(); } catch (Exception x) { Fail("操作没有完成", x); } };
            m.Items.Add(i);
            return i;
        }
        void Line(ContextMenu m) { m.Items.Add(new Separator { Style = (Style)Window.FindResource("MenuLine") }); }

        // at: the button under which the menu opens; null for the mouse
        void Menu(Card c, UIElement at)
        {
            var m = NewMenu(at ?? list, at == null ? PlacementMode.MousePoint : PlacementMode.Left);
            Action<string, bool, Action> add = (text, can, action) => Item(m, T(text), can, action);
            Action line = () => Line(m);
            if (c.Installed)
            {
                add("打开文件夹", true, () => OpenFolder(c));
                if (c.Settings != null) add("打开设置文件", true, () => Edit(c.Settings));
                if (c.Tunes) add("更改设置…", Free, () => Do(() => ChangeSettings(c.Id)));
                if (c.Rebind) add("更改按键…", Free, () => Do(() => ChangeKeys(c.Id)));
                var its = facts.Shop.FirstOrDefault(h => h.Programs.Count > 0 && h.Old != null && h.Old.Id == c.Id); // many can also repair the mod, or offer a choice
                if (its != null) add(its.Programs.Any(p => p.Sure) ? "运行安装程序…" : "运行它的程序…", Free, () => Do(() => RunInstaller(its.Programs, its.Name)));
                if (c.Home != null) add("打开主页", true, () => Open(c.Home));
                line();
            }
            if (c.Movable)
            {
                var ids = Order();
                add("上移", ids.IndexOf(c.Id) > 0, () => MoveBy(c, -1));
                add("下移", ids.IndexOf(c.Id) < ids.Count - 1, () => MoveBy(c, 1));
                line();
            }
            if (c.BuiltIn) add(c.Installed ? "重新安装自带的版本" : "现在安装", true, () => Do(() => Reinstall(c.Id, c.Installed, c.Now)));
            else if (c.Shares) add("打包分享…", true, () => Do(() => ShareMod(c.Id), false));
            if (c.Installed) add("卸载", true, () => Do(() => Remove(c.Id)));
            m.IsOpen = true;
        }

        async Task Reinstall(string id, bool installed, ModState now)
        {
            var eng = engine;
            if (now == ModState.Different && await Ask(T("换成自带的版本？"), T("{0}和管理器自带的版本不同，可能更新，也可能被改过。换掉的文件会先备份。", NameOf(id)), "换成自带的", "取消") != 0) return;
            await Work("正在安装…", () =>
            {
                var done = eng.Prepare(null);
                var again = eng.InstallMod(id);
                if (!installed) eng.SetEnabled(id, true);
                done.Add(T("已安装{0}", NameOf(id)));
                if (again) done.Add(T(Engine.Again));
                return done;
            }, "");
        }

        // What stays in the game without these mods. With more than one of them, the names go with it.
        static IEnumerable<string> After(List<string> ids)
        {
            return ids.Where(id => Known.Said("after", id) != "").Select(id => ids.Count == 1 ? T(Known.Said("after", id)) : T("{0}：{1}", NameOf(id), T(Known.Said("after", id))));
        }

        async Task Remove(string id)
        {
            if (!await LeaveStacks(id, true)) return;
            var name = NameOf(id);
            var stays = facts.Shop.Any(h => h.Old != null && h.Old.Id == id);
            var q = new Question { Title = T("卸载{0}？", name), Buttons = new[] { "卸载", "取消" } };
            var after = After(new List<string> { id }).ToList();
            q.Text.Add(T(after.Count > 0 ? "文件会移到备份文件夹。" : "文件会移到备份文件夹，存档不受影响。"));
            q.Text.AddRange(after);
            if (stays) q.Text.Add(T("你还在创意工坊订阅着它。以后想用，点“工坊订阅”就能再装。"));
            if (await Ask(q) != 0) return;
            var eng = engine;
            await Work("正在卸载…", () => { var m = eng.Find(id); if (m != null) eng.Remove(m); return Done(T("已卸载{0}", name), T("原文件在备份里")); }, "");
        }

        // Back to the game without mods.
        async Task RemoveAll()
        {
            if (cards.Any(c => c.Id == Engine.Stacks) && !await LeaveStacks(Engine.Stacks, true)) return;
            var all = cards.Where(c => c.Installed).Select(c => c.Id).ToList();
            var q = new Question { Title = T("全部卸载？"), Buttons = new[] { "卸载", "取消" } };
            if (all.Count > 0) q.Text.Add(T("将卸载{0}。", L.List(all.Select(NameOf))));
            var after = After(all).ToList();
            q.Text.Add(T(after.Count > 0 ? "文件会移到备份文件夹。" : "文件会移到备份文件夹，存档不受影响。"));
            q.Text.AddRange(after);
            if (facts.Runtime != RuntimeState.Missing) q.Ticks.Add(new Tick { Text = T("同时移除 UE4SS，让游戏回到没装模组的样子"), On = true });
            if (await Ask(q) != 0) return;
            var eng = engine;
            var runtime = q.Ticked(0);
            await Work("正在卸载…", () => { eng.Uninstall(true, runtime); return Done(T(!runtime ? "已卸载模组" : all.Count > 0 ? "已卸载模组和 UE4SS" : "已卸载 UE4SS"), T("原文件在备份里")); }, "");
        }

        // ---- load order ----

        const double RowHeight = 64;
        Card held;        // the card under the mouse button
        double grabbed;   // where in the card
        bool dragged;

        // The mods that have a place in the load order: those of UE4SS, first in the list.
        List<string> Order() { return cards.Where(c => c.Movable).Select(c => c.Id).ToList(); }

        void MoveBy(Card c, int by)
        {
            var ids = Order();
            int at = ids.IndexOf(c.Id), to = at + by;
            if (at < 0 || to < 0 || to >= ids.Count) return;
            ids.RemoveAt(at); ids.Insert(to, c.Id);
            Do(() => Reorder(() => ids));
        }

        // The card at a place of the list that is no button. A click on a text of several colours comes from the part that was hit, which is no Visual: its parent is the text.
        static Card CardAt(DependencyObject o)
        {
            for (; o != null; o = o is Visual ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o)) if (o is ButtonBase) return null; else if (o is ContentPresenter && ((ContentPresenter)o).Content is Card) return (Card)((ContentPresenter)o).Content;
            return null;
        }
        FrameworkElement Holder(int i) { return (FrameworkElement)list.ItemContainerGenerator.ContainerFromIndex(i); }

        void Grab(Card c, double y)
        {
            dragged = false;
            if (!c.Movable || !c.Free || search.Text != "" || Order().Count < 2) return;
            held = c;
            grabbed = y - cards.IndexOf(c) * RowHeight;
            list.CaptureMouse();
        }

        // Moves the held card with the mouse; the others make room. inView: the height in the visible part, to scroll near its ends.
        void Drag(double y, double inView)
        {
            if (held == null) return;
            int from = cards.IndexOf(held), last = Order().Count - 1;
            var top = Math.Max(-8, Math.Min(last * RowHeight + 8, y - grabbed));
            if (!dragged && Math.Abs(top - from * RowHeight) < 5) return;
            if (!dragged) { dragged = true; held.Hold(true); }
            var to = Math.Max(0, Math.Min(last, (int)Math.Round(top / RowHeight)));
            if (to != from)
            {
                cards.Move(from, to);
                var n = 0;
                foreach (var c in cards) if (c.Order != "") c.Place((++n).ToString());
                list.UpdateLayout();
                for (int i = Math.Min(from, to); i <= Math.Max(from, to); i++) if (i != to) Slide(Holder(i), to > from ? RowHeight : -RowHeight);
            }
            var box = Holder(to);
            System.Windows.Controls.Panel.SetZIndex(box, 1);
            box.RenderTransform = new TranslateTransform(0, top - to * RowHeight);
            var scroll = Get<ScrollViewer>("scroll");
            if (inView < 20) scroll.LineUp(); else if (inView > scroll.ActualHeight - 20) scroll.LineDown();
        }

        static void Slide(FrameworkElement box, double from)
        {
            var t = new TranslateTransform();
            box.RenderTransform = t;
            t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(from, 0, TimeSpan.FromSeconds(0.12)));
        }

        void Release()
        {
            if (held == null) return;
            var c = held;
            held = null;
            list.ReleaseMouseCapture();
            if (!dragged) return;
            c.Hold(false);
            var box = Holder(cards.IndexOf(c));
            System.Windows.Controls.Panel.SetZIndex(box, 0);
            box.RenderTransform = null;
            var ids = Order();
            if (!ids.SequenceEqual(facts.Cards.Where(x => x.Movable).Select(x => x.Id))) Do(() => Reorder(() => ids));
        }

        async Task Reorder(Func<List<string>> order)
        {
            var eng = engine;
            List<string> want = null, got = null;
            if (await Work("正在更改…", () =>
            {
                want = order();
                var mods = eng.Mods();
                eng.SetOrder(want.SelectMany(id => mods.Where(m => m.Id == id).SelectMany(m => m.Parts).Where(p => Engine.KindOf(p) == Kind.Ue4ss).DefaultIfEmpty(id)).Distinct().ToList()); // with the other parts of each mod
                got = eng.InOrder().Where(want.Contains).ToList();
                return Done(T("已调整加载顺序，下次启动游戏时生效"));
            }, "") && !got.SequenceEqual(want))
                Say(T("UE4SS 总是先加载 C++ 模组，最后加载文件夹名里有空格的模组。需要别的模组的，排在那个模组后面。其余的已按你的顺序排好。"), Paint.Gold);
        }

        // ---- the game folder ----

        async Task Use(string root)
        {
            Take(root);
            starting = false;
            Game.Remember(root);
            await Refresh();
            Say(T("已选择游戏文件夹。"), Paint.Good);
            if (open.Count == 0) { OfferBrought(); return; }
            var waiting = open.ToArray();
            open.Clear();
            Dropped(waiting);
        }

        async void Browse()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = T("选择游戏文件夹里的 GCMC.exe（在 steamapps\\common\\Abyssal Lapidary）"), Filter = "Abyssal Lapidary (GCMC.exe)|GCMC.exe" };
            if (engine != null) d.InitialDirectory = engine.Root;
            if (d.ShowDialog(Window) != true) return;
            var root = Game.Normalize(d.FileName);
            if (root == null) Say(T("这里不是《地渊珠宝匠》的游戏文件夹：{0}", d.FileName), Paint.Warn);
            else await Use(root);
        }

        // ---- adding mods ----

        bool CanImport { get { return !busy && asking == null && !facts.Running; } }

        async void Dropped(string[] paths)
        {
            if (busy || asking != null) return;
            Panel(false); Pages(false); ShopPane(false);
            var first = Path.GetFullPath(paths[0]).TrimEnd('\\');
            var root = Game.Normalize(first);
            if (root != null && (Same(first, root) || Same(Path.GetDirectoryName(first), root))) await Use(root); // the game folder, or GCMC.exe in it
            else if (engine == null) Say(T("请先选择游戏文件夹，再导入模组。这里不是《地渊珠宝匠》的游戏文件夹：{0}", paths[0]), Paint.Warn);
            else Do(() => Import(paths));
        }
        static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        // Files that were copied in Explorer.
        void Paste()
        {
            StringCollection files = null;
            try { if (Clipboard.ContainsFileDropList()) files = Clipboard.GetFileDropList(); }
            catch (COMException) { } // another program holds the clipboard
            if (files != null && files.Count > 0) Dropped(files.Cast<string>().ToArray());
            else Say(T("剪贴板里没有文件。先在文件夹里选中模组，按 Ctrl+C 复制。"), Paint.Warn);
        }

        // The mods that came with this copy of the manager to be offered, see Share.cs.
        bool OfferBrought()
        {
            if (engine == null || facts.Running) return false;
            var paths = App.NotOffered().ToArray();
            if (paths.Length > 0) Do(() => Import(paths, true));
            return paths.Length > 0;
        }
        // What the player opened with the manager while this window was there already.
        void TakeHanded()
        {
            if (busy || asking != null || choosing) return;
            var paths = App.Handed().Where(p => !App.Same(p, App.BuiltInDir)).ToArray();
            if (paths.Length > 0) Dropped(paths);
        }

        async Task PickMod()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = T("选择模组文件，可以一次选多个"), Filter = "Mod (*.zip;*.7z;*.rar;*.exe;*.pak;*.asi)|*.zip;*.7z;*.rar;*.exe;*.msi;*.bat;*.cmd;*.ps1;*.pak;*.asi", Multiselect = true };
            var got = Wine.Own("DOWNLOAD", "Downloads");
            if (got != null && Directory.Exists(got)) d.InitialDirectory = got;
            if (d.ShowDialog(Window) == true) await Import(d.FileNames);
        }

        static string Few(List<string> names) { return names.Count > 3 ? T("{0} 等 {1} 个", L.List(names.Take(3)), names.Count) : L.List(names); }

        // Reads everything, asks once, then installs the mods and what they need of UE4SS.
        // brought: they came with this copy of the manager; nothing is asked when they are there already, and they are not offered again.
        // shop: only these mods of items that the player has subscribed to. byItself: nobody has clicked anything, the window has just opened.
        async Task Import(string[] paths, bool brought = false, List<Held> shop = null, bool byItself = false)
        {
            var eng = engine;
            var all = new Package();
            var not = new List<string>(); // what holds no mod, and why
            var runs = new List<Installer>(); // programs that came instead of a mod
            var from = new List<string>();
            busy = reading = true;
            try
            {
                foreach (var path in paths)
                {
                    var item = Workshop.Of(path);
                    var file = item != null ? item.Title : Path.GetFileName(path.TrimEnd('\\'));
                    Say(T("正在读取 {0}…", file)); Show();
                    try
                    {
                        var p = await Task.Run(() => new Package(path));
                        all.Add(p);
                        if (Engine.IsByHand(p) && p.Programs.Count > 0) { runs.AddRange(p.Programs); from.Add(file); }
                        if (p.Mods.Count == 0) not.Add(T(p.Why, file));
                    }
                    catch (Exception e) { App.Log("{0} 打不开：{1}", path, e); not.Add(T("{0} 打不开：{1}", file, e.Message.Trim().TrimEnd('。', '.'))); }
                }
            }
            finally { busy = reading = false; Show(); }
            Func<NewMod, Held> held = m => shop == null || m.Item == null ? null : shop.FirstOrDefault(h => h.Item.Id == m.Item.Id && Same(h.Mod.Id, m.Id));
            if (shop == null && !brought && runs.Count > 0 && Engine.IsByHand(all)) { await RunInstaller(runs, L.List(from)); return; }
            if (shop != null) all.Mods.RemoveAll(m => held(m) == null);
            var skipped = string.Join(L.Semicolon, not);
            bool newer = false, needs = false;
            List<Pick> picks = null;
            List<string> lacking = null, lame = null, seen = new List<string>(), libraries = new List<string>(), had = null; // what is missing, and the mods that need it; what was found of it; the mods whose settings are in the backup
            busy = reading = true;
            try
            {
                while (true)
                {
                    await Task.Run(() =>
                    {
                        newer = eng.BringsNewer(all);
                        needs = newer && eng.NeedsIts(all);
                        picks = eng.Picks(all, shop != null && shop.Count > 1);
                        foreach (var p in picks.Where(p => held(p.Mod) != null))
                            if (shop.Count > 1 && held(p.Mod).State == Fresh.Other) p.Take = false;
                            else if (held(p.Mod).State == Fresh.Update && p.Note == T("替换已装的版本")) p.Note = T("有新版本");
                        lacking = new List<string>(); lame = new List<string>(); had = eng.HadSettings(all);
                        var taken = all.Only(picks.Where(p => p.Take).Select(p => p.Mod));
                        foreach (var m in taken.Mods)
                        {
                            var needed = eng.Lacking(taken, m);
                            if (needed.Count > 0) lame.Add(m.Name);
                            lacking = lacking.Union(needed, StringComparer.OrdinalIgnoreCase).ToList();
                        }
                    });
                    var want = lacking.Except(seen, StringComparer.OrdinalIgnoreCase).ToList();
                    if (want.Count == 0) break;
                    seen.AddRange(want);
                    Say(T("正在找 {0}…", L.List(want))); Show();
                    foreach (var f in await Task.Run(() => Supply.Find(eng, want, paths))) // it may need something in its turn
                    {
                        var those = f.Names.SelectMany(n => Supply.Those(f.Package, n)).Distinct().ToList();
                        foreach (var m in those) m.Why = T("前置，在“{0}”里找到", Supply.Where(f.Path));
                        if (those.Count == 0) libraries.Add(T("{0}（在“{1}”里找到）", L.List(f.Names), Supply.Where(f.Path)));
                        all.Add(f.Package, those);
                    }
                }
            }
            finally { busy = reading = false; Say(""); Show(); }
            Action settled = () => { if (brought) App.Offered(paths); if (shop != null) HaveAsked(shop.Select(h => h.Item.Id)); };
            if (all.Mods.Count == 0)
            {
                settled();
                if (Engine.HasLoader(all) && await Task.Run(() => eng.LacksLoader()))
                {
                    if (await Ask(T("安装 {0}？", Engine.AsiLoader), T("已装的 asi 插件要靠它才能运行。") + "\n" + T("模组能在你的电脑上运行代码，请只导入信任的来源。"), "安装", "取消") == 0) await Work("正在安装…", () => eng.AddLoader(all), "");
                    else Say("");
                    return;
                }
                if (!newer) { Say(L.Sentences(new[] { skipped }), Paint.Warn); return; }
                if (await Ask(T("换成这个 UE4SS？"), T("它比游戏里的 UE4SS（{0}）新。没有模组需要的话，不用换。", facts.RuntimeName) + "\n" + T("换掉的文件会先备份。"), "换成新的", "取消") != 0) { Say(""); return; }
                await Work("正在更换 UE4SS…", () => eng.Import(all, true), "");
                return;
            }
            if (brought && picks.All(p => p.There || p.Old)) { settled(); Hint(); return; }

            var old = L.List(picks.Where(p => p.Old).Select(p => p.Mod.Name)); // the next start would replace them by the ones that come with the manager
            var updates = shop != null && shop.All(h => h.State == Fresh.Update);
            var play = byItself && lacking.Count == 0; // from the first start straight into the game
            var q = new Question { Buttons = play ? new[] { "导入并启动游戏", "只导入", "先不导入" } : new[] { updates ? "更新" : "导入", byItself ? "先不导入" : "取消" } };
            q.Mods.AddRange(picks.Where(p => !p.Old).OrderBy(p => p.Lasting ? 0 : p.Take ? 1 : 2).Select(p => new Offer { Pick = p, Others = q.Mods, Name = p.Mod.Name + (all.Mods.Count(m => m.Id == p.Mod.Id) > 1 && !Known.Of("form").Any(l => Same(l[1], p.Mod.Id)) ? T("（{0}）", p.Mod.Source) : ""), Note = p.Note == "" ? p.Mod.Why : p.Note, About = About(p.Mod.Id, p.Mod.Meta),
                Line = string.Join("　", new[] { Numbered(p.Mod.Given), Author(p.Mod.Id, p.Mod.Meta), Kinds(p.Mod.Parts.Select(x => x.Id), id => !all[id].Keys.Any(f => f.StartsWith("Scripts/", StringComparison.OrdinalIgnoreCase))) }.Where(x => x != "")) }));
            if (q.Mods.Count == 0) { Say(T("{0}不用导入，管理器自带的更新。", old), Paint.Warn); return; }
            if (q.Mods.Count == 1) q.Mods[0].Alone = q.Mods[0].Take = true;
            q.Title = q.Mods.Count > 3 ? T(updates ? "更新 {0} 个模组？" : shop != null ? "导入你订阅的 {0} 个工坊模组？" : "导入 {0} 个模组？", q.Mods.Count) : T(updates ? "更新{0}？" : shop != null ? "导入你订阅的{0}？" : "导入{0}？", L.List(q.Mods.Select(o => o.Name)));
            var warned = false; // about what a new mod does to the save
            if (lacking.Count > 0) q.Text.Add(T("还缺少前置 {0}，没有它，{1} 可能无法运行。下载文件夹和桌面里也没有找到。请下载它，之后也导入。", L.List(lacking), L.List(lame)));
            if (libraries.Count > 0) q.Text.Add(T("会一起装好前置 {0}。", L.List(libraries)));
            if (old != "") q.Text.Add(T("没有列出{0}，管理器自带的更新。", old));
            if (all.HasUe4ss && !newer && shop == null) q.Text.Add(T(facts.Runtime == RuntimeState.Missing ? "里面自带的 UE4SS 不用装，管理器会装好 v4.0.0。" : "里面自带的 UE4SS 不用装，游戏里已经有了。"));
            if (all.Left.Count > 0) q.Text.Add(T("不知道该放在哪里、所以不会安装的文件：{0}。", Few(all.Left.Select(f => f.Substring(f.LastIndexOf('/') + 1)).Distinct().ToList())));
            if (all.Shut.Count > 0) q.Text.Add(T("打不开的压缩包：{0}。它们可能有密码，或者没有下载完整，里面的模组不会安装。", Few(all.Shut.Distinct().ToList())));
            foreach (var w in all.Wrong.Distinct()) q.Text.Add(T("作者写的说明读不出来（{0}），不影响安装。", w));
            foreach (var o in q.Mods.Where(o => o.Pick.New))
            {
                var warnings = Known.Of("warn").Where(l => App.Same(l[1], o.Pick.Mod.Id)).Select(l => T(l[3])).ToList();
                var stale = Engine.Stale(o.Pick.Mod, facts.GameVersion);
                if (stale != null) warnings.Insert(0, T(stale));
                if (warnings.Count == 0) continue;
                warned = true;
                if (q.Mods.Count == 1) q.Text.AddRange(warnings); else o.Note = (o.Pick.Lasting ? T("没有默认勾选。") + L.Space : "") + warnings[0];
            }
            if (not.Count > 0) q.Text.Add(T("不会导入：{0}。", skipped));
            if (shop != null && !updates && UpdatesItself) q.Text.Add(T("以后作者更新了它们，启动游戏前会自动换成新版本。"));
            q.Text.Add(T("模组能在你的电脑上运行代码，请只导入信任的来源。"));
            var tick = SaveTicks(warned || App.Chosen("SavesFirst") != "0");
            q.Ticks.AddRange(tick);
            var its = new Tick { Text = T(needs ? "换成里面自带的 UE4SS（比现在的新，这个模组需要它）" : "换成里面自带的 UE4SS（比现在的新）"), On = needs };
            if (newer && (needs || shop == null)) q.Ticks.Add(its); // most items bring some UE4SS, which is nothing to choose from
            had = q.Mods.Where(o => had.Contains(o.Pick.Mod.Id)).Select(o => o.Name).Distinct().ToList();
            var mine = new Tick { Text = q.Mods.Count == 1 ? T("放回你上次用的设置") : T("放回你上次用的设置（{0}）", Few(had)), On = true };
            if (had.Count > 0) q.Ticks.Add(mine);
            var link = new Tick { Text = T("在桌面放一个管理器的快捷方式"), On = true };
            if (byItself && OffersShortcut) q.Ticks.Add(link);

            var answer = await Ask(q);
            settled();
            if (answer != 0 && !(play && answer == 1)) { Say(byItself ? T("想导入的时候，点“工坊订阅”。") : ""); return; }
            if (q.Ticks.Contains(link)) { App.Choose("ShopShortcut", link.On ? "1" : "0"); if (link.On) PutShortcut(); }
            if (tick.Count > 0 && !warned) App.Choose("SavesFirst", tick[0].On ? "1" : "0");
            var ids = q.Mods.Where(o => o.Take).Select(o => o.Pick.Mod.Id).ToList();
            var left = new List<string>();
            if (!await Work("正在导入…", () =>
            {
                var done = new List<string>();
                if (tick.Any(t => t.On)) done.Add(SavesDone());
                done.AddRange(eng.Import(all.Only(q.Mods.Where(o => o.Take).Select(o => o.Pick.Mod)), newer && its.On, left, had.Count > 0 && mine.On));
                return done;
            }, "")) return;
            var fine = !Warn(ids) && left.Count == 0;
            if (left.Count > 0) SayMore(T("没有覆盖游戏或别的程序的文件：{0}。", Few(left)), Paint.Warn);
            if (not.Count > 0) SayMore(T("没有导入：{0}。", skipped), Paint.Warn);
            if (ids.Count == 1) ShowCard(ids[0]);
            if (!play || answer != 0) return;
            if (fine) await Run(true); else SayMore(T("先没有启动游戏。不要紧的话，点“一键启动”。"), Paint.Warn);
        }
        // Says what the check has found about mods that have just been installed. Has it found anything?
        bool Warn(List<string> ids)
        {
            var bad = (facts.Findings ?? new List<Finding>()).Where(f => f.Serious && f.Mods.Any(id => ids.Contains(id, StringComparer.OrdinalIgnoreCase))).ToList();
            if (bad.Count > 0) SayMore(T(bad.Count == 1 ? "注意：{0}。" : "注意：{0}，等 {1} 个问题。", bad[0].Title, bad.Count), Paint.Warn);
            return bad.Count > 0;
        }
        void ShowCard(string id)
        {
            var card = cards.FirstOrDefault(c => Same(c.Id, id));
            if (card == null) return;
            search.Text = "";
            Select(card.Id);
            Holder(cards.IndexOf(card)).BringIntoView();
        }

        // ---- sharing ----

        // Where the player wants the new file. A field, as are the next ones, so that a test can answer.
        Func<string, string> savePath;
        Action<string> madeFile, openPage, copyText, startGame;
        string AskPath(string name)
        {
            var d = new Microsoft.Win32.SaveFileDialog { Title = T("保存到"), FileName = name, Filter = "Zip (*.zip)|*.zip", InitialDirectory = Wine.Home ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) };
            return d.ShowDialog(Window) == true ? d.FileName : null;
        }

        // Makes a file with which other players can install a mod.
        async Task ShareMod(string id)
        {
            var eng = engine;
            var m = await Task.Run(() => eng.Find(id));
            if (m == null) return;
            // What goes back into the author's file: the author's own words where there are any, not what the window shows in their place.
            string called = Engine.IsKnown(m.Id, m.Meta) ? m.Meta.Title : m.Name, about = m.Meta.About != "" ? m.Meta.About : About(m.Id, m.Meta);
            var fields = new[] { new Field { Label = T("名称"), Value = called }, new Field { Label = T("版本"), Value = eng.VersionOf(m) }, new Field { Label = T("作者"), Value = Author(m.Id, m.Meta) },
                new Field { Label = T("介绍"), Value = about, Tall = true }, new Field { Label = T("主页（可以不填）"), Value = m.Meta.Home } };
            var q = new Question { Title = T("打包分享{0}", m.Name), Buttons = new[] { "打包…", "取消" }, Form = fields.ToList(), Ticks = { new Tick { Text = T("连管理器和 UE4SS 一起打包：玩家解压后打开管理器就能装好"), On = true } } };
            q.Text.Add(T("会打包它现在的文件，包括你改过的设置。请只分享自己做的，或者作者允许转发的模组。"));
            var common = eng.CommonFiles(m);
            if (common.Count > 0) q.Text.Add(T("{0} 也会打包，但同一个文件夹里还有别的模组，它不一定属于这个模组。", L.List(common)));
            if (await Ask(q) != 0) return;
            var said = fields.Select(f => (f.Value ?? "").Trim()).ToList();
            if (said[0] == "") said[0] = called;
            var meta = m.Meta.With(said[0], said[1], said[2], said[3], said[4]);
            var name = Regex.Replace(said[0] + (meta.Version == "" ? "" : " v" + meta.Version), "[\\\\/:*?\"<>|]", "");
            var path = savePath((q.Ticked(0) ? T("{0} 安装包", name) : name) + ".zip");
            if (path == null) return;
            if (await Work("正在打包…", () => { var files = eng.FilesFor(m, meta); Share.Save(path, q.Ticked(0) ? Share.WithManager(name, "mods/" + name, files) : Share.Zip(files)); eng.Describe(m, meta); return Done(T("已打包到 {0}", path)); }, "")) madeFile(path);
        }

        void MakeShortcut()
        {
            if (App.Exe.StartsWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp") + "\\", StringComparison.OrdinalIgnoreCase)) // opened inside a zip
            {
                Say(T("管理器现在在临时文件夹里。请先把它放到一个固定的文件夹，再创建快捷方式。"), Paint.Warn);
                return;
            }
            var name = T("地渊珠宝匠（模组版）");
            Shortcut.Create(Path.Combine(App.Desktop, name + ".lnk"), App.Exe, "/play", T("检查模组并启动游戏"));
            Say(T("已在桌面创建“{0}”，双击它直接进游戏。移动管理器后需要重新创建。", name), Paint.Good);
        }
    }
}
