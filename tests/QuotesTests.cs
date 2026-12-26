using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Capsule
{
    public static class QuotesTests
    {
        public static void Run()
        {
            TheListIsTidy();
            OneADay();
            TheSwitchIsKept();
            SitsUnderTheTiles();
        }

        static void TheListIsTidy()
        {
            Quote[] all = Quotes.All;
            TestRunner.Check(all.Length >= 50, "enough quotes for seven weeks: " + all.Length);
            TestRunner.Eq(all.Length, all.Select(q => q.Text).Distinct().Count(), "no quote twice");
            for (int i = 0; i < all.Length; i++)
            {
                Quote q = all[i];
                TestRunner.Check(q.Author != "" && q.Work != "", "says who and which book: " + q.Text);
                TestRunner.Check(q.Text.Length <= Quotes.MaxChars, "short enough for the panel: " + q.Text);
                TestRunner.Check(char.IsUpper(q.Text[0]) && ".?!".IndexOf(q.Text[q.Text.Length - 1]) >= 0, "a whole sentence: " + q.Text);
                TestRunner.Check(q.Author != all[(i + 1) % all.Length].Author, "tomorrow's is by someone else: " + q.Text);
            }
        }

        static void OneADay()
        {
            var day = new DateTime(2026, 12, 26);
            Quote today = Quotes.ForDay(day);
            TestRunner.Check(ReferenceEquals(today, Quotes.ForDay(day.AddHours(23).AddMinutes(59))), "the same quote all day");
            TestRunner.Check(!ReferenceEquals(today, Quotes.ForDay(day.AddDays(1))), "another one after midnight");
            var seen = new HashSet<Quote>();
            for (int i = 0; i < Quotes.All.Length; i++) seen.Add(Quotes.ForDay(day.AddDays(i)));
            TestRunner.Eq(Quotes.All.Length, seen.Count, "every quote has its turn before one comes back");
        }

        static void TheSwitchIsKept()
        {
            string file = Path.Combine(TestRunner.NewTempDir(), "config.json");
            var c = new Config();
            TestRunner.Check(c.DailyQuote, "the quote starts on");
            c.DailyQuote = false;
            c.Save(file);
            TestRunner.Check(!Config.Load(file).DailyQuote, "and stays off after a restart");
            File.WriteAllText(file, "{}");
            TestRunner.Check(Config.Load(file).DailyQuote, "settings from an older version: on");
        }

        static void SitsUnderTheTiles()
        {
            Quote q = Quotes.All[0];
            var model = new PanelModel { Ideas = new IdeasTile(), Sessions = new SessionsTile { Hint = "No active sessions" }, Quote = q };
            var view = new PanelView();
            view.Update(model);
            view.ConstrainHeight(900);
            Lay(view);
            TextBlock text = Find(view, q.Text), by = Find(view, q.Author + ", " + q.Work);
            TestRunner.Check(text != null && by != null, "the panel shows the quote and who wrote it");
            TestRunner.Check(Top(view, text) > Top(view, Find(view, "Sessions")), "under the tiles");
            TestRunner.Check(Top(view, by) + by.ActualHeight <= view.Outline.Bounds.Bottom, "inside the glass");
            view.SelectTab("ideas");
            Lay(view);
            TestRunner.Check(Find(view, q.Text) != null, "on the other tabs too");
            view.SelectTab(PanelView.HomeTab);

            view.ConstrainHeight(300);
            Lay(view);
            TestRunner.Check(Find(view, q.Text) == null, "a very short screen keeps its room for the tiles");
            TestRunner.Check(view.DesiredSize.Height <= 300 + 2 * PanelView.ShadowMargin + 0.5, "and the panel still fits it");
            view.ConstrainHeight(900);
            Lay(view);
            TestRunner.Check(Find(view, q.Text) != null, "back on a taller one");

            foreach (Quote each in Quotes.All)
            {
                model.Quote = each;
                view.Update(model);
                Lay(view);
                text = Find(view, each.Text);
                by = Find(view, each.Author + ", " + each.Work);
                TestRunner.Check(text != null && text.ActualHeight < 60, "three lines at most: " + each.Text);
                by.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                TestRunner.Check(by.DesiredSize.Width <= PanelView.PanelWidth - 2 * (PanelView.Pad + 4), "its author and book fit on one line: " + each.Work);
            }

            model.Quote = null;
            view.Update(model);
            Lay(view);
            TestRunner.Check(text.Visibility == Visibility.Visible && Find(view, text.Text) == null, "switched off: gone at once");
        }

        static void Lay(PanelView view)
        {
            view.Relayout();
            view.Arrange(new Rect(view.DesiredSize));
            view.UpdateLayout();
        }

        static double Top(PanelView view, TextBlock t) { return t.TranslatePoint(new Point(), view).Y - PanelView.ShadowMargin; }

        // The text as drawn: nothing inside a hidden element counts.
        static TextBlock Find(DependencyObject root, string text)
        {
            var e = root as UIElement;
            if (e != null && e.Visibility != Visibility.Visible) return null;
            var t = root as TextBlock;
            if (t != null && t.Text == text && text != "") return t;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                TextBlock found = Find(VisualTreeHelper.GetChild(root, i), text);
                if (found != null) return found;
            }
            return null;
        }
    }
}
