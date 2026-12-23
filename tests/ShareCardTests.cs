using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Capsule
{
    public static class ShareCardTests
    {
        static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");
        static readonly DateTime Today = new DateTime(2026, 10, 21);

        public static void Run()
        {
            Numbers();
            Figures();
            Page();
            Buttons();
        }

        static UsageStore Store(string from, int days, Func<int, bool> active)
        {
            var s = new UsageStore { BackfillDone = true };
            DateTime first = DateTime.ParseExact(from, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            for (int i = 0; i < days; i++)
                if (active(i)) s.Add(first.AddDays(i).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "claude-opus-4-8", 1000000, 19000000);
            return s;
        }

        static void Numbers()
        {
            TestRunner.Eq("950", Format.TokensFine(950), "small counts as they are");
            TestRunner.Eq("13.3B", Format.TokensFine(13280000000), "one decimal under 100");
            TestRunner.Eq("578M", Format.TokensFine(578000000), "none from 100");
            TestRunner.Eq("100M", Format.TokensFine(99960000), "99.96 rounds up to 100, not 100.0");
            TestRunner.Eq("1B", Format.TokensFine(999700000), "and 999.7M to the next unit");
        }

        static void Figures()
        {
            // Ten days up to today, two of them idle: runs of 4 and 4.
            ShareCardModel m = ShareCardModel.Build(Store("2026-10-12", 10, i => i != 4 && i != 5), null, Today, En);
            TestRunner.Eq(10, m.Days, "counts from the first day on record to today");
            TestRunner.Eq(8, m.Active, "active days");
            TestRunner.Eq(4, m.Longest, "longest streak inside the dates");
            TestRunner.Eq(8000000L, m.Fresh, "new tokens");
            TestRunner.Eq(160000000L, m.Total, "the headline includes cached tokens");
            TestRunner.Eq("Oct 12 – Oct 21, 2026", m.Dates, "the dates end today, not at the week's end");
            TestRunner.Check(m.Bars, "little history: bars");
            TestRunner.Check(m.Caption.StartsWith("160M tokens with Claude Code, Oct 12", StringComparison.Ordinal) && m.Caption.Contains("https://github.com/vorgtrom/capsule-notch"), "the caption has the figures and the link");

            TestRunner.Check(ShareCardModel.Build(Store("2026-08-28", 55, i => true), null, Today, En).Bars, "55 days: still bars");
            TestRunner.Check(!ShareCardModel.Build(Store("2026-08-27", 56, i => true), null, Today, En).Bars, "8 weeks: the heatmap");

            // A long streak that began before the window counts only its days inside it.
            ShareCardModel old = ShareCardModel.Build(Store("2025-10-22", 365, i => true), null, Today, En);
            TestRunner.Eq(old.Days, old.Longest, "a streak is cut at the window's first day");
            TestRunner.Eq(old.Heat.Columns[0][0].Day, old.Start, "older history: the window starts at its first week");
            TestRunner.Check(!old.Bars && old.Days > 175 && old.Days <= 182, "26 weeks as a heatmap");
            ShareCardModel rested = ShareCardModel.Build(Store("2025-10-22", 365, i => i < 100 || i > 200), null, Today, En);
            TestRunner.Eq(old.Start, rested.Start, "days off at the window's start still count when there is older history");

            TestRunner.Check(ShareCardModel.Build(new UsageStore { BackfillDone = true }, null, Today, En) == null, "nothing on record: no card");
            TestRunner.Check(ShareCardModel.Build(Store("2024-01-01", 5, i => true), null, Today, En) == null, "nothing in the last 26 weeks: no card");

            foreach (ShareCardModel each in new[] { m, old, ShareCardModel.Build(Store("2026-10-21", 1, i => true), null, Today, En) })
                foreach (bool light in new[] { false, true })
                {
                    CaptureFrame f = ShareCard.Render(each, light, true, En);
                    bool opaque = f.Width == 2400 && f.Height == 1350;
                    for (int i = 3; i < f.Pixels.Length && opaque; i += 4) opaque = f.Pixels[i] == 255;
                    TestRunner.Check(opaque, "the picture is 2400 × 1350 and opaque (" + each.Days + " days, light " + light + ")");
                }
        }

        static void Page()
        {
            UsageStore store = Store("2026-10-12", 10, i => true);
            TestRunner.Eq("200M including cached", UsageModel.Build(store, UsagePeriod.Heat, 0, Today, En, true).WithCached, "the page says the total with cached tokens");
            TestRunner.Eq("", UsageModel.Build(store, UsagePeriod.Heat, 0, Today, En, true).ShareBlocked, "history: Share works");
            TestRunner.Eq("", UsageModel.Build(store, UsagePeriod.Heat, -1, Today, En, true).ShareBlocked, "also from an older page: the card is always the latest weeks");
            TestRunner.Check(UsageModel.Build(new UsageStore { BackfillDone = true }, UsagePeriod.Heat, 0, Today, En, true).ShareBlocked != "", "no history: Share says why not");
            foreach (bool can in new[] { true, false })
            {
                var view = new UsageView();
                int shared = 0;
                view.ShareClicked += delegate { shared++; };
                view.Update(UsageModel.Build(can ? store : new UsageStore { BackfillDone = true }, UsagePeriod.Heat, 0, Today, En, true));
                Border icon = ((DockPanel)view.Children[0]).Children.OfType<Border>().First(b => ((TextBlock)b.Child).Text == "\uE72D");
                icon.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                TestRunner.Eq(can ? 1 : 0, shared, can ? "the Share icon opens the card" : "and does nothing with no history");
            }
            store.BackfillDone = false;
            TestRunner.Check(UsageModel.Build(store, UsagePeriod.Heat, 0, Today, En, true).ShareBlocked != "", "still reading the logs: Share waits");
        }

        static void Buttons()
        {
            ShareCardModel m = ShareCardModel.Build(Store("2026-10-12", 10, i => true), null, Today, En);
            Exception fail = null;
            CaptureFrame copied = null;
            string caption = null;
            var w = new ShareCardWindow(m, En, f => { if (fail != null) throw fail; copied = f; return true; }, f => { if (fail != null) throw fail; return false; }, t => { if (fail != null) throw fail; caption = t; });
            try
            {
                TestRunner.Check(w.ValueBox.IsChecked == false && !w.ValueBox.IsEnabled, "API value is off, and can't be turned on with nothing priced");
                Click(w.CopyButton);
                TestRunner.Check(copied != null && w.StatusText == "Copied the picture.", "Copy image");
                CaptureFrame first = copied;
                w.LightBox.IsChecked = w.LightBox.IsChecked != true;
                w.LightBox.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Click(w.CopyButton);
                TestRunner.Check(!first.Pixels.SequenceEqual(copied.Pixels), "Light card changes what is copied");
                Click(w.CaptionButton);
                TestRunner.Eq(m.Caption, caption, "Copy caption");
                Click(w.SaveButton);
                TestRunner.Eq("", w.StatusText, "a cancelled save says nothing");
                fail = new ExternalException();
                Click(w.CopyButton);
                TestRunner.Eq("The clipboard is busy. Try again.", w.StatusText, "a busy clipboard says so");
                fail = new IOException();
                Click(w.SaveButton);
                TestRunner.Check(w.StatusText.Contains("couldn't be saved"), "a failed save says so");
            }
            finally { w.Close(); }
        }

        static void Click(Button b) { b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }
    }
}
