using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace AbyssalLauncher
{
    // The part of the window for the mods that the player has subscribed to in the Steam Workshop. What it knows of them is in Workshop.cs.
    partial class Manager
    {
        const string ShopPage = "steam://url/SteamWorkshopPage/" + App.SteamAppId, ItemPage = "steam://url/CommunityFilePage/";
        bool shopping;                                    // the first look into many items takes a moment, so the window comes first
        DateTime shelf;                                   // when Steam last wrote its list
        readonly HashSet<string> told = new HashSet<string>(); // items that the player has seen or heard of since the window is open

        // The items the player was asked about. They are not offered again without being asked for.
        static List<string> Asked { get { return (App.Chosen("Shop") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList(); } }
        static void HaveAsked(IEnumerable<string> ids) { App.Choose("Shop", string.Join(",", Asked.Union(ids))); }
        static bool UpdatesItself { get { return App.Chosen("ShopUpdate") != "0"; } }
        static bool ShowsDesigns { get { return App.Chosen("ShopFix") != "0"; } }
        // Puts the fix for the list of Workshop designs into the game, or takes it out, see Mend. It must not keep the game from starting.
        static void ShowDesigns(Engine e)
        {
            try { e.Mend(ShowsDesigns); }
            catch (IOException x) { App.Log("修复创意工坊饰品的脚本没有放好：{0}", x.Message); }
            catch (UnauthorizedAccessException x) { App.Log("修复创意工坊饰品的脚本没有放好：{0}", x.Message); }
        }
        // Will the next start replace the installed mod by this one?
        static bool ComesItself(Held h) { return h.Mod != null && h.State == Fresh.Update && UpdatesItself && h.Old.Note != null && h.Old.Note.Item == h.Item.Id; }
        static bool IsReady(Held h) { return h.Mod != null && (h.State == Fresh.New || h.State == Fresh.Update); }
        List<Held> Unasked() { var asked = Asked; return facts.Shop.Where(h => h.Mod != null && h.State == Fresh.New && !asked.Contains(h.Item.Id)).ToList(); }

        // When the window opens: mods that were subscribed to since the last time, and those that no longer are.
        async Task<bool> OfferShop()
        {
            shopping = true;
            shelf = Workshop.Changed(engine.Root);
            await Refresh();
            if (!await Chosen()) return true;
            var fresh = Unasked();
            told.UnionWith(facts.Shop.Select(h => h.Item.Id));
            if (facts.Running || busy || asking != null) return false;
            var gone = Untold();
            Func<Task> next = () => ImportShop(facts.Shop.Where(h => h.State == Fresh.Update && h.Mod != null).Concat(fresh).ToList(), true);
            if (gone.Count > 0) Do(async () => { await AskDropped(gone); if (fresh.Count > 0) await next(); });
            else if (fresh.Count > 0) Do(next);
            else if (OffersShortcut) Do(OfferShortcut, false);
            else { var run = Runnable(); if (run.Count > 0) Say(ToRun(run), Paint.Gold); return false; }
            return true;
        }
        // News of items that can only be run.
        static string ToRun(List<Held> which) { return T("你订阅的{0}要用自带的安装程序来装，点“工坊订阅”就能运行。", Few(which.Select(h => h.Name).ToList())); }

        // Mods from items that the player no longer subscribes to, once as long as the window is open.
        List<Mod> Untold() { return facts.Dropped.Where(m => told.Add("-" + m.Id)).ToList(); }
        // Are they to be uninstalled, too? Those that stay are not named again. Whoever leaves the question is asked the next time.
        async Task AskDropped(List<Mod> gone)
        {
            var eng = engine;
            var users = gone.ToDictionary(m => m.Id, m => eng.NeededBy(m));
            var stay = new HashSet<string>(users.Values.SelectMany(u => u).Select(o => o.Id).Where(id => !users.ContainsKey(id))); // mods that are not asked about, then those that they need, and so on
            for (var n = -1; n != stay.Count; ) { n = stay.Count; stay.UnionWith(gone.Where(m => users[m.Id].Any(o => stay.Contains(o.Id))).Select(m => m.Id)); }
            Func<Mod, string> its = m => L.List(users[m.Id].Select(o => o.Name));
            var one = gone.Count == 1 ? gone[0] : null;
            var q = new Question { Title = one != null ? T("卸载{0}？", one.Name) : T("卸载 {0} 个不再订阅的模组？", gone.Count), Buttons = new[] { "卸载", one != null ? "留着" : "都留着" } };
            q.Text.Add(T(one != null ? "它已经不在你的创意工坊订阅里了，可能是你取消了订阅，也可能是作者删掉了它。它还装在游戏里。" : "它们已经不在你的创意工坊订阅里了，可能是你取消了订阅，也可能是作者删掉了它们。它们还装在游戏里。"));
            if (one != null && its(one) != "") q.Text.Add(T("{0} 需要它，卸载以后可能无法运行。", its(one)));
            q.Text.Add(T("卸载时，文件和你的设置会移到备份文件夹，存档不受影响。"));
            q.Text.AddRange(After(gone.Select(m => m.Id).ToList()));
            q.Text.Add(T(one != null ? "选了留着，以后就不再问。" : "没有勾选的会留着，以后不再问。"));
            if (one == null) q.Ticks.AddRange(gone.Select(m => new Tick { Text = its(m) == "" ? m.Name : T("{0}（{1} 需要它）", m.Name, its(m)), On = !stay.Contains(m.Id) }));
            var answer = await Ask(q);
            if (answer < 0) return;
            var off = answer == 1 ? new List<Mod>() : one != null ? gone : gone.Where((m, i) => q.Ticks[i].On).ToList();
            foreach (var m in gone.Except(off)) eng.LetStay(m);
            if (off.Count == 0) { Say(T(gone.Count == 1 ? "好，它会留着。" : "好，它们会留着。")); return; }
            if (off.Any(m => Same(m.Id, Engine.Stacks)) && !await LeaveStacks(Engine.Stacks, true)) off = off.Where(m => !Same(m.Id, Engine.Stacks)).ToList(); // to come back later, so it is asked again
            if (off.Count == 0) return;
            await Work("正在卸载…", () => { foreach (var m in off.Select(m => eng.Find(m.Id)).Where(m => m != null)) eng.Remove(m); return Done(T("已卸载{0}", L.List(off.Select(m => m.Name))), T("原文件在备份里")); }, "");
        }
        // While it is open: Steam has downloaded something.
        async Task LookAtShelf()
        {
            var now = Workshop.Changed(engine.Root);
            if (now != shelf) { shelf = now; await Refresh(); }
            var more = Unasked().Where(h => told.Add(h.Item.Id)).Select(h => h.Mod.Name).ToList();
            var run = Runnable().Where(h => told.Add(h.Item.Id)).ToList();
            var gone = busy || facts.Running || asking != null || choosing ? new List<Mod>() : Untold();
            var news = more.Count > 0 ? T("新订阅了 {0}，点“工坊订阅”就能导入。", Few(more)) : run.Count > 0 ? ToRun(run) : "";
            if (gone.Count > 0) Do(async () => { await AskDropped(gone); if (news != "") SayMore(news, Paint.Gold); });
            else if (news != "") Say(news, Paint.Gold);
        }

        Task ImportShop(List<Held> which, bool byItself = false)
        {
            ShopPane(false);
            return Import(which.Select(h => h.Item.Dir).Distinct().ToArray(), false, which, byItself);
        }

        // ---- the list of them ----

        void ShopPane(bool open)
        {
            Visible("shopPane", open);
            if (!open) return;
            Panel(false); Pages(false);
            HaveAsked(facts.Shop.Where(h => h.Mod == null).Select(h => h.Item.Id));
            ShowShop();
            Window.Dispatcher.BeginInvoke(new Action(() => (Get<Button>("shopAll").IsVisible && Get<Button>("shopAll").IsEnabled ? Get<Button>("shopAll") : Get<Button>("shopClose")).Focus()), DispatcherPriority.Input);
        }

        void ShowShop()
        {
            var ready = facts.Shop.Where(IsReady).ToList();
            Visible("shopBadge", ready.Count > 0);
            Get<TextBlock>("shopCount").Text = ready.Count.ToString();
            Get<Button>("shop").IsEnabled = engine != null && !busy;
            if (!IsOpen("shopPane")) return;

            var none = facts.Shop.Count == 0 && facts.Dropped.Count == 0;
            Get<TextBlock>("shopNote").Text = Workshop.Folder(engine.Root) == null ? T("这个游戏文件夹不在 Steam 的游戏库里，所以找不到你订阅的模组。")
                : none ? T("还没有订阅模组。在创意工坊里点“订阅”，等 Steam 下载好，它就会出现在这里，点一下就能导入。") : T("Steam 已经下载好的模组。首饰图纸由游戏自己读取，不在这里列出。");
            Visible("shopAll", ready.Count > 0);
            Get<Button>("shopAll").IsEnabled = Free;
            Get<Button>("shopAll").Content = ready.All(h => h.State == Fresh.Update) ? T("全部更新（{0} 个）", ready.Count) : T("全部导入（{0} 个）", ready.Count);
            Get<CheckBox>("shopAuto").IsChecked = UpdatesItself;
            var view = T("不让模组的提示挡住首饰工作台里的工坊饰品");
            Get<CheckBox>("shopFix").Content = facts.Runtime == RuntimeState.Missing ? T("{0}（要先装 UE4SS）", view) : view;
            Get<CheckBox>("shopFix").IsChecked = ShowsDesigns;
            Visible("shopAuto", !none);
            Get<ItemsControl>("shopRows").ItemsSource = facts.Shop.Where(h => !h.Fine).OrderBy(h => h.State == Fresh.Update ? 0 : h.Mod == null ? h.Programs.Any(p => p.Sure) ? 2 : 4 : h.State == Fresh.New ? 1 : 3).Select(RowOf).Concat(facts.Dropped.Select(RowOf)).Concat(Here()).ToList();
        }
        // Those that are fine take one line together.
        IEnumerable<Row> Here()
        {
            var names = facts.Shop.Where(h => h.Fine).Select(h => h.Name).ToList();
            if (names.Count > 0) yield return new Row { Title = T(names.Count == 1 ? "1 个已经导入" : "{0} 个已经导入", names.Count), Text = L.List(names), Color = Paint.Good, Fixes = new List<Fix>() };
        }
        Row RowOf(Mod dropped)
        {
            var r = new Row { Title = dropped.Name, Text = T("已经不再订阅，还装在游戏里"), Color = Paint.Muted, Fixes = new List<Fix>() };
            Add(r, T("卸载…"), () => { ShopPane(false); return AskDropped(new List<Mod> { dropped }); });
            Add(r, T("工坊页面"), () => { openPage(ItemPage + dropped.Note.Item); return Task.FromResult(0); }, false);
            return r;
        }
        Row RowOf(Held h)
        {
            var r = new Row { Title = h.Mod == null ? h.Name : (h.Name + "  " + Numbered(h.Mod.Given)).TrimEnd(), Color = IsReady(h) || h.State == Fresh.Update ? Paint.Gold : Paint.Muted, Fixes = new List<Fix>() };
            var one = new List<Held> { h };
            if (h.Mod == null && h.State == Fresh.Current) r.Text = T("已经导入");
            else if (h.Mod == null)
            {
                r.Text = L.Without(r.Title, h.Why);
                if (h.Programs.Count > 0) Add(r, T(h.Programs.Any(p => p.Sure) ? "运行安装程序…" : "运行它的程序…"), () => RunInstaller(h.Programs, h.Name));
                if (h.Old != null && !engine.IsOn(h.Old)) Add(r, T("启用"), () => Switch(h.Old.Id, true));
            }
            else if (h.State == Fresh.New) { r.Text = T("还没有导入"); Add(r, T("导入"), () => ImportShop(one)); }
            else if (h.State == Fresh.Update) { r.Text = T(ComesItself(h) && cards.Any(c => c.On && c.Id == h.Old.Id) ? "有新版本，下次启动游戏时会更新" : "有新版本"); Add(r, T("更新"), () => ImportShop(one)); }
            else if (h.Why != "") { r.Text = h.Why; Add(r, T("导入"), () => ImportShop(one)); }
            else if (h.State == Fresh.Other)
            {
                string its = h.Mod.Given, have = engine.VersionOf(h.Old);
                r.Text = Engine.IsOlder(its, have) ? T("比装在游戏里的 v{0} 旧", have) : Engine.IsOlder(have, its) ? T("比装在游戏里的 v{0} 新", have) : T("和已经装的不一样，看不出哪一个更新");
                Add(r, T("换成这一个"), () => ImportShop(one));
            }
            else r.Text = T("已经导入");
            if (h.Item.Waiting) r.Text = L.Sentences(new[] { r.Text, T("作者又更新了它，等 Steam 下载好就能换") });
            if (h.Mod == null) Add(r, T("打开文件夹"), () => { openPage(h.Item.Dir); return Task.FromResult(0); }, false);
            if (h.Mod == null || h.State != Fresh.Current) Add(r, T("工坊页面"), () => { openPage(ItemPage + h.Item.Id); return Task.FromResult(0); }, false);
            return r;
        }

        // ---- a manager that lies among the items of the Workshop itself ----

        // It is many folders deep there, so a shortcut is offered once. Not on Linux, where the desktop of the prefix is not the one that the player sees.
        static bool OffersShortcut { get { return App.InWorkshop && !Wine.Here && App.Chosen("ShopShortcut") == null; } }
        async Task OfferShortcut()
        {
            var a = await Ask(T("在桌面放一个快捷方式？"), T("管理器在创意工坊的文件夹里，要翻很多层才能找到。放一个快捷方式，以后双击它就能打开。"), "放一个", "不用");
            App.Choose("ShopShortcut", a == 0 ? "1" : "0");
            if (a == 0) Say(PutShortcut(), Paint.Good); else Say("");
        }
        // Opens the manager, unlike the one for playing, see MakeShortcut.
        static string PutShortcut()
        {
            Shortcut.Create(Path.Combine(App.Desktop, App.Title + ".lnk"), App.Exe, "", T("导入和管理《地渊珠宝匠》的模组"));
            return T("已在桌面创建“{0}”。", App.Title);
        }
    }
}
