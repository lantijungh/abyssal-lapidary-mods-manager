using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;

namespace AbyssalLauncher
{
    // What the window shows, read from the game folder in the background.
    class Facts
    {
        public bool Running, Spare, Unhooked, Usual = true; // the game runs; there is a second UE4SS; UE4SS is off; nobody changed the load order
        public string GameVersion = "", RuntimeName, RuntimeFull; // the UE4SS by its name, and with its date
        public RuntimeState Runtime;
        public List<Card> Cards = new List<Card>();
        public List<KeyRow> Keys = new List<KeyRow>();
        public List<Finding> Findings;            // null: could not be checked
        public List<Finding> Ignored = new List<Finding>(); // those of them that the player does not want to hear of
        public List<Held> Shop = new List<Held>(); // the mods in the items of the Workshop
        public List<Mod> Dropped = new List<Mod>(); // installed mods from items that the player no longer subscribes to
    }

    // The window and what it shows. What the player can do in it is in Actions.cs.
    partial class Manager
    {
        const double UsualWidth = 1120, UsualHeight = 740, LeastWidth = 980, LeastHeight = 620;
        public readonly Window Window;
        readonly bool autoPlay;
        readonly List<string> open; // packages to offer at the start
        readonly ObservableCollection<Card> cards = new ObservableCollection<Card>();
        readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }, left = new DispatcherTimer { Interval = TimeSpan.FromSeconds(0.15) };
        readonly TextBlock message;
        readonly TextBox search;
        readonly ItemsControl list;
        Engine engine;
        Facts facts = new Facts();
        bool busy, reading, starting, sawGame, looking = true; // looking: for the game, at the start
        double scale = 1;
        string selected; // the id of the mod whose details are shown
        DateTime started;
        TaskCompletionSource<int> asking;
        bool choosing, replaced; // the menu of the languages is open; a window in another language has taken the place of this one
        UIElement focused; // what had the keys before the question

        T Get<T>(string name) where T : class { return (T)Window.FindName(name); }
        static string T(string zh, params object[] with) { return L.T(zh, with); }
        void Visible(string name, bool on) { Get<UIElement>(name).Visibility = on ? Visibility.Visible : Visibility.Collapsed; }
        bool IsOpen(string name) { return Get<UIElement>(name).Visibility == Visibility.Visible; }

        public Manager(bool autoPlay, List<string> open)
        {
            this.autoPlay = autoPlay;
            this.open = open;
            savePath = AskPath; madeFile = ShowFile; openPage = Open; startGame = Game.Start; copyText = t => Clipboard.SetDataObject(t, true); runProgram = Installer.Run;
            Window = Look();
            Window.Title = App.Title;
            message = Get<TextBlock>("message");
            search = Get<TextBox>("search");
            list = Get<ItemsControl>("list");
            list.ItemsSource = cards;
            Get<Image>("art").Source = Picture("art.png");

            if (T("地渊珠宝匠").StartsWith("Abyssal")) Get<TextBlock>("small").Text = "地 渊 珠 宝 匠";
            Get<TextBlock>("version").Text = "Mods Manager  v" + App.Version;
            Get<TextBlock>("signature").Text = T("{0} 制作", Signature.Author);
            Get<TextBlock>("creditPartner").Text = T("{0}　原安装器与界面设计", Signature.Partner);
            Get<TextBlock>("creditAuthor").Text = T("{0}　管理器", Signature.Author);
            Get<TextBlock>("languageName").Text = L.Names[Array.IndexOf(L.Codes, L.Code)];
            Fit(SystemParameters.WorkArea);
            Visible("shortcut", !Wine.Here); // see OffersShortcut

            Click("play", () => Do(() => Run(true)));
            Click("install", () => Do(() => Run(false)));
            Click("removeAll", () => Do(RemoveAll));
            Click("import", () => Do(PickMod));
            Click("importHere", () => Do(PickMod));
            Click("shop", () => ShopPane(true));
            Click("shopClose", () => ShopPane(false));
            Click("shopAll", () => { var all = facts.Shop.Where(h => h.Mod != null && h.Why == "" && h.State != Fresh.Current).ToList(); Do(() => ImportShop(all)); });
            Click("shopWeb", () => openPage(ShopPage));
            Click("shopAuto", () => { App.Choose("ShopUpdate", Get<CheckBox>("shopAuto").IsChecked == true ? "1" : "0"); Do(() => Task.FromResult(0), false); });
            Click("shopFix", () => { var on = Get<CheckBox>("shopFix").IsChecked == true; var eng = engine; Do(() => { App.Choose("ShopFix", on ? "1" : "0"); return Task.Run(() => eng.Mend(on)); }); });
            Click("usual", () => Do(() => { var eng = engine; return Reorder(() => eng.UsualOrder()); }));
            Click("pause", () => Do(() => cards.Any(c => c.On) ? Pause() : Resume()));
            Click("check", () => Panel(true));
            Click("checkClose", () => Panel(false));
            Click("ignored", () => { unfolded = !unfolded; ShowFindings(cards.Count(c => c.On)); if (unfolded) Window.Dispatcher.BeginInvoke(new Action(() => Get<ItemsControl>("ignoredRows").BringIntoView()), DispatcherPriority.Background); });
            Click("hunt", () => Do(StartHunt));
            Click("searchClear", () => { search.Text = ""; search.Focus(); });
            Click("detailClose", () => Select(null));
            Click("detailOpen", () => OpenFolder(Selected));
            Click("detailSettings", () => Edit(Selected.Settings));
            Click("detailHome", () => Open(Selected.Home));
            Click("detailTune", () => { var id = selected; Do(() => ChangeSettings(id)); });
            Click("detailKeys", () => { var id = selected; Do(() => ChangeKeys(id)); });
            Get<UIElement>("askKeys").AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, e) => { var k = ((FrameworkElement)e.OriginalSource).DataContext as KeyEdit; foreach (var o in edited) o.Wait(o == k && !o.Waits); }));
            Click("detailShare", () => { var id = selected; Do(() => ShareMod(id), false); });
            Click("browse", Browse);
            Click("openGame", () => Open(engine.Root));
            Click("runtimeFix", () => { if (fetching != null) fetching.Stop(); else Do(FixRuntime); });
            Click("shortcut", MakeShortcut);
            Click("manual", () => Edit(App.WriteManual()));
            Click("saves", () => Do(BackUpSaves, false));
            Click("backups", () => { Directory.CreateDirectory(App.BackupDir); Open(App.BackupDir); });
            Click("log", ChooseLog);
            Click("feedback", () => Pages(true));
            Click("pagesClose", () => Pages(false));
            Click("sayOnSteam", () => openPage(Comments(PageOf("Manager", "workshop"))));
            Click("sayOnGitHub", () => openPage(App.Home + "/issues/new?template=feedback.yml"));
            Click("copyVersions", CopyVersions);
            Click("rateNow", Rate);
            Click("rateLater", RateLater);
            Click("rateNever", RateNever);
            Get<UIElement>("rated").AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, e) => { try { Visit((Page)((FrameworkElement)e.OriginalSource).DataContext); } catch (Exception x) { Fail("操作没有完成", x); } }));
            Click("language", ChooseLanguage);
            Click("minimize", () => Window.WindowState = WindowState.Minimized);
            Click("maximize", () => Window.WindowState = Window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
            Click("close", Window.Close);
            list.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, e) =>
            {
                var b = (FrameworkElement)e.OriginalSource;
                var card = (Card)b.DataContext;
                if ((string)b.Tag == "switch") Do(() => Switch(card.Id, !card.On)); else Menu(card, b);
            }));
            foreach (var where in new[] { "findings", "ignoredRows", "detail", "shopRows" })
                Get<UIElement>(where).AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, e) => { var fix = ((FrameworkElement)e.OriginalSource).DataContext as Fix; if (fix != null) Do(fix.Act, fix.Changes); }));

            Card pressed = null;
            list.PreviewMouseLeftButtonDown += (s, e) => { pressed = CardAt(e.OriginalSource as DependencyObject); if (pressed == null) return; list.Focus(); Grab(pressed, e.GetPosition(list).Y); };
            list.MouseMove += (s, e) => Drag(e.GetPosition(list).Y, e.GetPosition(Get<ScrollViewer>("scroll")).Y);
            list.MouseLeftButtonUp += (s, e) => { var c = dragged ? null : pressed; pressed = null; Release(); if (c != null) Select(c.Id == selected ? null : c.Id); };
            list.MouseRightButtonUp += (s, e) => { var c = CardAt(e.OriginalSource as DependencyObject); if (c == null || held != null) return; list.Focus(); Select(c.Id); if (c.Free) Menu(c, null); };
            list.LostMouseCapture += (s, e) => Release();
            search.TextChanged += (s, e) => Filter();
            Get<ScrollViewer>("scroll").SizeChanged += (s, e) => Invite();
            Window.PreviewKeyDown += (s, e) => e.Handled = Pressed(e.Key == Key.System ? e.SystemKey : e.Key == Key.ImeProcessed && !(Keyboard.FocusedElement is TextBox) ? e.ImeProcessedKey : e.Key, Keyboard.Modifiers, Keyboard.FocusedElement is TextBox);

            DragEventHandler over = (s, e) =>
            {
                var can = CanImport && e.Data.GetDataPresent(DataFormats.FileDrop);
                e.Effects = can ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
                left.Stop();
                Visible("dropping", can);
            };
            Window.PreviewDragEnter += over; Window.PreviewDragOver += over;
            Window.PreviewDragLeave += (s, e) => { left.Stop(); left.Start(); }; // also comes when the mouse goes from one part of the window to the next
            left.Tick += (s, e) => { left.Stop(); Visible("dropping", false); };
            Window.PreviewDrop += (s, e) =>
            {
                Visible("dropping", false);
                e.Handled = true;
                var f = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (f != null && f.Length > 0) Window.Dispatcher.BeginInvoke(new Action(() => Dropped(f)));
            };
            Window.Activated += async (s, e) => { if (busy || asking != null || held != null) return; await Refresh(); TakeHanded(); if (shopping && engine != null && !facts.Running && !busy && asking == null) await LookAtShelf(); };
            Window.Closing += (s, e) => { if (busy && !reading) { e.Cancel = true; Say(T("正在处理文件，请等它完成。"), Paint.Warn); } else KeepSize(); };
            Window.StateChanged += (s, e) => Get<Button>("maximize").Content = Window.FindResource(Window.WindowState == WindowState.Maximized ? "Restore" : "Maximize");
            Window.SourceInitialized += (s, e) => HwndSource.FromHwnd(new WindowInteropHelper(Window).Handle).AddHook(Hook);
            watch.Tick += async (s, e) => await Tick();
            Window.Loaded += async (s, e) => await Begin();
            Show();
        }

        // window.xaml with its texts and fonts for the language of the player
        public static Window Look()
        {
            string look;
            using (var r = new StreamReader(App.Resource("window.xaml"), Encoding.UTF8)) look = r.ReadToEnd().Replace("assembly=launcher", "assembly=" + typeof(Manager).Assembly.GetName().Name); // where it finds the classes of this program
            foreach (var f in Fonts) if (f[0] == L.Code) look = look.Replace(f[1], f[2]);
            if (Wine.Here) look = Regex.Replace(look, "(?<=FontFamily(\" Value)?=\")[^\"]+", m => OnLinux(m.Value));
            return (Window)XamlReader.Parse(Regex.Replace(look, "(?<==\")[^\"]*[\\u3000-\\uffef][^\"]*(?=\")", m => T(m.Value).Replace("\"", "&quot;")));
        }

        static ImageSource Picture(string name) { using (var s = App.Resource(name)) return Picture(s, 0); }
        static ImageSource Picture(Stream s, int width)
        {
            var p = new BitmapImage();
            p.BeginInit(); p.CacheOption = BitmapCacheOption.OnLoad; p.DecodePixelWidth = width; p.StreamSource = s; p.EndInit();
            p.Freeze();
            return p;
        }

        void Click(string name, Action action)
        {
            Get<ButtonBase>(name).Click += (s, e) => { try { action(); } catch (Exception x) { Fail("操作没有完成", x); } };
        }

        // ---- the size of the window ----

        // As large as it was the last time where there is room for it, and everything in it smaller on small screens. The window has a frame of its own.
        void Fit(Rect room)
        {
            double w = UsualWidth, h = UsualHeight, a, b;
            var last = (App.Chosen("Window") ?? "").Split('x');
            if (last.Length == 2 && double.TryParse(last[0], NumberStyles.Float, CultureInfo.InvariantCulture, out a) && double.TryParse(last[1], NumberStyles.Float, CultureInfo.InvariantCulture, out b)) { w = Math.Max(LeastWidth, a); h = Math.Max(LeastHeight, b); }
            scale = Math.Min(1, Math.Min(room.Width / LeastWidth, room.Height / LeastHeight));
            Get<Grid>("root").LayoutTransform = new ScaleTransform(scale, scale);
            Window.MinWidth = LeastWidth * scale; Window.MinHeight = LeastHeight * scale;
            Window.Width = Math.Min(room.Width, w * scale); Window.Height = Math.Min(room.Height, h * scale);
            if (App.Chosen("Maximized") == "1") Window.WindowState = WindowState.Maximized;
            WindowChrome.SetWindowChrome(Window, new WindowChrome { CaptionHeight = 40 * scale, CornerRadius = new CornerRadius(0), GlassFrameThickness = new Thickness(0, 0, 0, 1),
                ResizeBorderThickness = new Thickness(6), UseAeroCaptionButtons = false });
        }

        void KeepSize()
        {
            var r = Window.RestoreBounds;
            if (r.IsEmpty) return;
            var now = Math.Round(r.Width / scale).ToString(CultureInfo.InvariantCulture) + "x" + Math.Round(r.Height / scale).ToString(CultureInfo.InvariantCulture);
            var large = Window.WindowState == WindowState.Maximized ? "1" : "0";
            try
            {
                if (now != (App.Chosen("Window") ?? UsualWidth + "x" + UsualHeight)) App.Choose("Window", now);
                if (large != (App.Chosen("Maximized") ?? "0")) App.Choose("Maximized", large);
            }
            catch (IOException) { } // the window closes all the same
            catch (UnauthorizedAccessException) { }
        }

        // A window without a frame would cover the taskbar when it is maximized.
        [StructLayout(LayoutKind.Sequential)] struct MinMax { public int a, b, width, height, x, y, c, d, e, f; }
        [StructLayout(LayoutKind.Sequential)] struct Screen { public int size, left, top, right, bottom, workLeft, workTop, workRight, workBottom, flags; }
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr window, int how);
        [DllImport("user32.dll")] static extern bool GetMonitorInfoW(IntPtr monitor, ref Screen info);
        static IntPtr Hook(IntPtr window, int message, IntPtr w, IntPtr l, ref bool handled)
        {
            var on = new Screen { size = Marshal.SizeOf(typeof(Screen)) };
            if (message != 0x24 || !GetMonitorInfoW(MonitorFromWindow(window, 2), ref on)) return IntPtr.Zero; // WM_GETMINMAXINFO
            var m = (MinMax)Marshal.PtrToStructure(l, typeof(MinMax));
            m.x = on.workLeft - on.left; m.y = on.workTop - on.top; m.width = on.workRight - on.workLeft; m.height = on.workBottom - on.workTop;
            if (m.height == on.bottom - on.top) m.height--; // so that a taskbar that hides itself can still come up
            Marshal.StructureToPtr(m, l, true);
            return IntPtr.Zero; // WPF adds the smallest size
        }

        // window.xaml names the fonts for Simplified Chinese, whose letters look wrong in other languages, or are not there. language, what to replace, by what
        static readonly string[][] Fonts =
        {
            new[] { "zh-Hant", "\"Microsoft YaHei UI, Microsoft YaHei\"", "\"Microsoft JhengHei UI, Microsoft JhengHei, Microsoft YaHei UI\"" }, new[] { "zh-Hant", "Noto Serif SC, SimSun", "Noto Serif TC, PMingLiU, SimSun" },
            new[] { "ru", "\"Microsoft YaHei UI, Microsoft YaHei\"", "\"Segoe UI, Microsoft YaHei UI, Microsoft YaHei\"" },
            new[] { "cs", "\"Microsoft YaHei UI, Microsoft YaHei\"", "\"Segoe UI, Microsoft YaHei UI, Microsoft YaHei\"" },
            new[] { "ko", "\"Microsoft YaHei UI, Microsoft YaHei\"", "\"Malgun Gothic, Microsoft YaHei UI, Microsoft YaHei\"" }, new[] { "ko", "Noto Serif SC, SimSun", "Noto Serif KR, Batang, Malgun Gothic" }
        };

        // Linux has other fonts. Arial comes first because Segoe UI turns into one like Times there, and because the .NET of Proton draws a box behind bold texts with fi or fl in the others.
        static string OnLinux(string fonts)
        {
            var east = L.Code == "zh-Hant" ? "TC" : L.Code == "ko" ? "KR" : "SC";
            return (fonts.StartsWith("Georgia", StringComparison.Ordinal) ? "" : "Arial, Liberation Sans, DejaVu Sans, ") + fonts + (fonts.Contains("Serif") ? ", Noto Serif CJK " + east : "") + ", Noto Sans CJK " + east + ", WenQuanYi Micro Hei, WenQuanYi Zen Hei";
        }

        // Every language is in the menu with its own name.
        void ChooseLanguage()
        {
            if (busy || asking != null) return;
            var m = NewMenu(Get<Button>("language"), PlacementMode.Bottom);
            for (int n = 0; n < L.Codes.Length; n++)
            {
                var code = L.Codes[n];
                var i = Item(m, L.Names[n], true, () => { if (code != L.Code) SwitchLanguage(code); });
                if (code == L.Code) i.Foreground = Paint.Gold;
            }
            choosing = true;
            m.Closed += (s, e) => Window.Dispatcher.BeginInvoke(new Action(() => choosing = false), DispatcherPriority.Background); // the click on a language comes after this
            m.IsOpen = true;
        }
        // Until the player has chosen, nothing starts by itself that would keep the language from changing. false: it is for the new window now.
        async Task<bool> Chosen() { while (choosing) await Task.Delay(100); return !replaced; }

        // A new window in the other language takes the place of this one.
        void SwitchLanguage(string code)
        {
            if (busy || asking != null) return;
            replaced = true;
            L.Code = code;
            KeepSize();
            var next = new Manager(false, open) { starting = starting, started = started, sawGame = sawGame, selected = selected };
            next.Window.WindowStartupLocation = WindowStartupLocation.Manual;
            var at = Window.RestoreBounds;
            if (!at.IsEmpty) { next.Window.Left = at.Left; next.Window.Top = at.Top; }
            next.Window.Show();
            watch.Stop();
            Window.Close();
        }

        public async Task Begin()
        {
            Say(T("正在检查文件…"));
            var root = await Task.Run(() => Game.Find());
            looking = false;
            if (root != null) Take(root);
            await Refresh();
            if (FocusManager.GetFocusedElement(Window) == null) Get<Button>(engine != null ? "play" : "browse").Focus(); // it could not be used before
            if (!await Chosen()) return;
            Hint();
            watch.Start();
            var tidied = Task.Run(() => Installer.Tidy());
            if (autoPlay && engine != null) Do(() => Run(true));
            else if (engine != null && open.Count > 0) { var paths = open.ToArray(); open.Clear(); Dropped(paths); }
            else if (!OfferBrought() && engine != null) await OfferShop();
            shopping = true;
            if (due == null) due = !autoPlay && IsDue(DateTime.Today);
        }

        List<string> back = new List<string>(); // mods that the player had uninstalled and that this copy would install again
        void Take(string root)
        {
            engine = new Engine(root);
            hunt = Hunt.Saved;
            back = autoPlay ? new List<string>() : App.Welcome(Payload.Mods.Any(id => engine.Mod(id) != ModState.Missing)); // the shortcut does not ask, so it keeps to what was uninstalled
        }

        void Hint()
        {
            if (engine == null) Say(T("没有自动找到游戏。请点“更改…”选择游戏文件夹里的 GCMC.exe，或把游戏文件夹拖进来。"), Paint.Warn);
            else if (back.Count > 0) Say(T("你以前卸载过{0}，这个一键启动版会重新装上。不想装就关掉它的开关。", L.List(back.Select(NameOf))), Paint.Warn);
            else Say(T("你只管导入模组，UE4SS、前置、重复和冲突由管理器来检查。"));
        }

        // ---- what it says ----

        void Say(string text, Brush color = null) { message.Text = text; message.ToolTip = text == "" ? null : text; message.Foreground = color ?? Paint.Muted; }
        void SayMore(string text, Brush color) { Say(message.Text + L.Space + text, color); }

        // what: a Chinese text, see L.T
        void Fail(string what, Exception e)
        {
            App.Log("{0}：{1}", T(what), e);
            var files = e is UnauthorizedAccessException || e is IOException && !(e is FileNotFoundException);
            Say(T(files ? "{0}：{1}。请确认游戏已退出、目录可以写入，再试一次。" : "{0}：{1}。", T(what), e.Message.Trim().TrimEnd('。', '.')), Paint.Bad);
        }

        // ---- reading the game folder ----

        static Facts Read(Engine e, bool shopping)
        {
            var f = new Facts();
            if (e == null) return f;
            f.Running = Game.IsRunning(e.Root);
            f.GameVersion = Game.Version(e.Root);
            f.Runtime = e.Runtime();
            f.RuntimeName = e.RuntimeName();
            var built = e.RuntimeBuilt();
            f.RuntimeFull = built == null ? f.RuntimeName : T("{0}（{1}）", f.RuntimeName, built.Value.ToString("yyyy-MM-dd"));
            f.Spare = e.HasSpare();
            f.Unhooked = e.Unhooked;
            try
            {
                var all = Check.Run(e, f.Running);
                var not = Ignored.All;
                f.Ignored = all.Where(x => not.Contains(x.Mark)).ToList();
                f.Findings = all.Except(f.Ignored).ToList();
            }
            catch (IOException x) { App.Log("检查冲突没有完成：{0}", x.Message); }
            catch (UnauthorizedAccessException x) { App.Log("检查冲突没有完成：{0}", x.Message); }
            f.Usual = e.InOrder().SequenceEqual(e.UsualOrder());

            if (shopping) f.Shop = e.Shop();
            var mods = e.Mods();
            if (shopping) f.Dropped = e.Dropped(mods, f.Shop);
            foreach (var m in mods) f.Cards.Add(CardOf(e, m, f.Findings ?? new List<Finding>(), f.Ignored, f.Shop.FirstOrDefault(h => h.State == Fresh.Update && h.Old != null && h.Old.Id == m.Id)));
            var n = 0;
            foreach (var c in f.Cards.Where(c => c.Movable && c.On)) c.Order = (++n).ToString();
            foreach (var id in Payload.Mods.Where(id => !mods.Any(m => App.Same(m.Id, id))))
            {
                var meta = Payload.MetaOf(id);
                var c = new Card { Id = id, BuiltIn = true, Name = Engine.NameOf(id), Version = Numbered(Engine.BundledVersion(id)), Author = Author(id, meta), About = About(id, meta), Kinds = T("自带"), On = App.Wanted(id), Now = ModState.Missing, NeedsUe4ss = true, Picture = Payload.Of(id, "icon.png") };
                Set(c, T(c.On ? "还没有安装，启动时会装好" : "未安装"), c.On ? Paint.Warn : Paint.Muted);
                f.Cards.Add(c);
            }

            foreach (var c in f.Cards.Where(c => c.Installed && c.On))
            {
                var uses = Check.Uses(e, c.Mod);
                var labels = e.ChoicesOf(c.Mod).Where(k => k.What != "").Take(4).ToList();
                f.Keys.AddRange(uses.Count > 0 ? uses.Select(l => new KeyRow { Key = Check.Shown(l.Key), Text = T(l.Value) }) : labels.Count > 0 ? labels.Select(k => new KeyRow { Key = Check.Shown(k.Now), Text = c.Name + " · " + k.What })
                    : c.Keys.Take(3).Select(k => new KeyRow { Key = k, Text = c.Name }));
            }
            return f;
        }

        // newer: the later version of it in the Workshop, or null
        static Card CardOf(Engine e, Mod m, List<Finding> findings, List<Finding> ignored, Held newer)
        {
            var c = new Card { Id = m.Id, Mod = m, BuiltIn = m.BuiltIn, Name = m.Name, Installed = true, On = e.IsOn(m), Now = m.BuiltIn ? e.Mod(m.Id) : ModState.Current, Movable = Engine.KindOf(m.Id) == Kind.Ue4ss, NeedsUe4ss = e.NeedsUe4ss(m) };
            string ours = m.BuiltIn ? Engine.BundledVersion(m.Id) : "", have = e.VersionOf(m);
            c.Version = Numbered(have);
            c.Kinds = m.BuiltIn ? T("自带") : Kinds(m.Parts, e.IsCpp);
            c.Author = Author(m.Id, m.Meta);
            c.Keys = Check.Uses(e, m).Select(l => l.Key).Union(Check.Ordered(Check.KeysOf(e, m))).Select(Check.Shown).ToList();
            var about = About(m.Id, m.Meta);
            var item = m.Note == null ? "" : m.Note.Item;
            var own = Known.Of("own", m).Select(l => l[2]).FirstOrDefault();
            var from = T(item == "" ? "自己安装的模组" : "从创意工坊导入");
            c.About = about != "" ? about : c.Keys.Count > 0 ? T("{0} · 按键 {1}", from, L.List(c.Keys)) : from;
            c.Needs = L.List(Check.Needs(e, m).Where(n => !e.Covers(n)));
            c.Places = Engine.PlacesOf(m);
            c.Problems = findings.Where(x => c.On && x.Mods.Contains(m.Id)).Select(Brief).ToList();
            c.Settings = e.SettingsOf(m);
            c.Rebind = e.ChoicesOf(m).Count > 0;
            c.Tunes = e.SettingsFor(m).Count > 0;
            c.OnPage = e.OnPage(m);
            c.Home = m.Meta.Home != "" ? m.Meta.Home : item != "" ? Workshop.Page(item) : own != null ? Workshop.Page(own) : null;
            c.Shares = !m.BuiltIn && own == null;
            c.Picture = e.IconOf(m);

            var note = c.On ? findings.Where(x => x.Notes.ContainsKey(m.Id)).Select(x => x.Notes[m.Id]).FirstOrDefault() : null;
            if (!c.On && findings.Concat(ignored).Any(x => x.Anyway && x.Notes.ContainsKey(m.Id))) Set(c, T("已停用，但还会运行"), Paint.Warn);
            else if (!c.On) Set(c, T(newer == null ? "已停用" : "已停用 · 创意工坊有新版本"), Paint.Muted);
            else if (c.Now == ModState.Outdated) Set(c, ours != "" && ours != have ? T("可以更新到 v{0}，启动时会更新", ours) : T("有新版本，启动时会更新"), Paint.Warn);
            else if (c.Now == ModState.Broken) Set(c, T("文件不全，启动时会修复"), Paint.Warn);
            else if (note != null) Set(c, T("已启用 · {0}", note), Paint.Warn);
            else if (newer != null && !ComesItself(newer)) Set(c, T("创意工坊有新版本"), Paint.Gold);
            else if (newer != null) Set(c, newer.Mod.Given != "" && newer.Mod.Given != have ? T("可以更新到 v{0}，启动时会更新", newer.Mod.Given) : T("有新版本，启动时会更新"), Paint.Warn);
            else if (!m.BuiltIn) Set(c, T("已启用"), Paint.Good);
            else if (c.Now == ModState.Different && Engine.IsOlder(ours, have)) Set(c, T("已启用 · 比自带的版本新"), Paint.Good);
            else if (c.Now == ModState.Different) Set(c, T("已启用 · 和自带的版本不同，保留不动"), Paint.Gold);
            else Set(c, T("已启用 · 最新版"), Paint.Good);
            return c;
        }
        static string Numbered(string version) { return version == "" ? "" : "v" + version; }
        static void Set(Card c, string state, Brush color) { c.State = state; c.Color = color; }

        // The author's own words, or ours where these are missing in the language of the window.
        static string About(string id, Meta meta)
        {
            var known = Known.Said("about", id);
            return known != "" && (meta.About == "" || !meta.Told && Engine.IsKnown(id, meta)) ? T(known) : meta.About;
        }
        static string Author(string id, Meta meta) { return meta.Author != "" ? meta.Author : Known.Said("author", id); }

        // What a mod is made of: Lua + C++, pak and so on.
        static string Kinds(IEnumerable<string> parts, Func<string, bool> cpp)
        {
            return string.Join(" + ", parts.Select(p => new { Part = p, Kind = Engine.KindOf(p) }).Where(p => p.Kind != Kind.Loader)
                .Select(p => p.Kind == Kind.Ue4ss ? cpp(p.Part) ? "C++" : "Lua" : p.Kind == Kind.BaseMod ? "BaseMod" : p.Kind == Kind.Pak ? "pak" : p.Kind == Kind.Plugin ? "asi" : T("文件")).Distinct());
        }

        int reads, shown; // how often the folder was read, and which time is on show

        public async Task Refresh()
        {
            var e = engine;
            var mine = ++reads;
            try
            {
                var look = shopping;
                var f = await Task.Run(() => Read(e, look));
                while (held != null) await Task.Delay(30); // the player is moving a card, and showing it now would put the card back
                if (e == engine && mine > shown) { facts = f; shown = mine; }
            }
            catch (Exception x) { Fail("读取游戏目录失败", x); }
            if (e == engine) Show(); // otherwise the game has been found since, and it is read again
        }

        // ---- showing it ----

        bool Free { get { return engine != null && !busy && !facts.Running; } }

        void Dress(Card c)
        {
            c.Free = Free;
            var kind = Engine.KindOf(c.Id);
            var look = c.Id == "StorageArranger" ? new[] { "#12352D", "#2F7560", "#78DDB8", "Blocks" }
                : c.Id == "FacetPlanner" ? new[] { "#15303C", "#38697F", "#93D3EC", "Facets" } : kind == Kind.BaseMod ? new[] { "#26283D", "#565B8C", "#B5BAF0", "Stack" }
                : kind == Kind.Plugin ? new[] { "#35232B", "#7C4C5E", "#EBA8BB", "Plug" } : kind == Kind.Pak || kind == Kind.Files ? new[] { "#2E2A1E", "#6E6243", "#D9C48E", "Box" } : new[] { "#1C2D31", "#456165", "#91AAA9", "Stack" };
            c.Tile = Paint.B(look[0]); c.Edge = Paint.B(look[1]); c.Tint = Paint.B(look[2]);
            c.Icon = (Geometry)Window.FindResource(look[3]);
            var own = c.Picture == null ? null : Own(c);
            if (own == null) return;
            c.Tile = own;
            c.Icon = null;
        }

        // The icons that the mods brought. With many mods it would be felt if they were read again whenever the window shows something new.
        readonly Dictionary<string, KeyValuePair<byte[], Brush>> icons = new Dictionary<string, KeyValuePair<byte[], Brush>>(StringComparer.OrdinalIgnoreCase);
        Brush Own(Card c)
        {
            KeyValuePair<byte[], Brush> had;
            Brush its = null;
            if (icons.TryGetValue(c.Id, out had) && (had.Key == c.Picture || Payload.Equal(had.Key, c.Picture))) its = had.Value;
            else
                try
                {
                    using (var s = new MemoryStream(c.Picture)) its = new ImageBrush(Picture(s, 96)) { Stretch = Stretch.UniformToFill };
                    its.Freeze();
                }
                catch (Exception e) { App.Log("{0} 打不开：{1}", "icon.png", e.Message); its = null; } // whatever is wrong with it, the mod gets the usual picture
            icons[c.Id] = new KeyValuePair<byte[], Brush>(c.Picture, its);
            return its;
        }

        void Show()
        {
            for (int i = 0; i < facts.Cards.Count; i++)
            {
                var c = facts.Cards[i];
                Dress(c);
                if (i >= cards.Count) cards.Add(new Card());
                cards[i].Take(c);
            }
            while (cards.Count > facts.Cards.Count) cards.RemoveAt(cards.Count - 1);

            var found = engine != null;
            var other = found && facts.GameVersion != "" && !Game.IsTested(facts.GameVersion);
            var game = facts.GameVersion == "" ? T("已找到") : "v" + facts.GameVersion;
            Fact("gameFact", looking ? "—" : !found ? T("未找到") : facts.Running ? T("{0} · 正在运行", game) : other ? T("{0} · 未测试的版本", game) : game, looking ? Paint.Muted : !found || other ? Paint.Warn : facts.Running ? Paint.Good : Paint.Light,
                !found ? null : engine.Root + (other ? "\n" + T("管理器是按游戏 v{0} 做的。游戏更新后，有的模组要等作者更新。出现异常时，先把模组关掉再启动。", App.TestedGame) : ""));
            ShowRuntime(found, cards.Any(c => c.On && c.NeedsUe4ss));
            int on = cards.Count(c => c.On && c.Installed), all = cards.Count(c => c.Installed);
            Get<TextBlock>("modFact").Text = !found ? T("模组") : all > 0 ? T("已启用 {0} 个，共 {1} 个", on, all) : T("还没有安装模组");

            foreach (var b in new[] { "play", "install", "import", "importHere", "usual", "detailKeys" }) Get<Button>(b).IsEnabled = Free;
            Visible("usual", !facts.Usual);
            var paused = Paused();
            Get<TextBlock>("pauseText").Text = cards.Any(c => c.On) || paused.Count == 0 ? T("全部停用") : T("恢复停用的 {0} 个", paused.Count);
            Get<Button>("pause").IsEnabled = Free && (cards.Any(c => c.On) || paused.Count > 0);
            Get<Button>("removeAll").IsEnabled = Free && (all > 0 || facts.Runtime != RuntimeState.Missing);
            Get<Button>("browse").IsEnabled = Get<Button>("language").IsEnabled = Get<Button>("saves").IsEnabled = !busy;
            Get<Button>("openGame").IsEnabled = found;
            Get<TextBlock>("playText").Text = T(facts.Running ? "游戏正在运行" : "一键启动");
            var todo = ToDo();
            Get<TextBlock>("plan").Text = Plan(todo);
            var only = Payload.Mods.Count > 0 || todo.Count > 0; // imported mods are installed already
            Visible("install", only);
            Grid.SetColumnSpan(Get<Button>("play"), only ? 1 : 2);
            Get<ItemsControl>("keys").ItemsSource = facts.Keys;
            Visible("noKeys", facts.Keys.Count == 0);
            ShowFindings(on);
            ShowShop();
            Filter();
            Moving(busy || starting);
            if (!Calm) Visible("plead", false);
        }

        // The state of UE4SS, and a button for what can be done about it at once.
        void ShowRuntime(bool found, bool needed)
        {
            string fix = null, state, tip = null;
            if (!found) state = "—";
            else if (facts.Runtime == RuntimeState.Missing) { state = L.Short("未安装"); fix = "安装"; tip = T("从 GitHub 下载 UE4SS v4.0.0（8.4 MB），装进游戏。下不了就用管理器自带的那份。"); }
            else if (facts.Unhooked) { state = L.Short("已停用"); fix = "启用"; tip = T("游戏现在不会加载 UE4SS，靠它运行的模组都不起作用。"); }
            else if (facts.Runtime == RuntimeState.Broken) { state = T("缺少文件"); fix = "修复"; tip = T("补上缺少的文件，你的设置和模组不变。"); }
            else if (facts.Runtime == RuntimeState.Older) { state = T("旧版本"); fix = "更新"; tip = T("现在的版本：{0}。会换成 v4.0.0，旧文件先备份。", facts.RuntimeFull); }
            else if (facts.Runtime == RuntimeState.Unknown) { state = T("其他版本"); fix = "更换…"; tip = T("现在的版本：{0}", facts.RuntimeFull); }
            else if (facts.Spare) { state = T("有两份"); fix = "清理"; tip = T("游戏文件夹里有两份 UE4SS，多余的那份不会生效。清理时移到备份，里面的模组会移到正确的位置。"); }
            else if (facts.Runtime == RuntimeState.Newer) { state = T("比 v4.0.0 新 · 保留"); tip = T("现在的版本：{0}。它比管理器带的 v4.0.0 新，所以保留。", facts.RuntimeFull); }
            else { state = T("{0} · 已就绪", facts.RuntimeName); tip = T("现在的版本：{0}", facts.RuntimeFull); }
            var asks = found && facts.Runtime == RuntimeState.Unknown;
            if (fix != null) tip += "\n" + T(!needed && !facts.Spare ? "现在没有启用的模组需要它，可以先不管。" : asks ? "不点也行，启动游戏前会问你。" : "不点也行，启动游戏时会自动处理。");
            Fact("runtimeFact", state, !found || !needed && (facts.Runtime == RuntimeState.Missing || facts.Unhooked) ? Paint.Muted : fix != null ? Paint.Warn : Paint.Light, tip);
            var b = Get<Button>("runtimeFix");
            if (fetching != null) { fix = "不等了"; tip = T("停止下载，直接用管理器自带的那份，版本一样。"); }
            b.Content = fix == null ? null : T(fix);
            b.ToolTip = tip;
            b.IsEnabled = Free || fetching != null;
            Visible("runtimeFix", fix != null);
        }

        void Fact(string name, string text, Brush color, string tip) { var t = Get<TextBlock>(name); t.Text = text; t.Foreground = color; t.ToolTip = tip; }

        // What the next start puts in order first.
        List<string> ToDo()
        {
            var todo = new List<string>();
            if (engine == null) return todo;
            foreach (var kind in new[] { new { Verb = "安装{0}", Mod = ModState.Missing, Runtime = RuntimeState.Missing }, new { Verb = "更新{0}", Mod = ModState.Outdated, Runtime = RuntimeState.Older },
                new { Verb = "修复{0}", Mod = ModState.Broken, Runtime = RuntimeState.Broken } })
            {
                var names = cards.Where(c => c.BuiltIn && c.On && c.Now == kind.Mod).Select(c => c.Name).ToList();
                if (kind.Mod == ModState.Outdated) names.AddRange(facts.Shop.Where(h => ComesItself(h) && cards.Any(c => c.On && c.Id == h.Old.Id)).Select(h => h.Mod.Name));
                if (cards.Any(c => c.On && c.NeedsUe4ss) && facts.Runtime == kind.Runtime) names.Insert(0, "UE4SS");
                if (names.Count > 0) todo.Add(T(kind.Verb, L.List(names)));
            }
            if (facts.Spare && facts.Runtime != RuntimeState.Older) todo.Add(T("清理重复的 UE4SS"));
            return todo;
        }
        string Plan(List<string> todo)
        {
            if (engine == null) return T(looking ? "正在检查文件…" : "先选择游戏文件夹");
            if (facts.Running) return T("退出游戏后才能更改模组");
            if (todo.Count > 0) return T("先{0}，再进游戏", string.Join(L.Code == "ru" || L.Code == "cs" ? L.Semicolon : L.Comma, todo)); // in these every part ends in a list of its own
            return T(cards.Any(c => c.On && c.Installed) ? "模组已就绪，点一下就进游戏" : "没有启用模组，直接进游戏");
        }

        bool moving;
        void Moving(bool on)
        {
            if (moving == on) return;
            moving = on;
            var p = Get<System.Windows.Shapes.Rectangle>("progress");
            p.Visibility = on ? Visibility.Visible : Visibility.Hidden;
            p.RenderTransform.BeginAnimation(TranslateTransform.XProperty, on ? new DoubleAnimation(-p.Width, ((FrameworkElement)p.Parent).ActualWidth, TimeSpan.FromSeconds(1.3)) { RepeatBehavior = RepeatBehavior.Forever } : null);
        }

        // ---- the search ----

        void Filter()
        {
            var words = search.Text.Split(new[] { ' ', '　' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var c in cards)
            {
                var text = string.Join("\n", c.Name, c.Id, c.Author, c.About, c.Kinds, c.State);
                c.Look(c.Id == selected, words.Any(w => text.IndexOf(w, StringComparison.CurrentCultureIgnoreCase) < 0));
            }
            Visible("searchHint", search.Text == "");
            Visible("searchClear", search.Text != "");
            Visible("noMatch", cards.Count > 0 && cards.All(c => c.Hidden));
            Get<TextBlock>("noMatch").Text = T("没有找到“{0}”", search.Text.Trim());
            Visible("importHere", words.Length == 0);
            Invite();
            ShowDetail();
        }

        // Without any mod the place to drop them takes all the room, and tells more.
        void Invite()
        {
            var empty = cards.Count == 0;
            Visible("dropFirst", empty); Visible("dropMore", !empty);
            Get<Button>("importHere").Height = empty ? Math.Max(200, Get<ScrollViewer>("scroll").ActualHeight) : 46;
        }

        // ---- the details of one mod ----

        Card Selected { get { return cards.FirstOrDefault(c => c.Id == selected && !c.Hidden); } }

        void Select(string id)
        {
            selected = id;
            foreach (var c in cards) c.Look(c.Id == id, c.Hidden);
            ShowDetail();
        }

        void ShowDetail()
        {
            var c = Selected;
            var shown = Get<FrameworkElement>("detail");
            shown.DataContext = c;
            Visible("detail", c != null);
            Visible("keysPane", c == null);
            Get<UIElement>("shade").BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(c == null ? 0 : 1, TimeSpan.FromSeconds(0.16)));
            if (c == null) return;
            Visible("detailOpen", c.Installed);
            Visible("detailSettings", c.Settings != null);
            Visible("detailHome", c.Home != null);
            Get<Button>("detailHome").ToolTip = c.Home;
            Visible("detailShare", c.Installed && c.Shares);
            Visible("detailKeys", c.Rebind);
            Visible("detailTune", c.Tunes);
            Visible("detailPage", c.OnPage);
        }

        // ---- the check ----

        // On the left side there is no room for buttons.
        static Row Brief(Finding f) { return new Row { Title = f.Title, Text = f.Text, Color = f.Serious ? Paint.Warn : Paint.Muted, Fixes = new List<Fix>() }; }
        Row RowOf(Finding f)
        {
            var r = Brief(f);
            if (f.Lacking.Count > 0) Add(r, T("帮我找 {0}", L.List(f.Lacking)), () => Fetch(f.Lacking));
            foreach (var l in Known.Of("get").Where(l => f.Lacking.Contains(l[1], StringComparer.OrdinalIgnoreCase))) Add(r, T("打开下载页"), () => { openPage(l[2]); return Task.FromResult(0); }, false);
            foreach (var id in f.Enable) Add(r, T("启用{0}", NameOf(id)), () => Switch(id, true));
            foreach (var c in f.Change)
                if (f.To.ContainsKey(c.Mod)) Add(r, T("{0}改用 {1}", NameOf(c.Mod), Check.Shown(c.With(f.To[c.Mod]))), () => { var eng = engine; return Work("正在更改…", () => { eng.SetKey(c, f.To[c.Mod]); return Done(T("{0}的按键从 {1} 换成了 {2}", NameOf(c.Mod), Check.Shown(c.Now), Check.Shown(c.With(f.To[c.Mod])))); }, ""); });
                else Add(r, T("更改{0}的按键…", NameOf(c.Mod)), () => ChangeKeys(c.Mod));
            if (f.Serious) foreach (var id in f.Mods.Where(id => !Engine.IsBuiltIn(id))) Add(r, T("停用{0}", NameOf(id)), () => Switch(id, false));
            if (f.Again != null) Add(r, T("重新导入"), () => Fetch(new List<string> { f.Again }));
            if (f.Astray) Add(r, T("放到正确的位置"), () => { var eng = engine; return Work("正在处理…", () => Done(T("{0} 已放到正确的位置", L.List(eng.PutRight()))), ""); });
            if (f.Twice) Add(r, T("只运行管理器装的"), () => { var eng = engine; return Work("正在处理…", () => { eng.Guard(); return Done(T("WorkshopLoader 不会再运行它们")); }, ""); });
            if (f.Crash != null) Add(r, T("逐步排查"), StartHunt);
            if (f.Passed.Count > 0) { Add(r, T("设好"), SetWine); Add(r, T("复制启动选项"), () => CopyOptions(f.Passed), false); }

            if (!string.IsNullOrEmpty(f.Said)) Add(r, T(copied == f.Title ? "已复制" : "复制给作者"), () => Copy(f), false);
            Put(r, f, true);
            return r;
        }
        // One that the player has put aside: nothing but what it is about, and the way back.
        Row IgnoredRow(Finding f) { var r = Brief(f); r.Color = Paint.Muted; Put(r, f, false); return r; }
        void Put(Row r, Finding f, bool aside)
        {
            r.Aside = new Fix { Text = T(aside ? "忽略" : "不再忽略"), Act = () => { Ignored.Set(f, aside); return Task.FromResult(0); }, Changes = false, Free = !busy };
            r.AsideTip = T(aside ? "以后不再提醒这一条。情况有变化时会再告诉你" : "重新提醒这一条");
        }
        void Add(Row r, string text, Func<Task> act, bool changes = true) { r.Fixes.Add(new Fix { Text = text, Act = act, Changes = changes, Free = changes ? Free : !busy }); }
        static readonly Dictionary<string, string> names = new Dictionary<string, string>(); // of the mods that were seen last
        static string NameOf(string id) { string name; return names.TryGetValue(id, out name) ? name : id; }

        bool unfolded; // the list of what the player has put aside is open
        void ShowFindings(int on)
        {
            foreach (var c in cards) names[c.Id] = c.Name;
            var failed = facts.Findings == null;
            var all = facts.Findings ?? new List<Finding>();
            int bad = all.Count(f => f.Serious), hints = all.Count - bad, put = facts.Ignored.Count;
            var least = facts.Ignored.Count(f => f.Serious); // problems all the same: it must not say that there are none
            var able = on > 0 || all.Count > 0 || put > 0 || hunt != null;
            var color = hunt != null ? Paint.Gold : !able ? Paint.Muted : failed || bad > 0 ? Paint.Warn : Paint.Good;
            Get<Button>("check").IsEnabled = able;
            Fact("checkText", hunt != null ? T(hunt.Over ? "排查完了，点这里看结果" : "正在排查，点这里继续") : !able ? engine == null ? "—" : T("没有启用模组") : failed ? T("没有检查成功") : bad > 0 ? T(bad == 1 ? "1 个问题，点这里处理" : "{0} 个问题，点这里处理", bad)
                : least > 0 ? T(least == 1 ? "忽略了 1 个问题" : "忽略了 {0} 个问题", least) : hints > 0 ? T(hints == 1 ? "没有冲突 · 1 条提示" : "没有冲突 · {0} 条提示", hints) : T("没有冲突"), color, null);
            Get<System.Windows.Shapes.Path>("checkMark").Fill = color;
            Visible("hunt", hunt == null && on > 0);
            Get<Button>("hunt").IsEnabled = Free;
            Get<TextBlock>("checkTitle").Text = hunt != null ? T("逐步排查") : failed ? T("没有检查成功") : bad > 0 ? T(bad == 1 ? "有 1 个问题" : "有 {0} 个问题", bad) : T(least > 0 ? "没有别的问题" : "没有发现冲突");
            var hides = cards.Where(c => c.On && c.Installed && Check.Hides(engine, c.Mod)).ToList();
            List<string> hidden = hides.Where(c => c.Keys.Count == 0).Select(c => c.Name).ToList(), partly = hides.Where(c => c.Keys.Count > 0).Select(c => c.Name).ToList(); // a script tells some of its keys, a dll does not
            Visible("checkNote", hunt == null || !hunt.Over);
            Get<TextBlock>("checkNote").Text = hunt != null ? T("排查时先不要导入模组，也不要自己开关它们。") : (failed ? T("有文件正在被别的程序使用。请过一会儿再打开管理器。") : T("检查了 {0} 个启用的模组：按键、改动的游戏功能和文件、重复安装、缺少的前置、和 UE4SS 是否匹配，还有上次运行的日志和闪退记录。", on))
                + (hidden.Count > 0 ? "\n" + T("{0} 的代码在 dll 里，查不到它用哪些按键。", L.List(hidden)) : "")
                + (partly.Count > 0 ? "\n" + T("{0} 有一部分代码在 dll 里，可能还有查不到的按键。", L.List(partly)) : "");
            Get<ItemsControl>("findings").ItemsSource = hunt != null ? new List<Row> { HuntRow() } : all.Select(RowOf).ToList();
            if (put == 0) unfolded = false;
            Visible("ignored", hunt == null && put > 0);
            Visible("ignoredRows", hunt == null && unfolded);
            Get<Button>("ignored").Content = T(unfolded ? "收起忽略的 {0} 条" : "已忽略 {0} 条，点这里看", put);
            Get<ItemsControl>("ignoredRows").ItemsSource = facts.Ignored.Select(IgnoredRow).ToList();
            if (!able) Panel(false);
        }

        void Panel(bool open)
        {
            Visible("checks", open);
            if (open) Window.Dispatcher.BeginInvoke(new Action(() => Get<Button>("checkClose").Focus()), DispatcherPriority.Input);
        }

        // ---- feedback ----

        static string PageOf(string mod, string site) { return Known.Of("page").First(l => l[1] == mod && l[2] == site)[3]; }
        static string Comments(string page) { return page.Replace("/?id=", "/comments/"); } // of an item of the Workshop, where players write what they think of it

        void Pages(bool open)
        {
            Visible("pages", open);
            if (!open) return;
            Get<Button>("copyVersions").Content = T("复制版本信息");
            Get<ItemsControl>("rated").ItemsSource = Known.Of("page").GroupBy(l => l[1]).Where(g => g.Key == "Manager" || cards.Any(c => c.Id == g.Key)).Select(g => new Rated { Name = g.Key == "Manager" ? App.Title : NameOf(g.Key), Pages = g.SelectMany(l => l[2] == "workshop"
                ? new[] { new Page { Text = T("工坊点赞"), Tip = T("打开它的创意工坊页面，在那里点赞或收藏"), Address = l[3] }, new Page { Text = T("写评价"), Tip = T("在它的创意工坊页面留言，说说你觉得怎么样"), Address = Comments(l[3]) } }
                : new[] { new Page { Text = T("GitHub 点星"), Tip = T("打开项目主页，点右上角的 Star。新版本和源码也在那里"), Address = l[3] } }).ToList() }).ToList();
            Window.Dispatcher.BeginInvoke(new Action(() => Get<Button>("pagesClose").Focus()), DispatcherPriority.Input);
        }

        void CopyVersions()
        {
            var done = true;
            try { copyText(Versions()); } catch (ExternalException) { done = false; } // another program holds the clipboard
            Get<Button>("copyVersions").Content = T(done ? "已复制，去贴上吧" : "没有复制成功，再点一次");
        }

        // What helps to find the cause of a problem. No paths and nothing about the player.
        string Versions()
        {
            var text = new List<string> { App.Title + " v" + App.Version + (Payload.Mods.Count > 0 ? T("（一键启动版：{0}）", L.List(Payload.Mods.Select(Engine.NameOf))) : ""), "Windows " + Environment.OSVersion.Version + (Wine.Here ? " (Wine)" : "") };
            if (engine == null) { text.Add(T("没有找到游戏")); return string.Join("\r\n", text); }
            text.Add(T("游戏：{0}", Get<TextBlock>("gameFact").Text));
            string state = Get<TextBlock>("runtimeFact").Text, name = facts.RuntimeName, full = facts.RuntimeFull;
            text.Add(T("UE4SS：{0}", string.IsNullOrEmpty(name) ? state : state.StartsWith(name) ? full + state.Substring(name.Length) : full + " · " + state));
            text.Add(T("模组：{0}", cards.Any(c => c.Installed) ? "" : T("没有")).TrimEnd());
            text.AddRange(cards.Where(c => c.Installed).Select(c => "- " + (c.Name + " " + c.Version).TrimEnd() + " [" + string.Join(" + ", c.Mod.Parts) + "] " + c.State));
            if (facts.Findings == null) text.Add(T("没有检查成功"));
            else if (facts.Findings.Count > 0) { text.Add(T("检查：")); text.AddRange(facts.Findings.Select(f => "- " + f.Title)); }
            if (facts.Ignored.Count > 0) { text.Add(T("已忽略：")); text.AddRange(facts.Ignored.Select(f => "- " + f.Title)); }
            return string.Join("\r\n", text);
        }

        // ---- questions ----

        Task<int> Ask(string title, string text, params string[] buttons) { return Ask(new Question { Title = title, Text = text.Split('\n').ToList(), Buttons = buttons }); }

        // Shows a question over the window. Returns the number of the button, or -1 when the player leaves it.
        Task<int> Ask(Question q)
        {
            Get<TextBlock>("askTitle").Text = q.Title;
            foreach (var part in new Dictionary<string, System.Collections.ICollection> { { "askMods", q.Mods }, { "askText", q.Text }, { "askForm", q.Form }, { "askTicks", q.Ticks }, { "askKeys", q.Keys }, { "askTunings", q.Tunings } })
            {
                Get<ItemsControl>(part.Key).ItemsSource = part.Value;
                Visible(part.Key, part.Value.Count > 0);
            }
            var row = Get<StackPanel>("askButtons");
            row.Children.Clear();
            for (int i = 0; i < q.Buttons.Length; i++)
            {
                var n = i;
                var b = new Button { Content = T(q.Buttons[i]), Style = (Style)Window.FindResource(i == 0 ? "Main" : "Btn"), Height = 38, MinWidth = 96, Margin = new Thickness(12, 0, 0, 0), Padding = new Thickness(20, 0, 20, 0) };
                b.Click += (s, e) => Answer(n);
                row.Children.Add(b);
            }
            Action able = () => ((Button)row.Children[0]).IsEnabled = (q.Mods.Count == 0 || q.Mods.Any(o => o.Take)) && (q.Keys.Count == 0 || q.Keys.Any(k => k.New != null))
                && (q.Tunings.Count == 0 || q.Tunings.All(s => s.Will != null) && q.Tunings.Any(s => s.Will != s.Of.Now));
            foreach (var o in q.Mods) o.PropertyChanged += (s, e) => able();
            foreach (var k in q.Keys) k.PropertyChanged += (s, e) => able();
            foreach (var t in q.Tunings) t.PropertyChanged += (s, e) => able();
            edited = q.Keys;
            able();
            Get<ScrollViewer>("askScroll").ScrollToTop();
            Visible("veil", true);
            focused = Keyboard.FocusedElement as UIElement;
            asking = new TaskCompletionSource<int>();
            Window.Dispatcher.BeginInvoke(new Action(() => { if (asking != null) row.Children.Cast<Button>().First(b => b.IsEnabled).Focus(); }), DispatcherPriority.Input);
            return asking.Task;
        }

        void Answer(int n)
        {
            var a = asking;
            if (a == null) return;
            asking = null;
            Visible("veil", false);
            if (focused != null && focused.IsVisible) focused.Focus(); // so that the keys go on working where they did before
            a.SetResult(n);
        }
    }
}
