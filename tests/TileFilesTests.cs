using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Capsule
{
    public static class TileFilesTests
    {
        const long Now = 1798279200000;   // 2026-12-26 10:00 UTC

        public static void Run()
        {
            ReadsATile();
            SaysWhatIsWrong();
            OnlyPlainHttpsLinks();
            TextIsMadeSafe();
            ReadsTheFolder();
            TheSample();
            ChoicesAreKept();
            ALockedFileIsReadLater();
            OneBadFileStopsNothing();
            SwitchedOnFilesComeFirst();
            OnlySwitchedOnTilesShow();
            UnchangedTilesStay();
            WideValuesLeaveRoom();
            ALinkSaysWhereItGoes();
            SettingsListsEveryFile();
        }

        static void ReadsATile()
        {
            TileFile t = TileFile.Parse("golf", "{\"capsule_tile\":1,\"title\":\"Golf\",\"by\":\"Alex\",\"note\":\"Resets on Sunday\",\"updated\":\"2026-12-26T09:00:00Z\",\"later\":{},"
                + "\"rows\":[{\"text\":\"Handicap\",\"value\":18.25},{\"text\":\"Range\",\"value\":\"3 of 5\",\"bar\":160,\"color\":\"green\"},{\"text\":\"x\",\"bar\":-4,\"color\":\"amber\"},7,{},{\"value\":\"alone\"}]}");
            TestRunner.Check(t.Problem == "" && t.Title == "Golf" && t.By == "Alex" && t.Note == "Resets on Sunday", "title, author and note");
            TestRunner.Eq(Now - 60 * 60 * 1000, t.UpdatedMs, "when it was updated");
            TestRunner.Eq(4, t.Rows.Count, "rows that aren't rows, or are empty, are left out");
            TestRunner.Check(t.Rows[0].Value == "18.25" && !t.Rows[0].Bar.HasValue, "a number as a value");
            TestRunner.Check(t.Rows[1].Bar == 100 && t.Rows[1].Color == Palette.Green, "a bar stops at full");
            TestRunner.Check(t.Rows[2].Bar == 0 && t.Rows[2].Color == Palette.Secondary, "and at empty; amber is Capsule's own, so it's grey");
            string many = "{\"capsule_tile\":1,\"title\":\"Many\",\"rows\":[" + string.Join(",", Enumerable.Repeat("{\"text\":\"a\"}", 50)) + "]}";
            TestRunner.Eq(TileFile.MaxRows, TileFile.Parse("many", many).Rows.Count, "no more than eight rows");
        }

        static void SaysWhatIsWrong()
        {
            foreach (string text in new[] { null, "", "{", "[]", "7", "{\"title\":\"No version\"}", "{\"capsule_tile\":2,\"title\":\"Later\"}", "{\"capsule_tile\":1}", "{\"capsule_tile\":1,\"title\":\" \\u200b \"}", "{\"capsule_tile\":\"1\",\"title\":\"Text\"}" })
            {
                TileFile t = TileFile.Parse("bad", text);
                TestRunner.Check(t.Problem != "" && t.Rows.Count == 0 && t.Title == "bad", "not a tile: " + text);
            }
            TestRunner.Check(TileFile.Parse("bad", "{\"capsule_tile\":2,\"title\":\"Later\"}").Problem.Contains("newer"), "a later format asks for a newer Capsule");
            TestRunner.Check(TileFile.Parse("odd", "{\"capsule_tile\":1,\"title\":\"Odd\",\"rows\":{\"text\":1},\"by\":[],\"updated\":5}").Problem == "", "a field of the wrong kind is only left out");
        }

        static void OnlyPlainHttpsLinks()
        {
            foreach (string bad in new[] { "http://example.com", "file:///C:/Windows/System32/calc.exe", "claude://code/new?q=x", "codex://x", "javascript:alert(1)", "ms-settings:", "\\\\server\\share",
                "C:\\Windows\\notepad.exe", "https://bank.com@evil.com/", "https://127.0.0.1/", "https://[::1]/", "example.com", "", "https://example.com/" + new string('a', 600) })
                TestRunner.Check(TileFile.SafeLink(bad) == null, "not opened: " + bad);
            TestRunner.Eq("https://example.com/a?b=1", TileFile.SafeLink("https://example.com/a?b=1").AbsoluteUri, "an ordinary https link is");
            TileFile t = TileFile.Parse("links", "{\"capsule_tile\":1,\"title\":\"L\",\"rows\":[{\"text\":\"claude.ai\",\"link\":\"https://\\u0441laude.ai/\"},{\"text\":\"run\",\"link\":\"file:///c:/x.exe\"}]}");
            TestRunner.Check(t.Rows[0].Host.StartsWith("xn--") || t.Rows[0].Link == "", "a look-alike letter in a site's name shows, or the link is refused: " + t.Rows[0].Host);
            foreach (string bad in new[] { "https://\u0378.com/", "https://xn--\u0441.com/", "https://stra\u00DFe.de/", "https://a\u200Db.com/", "https://i\u037Eh.com/", "https://@evil.com/" })
                TestRunner.Check(TileFile.SafeLink(bad) == null, "a name that is broken, or that browsers read differently, isn't opened: " + bad);
            string wide = "https://example.com/" + new string('\u3042', 60);
            TestRunner.Check(TileFile.SafeLink(wide) == null, "too long once written out: refused at once, not when it's clicked");
            Uri city = TileFile.SafeLink("https://m\u00FCnchen.de:8443/a?b=1#c");
            TestRunner.Check(city != null && city.AbsoluteUri == "https://xn--mnchen-3ya.de:8443/a?b=1#c", "the browser gets the very name that is shown");
            TestRunner.Check(t.Rows[1].Link == "" && t.Rows[1].Text == "run", "a row with a refused link is plain text");
        }

        static void TextIsMadeSafe()
        {
            TestRunner.Eq("a b c", TileFile.Clean(" a\r\n\tb \0c ", 40), "one line, without control characters");
            TestRunner.Eq("exe.txt", TileFile.Clean("\u202Eexe\u200B.txt\u2069", 40), "without the marks that reverse or hide text");
            TestRunner.Eq("abcd\u2026", TileFile.Clean("abcdefgh", 5), "cut to its length");
            TestRunner.Eq("abc\u2026", TileFile.Clean("abc\U0001F600defgh", 5), "never through the middle of an emoji");
            TestRunner.Eq("", TileFile.Clean(new object[0], 5), "only text and numbers");
            TestRunner.Eq("a\u0301\u0323\u0336\u0489b\u0301", TileFile.Clean("a\u0301\u0323\u0336\u0489\u20DDb\u0301", 40), "no pile of accents on a letter");
            TestRunner.Eq("a\u0301\u0323\u0336\u0489", TileFile.Clean("a\u0301\u0323\u200B\u0336\u0489\u0001\u20DD\u200B\u0301", 40), "nor one split by marks that are left out");
            foreach (string word in new[] { "\u1010\u102D\u102F\u1037", "\u101C\u103B\u103E\u102D\u102F\u1037", "\u092A\u0922\u093C\u0942\u0901" })
                TestRunner.Eq(word, TileFile.Clean(word, 40), "a Burmese or Hindi word keeps its marks");
        }

        static void ReadsTheFolder()
        {
            string dir = Path.Combine(TestRunner.NewTempDir(), "tiles");
            var folder = new TileFolder(dir);
            TestRunner.Eq(0, folder.Read(Now).Count, "no folder yet: no tiles");
            TestRunner.Check(!Directory.Exists(dir), "and looking doesn't make one");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "b.json"), "{\"capsule_tile\":1,\"title\":\"B\"}");
            File.WriteAllText(Path.Combine(dir, "A.json"), "{\"capsule_tile\":1,\"title\":\"A\"}");
            File.WriteAllText(Path.Combine(dir, "not a name.json"), "{\"capsule_tile\":1,\"title\":\"C\"}");
            File.WriteAllText(Path.Combine(dir, "d.jsonx"), "{\"capsule_tile\":1,\"title\":\"D\"}");
            File.WriteAllText(Path.Combine(dir, "e.dll"), "x");
            File.WriteAllText(Path.Combine(dir, "big.json"), "{\"capsule_tile\":1,\"title\":\"Big\"," + new string(' ', TileFolder.MaxBytes) + "\"by\":\"x\"}");
            TestRunner.Eq(0, folder.Read(Now + 100).Count, "not read again at once");
            List<TileFile> read = folder.Read(Now + 5000);
            TestRunner.Eq("a,b,big,not a name", string.Join(",", read.Select(t => t.Id).OrderBy(i => i)), "the .json files");
            TestRunner.Check(read.Find(t => t.Id == "not a name").Problem.Contains("Rename"), "one with a name that can't be used says so");
            TestRunner.Check(read.Find(t => t.Id == "big").Problem.Contains("32 KB"), "a file that is too big isn't read");
            TileFile a = read.Find(t => t.Id == "a");
            TestRunner.Check(ReferenceEquals(a, folder.Read(Now + 10000).Find(t => t.Id == "a")), "an unchanged file isn't read again");
            File.WriteAllText(Path.Combine(dir, "A.json"), "{\"capsule_tile\":1,\"title\":\"A, changed\"}");
            TestRunner.Eq("A, changed", folder.Read(Now + 15000).Find(t => t.Id == "a").Title, "a changed one is");
            File.Delete(Path.Combine(dir, "A.json"));
            TestRunner.Check(!folder.Read(Now + 20000).Exists(t => t.Id == "a"), "and a deleted one is gone");
            for (int i = 0; i < 30; i++) File.WriteAllText(Path.Combine(dir, "many" + i + ".json"), "{\"capsule_tile\":1,\"title\":\"M\"}");
            TestRunner.Eq(TileFolder.MaxFiles, folder.Read(Now + 25000).Count, "no more than twenty files");
        }

        static string NewFolder()
        {
            string dir = Path.Combine(TestRunner.NewTempDir(), "tiles");
            Directory.CreateDirectory(dir);
            return dir;
        }

        static void ALockedFileIsReadLater()
        {
            string dir = NewFolder(), path = Path.Combine(dir, "golf.json");
            File.WriteAllText(path, "{\"capsule_tile\":1,\"title\":\"Golf\"}");
            var folder = new TileFolder(dir);
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
                TestRunner.Check(folder.Read(Now)[0].Problem.Contains("Another program"), "a file another program holds says so");
            TestRunner.Eq("", folder.Read(Now + 5000)[0].Problem, "and is read once it's free, though it didn't change");
        }

        static void OneBadFileStopsNothing()
        {
            string dir = NewFolder();
            File.WriteAllText(Path.Combine(dir, "good.json"), "{\"capsule_tile\":1,\"title\":\"Good\"}");
            File.WriteAllText(Path.Combine(dir, "odd.json"), "{\"capsule_tile\":1,\"title\":\"Odd\",\"rows\":[{\"text\":\"x\",\"link\":\"https://\\u0378.com/\"}]}");
            List<TileFile> read = new TileFolder(dir).Read(Now);
            TestRunner.Check(read.Count == 2 && read[0].Title == "Good" && read[1].Rows[0].Link == "", "a link .NET can't read leaves its row as text, and the rest as it was");
        }

        static void SwitchedOnFilesComeFirst()
        {
            string dir = NewFolder();
            for (int i = 0; i < 25; i++) File.WriteAllText(Path.Combine(dir, "a" + i + ".json"), "{\"capsule_tile\":1,\"title\":\"A\"}");
            File.WriteAllText(Path.Combine(dir, "zed.json"), "{\"capsule_tile\":1,\"title\":\"Zed\"}");
            var folder = new TileFolder(dir);
            List<TileFile> read = folder.Read(Now, false, new[] { "zed" });
            TestRunner.Check(read.Count == TileFolder.MaxFiles && read.Last().Id == "zed", "one you switched on is never crowded out");
            TestRunner.Eq(6, folder.Left, "and the rest are counted");
            PanelModel m = Sample("golf");
            m.TileFiles.Left = 6;
            var view = new PanelView();
            view.Update(m);
            view.ShowSettings(false, "", HotkeyText.Default);
            view.ShowEverySetting();
            Lay(view);
            TestRunner.Check(Find(view, "Capsule reads up to 20 tile files. Not read: 6") != null, "which Settings says");
        }

        static void UnchangedTilesStay()
        {
            var view = new PanelView();
            PanelModel m = Sample("golf", "broken");
            view.Update(m);
            view.SelectTab("tiles");
            Lay(view);
            Border link = Named(view, "Your bank, opens evil.example");
            m.TileFiles.Now += 60 * 60 * 1000;
            m.TileFiles.Files[1] = TileFile.Parse("broken", "{\"capsule_tile\":1,\"title\":\"Mended\"}");
            view.Update(m);
            Lay(view);
            TestRunner.Check(link != null && link == Named(view, "Your bank, opens evil.example"), "a tile whose file didn't change isn't drawn again, so the keyboard stays on its link");
            TestRunner.Check(Find(view, "By Alex \u00B7 Updated 2 hr ago") != null, "but its age moves on");
            TestRunner.Check(Find(view, "Mended") != null && Find(view, "This file isn't readable JSON") == null, "and one that changed is");
            m.TileFiles.Files.Insert(0, TileFile.Parse("first", "{\"capsule_tile\":1,\"title\":\"First\"}"));
            m.TileFiles.On.Add("first");
            m.TileFiles.On.Remove("broken");
            view.Update(m);
            Lay(view);
            TestRunner.Check(Find(view, "First") != null && Named(view, "Your bank, opens evil.example") != null && Find(view, "Mended") == null, "and one can come and another go");
            Border before = Named(view, "Your bank, opens evil.example");
            try
            {
                Theme.Use(Theme.For(true, false));
                view.Update(m);
                Lay(view);
                Border after = Named(view, "Your bank, opens evil.example");
                TestRunner.Check(after != null && after != before, "a new theme draws them all again, in its colours");
            }
            finally { Theme.Use(Theme.For(false, false)); }
        }

        static void WideValuesLeaveRoom()
        {
            var view = new PanelView();
            PanelModel m = Sample("wide");
            m.TileFiles.Files.Add(TileFile.Parse("wide", "{\"capsule_tile\":1,\"title\":\"Wide\",\"rows\":[{\"text\":\"Some ordinary words\",\"value\":\"" + new string('W', 24) + "\"}]}"));
            view.Update(m);
            view.SelectTab("tiles");
            Lay(view);
            TextBlock words = Find(view, "Some ordinary words");
            TestRunner.Check(words != null && words.ActualWidth > 80 && words.ActualHeight < 60, "a wide value leaves the text beside it room");
        }

        static void TheSample()
        {
            string shipped = File.ReadAllText(Path.Combine(TestRunner.RepoRoot(), "samples", "tiles", "sample.json")).Replace("\r\n", "\n");
            TestRunner.Eq(shipped, TileFolder.Sample, "Settings adds the sample that is in the repository");
            TileFile t = TileFile.Parse("sample", TileFolder.Sample);
            TestRunner.Check(t.Problem == "" && t.Rows.Count == 3 && t.Rows[2].Host == "github.com" && t.Rows[1].Bar == 60, "and it is a good tile");
            string dir = Path.Combine(TestRunner.NewTempDir(), "tiles");
            var folder = new TileFolder(dir);
            TestRunner.Check(folder.AddSample() && folder.Read(Now).Count == 1, "it makes the folder");
            File.WriteAllText(Path.Combine(dir, "sample.json"), "{\"capsule_tile\":1,\"title\":\"Mine\"}");
            TestRunner.Check(folder.AddSample() && folder.Read(Now, true)[0].Title == "Mine", "one you changed isn't written over");
        }

        static void ChoicesAreKept()
        {
            string file = Path.Combine(TestRunner.NewTempDir(), "config.json");
            var c = new Config();
            TestRunner.Eq(0, c.TileFiles.Count, "every tile file starts off");
            c.TileFiles.Add("golf");
            c.TileFiles.Add("books");
            c.Save(file);
            TestRunner.Check(Config.Load(file).TileFiles.SetEquals(new[] { "golf", "books" }), "the ones switched on stay on after a restart");
            File.WriteAllText(file, "{\"tile_files\":[\"golf\",7,\"../x\",\"\"]}");
            TestRunner.Eq("golf", string.Join(",", Config.Load(file).TileFiles), "only names count");
        }

        static PanelModel Sample(params string[] on)
        {
            var m = new PanelModel { Ideas = new IdeasTile(), Sessions = new SessionsTile { Hint = "No active sessions" }, TileFiles = new TileFilesModel { Now = Now, On = new HashSet<string>(on) } };
            m.TileFiles.Files.Add(TileFile.Parse("golf", "{\"capsule_tile\":1,\"title\":\"Golf\",\"by\":\"Alex\",\"updated\":\"2026-12-26T09:00:00Z\",\"rows\":[{\"text\":\"Handicap\",\"value\":\"18.2\"},{\"text\":\"Your bank\",\"link\":\"https://evil.example/login\"}]}"));
            m.TileFiles.Files.Add(TileFile.Parse("broken", "{"));
            return m;
        }

        static void OnlySwitchedOnTilesShow()
        {
            var view = new PanelView();
            view.Update(Sample());
            view.SelectTab("tiles");
            Lay(view);
            TestRunner.Check(view.Tab == PanelView.HomeTab && Find(view, "Golf") == null, "a file that is off shows nowhere, and there's no Tiles tab");
            view.Update(Sample("golf", "gone"));
            view.SelectTab("tiles");
            Lay(view);
            TestRunner.Check(view.Tab == "tiles" && Find(view, "Golf") != null && Walk(view, e => e is TextBlock && AutomationProperties.GetName(e) == "18.2") != null, "switched on, it has the Tiles tab");
            TestRunner.Check(Find(view, "golf.json") != null, "and names its file, in Capsule's words");
            TestRunner.Check(Find(view, "By Alex \u00B7 Updated 1 hr ago") != null, "with its author and its age");
            TextBlock lead = (TextBlock)Walk(view, e => e is TextBlock && AutomationProperties.GetName(e) == "18.2");
            TestRunner.Check(lead != null && lead.FontSize > 20, "its first number leads, drawn large");
            view.SelectTab(PanelView.HomeTab);
            Lay(view);
            TestRunner.Check(Find(view, "Golf") == null, "never on Home");
            view.SelectTab("tiles");
            view.Update(Sample("broken"));
            Lay(view);
            TestRunner.Check(Find(view, "This file isn't readable JSON") != null, "one that broke since says so");
            PanelModel every = Sample("golf");
            every.Calendar = new CalendarTile();
            every.Weather = new WeatherTile();
            every.Music = new MusicSnapshot();
            every.Focus = new FocusTile();
            every.Clipboard = new ClipboardTile();
            view.Update(every);
            Lay(view);
            double right = 0;
            foreach (string[] t in PanelView.Tabs)
            {
                Border b = Named(view, t[2] + " tab");
                TestRunner.Check(b != null, "a tab for " + t[2]);
                if (b != null) right = Math.Max(right, b.TranslatePoint(new Point(b.ActualWidth, 0), view).X);
            }
            TestRunner.Check(right <= PanelView.PanelWidth - PanelView.Pad + 0.5, "every tab at once fits across the panel: " + right);
            view.Update(new PanelModel { Ideas = new IdeasTile() });
            TestRunner.Eq(PanelView.HomeTab, view.Tab, "with none left, back to Home");
        }

        static void ALinkSaysWhereItGoes()
        {
            var view = new PanelView();
            view.Update(Sample("golf"));
            view.SelectTab("tiles");
            Lay(view);
            TestRunner.Check(Find(view, "Opens evil.example") != null, "the site it really opens is written under it");
            TileFileRow opened = null;
            view.TileLinkClicked += r => opened = r;
            Border link = Named(view, "Your bank, opens evil.example");
            TestRunner.Check(link != null, "for screen readers too");
            Click(link);
            TestRunner.Check(opened != null && opened.Link == "https://evil.example/login", "a click asks for that address");
        }

        static void SettingsListsEveryFile()
        {
            var view = new PanelView();
            view.Update(Sample("golf"));
            view.ShowSettings(false, "", HotkeyText.Default);
            view.ShowEverySetting();
            view.Relayout();
            Lay(view);
            string id = null;
            bool? on = null;
            view.TileFileToggled += (i, now) => { id = i; on = now; };
            Click(Named(view, "Golf (golf.json), on"));
            TestRunner.Check(id == "golf" && on == false, "its switch turns it off");
            id = null;
            Border broken = Named(view, "broken.json, off");
            TestRunner.Check(broken != null && Find(view, "This file isn't readable JSON") != null, "a broken file is listed, with why");
            Click(broken);
            TestRunner.Check(id == null, "and can't be switched on");
            TestRunner.Check(Find(view, "1 on") != null, "the line says how many are on");
            bool sample = false, folder = false;
            view.SampleTileClicked += () => sample = true;
            view.TilesFolderClicked += () => folder = true;
            Click(Named(view, "Add a sample"));
            Click(Named(view, "Open the folder"));
            TestRunner.Check(sample && folder, "the sample and the folder are one click away");
        }

        static void Click(UIElement e)
        {
            if (e != null) e.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
        }

        static void Lay(PanelView view)
        {
            view.Relayout();
            view.Arrange(new Rect(view.DesiredSize));
            view.UpdateLayout();
        }

        static TextBlock Find(DependencyObject root, string text) { return (TextBlock)Walk(root, e => e is TextBlock && ((TextBlock)e).Text == text); }

        static Border Named(DependencyObject root, string name) { return (Border)Walk(root, e => e is Border && AutomationProperties.GetName(e) == name); }

        // Only what is shown: nothing inside a hidden element counts.
        static DependencyObject Walk(DependencyObject root, Predicate<DependencyObject> wanted)
        {
            var e = root as UIElement;
            if (e != null && e.Visibility != Visibility.Visible) return null;
            if (wanted(root)) return root;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                DependencyObject found = Walk(VisualTreeHelper.GetChild(root, i), wanted);
                if (found != null) return found;
            }
            return null;
        }
    }
}
