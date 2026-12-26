using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Capsule
{
    public static class PanelViewTests
    {
        const long Now = 1790690940000;
        static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");

        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hWnd);

        public static void Run()
        {
            SizesThePanel();
            TilesShowTheirModels();
            UsageTextFitsBothTiles();
            ClipboardCopyFeedback();
            SignInReplacesTheNumbers();
            IdeasBoxSurvivesUpdates();
            AskClaudeBox();
            AnIdeaGoesToTheAskBox();
            PastedParagraphsAreJoined();
            SettingsShowWhatIsSaved();
            TheSecretBoxIsWriteOnly();
            SaveKeepsAPastedSecretUntilItIsKept();
            SaveButtonKeepsItsSize();
            ShortcutBoxTakesKeysDirectly();
            ShowsTheRefreshIcon();
            ShowsTheSettingsIcons();
            SurvivesBeingClosed();
            GrowsFromInsideItsWindow();
            DiskNoteIsAmberEvenBeforeSetup();
            SettingsPages();
            SessionsFold();
            SessionReviewQueue();
            PagesScrollInsideTheWorkArea();
            SettingsAndFormsKeepThePanelOpen();
            PanelOpeningPreference();
            WeatherTileFollowsSettings();
        }

        static void WeatherTileFollowsSettings()
        {
            var view = new PanelView();
            var model = Sample(5);
            model.Calendar = new CalendarTile();
            view.SelectTab("weather");
            view.Update(model);
            Lay(view);
            TestRunner.Check(!HasText(view, "Weather") && view.Tab == PanelView.HomeTab, "the weather tile is hidden without a saved place");

            WeatherForecast forecast = WeatherApi.Forecast(TestRunner.Fixture("weather-forecast.json"), "celsius");
            model.Weather = new WeatherTile { Place = "Zürich", Forecast = forecast, UpdatedAt = Now };
            view.Update(model);
            Lay(view);
            TestRunner.Check(view.Tab == "weather" && !HasText(view, "Calendar") && !HasText(view, "Claude"), "Weather has a tab to itself");
            TestRunner.Check(HasText(view, "Zürich") && HasText(view, "4°C"), "Weather displays the selected place and temperature");
            TestRunner.Check(!HasText(view, "19%") && HasText(view, "20%"), "Weather shows rain chance only from twenty percent");
            TextBlock hourHeading = FindText(view, "Next 6 hours");
            var forecastRows = (StackPanel)hourHeading.Parent;
            var hours = (System.Windows.Controls.Primitives.UniformGrid)forecastRows.Children[forecastRows.Children.IndexOf(hourHeading) + 1];
            var nightGlyph = (TextBlock)((StackPanel)hours.Children[0]).Children[1];
            TestRunner.Eq(WeatherCondition.For(0, false).Glyph, nightGlyph.Text, "the first clear hour shows the moon at night");

            var tile = (StackPanel)((DockPanel)FindText(view, "Weather").Parent).Parent;
            var attribution = (TextBlock)tile.Children[tile.Children.Count - 1];
            var link = attribution.Inlines.LastInline as Hyperlink;
            var credit = link != null ? link.Inlines.FirstInline as Run : null;
            TestRunner.Check(credit != null && credit.Text == "Weather data by Open-Meteo.com" &&
                link.NavigateUri.AbsoluteUri == "https://open-meteo.com/", "Weather credits and links to its provider");

            model.PanelHome = "weather";
            view.SelectTab(PanelView.HomeTab);
            view.Update(model);
            view.SelectStartTab();
            Lay(view);
            TestRunner.Eq("weather", view.Tab, "the panel can open on Weather");
            model.Weather = null;
            view.Update(model);
            Lay(view);
            TestRunner.Check(!HasText(view, "Weather") && view.Tab == PanelView.HomeTab && HasText(view, "Claude"),
                "turning Weather off hides the tile and falls back to Home");
        }

        static void PanelOpeningPreference()
        {
            string file = System.IO.Path.Combine(TestRunner.NewTempDir(), "config.json");
            System.IO.File.WriteAllText(file, "{}");
            TestRunner.Eq("default", Config.Load(file).PanelHome, "an older config keeps the default panel order");
            var config = new Config { PanelHome = "calendar" };
            TestRunner.Check(config.Save(file), "save the panel opening preference");
            TestRunner.Eq("calendar", Config.Load(file).PanelHome, "the panel preference survives restart");
            System.IO.File.WriteAllText(file, "{\"panel_home\":\"unknown\"}");
            TestRunner.Eq("default", Config.Load(file).PanelHome, "an unknown panel section uses default order");

            var view = new PanelView();
            var model = Sample(5);
            model.PanelHome = "calendar";
            model.Calendar = new CalendarTile();
            model.Clipboard = new ClipboardTile();
            view.Update(model);
            view.SelectStartTab();
            Lay(view);
            TestRunner.Check(view.Tab == "calendar" && HasText(view, "Calendar") && !HasText(view, "Claude"), "the panel opens on the Calendar tab when set");
            view.SelectTab(PanelView.HomeTab);
            Lay(view);
            TestRunner.Near(Position(view, "Claude").Y, Position(view, "Codex").Y, "the usage tiles stay paired on Home");
            TestRunner.Check(Position(view, "Claude").Y < Position(view, "Sessions").Y && !HasText(view, "Calendar"), "Home has the usage tiles and sessions, and nothing else");
            model.Calendar = null;
            view.Update(model);
            view.SelectStartTab();
            Lay(view);
            TestRunner.Eq(PanelView.HomeTab, view.Tab, "with no calendar, it opens on Home");
            model.PanelHome = "clipboard";
            view.Update(model);
            view.SelectStartTab();
            Lay(view);
            TestRunner.Check(view.Tab == "clipboard" && HasText(view, "Clipboard"), "it can open on Clipboard");
            view.UpdateClipboard(null);
            Lay(view);
            TestRunner.Check(view.Tab == PanelView.HomeTab && HasText(view, "Claude"), "turning clipboard history off falls back to Home at once");
            foreach (string[] t in PanelView.Tabs)
                TestRunner.Check(t[1].Length == 1 && t[1][0] >= (char)0xE000 && t[1][0] <= (char)0xF8FF, t[2] + " tab icon is one icon-font character");

            view.SelectTab(PanelView.HomeTab);
            view.ConstrainHeight(190);
            Lay(view);
            ScrollViewer scroll = ScrollOf(view);
            scroll.ScrollToBottom();
            view.UpdateLayout();
            TestRunner.Check(scroll.VerticalOffset > 0, "the board was scrolled");
            view.ScrollBoardToTop();
            view.UpdateLayout();
            TestRunner.Near(0, scroll.VerticalOffset, "an ordinary open returns to the top");
            view.FocusIdeas();
            view.UpdateLayout();
            TestRunner.Check(view.Tab == "ideas", "the Ideas shortcut opens the Ideas tab");
        }

        static Point Position(PanelView view, string text)
        {
            return FindText(view, text).TranslatePoint(new Point(), view);
        }

        static ScrollViewer ScrollOf(DependencyObject root)
        {
            var element = root as UIElement;
            if (element != null && element.Visibility != Visibility.Visible) return null;
            if (root is ScrollViewer) return (ScrollViewer)root;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                ScrollViewer found = ScrollOf(VisualTreeHelper.GetChild(root, i));
                if (found != null) return found;
            }
            return null;
        }

        static void CheckScroll(PanelView view, double height, string title)
        {
            view.ConstrainHeight(height);
            view.Relayout();
            Lay(view);
            TestRunner.Check(view.DesiredSize.Height <= height + 2 * PanelView.ShadowMargin + 0.5, "the page fits the monitor's work area");
            TestRunner.Near(view.DesiredSize.Height - 2 * PanelView.ShadowMargin, view.Outline.Bounds.Height, "glass fits the viewport, not the hidden content");
            foreach (UIElement page in view.Children)
                if (!(page is GlassSurface) && page.Visibility == Visibility.Visible)
                    TestRunner.Check(page.Clip != null && !page.Clip.FillContains(new Point(PanelView.PanelWidth - 1, view.Outline.Bounds.Height - 1)), "content and scrollbars stay inside the rounded glass corners");
            ScrollViewer scroll = ScrollOf(view);
            TestRunner.Check(scroll != null && scroll.ScrollableHeight > 0, "the overflowing page scrolls");
            var bar = (System.Windows.Controls.Primitives.ScrollBar)scroll.Template.FindName("PART_VerticalScrollBar", scroll);
            TestRunner.Near(ScrollBars.Size, bar.ActualWidth, "with Capsule's thin scroll bar");
            TestRunner.Check(bar.Track != null && bar.Track.Thumb.ActualHeight >= 24, "whose thumb is long enough to grab");
            TestRunner.Near(scroll.ActualWidth, scroll.ViewportWidth, "and which takes no room from the page");
            TextBlock header = FindText(view, title);
            double top = header.TranslatePoint(new Point(), view).Y;
            scroll.ScrollToBottom();
            view.UpdateLayout();
            TestRunner.Check(scroll.VerticalOffset > 0, "the bottom can be reached");
            TestRunner.Near(top, header.TranslatePoint(new Point(), view).Y, "the header stays fixed while the body scrolls");
        }

        static void PagesScrollInsideTheWorkArea()
        {
            var view = new PanelView();
            view.Update(Sample(5));
            foreach (double height in new[] { 320.0, 240.0, 192.0 }) CheckScroll(view, height, "Capsule");
            view.ShowSettings(false, "", "Ctrl+Alt+N");
            view.ShowEverySetting();
            view.ShowGoogle(new GoogleSettings { ClientId = "synthetic-client" });
            CheckScroll(view, 320, "Settings");
            view.ClientIdBox.Text = "unfinished-client";
            view.ClientSecretBox.Password = "synthetic-secret";
            view.ConstrainHeight(240);
            view.Relayout();
            Lay(view);
            TestRunner.Check(view.ClientIdBox.Text == "unfinished-client" && view.ClientSecretBox.Password == "synthetic-secret", "resizing keeps unfinished settings in memory");
            MonthModel month = CalendarMonth.Build(2026, 10, new DateTime(2026, 10, 6), CalendarDayTests.Fixture(), new List<GoogleTask>(), CalendarDayTests.At(10, 6, 8, 0), CalendarDayTests.Zone, En);
            view.ShowBoard();
            OnCalendar(view);
            view.ShowMonth(month);
            view.ConstrainHeight(240);
            view.Relayout();
            Lay(view);
            TestRunner.Check(view.DesiredSize.Height <= 280.5 && ScrollOf(view).ScrollableHeight > 0, "the month page also scrolls within the work area");
        }

        static void OnCalendar(PanelView view)
        {
            PanelModel model = Sample(0);
            model.Calendar = new CalendarTile { CanOpenMonth = true };
            view.Update(model);
            view.SelectTab("calendar");
        }

        static void SettingsAndFormsKeepThePanelOpen()
        {
            var view = new PanelView();
            view.Update(Sample(0));
            TestRunner.Check(!view.KeepOpenOnDeactivate, "the normal board still dismisses on an app switch");
            view.ShowSettings(false, "", "Ctrl+Alt+N");
            view.ShowEverySetting();
            TestRunner.Check(view.KeepOpenOnDeactivate, "settings remain open while copying values from another app");
            view.ShowBoard();
            TestRunner.Check(!view.KeepOpenOnDeactivate, "Back restores normal dismissal");
            MonthModel month = CalendarMonth.Build(2026, 10, new DateTime(2026, 10, 6), CalendarDayTests.Fixture(), new List<GoogleTask>(), CalendarDayTests.At(10, 6, 8, 0), CalendarDayTests.Zone, En);
            month.CanAdd = true;
            month.Calendars.Add(new CalendarChoice { Id = "synthetic", Name = "Synthetic" });
            OnCalendar(view);
            view.ShowMonth(month);
            Lay(view);
            TestRunner.Check(!view.KeepOpenOnDeactivate, "a month with no open form remains transient");
            Click(Holder(view, "+ Add event"));
            TestRunner.Check(view.Month.FormOpen && view.KeepOpenOnDeactivate, "an open event form survives an app switch");
            view.Month.TitleBox.Text = "unfinished event";
            view.ShowMonth(month);
            TestRunner.Eq("unfinished event", view.Month.TitleBox.Text, "an update keeps the unfinished form");
            view.Month.HandleKey(Key.Escape, view.Month.TitleBox);
            TestRunner.Check(!view.KeepOpenOnDeactivate, "cancelling the form restores dismissal");
        }

        // Polish spec §4.3: what the Ideas tile says about the disk is amber, also while Notion isn't set up and the setup
        // hint beside it is grey.
        static void DiskNoteIsAmberEvenBeforeSetup()
        {
            PanelModel m = Sample(0);
            m.Ideas = new IdeasTile { Configured = false, Waiting = 1, Note = "Set up Notion to send ideas there.", DiskNote = "Couldn't save to disk yet. Retrying." };
            var view = new PanelView();
            view.SelectTab("ideas");
            view.Update(m);
            Lay(view);
            TextBlock disk = FindText(view, "Couldn't save to disk yet. Retrying.");
            TextBlock setup = FindText(view, "Set up Notion to send ideas there.");
            TestRunner.Check(disk != null && ((SolidColorBrush)disk.Foreground).Color == NotchView.Brush(Palette.Amber).Color, "the note about the disk is amber, though Notion isn't set up");
            TestRunner.Check(setup != null && ((SolidColorBrush)setup.Foreground).Color == NotchView.Brush(Palette.Secondary).Color, "while the setup hint stays grey");
        }

        // Finished sessions fold into one line that opens on a click; a waiting one asks for its request.
        static void SessionsFold()
        {
            var view = new PanelView();
            PanelModel m = Sample(0);
            m.Sessions = new SessionsTile();
            m.Sessions.Rows.Add(new SessionRow { SessionId = "a", State = States.Waiting, Project = "web", Right = "Review ›", Line = "Asked you a question" });
            m.Sessions.Rows.Add(new SessionRow { SessionId = "b", State = States.Done, Project = "docs", Right = "4 min ago" });
            m.Sessions.Rows.Add(new SessionRow { SessionId = "c", State = States.Done, Project = "api", Right = "9 min ago" });
            view.Update(m);
            Lay(view);
            TestRunner.Check(HasText(view, "2 finished · docs, api") && !HasText(view, "4 min ago"), "finished sessions fold into one line");
            string clicked = null;
            view.SessionClicked += row => clicked = row.SessionId;
            Click(CalendarViewTests.NamedFor(view, "web, Review ›"));
            TestRunner.Eq("a", clicked, "a waiting session asks for its request");
            Click(CalendarViewTests.NamedFor(view, "2 finished sessions"));
            Lay(view);
            TestRunner.Check(HasText(view, "4 min ago") && HasText(view, "9 min ago"), "the line opens to show them");
            Click(CalendarViewTests.NamedFor(view, "docs, 4 min ago"));
            TestRunner.Eq("b", clicked, "a finished session opens too");
        }

        static void SessionReviewQueue()
        {
            foreach (string provider in new[] { "claude", "codex" })
            {
                var claude = new PromptBroker(() => false);
                var codex = new PromptBroker(() => false);
                PromptBroker broker = provider == "claude" ? claude : codex;
                var first = broker.Arrive(new PromptRequest { Provider = provider, SessionId = "a" }, null, Now);
                var second = broker.Arrive(new PromptRequest { Provider = provider, SessionId = "b" }, null, Now + 1);
                var a = new SessionRow { Provider = provider, SessionId = "a", State = States.Waiting, Project = "First" };
                var b = new SessionRow { Provider = provider, SessionId = "b", State = States.Waiting, Project = "Second" };
                a.BindReview(broker);
                b.BindReview(broker);
                var view = new PanelView();
                PanelModel m = Sample(0);
                m.Sessions = new SessionsTile { Rows = new List<SessionRow> { b, a } };
                view.Update(m);
                Lay(view);
                SessionRow clicked = null;
                view.SessionClicked += row => clicked = row;
                var queued = CalendarViewTests.NamedFor(view, "Second, Queued");
                TestRunner.Check(queued != null && b.Review == null, provider + " marks the newer request queued");
                Click(queued);
                TestRunner.Check(clicked == null, "queued row cannot open another session's request");
                Click(CalendarViewTests.NamedFor(view, "First, Review \u203A"));
                TestRunner.Check(clicked == a && a.Review != null && NeedsYouTile.Review(a.Review, claude, codex, Now + 2) == first,
                    "Review targets the displayed provider and request");
                broker.Gone(first.Id);
                TestRunner.Check(a.Review != null && NeedsYouTile.Review(a.Review, claude, codex, Now + 3) == null,
                    "a stale session click cannot open the next request");
                b.BindReview(broker);
                view.Update(m);
                Lay(view);
                Click(CalendarViewTests.NamedFor(view, "Second, Review \u203A"));
                TestRunner.Check(clicked == b && b.Review != null && NeedsYouTile.Review(b.Review, claude, codex, Now + 4) == second,
                    "the queued session becomes reviewable in turn");
            }
        }

        // Settings in three pages: General first; each service on Connections is one line with how it stands.
        static void SettingsPages()
        {
            var view = new PanelView();
            view.Update(Sample(2));
            view.ShowRings(new Config());
            view.ShowSettings(true, NotionTests.Db, "Ctrl+Alt+N");
            view.ShowGitHubSettings("owner/repo");
            Lay(view);
            TestRunner.Check(view.SettingsPage == "general" && HasText(view, "Slim capsule") && HasText(view, "Start with Windows") && !HasText(view, "Notion secret"), "Settings open on General, without the services");
            view.ShowSettingsPage("connections");
            Lay(view);
            TestRunner.Check(HasText(view, "Google Calendar") && HasText(view, "owner/repo") && HasText(view, "Connected") && !HasText(view, "Notion secret"), "Connections lists each service with how it stands, closed");
            Click(CalendarViewTests.NamedFor(view, "Ideas → Notion"));
            Lay(view);
            TestRunner.Check(HasText(view, "Notion secret"), "clicking one opens its setup");
            view.ShowSettingsPage("keys");
            Lay(view);
            TestRunner.Check(HasText(view, "Ctrl+Alt+N") && !HasText(view, "Slim capsule"), "Keys has the shortcuts");
            string toggled = null;
            view.OptionToggled += (name, on) => toggled = name + "=" + on;
            view.ShowSettingsPage("general");
            Lay(view);
            Click(CalendarViewTests.NamedFor(view, "Sounds, on"));
            TestRunner.Eq("sounds=False", toggled, "the Sounds switch hands over its new state");
        }

        static void SettingsShowWhatIsSaved()
        {
            var view = new PanelView();
            view.Update(Sample(2));
            int resized = 0;
            view.Resized += delegate { resized++; };
            view.ShowSettings(true, NotionTests.Db, "Ctrl+Alt+N");
            view.ShowEverySetting();
            Lay(view);
            TestRunner.Check(view.ShowingSettings && resized >= 1, "the settings take the tiles' place, and the window is told to resize");
            TestRunner.Check(HasText(view, "Saved. Paste a new one to replace it."), "a saved secret is mentioned, not shown");
            TestRunner.Check(!HasText(view, "73% used"), "the tiles are hidden");
            TestRunner.Check(HasText(view, "Ctrl+Alt+N"), "the shortcut");
            TextBox link = null;
            PasswordBox secret = null;
            Find(view, ref link, ref secret);
            TestRunner.Check(link != null && link.Text == "https://app.notion.com/p/" + NotionTests.Db, "the database as a link");
            view.ShowNotionResult(true, "Connected to “Ideas”");
            Lay(view);
            TestRunner.Check(HasText(view, "✓ Connected to “Ideas”"), "a good test says so");
            view.ShowShortcutResult(false, "Ctrl+Alt+N", "Ctrl+Alt+Space is used by another app. Try another.");
            Lay(view);
            TestRunner.Check(HasText(view, "Ctrl+Alt+Space is used by another app. Try another."), "a taken shortcut says so");
            view.ShowBoard();
            Lay(view);
            TestRunner.Check(!view.ShowingSettings && HasText(view, "73% used"), "back to the tiles");
            view.ShowSettings(false, "", "Ctrl+Alt+N");
            view.ShowEverySetting();
            Lay(view);
            TestRunner.Check(HasText(view, "Your connection's secret, from app.notion.com/developers (Configuration tab)."), "no secret yet: where to find one");
        }

        // A paste, as WPF raises it on the box before it inserts the text; the text is what the handlers leave in the data.
        static string Paste(TextBox box, string text)
        {
            var args = new DataObjectPastingEventArgs(new DataObject(DataFormats.UnicodeText, text), false, DataFormats.UnicodeText);
            args.RoutedEvent = DataObject.PastingEvent;
            box.RaiseEvent(args);
            return args.DataObject.GetData(DataFormats.UnicodeText) as string;
        }

        // A single-line TextBox cuts a paste off at the first line break, so a pasted paragraph would arrive as its first
        // line only and the rest of the idea would be lost without a word. The box joins the lines first, as the lines of
        // an idea are joined when it is queued.
        static void PastedParagraphsAreJoined()
        {
            var view = new PanelView();
            TestRunner.Eq("first line second line third line", Paste(view.IdeaBox, "first line\r\nsecond line\nthird line"), "the lines of a pasted paragraph are joined with spaces");
            TestRunner.Eq("trailing newline gone", Paste(view.IdeaBox, "trailing newline gone\r\n"), "a copied line's closing line break doesn't leave a space or a cut");
            TestRunner.Eq("already one line", Paste(view.IdeaBox, "already one line"), "a paste that is one line is left as it is");
            string cut = Paste(view.IdeaBox, new string('x', 1500) + "\n" + new string('y', 1500));
            TestRunner.Eq(IdeasModule.MaxChars, cut.Length, "and a paste longer than an idea may be is cut to the same limit");
        }

        // The secret box is write-only: what was typed in it is gone once the settings are shown again or left.
        static void TheSecretBoxIsWriteOnly()
        {
            var view = new PanelView();
            view.Update(Sample(0));
            view.ShowSettings(true, NotionTests.Db, "Ctrl+Alt+N");
            view.ShowEverySetting();
            Lay(view);
            TextBox link = null;
            PasswordBox secret = null;
            Find(view, ref link, ref secret);
            if (secret == null)
            {
                TestRunner.Check(false, "the settings have a secret box");
                return;
            }
            secret.Password = "x";
            view.ShowSettings(true, NotionTests.Db, "Ctrl+Alt+N");
            view.ShowEverySetting();
            TestRunner.Check(secret.Password == "", "showing the settings starts with an empty secret box");
            secret.Password = "x";
            view.ShowBoard();
            TestRunner.Check(secret.Password == "", "leaving the settings empties the secret box");
        }

        // Save and test hands over the secret and the link, but the secret stays in the box until the Controller says it
        // kept it (SecretSaved): when the save fails, or the link is refused, the pasted secret isn't lost.
        static void SaveKeepsAPastedSecretUntilItIsKept()
        {
            var view = new PanelView();
            view.Update(Sample(0));
            view.ShowSettings(false, "", "Ctrl+Alt+N");
            view.ShowEverySetting();
            Lay(view);
            TextBox link = null;
            PasswordBox secret = null;
            Find(view, ref link, ref secret);
            if (link == null || secret == null)
            {
                TestRunner.Check(false, "the settings have a link box and a secret box");
                return;
            }
            int saves = 0, resized = 0;
            string sentSecret = null, sentLink = null;
            view.NotionSaved += delegate(string s, string l)
            {
                saves++;
                sentSecret = s;
                sentLink = l;
            };
            view.Resized += delegate { resized++; };
            TestRunner.Check(!HasText(view, "Saved. Paste a new one to replace it."), "no secret saved yet: the hint doesn't say one is");
            secret.Password = "pasted";
            link.Text = "https://app.notion.com/p/" + NotionTests.Db;
            Click(Holder(view, "Save and test"));
            TestRunner.Check(saves == 1 && sentSecret == "pasted" && sentLink == "https://app.notion.com/p/" + NotionTests.Db, "Save and test hands over the secret and the link");
            TestRunner.Check(secret.Password == "pasted", "the pasted secret stays in the box until it is kept, so a failed save can be tried again");
            resized = 0;
            view.SecretSaved();
            Lay(view);
            TestRunner.Check(secret.Password == "" && HasText(view, "Saved. Paste a new one to replace it."), "once it is kept the box empties and the hint says a secret is saved");
            TestRunner.Check(resized == 1, "and the window is told to resize: the hint changed");
        }

        // The Save and test button keeps its size when the result beside it wraps onto more lines.
        static void SaveButtonKeepsItsSize()
        {
            var view = new PanelView();
            view.Update(Sample(0));
            view.ShowSettings(false, "", "Ctrl+Alt+N");
            view.ShowEverySetting();
            Lay(view);
            FrameworkElement save = Holder(view, "Save and test");
            if (save == null)
            {
                TestRunner.Check(false, "the settings have a Save and test button");
                return;
            }
            double height = save.ActualHeight;
            string problem = "Can't reach Notion (The remote name could not be resolved: 'api.notion.com') — will retry";
            view.ShowNotionResult(false, problem);
            Lay(view);
            TextBlock result = FindText(view, problem);
            TestRunner.Check(result != null && result.ActualHeight > height, "a long result wraps onto more lines than the button is tall");
            TestRunner.Near(height, save.ActualHeight, "so the button beside it keeps its height");
        }

        // With an input method on (a Chinese IME, say) key presses reach the box as Key.ImeProcessed, which is no
        // shortcut: the box turns the input method off.
        static void ShortcutBoxTakesKeysDirectly()
        {
            var view = new PanelView();
            view.Update(Sample(0));
            view.ShowSettings(false, "", "Ctrl+Alt+N");
            view.ShowEverySetting();
            Lay(view);
            FrameworkElement box = Holder(view, "Ctrl+Alt+N");
            TestRunner.Check(box != null && !InputMethod.GetIsInputMethodEnabled(box), "the shortcut box turns the input method off, so key presses reach it as keys");
        }

        // The settings' database box (the TextBox that isn't the Ideas box) and secret box.
        // Collapsed parts (the month page's form, say) are skipped: they hold boxes of their own.
        static void Find(DependencyObject root, ref TextBox link, ref PasswordBox secret)
        {
            var e = root as UIElement;
            if (e != null && e.Visibility != Visibility.Visible) return;
            if (root is PasswordBox) secret = (PasswordBox)root;
            var box = root as TextBox;
            if (box != null && box.MaxLength != IdeasModule.MaxChars) link = box;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) Find(VisualTreeHelper.GetChild(root, i), ref link, ref secret);
        }

        static PanelModel Sample(int ideas)
        {
            var claude = new Reading { Provider = "claude", Status = "ok", HeadlineId = "five_hour", Plan = "Max", DataAtMs = Now };
            claude.Windows.Add(new LimitWindow { Id = "five_hour", Label = "Current session", Used = 73, ResetsAtMs = Now + 51 * 60 * 1000L });
            var sessions = new List<SessionStatus>
            {
                new SessionStatus { SessionId = "a", State = States.Waiting, Project = "confetti", Reason = "asked you a question", At = Now, Since = Now },
                new SessionStatus { SessionId = "b", State = States.Working, Project = "website", At = Now - 1000, Since = Now - 120000 },
            };
            var tile = new IdeasTile { Configured = true, Waiting = 2 };
            for (int i = 0; i < ideas; i++) tile.Rows.Add(new IdeaRow { Text = "idea " + i, State = i == 0 ? IdeaRow.Saved : "", Url = "https://app.notion.com/p/" + i });
            return new PanelModel
            {
                Claude = UsageTile.From(claude, Now, En),
                Codex = UsageTile.From(new Reading { Provider = "codex", Status = "none" }, Now, En),
                Sessions = SessionsTile.From(sessions, true, Now),
                Ideas = tile,
            };
        }

        static void Lay(FrameworkElement e)
        {
            e.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            e.Arrange(new Rect(e.DesiredSize));
            e.UpdateLayout();
        }

        // The TextBlock showing the text, or null. Collapsed parts of the tree are still in it, so they are skipped.
        static TextBlock FindText(DependencyObject root, string text)
        {
            var e = root as UIElement;
            if (e != null && e.Visibility != Visibility.Visible) return null;
            var t = root as TextBlock;
            if (t != null && (t.Text == text || System.Windows.Automation.AutomationProperties.GetName(t) == text)) return t;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                TextBlock found = FindText(VisualTreeHelper.GetChild(root, i), text);
                if (found != null) return found;
            }
            return null;
        }

        static bool HasText(DependencyObject root, string text) { return FindText(root, text) != null; }

        // What the text sits in: a button's Border, or the shortcut box.
        static FrameworkElement Holder(DependencyObject root, string text)
        {
            TextBlock t = FindText(root, text);
            return t == null ? null : VisualTreeHelper.GetParent(t) as FrameworkElement;
        }

        // A click on a button as the mouse would deliver it, with no window.
        static void Click(UIElement button)
        {
            if (button == null) return;
            button.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = button });
        }

        static bool Contains(DependencyObject root, DependencyObject wanted)
        {
            if (root == wanted) return true;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                if (Contains(VisualTreeHelper.GetChild(root, i), wanted)) return true;
            return false;
        }

        static int CountText(DependencyObject root, string text)
        {
            int n = 0;
            var t = root as TextBlock;
            if (t != null && t.Text == text) n++;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                n += CountText(VisualTreeHelper.GetChild(root, i), text);
            return n;
        }

        static void SizesThePanel()
        {
            var view = new PanelView();
            view.Update(Sample(5));
            Lay(view);
            TestRunner.Near(PanelView.PanelWidth + 2 * PanelView.ShadowMargin, view.DesiredSize.Width, "the panel's width, with room for its shadow");
            double height = view.DesiredSize.Height - 2 * PanelView.ShadowMargin;
            TestRunner.Check(height > 250 && height < 700, "a sensible height: " + height);
            Rect b = view.Outline.Bounds;
            TestRunner.Check(Math.Abs(b.Width - PanelView.PanelWidth) < 0.5 && Math.Abs(b.Height - height) < 0.5, "its glass is the panel's outline: " + b);
        }

        static void UsageTextFitsBothTiles()
        {
            var reading = new Reading { Provider = "claude", Status = "ok" };
            reading.Windows.Add(new LimitWindow { Id = "session", Label = "Current session", Used = 100 });
            var model = new PanelModel { Claude = UsageTile.From(reading, Now, En),
                Codex = UsageTile.From(new Reading { Provider = "codex", Status = "ok" }, Now, En), Ideas = new IdeasTile() };
            var view = new PanelView();
            view.Update(model);
            view.ConstrainHeight(145);
            Lay(view);
            TestRunner.Check(ScrollOf(view).ScrollableHeight > 0, "the narrow usage check has a scrollbar");
            foreach (string text in new[] { "100% used", "near limit", "–" })
            {
                TextBlock label = FindText(view, text);
                if (label != null) label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                FrameworkElement holder = label == null ? null : label.Parent as Panel ?? (FrameworkElement)((FrameworkElement)label.Parent).Parent;   // the chip's line holds its Border
                TestRunner.Check(label != null && label.DesiredSize.Width <= holder.ActualWidth + 0.5,
                    text + " fits in the two-column layout with the scrollbar");
            }
        }

        static void ClipboardCopyFeedback()
        {
            var view = new PanelView();
            view.SelectTab("clipboard");
            var clips = new ClipboardTile();
            ClipItem item = ClipboardHistory.FromText("git status", Now);
            clips.Items.Add(item);
            view.UpdateClipboard(clips);
            TestRunner.Check(!HasText(view, "Copied"), "refresh alone shows no confirmation");
            view.UpdateClipboard(clips, item);
            Lay(view);
            TextBlock copied = FindText(view, "Copied");
            TestRunner.Check(copied != null && ((DockPanel)copied.Parent).LastChildFill, "a successful copy confirms on its visible row");
            Click(Holder(view, "Images"));
            Lay(view);
            copied = FindText(view, "Copied");
            TestRunner.Check(copied != null && !((DockPanel)copied.Parent).LastChildFill, "confirmation moves to the header if its row is hidden");
            view.UpdateClipboard(new ClipboardTile());
            TestRunner.Check(!HasText(view, "Copied"), "clearing history also clears the confirmation");
        }

        static void TilesShowTheirModels()
        {
            var view = new PanelView();
            view.Update(Sample(3));
            Lay(view);
            TestRunner.Check(HasText(view, "Capsule"), "the header");
            TestRunner.Check(HasText(view, "73% used") && HasText(view, "Resets in 51 min") && HasText(view, "Max"), "the Claude tile");
            TestRunner.Check(HasText(view, "Codex isn't set up on this PC"), "the Codex tile says why it's empty");
            TestRunner.Check(HasText(view, "confetti") && HasText(view, "Asked you a question") && HasText(view, "Review ›") && HasText(view, "2m"), "the Sessions tile: a dot, the project, what it needs, and Review");
            int resized = 0;
            view.Resized += delegate { resized++; };
            view.SelectTab("ideas");
            TestRunner.Check(resized > 0, "a tab switch asks the window to fit the new tab at once");
            Lay(view);
            TestRunner.Check(HasText(view, "idea 0") && HasText(view, "✓") && HasText(view, "idea 2"), "the Ideas tile's rows");
            TestRunner.Check(HasText(view, "2 waiting to sync"), "and how many wait");
            TestRunner.Check(HasText(view, "Jot an idea…"), "an empty box shows its hint");
        }

        static void SignInReplacesTheNumbers()
        {
            PanelModel m = Sample(0);
            m.Claude = UsageTile.From(new Reading { Provider = "claude", Status = "signin", Note = "Sign in to the Claude CLI to see your usage" }, Now, En);
            var view = new PanelView();
            view.Update(m);
            Lay(view);
            TestRunner.Check(HasText(view, "Sign in") && HasText(view, "Sign in to the Claude CLI to see your usage"), "a Sign in button, with the reason");
        }

        // Ask Claude: a box that survives updates, and a link with the whole prompt escaped, so nothing in it is read as
        // part of the link.
        static void AskClaudeBox()
        {
            var view = new PanelView();
            view.Update(Sample(1));
            Lay(view);
            TextBox box = view.AskBox;
            TestRunner.Check(box.AcceptsReturn, "the Ask box takes new lines: Shift+Enter, and every line of a paste");
            TestRunner.Check(Contains(view, box) && box.MaxLength == PanelView.AskMaxChars, "the panel has the Ask Claude box, cut at the app's limit");
            box.Text = "half-typed";
            view.Update(Sample(4));
            TestRunner.Check(ReferenceEquals(box, view.AskBox) && box.Text == "half-typed", "an update keeps what's in the Ask box");
            view.AskResult(true, "Opened in Claude.");
            TestRunner.Eq("", box.Text, "sent clears the box");
            box.Text = "kept";
            view.AskResult(false, "The Claude app didn't open.");
            TestRunner.Eq("kept", box.Text, "not sent keeps the prompt");
            string prompt = "fix & ship | \"now\" 100% ^ #1 ?x=y\r\nline 2 中";
            string chat = Controller.AskLink(prompt, false), code = Controller.AskLink(prompt, true);
            TestRunner.Check(chat.StartsWith("claude://claude.ai/new?q=") && code.StartsWith("claude://code/new?q="), "Enter opens a chat, Ctrl+Enter a Claude Code session");
            string q = chat.Substring(chat.IndexOf("?q=") + 3);
            TestRunner.Check(q.IndexOfAny(new[] { '&', '|', '"', ' ', '^', '#', '?', '=', '\r', '\n' }) < 0, "every character that means something in a link or a shell is escaped");
            TestRunner.Eq(prompt, Uri.UnescapeDataString(q), "the prompt comes back whole");
            TestRunner.Check(Controller.AskLink(new string('中', PanelView.AskMaxChars), false).Length > Controller.AskLinkMax, "a long Chinese prompt is too long for the link, and is refused rather than cut");
            string longer = new string('x', PanelView.AskMaxChars - 1) + "😀";
            TestRunner.Eq(new string('x', PanelView.AskMaxChars - 1), Uri.UnescapeDataString(Controller.AskLink(longer, false).Substring(25)), "a prompt over the limit is cut without splitting a character");
        }

        static void AnIdeaGoesToTheAskBox()
        {
            var view = new PanelView();
            view.Update(Sample(2));
            view.SelectTab("ideas");
            Lay(view);
            TestRunner.Check(HasText(view, "Ask"), "a saved idea has Ask");
            view.AskIdea("idea 1");
            TestRunner.Check(view.Tab == PanelView.HomeTab && view.AskBox.Text == "idea 1", "it goes to Home's Ask box, not sent");
            view.AskIdea("idea 0");
            TestRunner.Eq("idea 1\nidea 0", view.AskBox.Text.Replace("\r", ""), "and never replaces what's typed there");
        }

        static void IdeasBoxSurvivesUpdates()
        {
            var view = new PanelView();
            view.Update(Sample(1));
            TextBox box = view.IdeaBox;
            box.Text = "half-typed";
            view.Update(Sample(4));
            Lay(view);
            TestRunner.Check(ReferenceEquals(box, view.IdeaBox) && box.Text == "half-typed", "an update keeps the Ideas box and what's in it");
            TestRunner.Check(Contains(view, box), "and the box stays in the panel");
            view.ClearIdea();
            TestRunner.Eq("", box.Text, "cleared after saving");
        }

        // The refresh icon is a private-use glyph (U+E72C) from the Segoe icon fonts. It is invisible in an editor and in
        // a diff, so a rewrite of the source can silently drop it and leave every refresh button blank.
        static void ShowsTheRefreshIcon()
        {
            string glyph = "\uE72C";
            TestRunner.Check(glyph.Length == 1 && glyph[0] == (char)0xE72C, "the test's own glyph is the single character U+E72C");
            var view = new PanelView();
            view.Update(Sample(0));
            Lay(view);
            TestRunner.Eq(3, CountText(view, glyph), "the header, the Claude tile and the Codex tile each have a refresh button showing U+E72C");
        }

        // The settings gear (U+E713) and the back arrow (U+E72B) are private-use glyphs too, and as invisible.
        static void ShowsTheSettingsIcons()
        {
            string gear = "\uE713", back = "\uE72B";
            TestRunner.Check(gear.Length == 1 && gear[0] == (char)0xE713 && back.Length == 1 && back[0] == (char)0xE72B, "the test's own glyphs are the single characters U+E713 and U+E72B");
            var view = new PanelView();
            view.Update(Sample(0));
            Lay(view);
            TestRunner.Check(HasText(view, gear) && !HasText(view, back), "the header has the settings gear, U+E713, and the tiles have no back arrow");
            view.ShowSettings(false, "", "Ctrl+Alt+N");
            view.ShowEverySetting();
            Lay(view);
            TestRunner.Check(HasText(view, back), "with the settings shown, the back button has its arrow, U+E72B");
        }

        static void GrowsFromInsideItsWindow()
        {
            TestRunner.Eq(new Point(0, 120), PanelWindow.Within(new Point(0, 120), 20, 360, 500, false), "beside the capsule, it grows from the capsule's middle");
            TestRunner.Eq(new Point(0, 140), PanelWindow.Within(new Point(0, 300), 20, 360, 120, false), "a short panel above the capsule grows from its own lower edge, not from outside its window");
            TestRunner.Eq(new Point(20, 0), PanelWindow.Within(new Point(-50, 0), 20, 360, 500, true), "along the top, the same sideways");
        }

        // Alt+F4 (or any other close request) must only dismiss the panel: a WPF window that has been closed can never be
        // shown again, so the capsule would do nothing until Capsule was restarted. Only the handle is made; nothing is shown.
        static void SurvivesBeingClosed()
        {
            var panel = new PanelWindow();
            bool closed = false;
            panel.Closed += delegate { closed = true; };
            IntPtr handle = new WindowInteropHelper(panel).EnsureHandle();
            panel.Close();
            IntPtr again = IntPtr.Zero;
            try { again = new WindowInteropHelper(panel).EnsureHandle(); }
            catch (InvalidOperationException) { }
            TestRunner.Check(!closed && again == handle && IsWindow(handle), "a close request (Alt+F4) only dismisses the panel: its window survives to be opened again");
        }
    }
}
