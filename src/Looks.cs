using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AbyssalLauncher
{
    // A frame with two opposite corners cut off like a gem, the shape of the buttons in 冬眠's installer.
    public class Cut : Decorator
    {
        static DependencyProperty Make(string name, Type type, object value)
        {
            return DependencyProperty.Register(name, type, typeof(Cut), new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.AffectsRender));
        }
        public static readonly DependencyProperty FillProperty = Make("Fill", typeof(Brush), null), StrokeProperty = Make("Stroke", typeof(Brush), null),
            SizeProperty = Make("Size", typeof(double), 9.0), FacetsProperty = Make("Facets", typeof(bool), false), DashedProperty = Make("Dashed", typeof(bool), false);
        public Brush Fill { get { return (Brush)GetValue(FillProperty); } set { SetValue(FillProperty, value); } }
        public Brush Stroke { get { return (Brush)GetValue(StrokeProperty); } set { SetValue(StrokeProperty, value); } }
        public double Size { get { return (double)GetValue(SizeProperty); } set { SetValue(SizeProperty, value); } }
        public bool Facets { get { return (bool)GetValue(FacetsProperty); } set { SetValue(FacetsProperty, value); } }
        public bool Dashed { get { return (bool)GetValue(DashedProperty); } set { SetValue(DashedProperty, value); } }

        static Geometry Shape(params double[] xy)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(xy[0], xy[1]), true, true);
                for (int i = 2; i < xy.Length; i += 2) c.LineTo(new Point(xy[i], xy[i + 1]), true, false);
            }
            g.Freeze();
            return g;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight, s = Size;
            if (w < s || h < s) return;
            var px = 1 / VisualTreeHelper.GetDpi(this).DpiScaleX; // a line as wide as one pixel of the screen, or two on fine ones
            px *= Math.Max(1, Math.Floor(1 / px));
            var o = Stroke == null ? 0 : px / 2;
            var shape = Shape(o, o, w - s, o, w - o, s, w - o, h - o, s, h - o, o, h - s);
            dc.DrawGeometry(Fill, null, shape);
            if (Facets)
            {
                dc.PushClip(shape);
                foreach (var f in new[] {
                    new { A = 20, G = Shape(0, 0, h * 1.5, 0, 0, h) }, new { A = 10, G = Shape(h * 1.5, 0, h * 2.7, 0, h * 0.8, h, 0, h) },
                    new { A = 16, G = Shape(w, h, w - h * 1.7, h, w, 0) }, new { A = 8, G = Shape(w - h * 1.7, h, w - h * 3.1, h, w - h * 0.7, 0, w, 0) } })
                    dc.DrawGeometry(new SolidColorBrush(Color.FromArgb((byte)f.A, 255, 255, 255)), null, f.G);
                dc.Pop();
            }
            if (Stroke != null) dc.DrawGeometry(null, new Pen(Stroke, px) { DashStyle = Dashed ? new DashStyle(new double[] { 5, 4 }, 0) : DashStyles.Solid }, shape);
        }
    }

    static class Paint
    {
        public static Brush B(string color) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)); b.Freeze(); return b; }
        public static readonly Brush Light = B("#F5EFDF"), Gold = B("#EDBF81"), Muted = B("#91AAA9"), Good = B("#78DDB8"), Warn = B("#FFC07F"), Bad = B("#FFA591");
    }

    // One mod: a row of the list, and what the left side shows about it once it is selected.
    public class Card : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        internal Mod Mod;                      // null when it is not installed
        internal bool BuiltIn;                 // belongs to this copy
        internal ModState Now;
        internal bool NeedsUe4ss;
        internal bool Rebind;                  // it has keys that can be changed
        internal bool Tunes;                   // and other settings, see Settings.cs
        internal bool OnPage;                  // its settings are on the page that the manager puts into the game
        internal byte[] Picture;               // its own icon
        internal string Settings, Home;        // a file, a web page; null without one
        internal bool Shares;                  // can be packed for others: not a mod that its own installer makes from the files of this game

        public Card() { Id = Name = Version = Author = About = State = Order = Kinds = Needs = ""; Keys = new List<string>(); Places = new List<string>(); Problems = new List<Row>(); }
        public string Id { get; set; }
        public string Name { get; set; }
        public string Version { get; set; }
        public string Author { get; set; }
        public string About { get; set; }
        public string Short { get { return Regex.Replace(About, @"\s+", " "); } } // in one line, for the row
        public string State { get; set; }
        public string Kinds { get; set; }      // Lua + C++, pak and so on
        public Brush Color { get; set; }
        public string Order { get; set; }      // the place in which it starts, "" when it does not
        public bool On { get; set; }
        public bool Installed { get; set; }
        public bool Movable { get; set; }      // has a place in the load order
        public bool Free { get; set; }
        public Brush Tile { get; set; }
        public Brush Edge { get; set; }
        public Brush Tint { get; set; }
        public Geometry Icon { get; set; }

        public string Needs { get; set; }
        public List<string> Keys { get; set; }
        public List<string> Places { get; set; }
        public List<Row> Problems { get; set; }
        public string More { get { return L.T("{0}：更多", Name); } }
        public string Line { get { return string.Join("　", new[] { Version, Author, Kinds }.Where(x => !string.IsNullOrEmpty(x))); } }

        // These belong to the row in the window, not to the mod.
        public bool Held { get; private set; } // while it is dragged
        public bool Selected { get; private set; }
        public bool Hidden { get; private set; }

        public void Take(Card c)
        {
            foreach (var p in typeof(Card).GetProperties()) if (p.GetSetMethod() != null) p.SetValue(this, p.GetValue(c, null), null);
            foreach (var f in typeof(Card).GetFields(BindingFlags.Instance | BindingFlags.NonPublic).Where(f => f.IsAssembly)) f.SetValue(this, f.GetValue(c));
            Changed();
        }
        public void Hold(bool on) { Held = on; Changed(); }
        public void Place(string order) { Order = order; Changed(); }
        public void Look(bool selected, bool hidden) { if (Selected == selected && Hidden == hidden) return; Selected = selected; Hidden = hidden; Changed(); }
        void Changed() { if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs("")); }
    }

    // A key of a mod, for the list on the left.
    public class KeyRow { public string Key { get; set; } public string Text { get; set; } }

    // One result of the check, with buttons for the mods that can be switched off or on.
    public class Row
    {
        public string Title { get; set; }
        public string Text { get; set; }
        public Brush Color { get; set; }
        public List<Fix> Fixes { get; set; }
        public Fix Aside { get; set; }         // at the top right: do not tell about this one any more, or do it again
        public string AsideTip { get; set; }
        // In the list of the Workshop: beside the text, but three of them would leave it no room.
        public Dock Side { get { return Fixes.Count > 2 ? Dock.Bottom : Dock.Right; } }
        public Thickness Gap { get { return Fixes.Count > 2 ? new Thickness(9, 10, 0, 1) : new Thickness(4, 0, 0, 0); } }
    }
    public class Fix
    {
        public string Text { get; set; }
        public bool Free { get; set; }
        internal System.Func<System.Threading.Tasks.Task> Act;
        internal bool Changes = true;          // files of the game, so the game must not run
    }

    // ---- what a question shows ----

    // A mod that can be imported.
    public class Offer : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        internal Pick Pick;
        internal List<Offer> Others;           // all mods of the question
        public string Name { get; set; }
        public string Line { get; set; }
        public string About { get; set; }
        public string Note { get; set; }
        public bool Alone { get; set; }        // the only one, so there is nothing to choose
        public bool Take
        {
            get { return Pick.Take; }
            set
            {
                Pick.Take = value;
                if (value) foreach (var o in Others.Where(o => o != this && o.Take && o.Pick.Mod.Id.Equals(Pick.Mod.Id, StringComparison.OrdinalIgnoreCase)).ToList()) o.Take = false; // another version of the same mod
                if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs(""));
            }
        }
    }
    // A page on the web, and one of the lines with them in the window for feedback.
    public class Page { public string Text { get; set; } public string Address { get; set; } public string Tip { get; set; } }
    public class Rated { public string Name { get; set; } public List<Page> Pages { get; set; } }

    public class Tick : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        internal List<Tick> Others; // only one of these can be ticked, and always one of them is
        bool on;

        public string Text { get; set; }
        public bool On
        {
            get { return on; }
            set
            {
                if (Others == null) { on = value; return; }
                foreach (var t in Others) { t.on = value ? t == this : t.on; if (t.PropertyChanged != null) t.PropertyChanged(t, new PropertyChangedEventArgs("On")); }
            }
        }
    }
    public class Field { public string Label { get; set; } public string Value { get; set; } public bool Tall { get; set; } }

    // A key in the question for changing them: what it does, and a button with the key, which waits for another one after a click.
    public class KeyEdit : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        internal KeyChoice Of;
        internal string New;                   // the new key by its name in UE4SS; null as long as it stays
        internal Func<string, string> Others;  // the mods that use a key as well, "" for none

        public string What { get; set; }
        public string Key { get { return Waits ? L.T("按一个键…") : Check.Shown(Will); } }
        public string Says { get { return What + "  " + Key; } }
        public string Note { get; private set; }
        public Brush Color { get; private set; }
        public bool Waits { get; private set; }
        internal string Will { get { return New == null ? Of.Now : Of.With(Known.Key(New)); } }

        internal void Wait(bool on) { Waits = on; Tell(); }
        internal void Take(string name) { New = Of.With(Known.Key(name)) == Of.Now ? null : name; Wait(false); }
        internal void Refuse() { Say(L.T(Of.Any ? "请按 F1 到 F12、字母或数字" : "请按 F1 到 F12 里的一个"), Paint.Warn); }
        internal void Tell()
        {
            var others = Others(Will);
            if (others != "") Say(L.T("{0}也在用这个键", others), Paint.Warn);
            else if (New != null) Say(L.T(Check.KeyOnly(Will).Length == 1 ? "启用的模组都没用这个键，但游戏自己可能会用" : "启用的模组都没用这个键"), Paint.Good);
            else Say(Of.Now == Of.Usual ? "" : L.T("默认是 {0}", Check.Shown(Of.Usual)), Paint.Muted);
        }
        void Say(string note, Brush color) { Note = note; Color = color; if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs("")); }
    }

    // A setting in the question for changing them: a box to tick, or one for a number.
    public class Tuning : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        internal readonly Setting Of;
        string typed;

        internal Tuning(Setting of) { Of = of; typed = of.Now.ToString(); }
        public string What { get { return Of.What; } }
        public bool Switch { get { return Of.Switch; } }
        public bool On { get { return typed == "1"; } set { Typed = value ? "1" : "0"; } }
        public string Typed { get { return typed; } set { typed = value.Trim(); if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs("")); } }
        internal int? Will { get { int n; return int.TryParse(typed, out n) && n >= Of.Least && n <= Of.Most ? n : (int?)null; } } // null for anything else than such a number
        public string Note { get { return Will == null ? L.T("要填 {0} 到 {1} 之间的整数", Of.Least, Of.Most) : string.Join(L.Semicolon, new[] { Of.More, Of.Switch ? "" : L.T("{0} 到 {1}，默认 {2}", Of.Least, Of.Most, Of.Usual) }.Where(t => t != "")); } }
        public Brush Color { get { return Will == null ? Paint.Warn : Paint.Muted; } }
    }

    class Question
    {
        public List<KeyEdit> Keys = new List<KeyEdit>();
        public List<Tuning> Tunings = new List<Tuning>();
        public string Title;
        public List<string> Text = new List<string>();
        public List<Offer> Mods = new List<Offer>();
        public List<Field> Form = new List<Field>();
        public List<Tick> Ticks = new List<Tick>();
        public string[] Buttons;               // the first one does it
        public bool Ticked(int i) { return i < Ticks.Count && Ticks[i].On; }
    }
}
