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
            try { done = await Task.Run(job); }
            catch (Exception e) { error = e; }
            busy = false;
            await Refresh();
            if (error != null) { Fail("操作没有完成", error); return false; }
            Say(done.Count == 0 ? T(nothing) : L.Sentences(done), Paint.Good);
            return true;
        }
        static List<string> Done(params string[] what) { return what.ToList(); }

        // The keys of the window. typing: the focus is in a text box.
        bool Pressed(Key key, ModifierKeys with, bool typing)
        {
            var ctrl = with == ModifierKeys.Control;
            if (key == Key.Escape)
            {
                if (asking != null) Answer(-1); else if (IsOpen("checks")) Panel(false); else if (search.Text != "") search.Text = ""; else if (selected != null) Select(null); else return false;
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
        static void Edit(string file)
        {
            if (new[] { ".txt", ".ini", ".log" }.Contains(Path.GetExtension(file).ToLowerInvariant())) Open(file);
            else Process.Start(new ProcessStartInfo("notepad.exe", "\"" + file + "\"") { UseShellExecute = false });
        }
        static void ShowFile(string file) { Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + file + "\"") { UseShellExecute = false }); }
        void OpenFolder(Card c)
        {
            var path = engine.PathOf(c.Id, c.Mod.Note);
            if (Directory.Exists(path)) Open(path); else ShowFile(path);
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
                var state = await Task.Run(() => eng.Runtime());
                var stuck = state == RuntimeState.Older ? await Task.Run(() => eng.NeedPresent()) : new List<string>();
                if (state == RuntimeState.Unknown || stuck.Count > 0)
                {
                    var others = cards.Where(c => c.Installed && !c.BuiltIn && c.NeedsUe4ss).Select(c => c.Name).ToList();
                    var text = new List<string>();
                    if (stuck.Count > 0) text.Add(T("{0} 是为现在的 UE4SS（{1}）做的，换成 v4.0.0 后加载不了，要找支持 v4.0.0 的版本。\n别的模组在旧版本上可能无法加载。", L.List(stuck.Select(NameOf)), facts.RuntimeName));
                    else if (eng.StrangeLoader()) text.Add(T("游戏文件夹里的 dwmapi.dll 不是 UE4SS 的，可能属于别的工具。UE4SS 也要用这个文件名，换掉以后那个工具就不能用了；不换，模组就不会加载。"));
                    else
                    {
                        text.Add(T("认不出游戏里的 UE4SS（{0}），模组在它上面可能无法加载。管理器带的是 v4.0.0。", facts.RuntimeName));
                        if (others.Count > 0) text.Add(T("你自己装的 {0} 可能需要现在这个版本。", L.List(others)));
                    }
                    text.Add(T("换掉的文件会先备份。"));
                    var a = await Ask(T("换成 UE4SS v4.0.0？"), string.Join("\n", text), "换成 v4.0.0", "保留现在的", "取消");
                    if (a != 0 && a != 1) return;
                    swap = a == 0;
                }
            }
            if (!await Work("正在检查并安装模组…", () => eng.Apply(wanted, swap, false), "模组都已就绪，没有需要改动的文件。") || !start) return;
            started = DateTime.UtcNow; sawGame = false; starting = true;
            Game.Start(eng.Root);
            Say(T("正在启动游戏…"), Paint.Good);
        }

        async Task Tick()
        {
            if (busy || held != null) return;
            TakeHanded();
            if (engine == null) return;
            var running = Game.IsRunning(engine.Root);
            if (starting) Watch(running);
            if (running == facts.Running) return;
            await Refresh();
            if (!running && !starting) Say(T("游戏已退出，可以更改模组了。"));
        }

        // Follows the start until the mods report that they run.
        void Watch(bool running)
        {
            var waited = (DateTime.UtcNow - started).TotalSeconds;
            sawGame |= running;
            if (!sawGame)
            {
                if (waited > 120) Ended(T("还没有看到游戏启动。请看看 Steam 是否有更新或弹窗。"), Paint.Warn);
                return;
            }
            if (!running) { Ended(T("游戏已退出，没有等到模组的加载记录。"), Paint.Warn); return; }
            var want = engine.Reporting();
            var ready = engine.ReadyMods(started);
            var missing = want.Except(ready).Select(NameOf).ToList();
            if (missing.Count == 0)
            {
                Ended(want.Count == 0 ? T("游戏已启动。祝玩得开心！") : T("游戏已启动，{0}已加载。祝玩得开心！", L.List(want.Select(NameOf))), Paint.Good);
                if (!autoPlay) return;
                var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                t.Tick += (s, e) => { t.Stop(); Window.Close(); };
                t.Start();
            }
            else if (waited > 240) Ended(T("游戏在运行，但没有看到这些模组的加载记录：{0}。可以查看 ue4ss\\UE4SS.log。", L.List(missing)), Paint.Warn);
            else Say(T("游戏已启动，正在等模组加载…"), Paint.Good);
        }
        void Ended(string text, Brush color) { starting = false; App.Log(text); Say(text, color); Moving(busy); }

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
            await Work("正在更改…", () => { Turn(eng, id, on); return Done(T(on ? "已启用{0}" : "已停用{0}", NameOf(id))); }, "");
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
            await Work("正在更改…", () => { foreach (var id in on) Turn(eng, id, false); return Done(T("已停用全部模组"), T("想再打开它们，点“恢复”")); }, "");
        }
        async Task Resume()
        {
            var off = Paused();
            var eng = engine;
            await Work("正在更改…", () => { foreach (var id in off) Turn(eng, id, true); App.Choose("Paused", ""); return Done(T("已恢复{0}", L.List(off.Select(NameOf)))); }, "");
        }

        // This mod puts the real numbers of the consumables back only from inside the game.
        async Task<bool> LeaveStacks(string id, bool remove)
        {
            if (id != Engine.Stacks || !engine.StacksLocked()) return true;
            return await Ask(T("消耗品还锁定在 999"), T("综合模组的“无限消耗品”还开着。想恢复原来的数量，请先进游戏，按 C 打开图鉴，点宝石双锤图标，关掉“无限消耗品”并保存进度，再回来{0}。\n现在{0}的话，存档里的消耗品会停在 999。",
                T(remove ? "卸载" : "停用").ToLowerInvariant()), remove ? "先不卸载" : "先不停用", remove ? "仍然卸载" : "仍然停用") == 1;
        }

        // at: the button under which the menu opens; null for the mouse
        void Menu(Card c, UIElement at)
        {
            var m = new ContextMenu { Style = (Style)Window.FindResource("Menu"), PlacementTarget = at ?? list, Placement = at == null ? PlacementMode.MousePoint : PlacementMode.Left };
            Action<string, bool, Action> add = (text, can, action) =>
            {
                var i = new MenuItem { Header = T(text), IsEnabled = can, Style = (Style)Window.FindResource("MenuItem") };
                i.Click += (s, e) => { try { action(); } catch (Exception x) { Fail("操作没有完成", x); } };
                m.Items.Add(i);
            };
            Action line = () => m.Items.Add(new Separator { Style = (Style)Window.FindResource("MenuLine") });
            if (c.Installed)
            {
                add("打开文件夹", true, () => OpenFolder(c));
                if (c.Settings != null) add("打开设置文件", true, () => Edit(c.Settings));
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
            else add("打包分享…", true, () => Do(() => ShareMod(c.Id), false));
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
                eng.InstallMod(id);
                if (!installed) eng.SetEnabled(id, true);
                done.Add(T("已安装{0}", NameOf(id)));
                return done;
            }, "");
        }

        async Task Remove(string id)
        {
            if (!await LeaveStacks(id, true)) return;
            var name = NameOf(id);
            if (await Ask(T("卸载{0}？", name), T("文件会移到备份文件夹，存档不受影响。"), "卸载", "取消") != 0) return;
            var eng = engine;
            await Work("正在卸载…", () => { var m = eng.Find(id); if (m != null) { Unwant(m); eng.Remove(m); } return Done(T("已卸载{0}", name), T("原文件在备份里")); }, "");
        }

        // Another copy of the manager may have this mod built in and would install it again.
        static void Unwant(Mod m) { foreach (var p in m.Parts.Where(p => Engine.KindOf(p) == Kind.Ue4ss)) App.Want(p, false); }

        // Back to the game without mods.
        async Task RemoveAll()
        {
            if (cards.Any(c => c.Id == Engine.Stacks) && !await LeaveStacks(Engine.Stacks, true)) return;
            var all = cards.Where(c => c.Installed).Select(c => c.Name).ToList();
            var q = new Question { Title = T("全部卸载？"), Buttons = new[] { "卸载", "取消" } };
            if (all.Count > 0) q.Text.Add(T("将卸载{0}。", L.List(all)));
            q.Text.Add(T("文件会移到备份文件夹，存档不受影响。"));
            if (facts.Runtime != RuntimeState.Missing) q.Ticks.Add(new Tick { Text = T("同时移除 UE4SS，让游戏回到没装模组的样子"), On = true });
            if (await Ask(q) != 0) return;
            var eng = engine;
            var runtime = q.Ticked(0);
            await Work("正在卸载…", () => { foreach (var m in eng.Mods()) Unwant(m); foreach (var id in Payload.Mods) App.Want(id, false); eng.Uninstall(true, runtime); return Done(T(!runtime ? "已卸载模组" : all.Count > 0 ? "已卸载模组和 UE4SS" : "已卸载 UE4SS"), T("原文件在备份里")); }, "");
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

        // The card at a place of the list that is no button.
        static Card CardAt(DependencyObject o)
        {
            for (; o is Visual; o = VisualTreeHelper.GetParent(o)) if (o is ButtonBase) return null; else if (o is ContentPresenter && ((ContentPresenter)o).Content is Card) return (Card)((ContentPresenter)o).Content;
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
                Say(T("UE4SS 总是先加载 C++ 模组，最后加载文件夹名里有空格的模组。其余的已按你的顺序排好。"), Paint.Gold);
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
            Panel(false);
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
        void OfferBrought()
        {
            if (engine == null || facts.Running) return;
            var paths = App.NotOffered().ToArray();
            if (paths.Length > 0) Do(() => Import(paths, true));
        }
        // What the player opened with the manager while this window was there already.
        void TakeHanded()
        {
            if (busy || asking != null) return;
            var paths = App.Handed().Where(p => !App.Same(p, App.Exe)).ToArray();
            if (paths.Length > 0) Dropped(paths);
        }

        async Task PickMod()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = T("选择模组文件，可以一次选多个"), Filter = "Mod (*.zip;*.7z;*.rar;*.exe;*.pak;*.asi)|*.zip;*.7z;*.rar;*.exe;*.pak;*.asi", Multiselect = true };
            if (d.ShowDialog(Window) == true) await Import(d.FileNames);
        }

        static string Few(List<string> names) { return names.Count > 3 ? T("{0} 等 {1} 个", L.List(names.Take(3)), names.Count) : L.List(names); }

        // Reads everything, asks once, then installs the mods and what they need of UE4SS.
        // brought: they came with this copy of the manager; nothing is asked when they are there already, and they are not offered again.
        async Task Import(string[] paths, bool brought = false)
        {
            var eng = engine;
            var all = new Package();
            var not = new List<string>(); // what holds no mod, and why
            busy = reading = true;
            try
            {
                foreach (var path in paths)
                {
                    var file = Path.GetFileName(path.TrimEnd('\\'));
                    Say(T("正在读取 {0}…", file)); Show();
                    try
                    {
                        var p = await Task.Run(() => new Package(path));
                        all.Add(p);
                        if (p.Mods.Count == 0) not.Add(T(p.Why, file));
                    }
                    catch (Exception e) { App.Log("{0} 打不开：{1}", path, e); not.Add(T("{0} 打不开：{1}", file, e.Message.Trim().TrimEnd('。', '.'))); }
                }
            }
            finally { busy = reading = false; Show(); }
            var skipped = string.Join(L.English ? "; " : "；", not);
            bool newer = false, needs = false;
            List<Pick> picks = null;
            List<string> lacking = new List<string>(), lame = new List<string>(); // what is missing, and the mods that need it
            await Task.Run(() =>
            {
                newer = eng.BringsNewer(all);
                needs = newer && eng.NeedsIts(all);
                picks = eng.Picks(all);
                var taken = all.Only(picks.Where(p => p.Take).Select(p => p.Mod));
                foreach (var m in taken.Mods)
                {
                    var needed = eng.Lacking(taken, m);
                    if (needed.Count > 0) lame.Add(m.Name);
                    lacking = lacking.Union(needed, StringComparer.OrdinalIgnoreCase).ToList();
                }
            });
            Action settled = () => { if (brought) App.Offered(paths); };
            if (all.Mods.Count == 0)
            {
                settled();
                if (!newer) { Say(L.Sentences(new[] { skipped }), Paint.Warn); return; }
                if (await Ask(T("换成这个 UE4SS？"), T("它比游戏里的 UE4SS（{0}）新。没有模组需要的话，不用换。", facts.RuntimeName) + "\n" + T("换掉的文件会先备份。"), "换成新的", "取消") != 0) { Say(""); return; }
                await Work("正在更换 UE4SS…", () => eng.Import(all, true), "");
                return;
            }
            if (brought && picks.All(p => p.There || p.Old)) { settled(); Hint(); return; }

            var old = L.List(picks.Where(p => p.Old).Select(p => p.Mod.Name)); // the next start would replace them by the ones that come with the manager
            var q = new Question { Buttons = new[] { "导入", "取消" } };
            q.Mods.AddRange(picks.Where(p => !p.Old).OrderBy(p => p.Take ? 0 : 1).Select(p => new Offer { Pick = p, Others = q.Mods, Name = p.Mod.Name + (all.Mods.Count(m => m.Id == p.Mod.Id) > 1 ? T("（{0}）", p.Mod.Source) : ""), Note = p.Note, About = About(p.Mod.Id, p.Mod.Meta),
                Line = string.Join("　", new[] { Numbered(p.Mod.Given), Author(p.Mod.Id, p.Mod.Meta), Kinds(p.Mod.Parts.Select(x => x.Id), id => !all[id].Keys.Any(f => f.StartsWith("Scripts/", StringComparison.OrdinalIgnoreCase))) }.Where(x => x != "")) }));
            if (q.Mods.Count == 0) { Say(T("{0}不用导入，管理器自带的更新。", old), Paint.Warn); return; }
            if (q.Mods.Count == 1) q.Mods[0].Alone = q.Mods[0].Take = true;
            q.Title = q.Mods.Count > 3 ? T("导入 {0} 个模组？", q.Mods.Count) : T("导入{0}？", L.List(q.Mods.Select(o => o.Name)));
            var warned = false; // about what a new mod does to the save
            if (lacking.Count > 0) q.Text.Add(T("还缺少前置 {0}，没有它，{1} 可能无法运行。之后请把它也导入。", L.List(lacking), L.List(lame)));
            if (old != "") q.Text.Add(T("没有列出{0}，管理器自带的更新。", old));
            if (all.HasUe4ss && !newer) q.Text.Add(T(facts.Runtime == RuntimeState.Missing ? "里面自带的 UE4SS 不用装，管理器会装好 v4.0.0。" : "里面自带的 UE4SS 不用装，游戏里已经有了。"));
            if (all.Left.Count > 0) q.Text.Add(T("不知道该放在哪里、所以不会安装的文件：{0}。", Few(all.Left.Select(f => f.Substring(f.LastIndexOf('/') + 1)).Distinct().ToList())));
            foreach (var w in all.Wrong.Distinct()) q.Text.Add(T("作者写的说明读不出来（{0}），不影响安装。", w));
            foreach (var o in q.Mods.Where(o => o.Pick.New))
            {
                var warnings = Known.Of("warn").Where(l => App.Same(l[1], o.Pick.Mod.Id)).Select(l => T(l[3])).ToList();
                if (warnings.Count == 0) continue;
                warned = true;
                if (q.Mods.Count == 1) q.Text.AddRange(warnings); else o.Note = warnings[0];
            }
            if (not.Count > 0) q.Text.Add(T("不会导入：{0}。", skipped));
            q.Text.Add(T("模组能在你的电脑上运行代码，请只导入信任的来源。"));
            var tick = SaveTicks(warned || App.Chosen("SavesFirst") != "0");
            q.Ticks.AddRange(tick);
            var its = new Tick { Text = T(needs ? "换成里面自带的 UE4SS（比现在的新，这个模组需要它）" : "换成里面自带的 UE4SS（比现在的新）"), On = needs };
            if (newer) q.Ticks.Add(its);

            var answer = await Ask(q);
            settled();
            if (answer != 0) { Say(""); return; }
            if (tick.Count > 0 && !warned) App.Choose("SavesFirst", tick[0].On ? "1" : "0");
            var ids = q.Mods.Where(o => o.Take).Select(o => o.Pick.Mod.Id).ToList();
            var left = new List<string>();
            if (!await Work("正在导入…", () =>
            {
                var done = new List<string>();
                if (tick.Any(t => t.On)) done.Add(SavesDone());
                done.AddRange(eng.Import(all.Only(q.Mods.Where(o => o.Take).Select(o => o.Pick.Mod)), newer && its.On, left));
                return done;
            }, "")) return;
            var bad = (facts.Findings ?? new List<Finding>()).Where(f => f.Serious && f.Mods.Any(id => ids.Contains(id, StringComparer.OrdinalIgnoreCase))).ToList();
            if (bad.Count > 0) SayMore(T(bad.Count == 1 ? "注意：{0}。" : "注意：{0}，等 {1} 个问题。", bad[0].Title, bad.Count), Paint.Warn);
            if (left.Count > 0) SayMore(T("没有覆盖游戏或别的程序的文件：{0}。", Few(left)), Paint.Warn);
            if (not.Count > 0) SayMore(T("没有导入：{0}。", skipped), Paint.Warn);
            var card = ids.Count == 1 ? cards.FirstOrDefault(c => Same(c.Id, ids[0])) : null;
            if (card == null) return;
            search.Text = "";
            Select(card.Id);
            Holder(cards.IndexOf(card)).BringIntoView();
        }

        // ---- sharing ----

        // Where the player wants the new file. A field, as are the next ones, so that a test can answer.
        Func<string, string> savePath;
        Action<string> madeFile;
        string AskPath(string name)
        {
            var d = new Microsoft.Win32.SaveFileDialog { Title = T("保存到"), FileName = name, Filter = (name.EndsWith(".exe") ? "Exe (*.exe)|*.exe" : "Zip (*.zip)|*.zip"), InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) };
            return d.ShowDialog(Window) == true ? d.FileName : null;
        }

        // Makes a file with which other players can install a mod.
        async Task ShareMod(string id)
        {
            var eng = engine;
            var m = await Task.Run(() => eng.Find(id));
            if (m == null) return;
            var fields = new[] { new Field { Label = T("名称"), Value = m.Name }, new Field { Label = T("版本"), Value = eng.VersionOf(m) }, new Field { Label = T("作者"), Value = Author(m.Id, m.Meta) },
                new Field { Label = T("介绍"), Value = About(m.Id, m.Meta), Tall = true }, new Field { Label = T("主页（可以不填）"), Value = m.Meta.Home } };
            var q = new Question { Title = T("打包分享{0}", m.Name), Buttons = new[] { "打包…", "取消" }, Form = fields.ToList(), Ticks = { new Tick { Text = T("做成一个 exe：里面带着管理器和 UE4SS，玩家双击就能装好"), On = true } } };
            q.Text.Add(T("会打包它现在的文件，包括你改过的设置。请只分享自己做的，或者作者允许转发的模组。"));
            if (await Ask(q) != 0) return;
            var said = fields.Select(f => (f.Value ?? "").Trim()).ToList();
            if (said[0] == "") said[0] = m.Name;
            var meta = m.Meta.With(said[0], said[1], said[2], said[3], said[4]);
            var name = Regex.Replace(said[0] + (meta.Version == "" ? "" : " v" + meta.Version), "[\\\\/:*?\"<>|]", "");
            var path = savePath(q.Ticked(0) ? T("{0} 安装包.exe", name) : name + ".zip");
            if (path == null) return;
            if (await Work("正在打包…", () => { Share.Save(path, Share.Zip(eng.FilesFor(m, meta))); eng.Describe(m, meta); return Done(T("已打包到 {0}", path)); }, "")) madeFile(path);
        }

        void MakeShortcut()
        {
            if (App.Exe.StartsWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp") + "\\", StringComparison.OrdinalIgnoreCase)) // opened inside a zip
            {
                Say(T("管理器现在在临时文件夹里。请先把它放到一个固定的文件夹，再创建快捷方式。"), Paint.Warn);
                return;
            }
            var name = T("地渊珠宝匠（模组版）");
            Shortcut.Create(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), name + ".lnk"), App.Exe, "/play", T("检查模组并启动游戏"));
            Say(T("已在桌面创建“{0}”，双击它直接进游戏。移动管理器后需要重新创建。", name), Paint.Good);
        }
    }
}
