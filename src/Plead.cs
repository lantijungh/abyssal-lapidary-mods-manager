using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace AbyssalLauncher
{
    // The little gem that begs for a good rating: a small card in the window that never holds anything up.
    partial class Manager
    {
        const int LaterDays = 3;
        static bool? due; // may it still come while the program runs? Another language opens another window, which is not another start.

        // From the second start on, and once a day at most. In choices.txt is the day from which on it may come, or 0 once the player has answered for good.
        static bool IsDue(DateTime today)
        {
            string day;
            DateTime from;
            try { day = App.Chosen("Rate"); }
            catch (IOException) { return false; } // whatever happens, nobody gets an error message because of a little gem
            catch (UnauthorizedAccessException) { return false; }
            if (day == null) Again(today);
            return day != null && DateTime.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out from) && from <= today;
        }
        static void Again(DateTime day) { KeepRate(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)); }
        static void KeepRate(string value)
        {
            try { App.Choose("Rate", value); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // Nothing that matters more: no work, no game, no problem.
        bool Calm { get { return engine != null && (!busy || reading) && !starting && !facts.Running && facts.Findings != null && !facts.Findings.Any(f => f.Serious); } }

        // It comes once everything else has been settled. It covers neither the messages nor the buttons below them, and the keys stay where they are.
        void Plead()
        {
            if (due != true || busy || !Calm || asking != null || hunt != null || new[] { "checks", "pages", "shopPane", "dropping" }.Any(IsOpen)) return;
            due = false;
            Again(DateTime.Today.AddDays(1));
            Face(T("球球你了给个好评吧！！"), T("（小宝石眼巴巴地看着你）"), false);
            Visible("plead", true);
            Play("GemAsks"); Play("GemHops");
        }

        void Face(string title, string text, bool happy)
        {
            var card = Get<FrameworkElement>("plead");
            card.MinWidth = happy ? card.ActualWidth : 0; card.MinHeight = happy ? card.ActualHeight : 0; // it keeps its size
            Get<TextBlock>("pleadTitle").Text = title;
            Get<TextBlock>("pleadText").Text = text;
            Get<TextBlock>("pleadText").Margin = new Thickness(text[0] == '\uff08' ? -7 : 0, 5, 0, 0); // half of this bracket is empty
            Visible("gemAsking", !happy);
            Visible("gemHappy", happy);
            Visible("pleadButtons", !happy);
        }
        void Play(string what) { ((Storyboard)Window.FindResource(what)).Begin(Window); }

        // The page of the manager in Steam, where the player is signed in and one click is enough.
        void Rate()
        {
            var page = PageOf("Manager", "workshop");
            try { openPage(ItemPage + page.Substring(page.IndexOf('=') + 1)); }
            catch (Win32Exception) { openPage(page); }
            KeepRate("0");
            Face(T("谢谢你！！"), T("（小宝石开心得转圈圈）"), true);
            Play("GemThanks"); Play("GemHops");
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; // Steam is in front now, so it waits for the player to come back
            t.Tick += (s, e) => { if (Window.IsLoaded && !Window.IsActive) return; t.Stop(); Visible("plead", false); };
            t.Start();
        }
        // The same page from the list in the feedback: whoever has been there need not be asked.
        void Visit(Page p)
        {
            openPage(p.Address);
            var page = PageOf("Manager", "workshop");
            if (p.Address != page && p.Address != Comments(page)) return;
            KeepRate("0");
            due = false;
            Visible("plead", false);
        }
        void RateLater()
        {
            Again(DateTime.Today.AddDays(LaterDays));
            Visible("plead", false);
            Say(T("说好了哦，过几天再来找你。"));
        }
        void RateNever()
        {
            KeepRate("0");
            Visible("plead", false);
            Say(T("好的，不会再弹了。想评价的时候，点下面的“反馈和评价”。"));
        }
    }
}
