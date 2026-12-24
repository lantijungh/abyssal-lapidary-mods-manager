using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AbyssalLauncher
{
    // Downloads UE4SS from the release of its authors on GitHub, only after a click of the player.
    // This is the only place where the manager goes online, and it sends nothing but the request for the file.
    class Online
    {
        // The address, the length and the SHA-256. A file that is not exactly this one is not used, wherever it came from.
        static readonly string[] it = App.Lines("ue4ss-online.txt", 3).First();
        static readonly int size = int.Parse(it[1]);
        const int Patience = 20; // seconds without any data

        // null: do not go online. The variable is there for tests: another address, or - for none.
        public static string Address
        {
            get { var a = Environment.GetEnvironmentVariable("ABYSSAL_LAUNCHER_UE4SS"); return string.IsNullOrEmpty(a) ? it[0] : a == "-" ? null : a; }
        }

        readonly TaskCompletionSource<bool> stop = new TaskCompletionSource<bool>();
        volatile int got;
        HttpWebRequest request;
        // What was in the zip, by the paths of Payload
        public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

        public void Stop() { stop.TrySetResult(true); }

        // say: gets what to show meanwhile, and how much of it is there, from 0 to 1.
        // Returns null when it has worked, "" when it was stopped, else what went wrong.
        public async Task<string> Run(Action<string, double> say)
        {
            var get = Task.Run((Action)Get);
            int last = 0;
            var since = DateTime.UtcNow;
            try
            {
                while (true)
                {
                    int now = got;
                    if (now != last) { last = now; since = DateTime.UtcNow; }
                    else if (DateTime.UtcNow - since > TimeSpan.FromSeconds(Patience)) throw new TimeoutException(L.T("等了 {0} 秒，没有收到数据", Patience));
                    say(now == 0 ? L.T("正在连接 GitHub…") : L.T("正在从 GitHub 下载 UE4SS（8.4 MB）… {0}%", 100L * now / size), (double)now / size);
                    var first = await Task.WhenAny(get, stop.Task, Task.Delay(200));
                    if (stop.Task.IsCompleted) return "";
                    if (first == get) break;
                }
                await get;
                App.Log("已从 GitHub 下载 UE4SS");
                return null;
            }
            catch (Exception e)
            {
                App.Log("下载 UE4SS 没有成功：{0}", e.Message);
                return e.Message.Trim().TrimEnd('。', '.');
            }
            finally { var r = request; if (r != null && !get.IsCompleted) ThreadPool.QueueUserWorkItem(x => r.Abort()); } // it may have to wait itself
        }

        void Get()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12; // by itself a program like this one asks for older ones, and GitHub does not take them
            request = (HttpWebRequest)WebRequest.Create(Address);
            request.UserAgent = "AbyssalLapidaryModsManager/" + App.Version;
            request.Timeout = request.ReadWriteTimeout = 2 * Patience * 1000; // Run gives up before that
            var all = new byte[size];
            var more = false;
            using (var answer = request.GetResponse())
            using (var s = answer.GetResponseStream())
            {
                for (int n; got < size && (n = s.Read(all, got, Math.Min(65536, size - got))) > 0; ) got += n;
                more = got == size && s.ReadByte() >= 0;
            }
            if (got < size || more || Payload.Hash(new MemoryStream(all)) != it[2]) throw new InvalidDataException(L.T("收到的文件不完整，或者和官方发布的不一样"));
            using (var zip = new ZipArchive(new MemoryStream(all)))
            {
                var names = zip.Entries.Select(e => e.FullName.Replace('\\', '/')).ToList();
                var top = names.First(n => n.Split('/').Last() == "dwmapi.dll").Length - "dwmapi.dll".Length; // what goes beside the game exe may lie in a folder
                for (int i = 0; i < names.Count; i++) if (!names[i].EndsWith("/") && names[i].Length > top) Files[names[i].Substring(top)] = Payload.Bytes(zip.Entries[i]);
            }
            if (!Payload.Take(Files)) throw new InvalidDataException(L.T("收到的文件不完整，或者和官方发布的不一样"));
            using (var ours = new MemoryStream()) { App.Resource("mods.txt").CopyTo(ours); Files[Payload.Mod + "mods.txt"] = ours.ToArray(); } // theirs also starts mods for developers
        }
    }

    // What comes up instead of the manager when the files of UE4SS are not beside it, as when somebody has taken only the exe out of the zip. It can download them.
    class Repair
    {
        public readonly Window Window = Manager.Look();
        readonly TextBlock text = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 21, Margin = new Thickness(0, 14, 0, 0) };
        readonly StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 24, 0, 0) };
        readonly Border bar = new Border { HorizontalAlignment = HorizontalAlignment.Left }, back = new Border { Height = 4, Margin = new Thickness(0, 14, 0, 0) };
        Online fetch;

        static string T(string zh, params object[] with) { return L.T(zh, with); }

        // True when everything is there and the manager can open.
        public static bool Run() { new Repair().Window.ShowDialog(); return Payload.Lost.Count == 0; }

        public Repair()
        {
            Window.Title = App.Title;
            Window.WindowStyle = WindowStyle.SingleBorderWindow; Window.ResizeMode = ResizeMode.CanMinimize; Window.AllowDrop = false;
            Window.Width = 560; Window.SizeToContent = SizeToContent.Height;
            bar.Background = Look("Gold"); back.Background = Look("Line"); back.Child = bar; text.Foreground = Look("Dim");
            var all = new StackPanel { Margin = new Thickness(30, 26, 30, 26) };
            foreach (var part in new UIElement[] { new TextBlock { Text = T("还差 UE4SS"), FontSize = 22, FontWeight = FontWeights.Bold }, text, back, row }) all.Children.Add(part);
            Window.Content = new Border { Background = Window.Background, Child = all };
            foreach (var n in new Dictionary<string, object> { { "repairText", text }, { "repairButtons", row } }) Window.RegisterName(n.Key, n.Value);
            Window.Closing += (s, e) => { if (fetch != null) fetch.Stop(); };
            Say(string.Join("\n\n", T("管理器旁边的 UE4SS 文件夹不完整，少了 {0}。大部分模组要靠 UE4SS 运行。", Name(Payload.Lost[0])),
                T("点“下载”，管理器就从 GitHub 下载 UE4SS v4.0.0（8.4 MB），下好以后会自动打开。"),
                T("不想下载的话，把管理器的 zip 全部解压，再打开解压出来的文件夹里的管理器。只有一个 exe 是不够的。已经全部解压过的话，文件可能被杀毒软件移走了。")), "下载");
        }
        Brush Look(string name) { return (Brush)Window.FindResource(name); }
        static string Name(string rel) { return rel.Split('/').Last(); }

        // go: the button that starts the download, or null while it runs
        void Say(string what, string go)
        {
            text.Text = what;
            back.Visibility = go == null ? Visibility.Visible : Visibility.Collapsed;
            row.Children.Clear();
            if (go != null) Add(go, "Main", Download);
            Add(go == null ? "取消" : "退出", "Btn", Window.Close);
        }
        void Add(string name, string style, Action action)
        {
            var b = new Button { Content = T(name), Style = (Style)Window.FindResource(style), Height = 38, MinWidth = 96, Margin = new Thickness(12, 0, 0, 0), Padding = new Thickness(20, 0, 20, 0) };
            b.Click += (s, e) => action();
            row.Children.Add(b);
        }

        async void Download()
        {
            fetch = new Online();
            Say(T("正在连接 GitHub…"), null);
            var wrong = await fetch.Run((what, part) => { text.Text = what; bar.Width = back.ActualWidth * part; });
            if (wrong == "") return; // the window is being closed
            if (wrong == null)
            {
                var lost = Payload.Lost.ToList();
                wrong = Payload.Keep(fetch.Files);
                if (wrong == null && Payload.Lost.Count == 0) { fetch = null; Window.Close(); return; }
                if (wrong == null) wrong = T("{0} 刚下载好又不见了，可能是杀毒软件移走的", Name(Payload.Lost[0]));
            }
            fetch = null;
            Say(T("下载没有成功：{0}。", wrong) + "\n\n" + T("看看网络，再试一次。也可以重新下载管理器的 zip，全部解压以后再打开。"), "再试一次");
        }
    }
}
