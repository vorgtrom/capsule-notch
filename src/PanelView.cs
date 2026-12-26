using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Automation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WEllipse = System.Windows.Shapes.Ellipse;
using WPath = System.Windows.Shapes.Path;

namespace Capsule
{
    // The full panel's content (spec §2): a header and a glass board of tiles (Claude and Codex small, Sessions, Calendar
    // and Ideas wide), or the settings sheet in its place, laid out in DIPs with room around it for its shadow.
    // PanelWindow shows it; Preview renders it. Update rebuilds the tiles' contents but keeps the Ideas box, so
    // typing is never interrupted.
    public sealed partial class PanelView : Grid
    {
        public const double PanelWidth = 360, Pad = 12, Gap = 8, Radius = 22, TileRadius = 16, TilePad = 12;
        public const double ShadowMargin = 20;
        public const string IconFont = "Segoe Fluent Icons, Segoe MDL2 Assets";
        const string RefreshGlyph = "\uE72C", SettingsGlyph = "\uE713", BackGlyph = "\uE72B";   // U+E72C Refresh, U+E713 Settings, U+E72B Back: the icon fonts' glyphs, kept as escapes because the characters themselves are invisible and a rewrite can drop them
        const string LinkGlyph = "\uE71B", TextGlyph = "\uE8A5", CodeGlyph = "\uE943", PinGlyph = "\uE718", PinnedGlyph = "\uE840", MinusSign = "\u2013";
        const string SecretSavedHint = "Saved. Paste a new one to replace it.";
        const string ClientSecretSavedHint = "Secret saved. Paste a new one to replace it.";
        const string ClientHint = "From your own Google Cloud OAuth client (Desktop app). Or paste its downloaded JSON into Client ID: it fills both.";
        const string ClientSecretPendingHint = "Secret kept for the next sign-in. Paste a new one to replace it.";
        const string LinkHint = "Read-only events. No Google Tasks or event changes. Click Get link: Google Calendar opens. Click your calendar, then Integrate calendar, and copy Secret address in iCal format. Capsule saves it as soon as you copy it.";
        readonly GlassSurface glass = new GlassSurface();
        readonly StackPanel board = new StackPanel();
        readonly ScrollViewer boardScroll = BodyScroll();
        // The quote of the day, under the tiles on every tab. It stays put while they scroll.
        readonly StackPanel quoteFoot = new StackPanel { Visibility = Visibility.Collapsed };
        readonly TextBlock quoteMark = new TextBlock { Text = "\u201C", FontSize = 34, FontWeight = FontWeights.SemiBold, LineHeight = 34, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, Height = 26, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -1, 8, 0) };
        readonly TextBlock quoteText = new TextBlock { FontSize = 12.5, LineHeight = 18, TextWrapping = TextWrapping.Wrap };
        readonly TextBlock quoteBy = new TextBlock { FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) };
        Quote quote;
        double available = double.PositiveInfinity;   // the height the last ConstrainHeight allowed
        const double QuoteRoom = 260;                 // the tiles keep at least this much: on a very short screen the quote goes first
        readonly DockPanel header = new DockPanel { LastChildFill = false };
        readonly Grid tiles = new Grid();
        readonly Dictionary<Border, int> tileRows = new Dictionary<Border, int>();
        string panelHome = "default";
        // Tabs: the panel shows one group of tiles at a time, picked from the row of icons under its header.
        public const string HomeTab = "home";
        internal static readonly string[][] Tabs =
        {
            // key, icon glyph (in both icon fonts, kept as an escape), name
            new[] { HomeTab, "\uE80F", "Home" },
            new[] { "calendar", "\uE163", "Calendar" },
            new[] { "weather", "\uE753", "Weather" },
            new[] { "music", "\uE8D6", "Music" },
            new[] { "focus", "\uE916", "Focus" },
            new[] { "clipboard", "\uE77F", "Clipboard" },
            new[] { "shelf", "\uE8B7", "Shelf" },
            new[] { "ideas", "\uEA80", "Ideas" },
            new[] { "tiles", "\uEA86", "Tiles" },
        };
        readonly Dictionary<UIElement, string> tileTab = new Dictionary<UIElement, string>();
        readonly Dictionary<UIElement, bool> wanted = new Dictionary<UIElement, bool>();   // shown by its model, whatever the tab
        readonly StackPanel tabBar = new StackPanel { Orientation = Orientation.Horizontal };
        readonly Dictionary<string, Border> tabButtons = new Dictionary<string, Border>();
        string tab = HomeTab;
        readonly ComboBox panelHomeChoice = new ComboBox();
        readonly TextBlock panelHomeResult = new TextBlock();
        readonly Border claudeTile = new Border(), codexTile = new Border(), higgsfieldTile = new Border(), sessionsTile = new Border(), calendarTile = new Border(), ideasTile = new Border();
        readonly Border needsYouTile = new Border();
        // Ask Claude: a prompt for a new Claude chat (Enter) or Claude Code session (Ctrl+Enter) in the Claude app.
        readonly Border askTile = new Border(), askField = new Border();
        readonly TextBox askBox = new TextBox();
        readonly TextBlock askHint = new TextBlock(), askKeys = new TextBlock(), askNote = new TextBlock();
        public const int AskMaxChars = 14000;   // the Claude app cuts a longer prompt there
        readonly StackPanel needsYou = new StackPanel(), reviewRows = new StackPanel(), githubRows = new StackPanel();
        readonly TextBlock reviewResult = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        readonly List<PendingReview> shownReviews = new List<PendingReview>();
        readonly List<TextBlock> reviewTimes = new List<TextBlock>();
        GitHubChecks shownGitHub;
        bool needsYouHasSources;

        readonly StackPanel ideasContent = new StackPanel();
        readonly Border musicTile = new Border();
        readonly Border focusTile = new Border(), clipTile = new Border();
        readonly ShelfView shelfTile = new ShelfView();
        ClipboardTile clipModel;
        ClipKind? clipFilter;   // null: every kind
        bool clipExpanded;      // every copy, not just the pinned ones and the first ClipRows others
        readonly TextBox clipSearch = new TextBox();   // kept through redraws, so typing in it goes on
        readonly TextBlock clipSearchHint = new TextBlock();
        StackPanel clipRows;    // the copies listed, redrawn alone while you type
        const int ClipRows = 5, ClipCopiedMs = 1200;
        string copiedClipKey;
        long copiedClipUntil;
        readonly MusicView music;
        readonly DockPanel ideasHeader = new DockPanel { LastChildFill = false };
        readonly StackPanel ideasRows = new StackPanel();
        readonly StackPanel ideasFooter = new StackPanel();
        readonly Border ideaField = new Border();
        readonly TextBox ideaBox = new TextBox();
        readonly TextBlock ideaHint = new TextBlock();

        // The settings sheet (spec §3): the Notion secret (write-only), the database link, and the shortcut.
        readonly StackPanel settings = new StackPanel();
        readonly StackPanel settingsBody = new StackPanel();
        readonly ScrollViewer settingsScroll = BodyScroll();
        readonly MonthView month = new MonthView();   // the month (month spec §2), on the Calendar tab under the agenda
        readonly Border monthTile = new Border();     // its own tile: the agenda's is rebuilt on every update, and would lose the open form
        bool monthShown;                              // what MonthOpened and MonthClosed last said
        readonly UsageView usage = new UsageView();   // the Usage page (usage history spec §3), likewise
        readonly PasswordBox secretBox = new PasswordBox();
        readonly TextBox linkBox = new TextBox();
        readonly TextBlock secretHint = new TextBlock();
        readonly TextBlock notionResult = new TextBlock();
        readonly Border shortcutBox = new Border();
        readonly TextBlock shortcutText = new TextBlock();
        readonly TextBlock shortcutResult = new TextBlock();
        string shortcut = HotkeyText.Default;
        readonly Border captureShortcutBox = new Border();
        readonly TextBlock captureShortcutText = new TextBlock();
        readonly TextBlock captureShortcutResult = new TextBlock();
        string captureShortcut = "Ctrl+Alt+S";
        bool captureShortcutRecording;
        bool capturing;
        readonly TextBox githubRepoBox = new TextBox();
        readonly TextBlock githubSettingsResult = new TextBlock { TextWrapping = TextWrapping.Wrap };
        readonly Button githubOff = new Button();
        readonly Button githubSave = new Button();

        public event Action<string> PanelHomeChanged;
        internal event Action<PendingReview> ReviewRequested;
        internal event Action<string, long> GitHubRunOpened;
        internal event Action<string> GitHubRepoSaved;
        public event Action CaptureClicked;
        public event Action<string> CaptureShortcutChosen;
        public event Action RefreshAllClicked;
        public event Action<string> RefreshClicked;        // "claude" or "codex"
        public event Action SignInClicked;
        public event Action<string, bool> AskClaude;          // the prompt, and true for Claude Code instead of a chat
        public event Action<string> IdeaSubmitted;         // the text in the Ideas box, on Enter
        public event Action<string> IdeaOpened;            // an idea's Notion link
        public event Action DiscardClicked;
        public event Action SettingsClicked;               // the ⚙ button: the Controller calls ShowSettings
        public event Action<string, string> NotionSaved;   // a new secret ("" to keep the saved one) and the link; SecretSaved follows once it is kept
        public event Action<string> ShortcutChosen;        // a new shortcut, as text
        public event Action<string, string> GoogleSignInClicked;   // the client ID and a new client secret ("" keeps the saved one)
        public event Action GoogleSignInCancelled;         // the sign-in waiting for the browser is given up
        public event Action GoogleSignOutClicked;
        public event Action<string, bool> CalendarToggled; // a calendar's id, and whether it is now shown
        public event Action<string> GoogleLinkSaved;       // what was pasted as the calendar's iCal address; LinkKept follows once it is kept
        public event Action<string, string> GoogleClientDraft;   // what is in the client's fields as the settings close, or a client file pasted whole
        public event Action GoogleLinkRemoved;
        public event Action GoogleQuickSignIn;             // Sign in with Google, with Capsule's own client
        public event Action GoogleLinkFetch;               // Get link: Google Calendar's settings open, and the iCal address is saved when it's copied
        public event Action Resized;                       // the content changed size outside Update
        public event Action<string> FocusCommand;          // "start", "pause", "resume", "skip" or "stop"
        public event Action<ClipItem> ClipPinToggled;
        public event Action<ClipItem> ClipCopyRequested;   // a copy clicked: back onto the clipboard
        public event Action ClipClearRequested;
        public event Action<string, bool> RingToggled;     // a ring's name, and whether it is now on
        public event Action<bool> ClipboardToggled;
        public event Action<bool> ClaudeRenewalToggled;
        public event Action<bool> SlimToggled;
        public event Action<string, int> FocusLengthChanged;   // "focus", "short" or "long", and its new minutes
        public event Action<bool> FocusQuietToggled;

        public PanelView() : this(null) { }

        internal PanelView(ISystemVolume systemVolume)
        {
            music = new MusicView(systemVolume);
            UseLayoutRounding = true;
            Margin = new Thickness(ShadowMargin);
            board.Width = PanelWidth;
            board.HorizontalAlignment = HorizontalAlignment.Left;

            header.Margin = new Thickness(Pad + 4, Pad, Pad, 8);
            board.Children.Add(header);
            tabBar.Margin = new Thickness(Pad, 0, Pad, 8);
            board.Children.Add(tabBar);

            tiles.Margin = new Thickness(Pad, 0, Pad, Pad);
            tiles.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tiles.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Gap) });
            tiles.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int i = 0; i < 27; i++) tiles.RowDefinitions.Add(new RowDefinition { Height = i % 2 == 1 ? new GridLength(Gap) : GridLength.Auto });
            Place(claudeTile, 0, 0, 1);
            Place(codexTile, 0, 2, 1);
            Place(needsYouTile, 2, 0, 3);
            Place(askTile, 4, 0, 3);
            BuildAsk();
            Place(sessionsTile, 6, 0, 3);
            Place(calendarTile, 8, 0, 3);
            Place(weatherTile, 10, 0, 3);
            Place(musicTile, 12, 0, 3);
            Place(focusTile, 14, 0, 3);
            Place(clipTile, 16, 0, 3);
            Place(shelfTile, 18, 0, 3);
            shelfTile.Resized += delegate { FixGaps(); RaiseResized(); };
            musicTile.Child = music;
            Place(ideasTile, 20, 0, 3);
            Place(higgsfieldTile, 22, 0, 3);
            Place(monthTile, 24, 0, 3);   // alone with the agenda on its tab, so right under it
            monthTile.Child = month;
            needsYouTile.Child = needsYou;
            needsYouTile.Visibility = Visibility.Collapsed;
            foreach (Border tile in new[] { calendarTile, monthTile, weatherTile, musicTile, focusTile, clipTile, higgsfieldTile }) tile.Visibility = Visibility.Collapsed;
            foreach (Border tile in new[] { claudeTile, codexTile, needsYouTile, askTile, sessionsTile, higgsfieldTile }) tileTab[tile] = HomeTab;
            tileTab[calendarTile] = "calendar";
            tileTab[monthTile] = "calendar";
            tileTab[weatherTile] = "weather";
            tileTab[musicTile] = "music";
            tileTab[focusTile] = "focus";
            tileTab[clipTile] = "clipboard";
            tileTab[shelfTile] = "shelf";
            tileTab[ideasTile] = "ideas";
            PlaceTileFiles(26);
            wanted[shelfTile] = true;   // the shelf and Ideas are always there
            wanted[ideasTile] = true;
            RefreshTabBar();
            FixGaps();
            boardScroll.Content = tiles;
            board.Children.Add(boardScroll);
            quoteMark.FontFamily = quoteText.FontFamily = quoteBy.FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            quoteFoot.Margin = new Thickness(Pad + 4, 0, Pad + 4, Pad + 2);
            var words = new StackPanel();
            words.Children.Add(quoteText);
            words.Children.Add(quoteBy);
            var line = new DockPanel();
            DockPanel.SetDock(quoteMark, Dock.Left);
            line.Children.Add(quoteMark);
            line.Children.Add(words);
            quoteFoot.Children.Add(line);
            board.Children.Add(quoteFoot);

            // The Ideas tile's header and box stay put (moving the box would take its keyboard focus); only the rows
            // and the footer below them are rebuilt on every update.
            ideaHint.Text = "Jot an idea…";
            ideaHint.IsHitTestVisible = false;
            ideaHint.VerticalAlignment = VerticalAlignment.Center;
            Plain(ideaBox);
            ideaBox.MaxLength = IdeasModule.MaxChars;
            DataObject.AddPastingHandler(ideaBox, PasteAs(IdeasModule.Clean));
            ideaBox.TextChanged += delegate { ideaHint.Visibility = ideaBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };
            ideaBox.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                if (ideaBox.Text.Trim() != "" && IdeaSubmitted != null) IdeaSubmitted(ideaBox.Text);
            };
            var field = new Grid();
            field.Children.Add(ideaHint);
            field.Children.Add(ideaBox);
            Field(ideaField, field);
            ideaField.Margin = new Thickness(0, 0, 0, 6);
            ideasContent.Children.Add(ideasHeader);
            ideasContent.Children.Add(ideaField);
            ideasContent.Children.Add(ideasRows);
            ideasContent.Children.Add(ideasFooter);
            ideasTile.Child = ideasContent;

            clipSearchHint.Text = "Search copies…";
            clipSearchHint.IsHitTestVisible = false;
            clipSearchHint.VerticalAlignment = VerticalAlignment.Center;
            Plain(clipSearch);
            System.Windows.Automation.AutomationProperties.SetName(clipSearch, "Search copies");
            clipSearch.TextChanged += delegate
            {
                clipSearchHint.Visibility = clipSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                if (clipModel == null || clipRows == null) return;
                FillClipRows(0);
                Relayout();
                RaiseResized();
            };

            BuildSettings();

            Children.Add(glass);
            Children.Add(board);
            Children.Add(settings);
            month.Resized += RaiseResized;
            usage.Visibility = Visibility.Collapsed;
            usage.BackClicked += ShowBoard;
            usage.Resized += RaiseResized;
            Children.Add(usage);
            foreach (Border tile in new[] { claudeTile, codexTile })
            {
                string provider = tile == claudeTile ? "claude" : "codex";
                tile.Cursor = Cursors.Hand;
                tile.ToolTip = "Usage history";
                tile.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e) { e.Handled = true; if (UsageClicked != null) UsageClicked(provider); };
            }
            Restyle();
        }

        void BuildAsk()
        {
            askHint.Text = "Ask Claude…";
            askHint.IsHitTestVisible = false;
            askHint.VerticalAlignment = VerticalAlignment.Center;
            askHint.TextTrimming = TextTrimming.CharacterEllipsis;
            Plain(askBox);
            askBox.MaxLength = AskMaxChars;
            askBox.TextWrapping = TextWrapping.Wrap;
            askBox.AcceptsReturn = true;   // without it a paste stops at its first line
            askBox.MaxHeight = 120;
            askBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            System.Windows.Automation.AutomationProperties.SetName(askBox, "Ask Claude");
            askKeys.Text = "Enter: chat · Ctrl+Enter: Code";   // the keys, small, at the bar's end while it's empty
            askKeys.IsHitTestVisible = false;
            askKeys.VerticalAlignment = VerticalAlignment.Center;
            askKeys.HorizontalAlignment = HorizontalAlignment.Right;
            askBox.TextChanged += delegate
            {
                askHint.Visibility = askKeys.Visibility = askBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                askNote.Visibility = Visibility.Collapsed;
            };
            askBox.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Enter) return;
                if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) return;   // Shift+Enter: a new line
                e.Handled = true;
                if (askBox.Text.Trim() != "" && AskClaude != null) AskClaude(askBox.Text, (Keyboard.Modifiers & ModifierKeys.Control) != 0);
            };
            var field = new Grid();
            field.Children.Add(askHint);
            field.Children.Add(askKeys);
            field.Children.Add(askBox);
            Field(askField, field);
            askNote.FontSize = 11.5;
            askNote.TextWrapping = TextWrapping.Wrap;
            askNote.Margin = new Thickness(2, 6, 0, 0);
            askNote.Visibility = Visibility.Collapsed;
            var box = new StackPanel();
            box.Children.Add(askField);
            box.Children.Add(askNote);
            askTile.Child = box;
        }

        public TextBox AskBox { get { return askBox; } }

        // After Enter: sent clears the box; otherwise the text stays and the note says why.
        public void AskResult(bool sent, string note)
        {
            if (sent) askBox.Clear();
            askNote.Text = note ?? "";
            askNote.Foreground = NotchView.Brush(sent ? Palette.Secondary : Palette.Amber);
            askNote.Visibility = string.IsNullOrEmpty(note) ? Visibility.Collapsed : Visibility.Visible;
            RaiseResized();
        }

        void Place(Border tile, int row, int column, int span)
        {
            Grid.SetRow(tile, row);
            Grid.SetColumn(tile, column);
            Grid.SetColumnSpan(tile, span);
            tileRows.Add(tile, row);
            tiles.Children.Add(tile);
        }

        public ShortcutField MicShortcut { get; private set; }
        public TextBox IdeaBox { get { return ideaBox; } }
        internal ShelfView ShelfTile { get { return shelfTile; } }
        public MusicView Music { get { return music; } }
        public bool ShowingSettings { get { return settings.Visibility == Visibility.Visible; } }
        public bool ShowingMonth { get { return board.Visibility == Visibility.Visible && monthTile.Visibility == Visibility.Visible; } }
        public bool KeepOpenOnDeactivate { get { return ShowingSettings || (ShowingMonth && month.FormOpen); } }
        public MonthView Month { get { return month; } }
        public UsageView Usage { get { return usage; } }
        public bool ShowingUsage { get { return usage.Visibility == Visibility.Visible; } }
        public event Action<string> UsageClicked;      // the Claude or Codex tile: the Controller calls ShowUsage
        public event Action UsageClosed;

        // The Usage page in the tiles' place, or redrawn in place when it already shows.
        public void ShowUsage(UsageModel m)
        {
            usage.Update(m);
            board.Visibility = Visibility.Collapsed;
            settings.Visibility = Visibility.Collapsed;
            usage.Visibility = Visibility.Visible;
            TellMonth();
            Relayout();
            RaiseResized();
        }
        public event Action MonthOpened;       // the Calendar tab shows, connected: the Controller calls ShowMonth
        public event Action MonthClosed;       // it gave way to another tab, the settings or the Usage page, or the panel closed

        // Says once when the month comes into view, and once when it leaves.
        void TellMonth()
        {
            if (ShowingMonth == monthShown) return;
            monthShown = !monthShown;
            Action tell = monthShown ? MonthOpened : MonthClosed;
            if (tell != null) tell();
        }

        // What the month on the Calendar tab says.
        public void ShowMonth(MonthModel m)
        {
            month.Update(m);
            // Redrawn in place, it can grow or shrink too (the day's list, its Add buttons once read): the glass and
            // the window follow it every time.
            Relayout();
            RaiseResized();
        }

        // The panel's glass, from the panel's top-left (inside the shadow margin).
        public Geometry Outline { get { return glass.Outline; } }

        // The theme changed: recolour what Update doesn't rebuild.
        public void Restyle()
        {
            Theme theme = Theme.Current;
            month.Restyle();
            usage.Restyle();
            music.Restyle();
            foreach (Border tile in new[] { claudeTile, codexTile, higgsfieldTile, askTile, sessionsTile, calendarTile, monthTile, weatherTile, musicTile, focusTile, clipTile, shelfTile, ideasTile, needsYouTile })
            {
                tile.CornerRadius = new CornerRadius(TileRadius);
                tile.Padding = new Thickness(TilePad);
                tile.BorderThickness = new Thickness(1);
                tile.Background = theme.Brush(theme.Tile);
                tile.BorderBrush = theme.Brush(theme.TileRim);
            }
            // Ask Claude is a bare search bar, not a tile with a box inside: one less frame on Home.
            askTile.Background = Brushes.Transparent;
            askTile.BorderThickness = new Thickness(0);
            askTile.Padding = new Thickness(0);
            askField.CornerRadius = new CornerRadius(TileRadius);
            askField.Padding = new Thickness(14, 10, 14, 10);
            askField.BorderThickness = new Thickness(1);
            askField.BorderBrush = theme.Brush(theme.TileRim);
            foreach (Border box in new[] { ideaField, askField, (Border)secretBox.Parent, (Border)linkBox.Parent, shortcutBox, captureShortcutBox, (Border)clientIdBox.Parent, (Border)clientSecretBox.Parent, (Border)calendarLinkBox.Parent, (Border)githubRepoBox.Parent }) box.Background = NotchView.Brush(Palette.Track);
            askField.Background = theme.Brush(theme.Tile);   // like the tiles above and below it, not a grey bar between them
            foreach (Control box in new Control[] { ideaBox, askBox, secretBox, linkBox, clientIdBox, clientSecretBox, calendarLinkBox, githubRepoBox }) box.Foreground = NotchView.Brush(Palette.Text);
            githubRepoBox.CaretBrush = NotchView.Brush(Palette.Text);
            StyleAction(githubSave);
            StyleAction(githubOff);
            RestyleWeather();
            quoteText.Foreground = NotchView.Brush(Palette.Text);
            quoteMark.Foreground = quoteBy.Foreground = NotchView.Brush(Palette.Secondary);
            reviewResult.Foreground = NotchView.Brush(Palette.Amber);
            githubSettingsResult.Foreground = NotchView.Brush(Palette.Secondary);
            needsYou.Children.Clear();
            needsYou.Children.Add(TileHeader("Needs you"));
            needsYou.Children.Add(reviewRows);
            needsYou.Children.Add(reviewResult);
            needsYou.Children.Add(githubRows);
            shownReviews.Clear();
            reviewRows.Children.Clear();
            shownGitHub = null;
            githubRows.Children.Clear();
            shelfTile.Refresh();
            calendarLinkBox.CaretBrush = NotchView.Brush(Palette.Text);
            ideaBox.CaretBrush = NotchView.Brush(Palette.Text);
            askBox.CaretBrush = NotchView.Brush(Palette.Text);
            askHint.Foreground = NotchView.Brush(Palette.Secondary);
            askHint.FontSize = 13;
            askHint.FontFamily = askBox.FontFamily;
            askKeys.Foreground = NotchView.Brush(Palette.Secondary);
            askKeys.FontSize = 11;
            askKeys.Opacity = 0.75;
            linkBox.CaretBrush = NotchView.Brush(Palette.Text);
            secretBox.CaretBrush = NotchView.Brush(Palette.Text);
            clientIdBox.CaretBrush = NotchView.Brush(Palette.Text);
            clientSecretBox.CaretBrush = NotchView.Brush(Palette.Text);
            clipSearch.CaretBrush = clipSearch.Foreground = NotchView.Brush(Palette.Text);
            clipSearchHint.Foreground = NotchView.Brush(Palette.Secondary);
            clipSearchHint.FontSize = 13;
            clipSearchHint.FontFamily = clipSearch.FontFamily;
            ideaHint.Foreground = NotchView.Brush(Palette.Secondary);
            ideaHint.FontSize = 13;
            ideaHint.FontFamily = ideaBox.FontFamily;
            shortcutText.Foreground = NotchView.Brush(Palette.Text);
            captureShortcutText.Foreground = NotchView.Brush(Palette.Text);
            if (MicShortcut != null) MicShortcut.Restyle();
            foreach (TextBlock t in new[] { higgsfieldResult, secretHint, shortcutResult, captureShortcutResult, notionResult, clientSecretHint, calendarLinkHint, builtInHint }) t.Foreground = NotchView.Brush(Palette.Secondary);
            googleAccount.Foreground = NotchView.Brush(Palette.Text);
            TintMusic(true);
            BuildPageButtons();   // the settings pages' pills, in the new colours
            BuildLooks();
            ListTileFiles();
            ShowSettingsPage(settingsPage);
            tabBar.Children.Clear();   // the tab icons, in the new colours
            tabButtons.Clear();
            RefreshTabBar();

            header.Children.Clear();
            Border gear = IconButton(SettingsGlyph, "Settings", delegate { if (SettingsClicked != null) SettingsClicked(); });
            DockPanel.SetDock(gear, Dock.Right);
            header.Children.Add(gear);
            Border refreshAll = IconButton(RefreshGlyph, "Refresh", delegate { if (RefreshAllClicked != null) RefreshAllClicked(); });
            DockPanel.SetDock(refreshAll, Dock.Right);
            header.Children.Add(refreshAll);
            Border capture = IconButton("\uE722", "Capture", delegate { if (CaptureClicked != null) CaptureClicked(); });
            System.Windows.Automation.AutomationProperties.SetName(capture, "Capture");
            DockPanel.SetDock(capture, Dock.Right);
            header.Children.Add(capture);
            TextBlock title = CardView.MakeText("Capsule", 15, Palette.Text, FontWeights.SemiBold);
            title.VerticalAlignment = VerticalAlignment.Center;
            header.Children.Add(title);

            ideasHeader.Children.Clear();
            TextBlock where = CardView.MakeText("Notion", 11.5, Palette.Secondary, FontWeights.Normal);
            DockPanel.SetDock(where, Dock.Right);
            ideasHeader.Children.Add(where);
            ideasHeader.Children.Add(TileHeader("Ideas"));

            settingsHeader.Children.Clear();
            Border back = IconButton(BackGlyph, "Back", ShowBoard);
            back.Margin = new Thickness(-6, 0, 4, 0);
            settingsHeader.Children.Add(back);
            TextBlock settingsTitle = CardView.MakeText("Settings", 15, Palette.Text, FontWeights.SemiBold);
            settingsTitle.VerticalAlignment = VerticalAlignment.Center;
            settingsHeader.Children.Add(settingsTitle);
            foreach (Action restyle in connectionRestyle) restyle();
            foreach (TextBlock label in settingsLabels) label.Foreground = NotchView.Brush(Palette.Secondary);
            saveButtonHost.Child = PillButton("Save and test", SaveNotion);
            RenderGoogle();
        }

        public void Update(PanelModel m)
        {
            SetPanelHome(m.PanelHome);
            // Claude and Codex share a row; either one alone takes all of it.
            bool claude = m.Claude != null, codex = m.Codex != null;
            Show(claudeTile, claude);
            Show(askTile, claude);   // Ask Claude goes with the Claude ring
            Show(codexTile, codex);
            Grid.SetColumnSpan(claudeTile, codex ? 1 : 3);
            Grid.SetColumn(codexTile, claude ? 2 : 0);
            Grid.SetColumnSpan(codexTile, claude ? 1 : 3);
            claudeTile.Child = claude ? UsageContent(m.Claude) : null;
            codexTile.Child = codex ? UsageContent(m.Codex) : null;
            Show(higgsfieldTile, m.Higgsfield != null);
            higgsfieldTile.Child = m.Higgsfield != null ? UsageContent(m.Higgsfield) : null;
            Show(sessionsTile, m.Sessions != null);
            sessionsTile.Child = m.Sessions != null ? SessionsContent(m.Sessions) : null;
            Show(calendarTile, m.Calendar != null);
            calendarTile.Child = m.Calendar != null ? CalendarContent(m.Calendar) : null;
            Show(monthTile, m.Calendar != null && m.Calendar.CanOpenMonth);
            UpdateWeather(m.Weather);
            BuildIdeas(m.Ideas);
            UpdateNeedsYou(m.NeedsYou);
            UpdateFocus(m.Focus);
            UpdateClipboard(m.Clipboard);
            UpdateTileFiles(m.TileFiles);
            UpdateQuote(m.Quote);
            UpdateMusic(m.Music);
            TellMonth();
        }

        // null: switched off.
        void UpdateQuote(Quote q)
        {
            if (q == quote) return;
            quote = q;
            quoteText.Text = q != null ? q.Text : "";
            quoteBy.Text = q != null ? q.Author + ", " + q.Work : "";
            if (double.IsInfinity(available)) quoteFoot.Visibility = q != null ? Visibility.Visible : Visibility.Collapsed;
            else ConstrainHeight(available);
        }

        public void UpdateMusic(MusicSnapshot model)
        {
            Show(musicTile, model != null);
            music.Update(model);
            TintMusic(false);
            FixGaps();
            Relayout();
        }

        Color? musicTint;

        // The Music tile takes the colour of the artwork, fading into the tile's own towards the bottom. Darkened in the
        // dark theme and lightened in the light one, so the text keeps its contrast.
        void TintMusic(bool restyled)
        {
            Color? tint = music.Tint;
            if (!restyled && tint == musicTint) return;
            musicTint = tint;
            Theme theme = Theme.Current;
            if (tint == null) { musicTile.Background = theme.Brush(theme.Tile); return; }
            Color c = tint.Value, toward = theme.Light ? Colors.White : Colors.Black;
            double keep = theme.Light ? 0.45 : 0.55;
            var shade = Color.FromArgb(0xF0, (byte)(c.R * keep + toward.R * (1 - keep)), (byte)(c.G * keep + toward.G * (1 - keep)), (byte)(c.B * keep + toward.B * (1 - keep)));
            var fill = new LinearGradientBrush(shade,
                theme.Light ? theme.Tile : Color.FromArgb(0x38, shade.R, shade.G, shade.B),   // the dark tile is see-through white: fading to it went through a grey band
                new Point(0, 0), new Point(0, 1));
            fill.Freeze();
            musicTile.Background = fill;
        }

        // The Focus tile alone, every second while the timer runs. null: the Focus ring is off.
        public void UpdateFocus(FocusTile t)
        {
            Show(focusTile, t != null);
            focusTile.Child = t != null ? FocusContent(t) : null;
            FixGaps();
            Relayout();
        }

        // The Clipboard tile alone, after each copy. null: clipboard history is off.
        public void UpdateClipboard(ClipboardTile t, ClipItem copied = null, bool cleared = false)
        {
            if (copied != null)
            {
                copiedClipKey = copied.Key;
                copiedClipUntil = Clock.NowMs() + ClipCopiedMs;
            }
            // The search controls can otherwise keep the entire previous tile alive through their parent.
            var old = clipSearch.Parent as Panel;
            if (old != null) old.Children.Clear();
            if (clipRows != null) clipRows.Children.Clear();
            clipRows = null;
            if (cleared || t == null || t.Items.Count == 0)
            {
                // Purge the search undo stack too, but keep Undo available while editing.
                clipSearch.IsUndoEnabled = false;
                clipSearch.Clear();
                clipSearch.IsUndoEnabled = true;
            }
            // A text key contains the full copy, even when only its first line is displayed.
            if (copiedClipKey != null && (t == null || !t.Items.Any(i => i.Key == copiedClipKey))) copiedClipKey = null;
            clipModel = t;
            Show(clipTile, t != null);
            clipTile.Child = t != null ? ClipboardContent(t) : null;
            ReorderTiles();
            Relayout();
        }

        public void SetPanelHome(string value)
        {
            panelHome = Config.NormalizePanelHome(value);
            string shown = panelHome == "needs_you" ? "default" : panelHome;   // Needs you lives on Home now
            foreach (ComboBoxItem choice in panelHomeChoice.Items)
                if ((string)choice.Tag == shown) { panelHomeChoice.SelectedItem = choice; break; }
            ReorderTiles();
        }

        public void ShowPanelHomeResult(bool saved)
        {
            panelHomeResult.Text = saved ? "" : "Couldn't save which section opens first.";
            panelHomeResult.Visibility = saved ? Visibility.Collapsed : Visibility.Visible;
            RaiseResized();
        }

        void ReorderTiles()
        {
            Show(needsYouTile, needsYouHasSources || panelHome == "needs_you");
            FixGaps();
        }

        public void ScrollBoardToTop() { boardScroll.ScrollToTop(); }

        // A tile its model shows, or hides; it appears only while its tab is the one picked.
        void Show(UIElement tile, bool shown)
        {
            if (tileTab.ContainsKey(tile))
            {
                wanted[tile] = shown;
                ApplyTab();
                return;
            }
            tile.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        }

        // The tab showing: the one picked, or Home while the picked one has nothing to show (its ring is off, say).
        public string Tab { get { return TabHasTiles(tab) ? tab : HomeTab; } }

        public void SelectTab(string key)
        {
            tab = key;
            ApplyTab();
            TellMonth();
            FixGaps();
            Relayout();
            RaiseResized();   // the window fits the new tab now: a taller one waited for the next refresh, up to a second, cut off
        }

        void ApplyTab()
        {
            string showing = Tab;
            foreach (var pair in tileTab)
            {
                bool want;
                wanted.TryGetValue(pair.Key, out want);
                pair.Key.Visibility = want && pair.Value == showing ? Visibility.Visible : Visibility.Collapsed;
            }
            RefreshTabBar();
        }

        // The tab the panel opens on: Home while something waits on you, otherwise the one "Open panel with" names.
        public void SelectStartTab()
        {
            clipSearch.Clear();   // the last search isn't left hiding copies
            string start = HomeTab;
            if (shownReviews.Count == 0 && (panelHome == "calendar" || panelHome == "weather" || panelHome == "clipboard")) start = panelHome;
            SelectTab(start);
        }

        bool TabHasTiles(string key)
        {
            if (key == HomeTab) return true;
            foreach (var pair in tileTab)
            {
                bool want;
                if (pair.Value == key && wanted.TryGetValue(pair.Key, out want) && want) return true;
            }
            return false;
        }

        // One icon per tab that has something to show; the picked one sits on a light chip.
        void RefreshTabBar()
        {
            if (tabButtons.Count == 0)
            {
                foreach (string[] t in Tabs)
                {
                    string key = t[0];
                    var icon = new TextBlock { Text = t[1], FontFamily = new FontFamily(IconFont), FontSize = 15, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                    Border b = Button(icon, delegate { SelectTab(key); }, Brushes.Transparent, NotchView.Brush(Palette.Track), new Thickness(8, 7, 8, 7));
                    b.ToolTip = t[2];
                    b.Margin = new Thickness(0, 0, 2, 0);   // all nine fit on the panel
                    b.Focusable = true;
                    b.FocusVisualStyle = null;
                    b.BorderThickness = new Thickness(1);
                    System.Windows.Automation.AutomationProperties.SetName(b, t[2] + " tab");
                    b.KeyDown += delegate(object sender, KeyEventArgs e)
                    {
                        if (e.Key != Key.Enter && e.Key != Key.Space) return;
                        e.Handled = true;
                        SelectTab(key);
                    };
                    b.GotKeyboardFocus += delegate { b.BorderBrush = NotchView.Brush(Palette.Text); };
                    b.LostKeyboardFocus += delegate { b.BorderBrush = null; };
                    tabButtons[key] = b;
                    tabBar.Children.Add(b);
                }
            }
            foreach (string[] t in Tabs)
            {
                Border b = tabButtons[t[0]];
                bool picked = t[0] == Tab;
                b.Visibility = TabHasTiles(t[0]) ? Visibility.Visible : Visibility.Collapsed;
                ((TextBlock)b.Child).Foreground = NotchView.Brush(picked ? Palette.Text : Palette.Secondary);
                Brush rest = picked ? NotchView.Brush(Palette.Track) : Brushes.Transparent;
                b.Background = rest;
                b.Tag = rest;
            }
        }

        // A gap above each shown tile that has a shown tile somewhere above it: none left behind a hidden one.
        void FixGaps()
        {
            bool above = false;
            for (int row = 0; row < tiles.RowDefinitions.Count; row += 2)
            {
                bool shown = false;
                foreach (UIElement child in tiles.Children)
                    if (Grid.GetRow(child) == row && child.Visibility == Visibility.Visible) shown = true;
                if (row > 0) tiles.RowDefinitions[row - 1].Height = new GridLength(shown && above ? Gap : 0);
                above |= shown;
            }
        }

        // The pages' own fade, over the panel's: they lag behind the shape as it grows, so it opens first and fills after.
        // No start is set, so a panel turned round halfway doesn't jump.
        internal void FadePages(double to, int ms, bool late)
        {
            foreach (UIElement page in Children)
            {
                if (page == glass) continue;
                page.BeginAnimation(OpacityProperty, null);
                if (ms <= 0)
                {
                    page.Opacity = to;
                    continue;
                }
                var fade = CardMotion.Motion(to, ms);
                if (late) fade.EasingFunction = new System.Windows.Media.Animation.QuadraticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseIn };
                page.BeginAnimation(OpacityProperty, fade);
            }
        }

        // Measures the shown page and fits the glass to it.
        public void Relayout()
        {
            UpdateLayout();   // a change deep in the page (a rebuilt list) reaches this panel's size only once laid out
            Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double height = Math.Max(DesiredSize.Height - 2 * ShadowMargin, 2 * Radius);
            var outline = new RectangleGeometry(new Rect(0, 0, PanelWidth, height), Radius, Radius);
            board.Clip = settings.Clip = usage.Clip = outline;
            glass.Apply(outline, null, ShadowMargin);
        }

        internal static ScrollViewer BodyScroll()
        {
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            ScrollBars.Use(scroll.Resources, true);   // it fits in the pages' right margin, Pad
            return scroll;
        }

        public void ConstrainHeight(double height)
        {
            header.Measure(new Size(PanelWidth, double.PositiveInfinity));
            settingsHeader.Measure(new Size(PanelWidth, double.PositiveInfinity));
            tabBar.Measure(new Size(PanelWidth, double.PositiveInfinity));   // DesiredSize includes its margin
            available = height;
            double room = height - header.DesiredSize.Height - tabBar.DesiredSize.Height, foot = 0;
            if (quote != null)
            {
                quoteFoot.Visibility = Visibility.Visible;   // a hidden element measures as nothing
                quoteFoot.Measure(new Size(PanelWidth, double.PositiveInfinity));
                foot = quoteFoot.DesiredSize.Height;
                if (room - foot < QuoteRoom) foot = 0;
            }
            quoteFoot.Visibility = foot > 0 ? Visibility.Visible : Visibility.Collapsed;
            boardScroll.MaxHeight = Math.Max(1, room - foot);
            settingsPages.Measure(new Size(PanelWidth, double.PositiveInfinity));
            settingsScroll.MaxHeight = Math.Max(1, height - settingsHeader.DesiredSize.Height - settingsPages.DesiredSize.Height - Pad);
            usage.ConstrainHeight(height);
        }

        public void FocusIdeas()
        {
            SelectTab("ideas");
            ideaBox.Focus();
            Keyboard.Focus(ideaBox);
            ideaBox.CaretIndex = ideaBox.Text.Length;
            ideaBox.BringIntoView();
        }

        internal void RevealShelf()
        {
            SelectTab("shelf");
            UpdateLayout();
            shelfTile.BringIntoView(new Rect(0, 0, shelfTile.ActualWidth, Math.Min(64, shelfTile.ActualHeight)));
        }

        public void ClearIdea() { ideaBox.Clear(); }

        // An idea's Ask: into the Ask Claude box, after anything half-typed there. You still send it yourself.
        internal void AskIdea(string text)
        {
            SelectTab(HomeTab);
            askBox.Text = askBox.Text.Trim() == "" ? text : askBox.Text.TrimEnd() + "\n" + text;
            askBox.Focus();
            Keyboard.Focus(askBox);
            askBox.CaretIndex = askBox.Text.Length;
            askBox.BringIntoView();
        }

        // For a one-line box: a paste of several lines goes in whole, through 'clean', where the box would stop at the first.
        internal static DataObjectPastingEventHandler PasteAs(Func<string, string> clean)
        {
            return delegate(object sender, DataObjectPastingEventArgs e)
            {
                string text = e.DataObject.GetDataPresent(DataFormats.UnicodeText) ? e.DataObject.GetData(DataFormats.UnicodeText) as string : null;
                if (text == null || text.IndexOfAny(new[] { '\r', '\n' }) < 0) return;   // not text, or already one line: left as it is
                e.DataObject = new DataObject(DataFormats.UnicodeText, clean(text));
                e.FormatToApply = DataFormats.UnicodeText;
            };
        }

        // ---- Settings ----

        readonly StackPanel settingsHeader = new StackPanel { Orientation = Orientation.Horizontal };
        // Settings in three pages, picked from a row of pills under the header: General, Connections and Keys.
        readonly StackPanel settingsPages = new StackPanel { Orientation = Orientation.Horizontal };
        readonly StackPanel generalPage = new StackPanel(), connectionsPage = new StackPanel(), keysPage = new StackPanel();
        readonly StackPanel looksBox = new StackPanel();   // the theme gallery
        readonly StackPanel capsuleBox = new StackPanel();
        public event Action<string> LookChosen;            // a theme's key
        readonly Dictionary<string, Border> pageButtons = new Dictionary<string, Border>();
        readonly Dictionary<string, TextBlock> connectionStatus = new Dictionary<string, TextBlock>();
        readonly Dictionary<string, Action<bool>> connectionOpen = new Dictionary<string, Action<bool>>();   // opens or closes a service's setup
        string settingsPage = "general";
        public event Action<string, bool> OptionToggled;   // "autostart", "sounds", "daily_quote", "limit_alerts", "unused_alerts" or "finished_alerts", and its new state
        public Func<bool> AutostartOn = () => false;
        public string SettingsPage { get { return settingsPage; } }
        readonly System.Collections.Generic.List<TextBlock> settingsLabels = new System.Collections.Generic.List<TextBlock>();
        readonly Border saveButtonHost = new Border();

        void BuildSettings()
        {
            settings.Width = PanelWidth;
            settings.HorizontalAlignment = HorizontalAlignment.Left;
            settings.Visibility = Visibility.Collapsed;
            settings.Margin = new Thickness(0, 0, 0, Pad);
            settingsHeader.Margin = new Thickness(Pad + 4, Pad, Pad, 10);
            settings.Children.Add(settingsHeader);
            settingsPages.Margin = new Thickness(Pad + 4, 0, Pad, 10);
            settings.Children.Add(settingsPages);
            settingsScroll.Content = settingsBody;
            settings.Children.Add(settingsScroll);
            foreach (StackPanel page in new[] { generalPage, connectionsPage, keysPage }) settingsBody.Children.Add(page);

            looksBox.Margin = new Thickness(Pad, 0, Pad, 8);
            generalPage.Children.Add(looksBox);
            capsuleBox.Margin = new Thickness(Pad + 4, 0, Pad + 4, 8);
            generalPage.Children.Add(capsuleBox);
            ringsBox.Margin = new Thickness(Pad + 4, 0, Pad + 4, 8);

            var opening = new StackPanel { Margin = new Thickness(Pad + 4, 0, Pad + 4, 8) };
            opening.Children.Add(SettingsHeading("Open panel with"));
            System.Windows.Automation.AutomationProperties.SetName(panelHomeChoice, "Open panel with");
            panelHomeChoice.Items.Add(new ComboBoxItem { Content = "Home", Tag = "default" });
            panelHomeChoice.Items.Add(new ComboBoxItem { Content = "Calendar", Tag = "calendar" });
            panelHomeChoice.Items.Add(new ComboBoxItem { Content = "Weather", Tag = "weather" });
            panelHomeChoice.Items.Add(new ComboBoxItem { Content = "Clipboard", Tag = "clipboard" });
            panelHomeChoice.SelectedIndex = 0;
            panelHomeChoice.SelectionChanged += delegate
            {
                var choice = panelHomeChoice.SelectedItem as ComboBoxItem;
                if (choice != null && (string)choice.Tag != panelHome && PanelHomeChanged != null)
                    PanelHomeChanged((string)choice.Tag);
            };
            panelHomeChoice.Visibility = Visibility.Collapsed;   // shown as pills; the box keeps the choice
            opening.Children.Add(panelHomeChoice);
            opening.Children.Add(Pills(panelHomeChoice));
            panelHomeResult.Foreground = NotchView.Brush(Palette.Amber);
            panelHomeResult.TextWrapping = TextWrapping.Wrap;
            panelHomeResult.Visibility = Visibility.Collapsed;   // only while there's something to say
            opening.Children.Add(panelHomeResult);
            generalPage.Children.Add(opening);
            generalPage.Children.Add(ringsBox);
            connectionsPage.Margin = new Thickness(0, 0, 0, 8);
            connectionsPage.Children.Add(Connection("google", "Google Calendar", BuildGoogle()));
            connectionsPage.Children.Add(Connection("weather", "Weather", BuildWeatherSettings()));
            connectionsPage.Children.Add(Connection("github", "GitHub checks", BuildGitHubSettings()));
            connectionsPage.Children.Add(Connection("higgsfield", "Higgsfield credits", BuildHiggsfield()));

            var notion = new StackPanel { Margin = new Thickness(Pad + 4, 0, Pad + 4, 0) };
            notion.Children.Add(Section("Ideas → Notion"));
            notion.Children.Add(Label("Notion secret"));
            Plain(secretBox);
            var secretField = new Border();
            Field(secretField, secretBox);
            notion.Children.Add(secretField);
            secretHint.FontSize = 11;
            secretHint.TextWrapping = TextWrapping.Wrap;
            secretHint.Margin = new Thickness(0, 3, 0, 8);
            notion.Children.Add(secretHint);
            notion.Children.Add(Label("Database link"));
            Plain(linkBox);
            var linkField = new Border();
            Field(linkField, linkBox);
            notion.Children.Add(linkField);
            TextBlock howTo = Hint("In Notion, open the database, then ••• → Connections and add your connection.");
            howTo.Margin = new Thickness(0, 3, 0, 8);
            notion.Children.Add(howTo);
            var save = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(saveButtonHost, Dock.Left);
            saveButtonHost.VerticalAlignment = VerticalAlignment.Top;   // keeps its size, and its place, when the result beside it wraps
            save.Children.Add(saveButtonHost);
            notionResult.FontSize = 11.5;
            notionResult.TextWrapping = TextWrapping.Wrap;
            notionResult.VerticalAlignment = VerticalAlignment.Center;
            notionResult.Margin = new Thickness(10, 0, 0, 0);
            save.Children.Add(notionResult);
            notion.Children.Add(save);
            connectionsPage.Children.Add(Connection("notion", "Ideas → Notion", notion));
            connectionsPage.Children.Add(Connection("tiles", "Tiles", BuildTileFiles()));
            ListTileFiles();

            var ideasKey = new StackPanel { Margin = new Thickness(Pad + 4, 0, Pad + 4, 0) };
            ideasKey.Children.Add(Section("Panel and Ideas"));
            shortcutText.FontSize = 13;
            shortcutText.FontWeight = FontWeights.SemiBold;
            shortcutBox.Child = shortcutText;
            shortcutBox.CornerRadius = new CornerRadius(10);
            shortcutBox.Padding = new Thickness(10, 6, 10, 6);
            shortcutBox.HorizontalAlignment = HorizontalAlignment.Left;
            shortcutBox.MinWidth = 150;
            shortcutBox.Focusable = true;
            InputMethod.SetIsInputMethodEnabled(shortcutBox, false);   // an input method would turn key presses into Key.ImeProcessed, which is no shortcut
            shortcutBox.FocusVisualStyle = null;
            shortcutBox.Cursor = Cursors.Hand;
            shortcutBox.MouseLeftButtonUp += delegate
            {
                capturing = true;
                shortcutText.Text = "Press a shortcut…";
                Keyboard.Focus(shortcutBox);
            };
            shortcutBox.PreviewKeyDown += OnShortcutKey;
            shortcutBox.LostKeyboardFocus += delegate
            {
                if (!capturing) return;
                capturing = false;
                shortcutText.Text = shortcut;
            };
            ideasKey.Children.Add(shortcutBox);
            shortcutResult.FontSize = 11;
            shortcutResult.TextWrapping = TextWrapping.Wrap;
            shortcutResult.Margin = new Thickness(0, 3, 0, 0);
            ideasKey.Children.Add(shortcutResult);
            keysPage.Children.Add(ideasKey);
            var captureSettings = new StackPanel { Margin = new Thickness(Pad + 4, 0, Pad + 4, 0) };
            captureSettings.Children.Add(Section("Capture"));
            captureShortcutText.FontSize = 13;
            captureShortcutText.FontWeight = FontWeights.SemiBold;
            captureShortcutBox.Child = captureShortcutText;
            captureShortcutBox.CornerRadius = new CornerRadius(10);
            captureShortcutBox.Padding = new Thickness(10, 6, 10, 6);
            captureShortcutBox.HorizontalAlignment = HorizontalAlignment.Left;
            captureShortcutBox.MinWidth = 150;
            captureShortcutBox.Focusable = true;
            InputMethod.SetIsInputMethodEnabled(captureShortcutBox, false);
            captureShortcutBox.FocusVisualStyle = null;
            captureShortcutBox.Cursor = Cursors.Hand;
            System.Windows.Automation.AutomationProperties.SetName(captureShortcutBox, "Capture shortcut");
            captureShortcutBox.MouseLeftButtonUp += delegate
            {
                Keyboard.Focus(captureShortcutBox);
                captureShortcutRecording = true;
                captureShortcutText.Text = "Press a shortcut...";
            };
            captureShortcutBox.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (!captureShortcutRecording || e.Key == Key.Escape) return;
                e.Handled = true;
                uint modifiers, key;
                if (!HotkeyText.FromKeys(e.Key, e.SystemKey, Keyboard.Modifiers, out modifiers, out key)) return;
                captureShortcutRecording = false;
                string refusal = HotkeyText.Refusal(modifiers, key);
                if (refusal != null) ShowCaptureShortcutResult(false, captureShortcut, refusal);
                else if (CaptureShortcutChosen != null) CaptureShortcutChosen(HotkeyText.Format(modifiers, key));
            };
            captureShortcutBox.LostKeyboardFocus += delegate
            {
                captureShortcutRecording = false;
                captureShortcutText.Text = captureShortcut;
            };
            captureSettings.Children.Add(captureShortcutBox);
            captureShortcutResult.FontSize = 11;
            captureShortcutResult.TextWrapping = TextWrapping.Wrap;
            captureShortcutResult.Margin = new Thickness(0, 3, 0, 0);
            captureSettings.Children.Add(captureShortcutResult);
            keysPage.Children.Add(captureSettings);
            MicShortcut = new ShortcutField(Section("Mute microphone"), "Mute microphone shortcut") { Margin = new Thickness(Pad + 4, 0, Pad + 4, 0) };
            keysPage.Children.Add(MicShortcut);
            TextBlock keysHint = Hint("Click one, then press the new keys. Ctrl, Alt or Win with a letter, digit, F-key or Space.");
            keysHint.Margin = new Thickness(Pad + 4, 12, Pad + 4, 0);
            keysPage.Children.Add(keysHint);
            BuildPageButtons();
            ShowSettingsPage("general");
        }

        void BuildPageButtons()
        {
            settingsPages.Children.Clear();
            pageButtons.Clear();
            foreach (string[] p in new[] { new[] { "general", "General" }, new[] { "connections", "Connections" }, new[] { "keys", "Keys" } })
            {
                string key = p[0];
                Border b = Button(CardView.MakeText(p[1], 12.5, Palette.Text, FontWeights.SemiBold), delegate { ShowSettingsPage(key); },
                    Brushes.Transparent, NotchView.Brush(Palette.Track), new Thickness(12, 4, 12, 5));
                b.Margin = new Thickness(0, 0, 4, 0);
                b.Focusable = true;
                b.FocusVisualStyle = null;
                b.BorderThickness = new Thickness(1);
                System.Windows.Automation.AutomationProperties.SetName(b, p[1] + " settings");
                b.KeyDown += delegate(object sender, KeyEventArgs e)
                {
                    if (e.Key != Key.Enter && e.Key != Key.Space) return;
                    e.Handled = true;
                    ShowSettingsPage(key);
                };
                b.GotKeyboardFocus += delegate { b.BorderBrush = NotchView.Brush(Palette.Text); };
                b.LostKeyboardFocus += delegate { b.BorderBrush = null; };
                pageButtons[key] = b;
                settingsPages.Children.Add(b);
            }
        }

        // One of the three settings pages; the picked pill sits on a light chip.
        public void ShowSettingsPage(string key)
        {
            settingsPage = key;
            generalPage.Visibility = key == "general" ? Visibility.Visible : Visibility.Collapsed;
            connectionsPage.Visibility = key == "connections" ? Visibility.Visible : Visibility.Collapsed;
            keysPage.Visibility = key == "keys" ? Visibility.Visible : Visibility.Collapsed;
            foreach (var pair in pageButtons)
            {
                Brush rest = pair.Key == key ? NotchView.Brush(Palette.Track) : Brushes.Transparent;
                pair.Value.Background = rest;
                pair.Value.Tag = rest;
                ((TextBlock)pair.Value.Child).Foreground = NotchView.Brush(pair.Key == key ? Palette.Text : Palette.Secondary);
            }
            settingsScroll.ScrollToTop();
            RaiseResized();
        }

        readonly System.Collections.Generic.List<Action> connectionRestyle = new System.Collections.Generic.List<Action>();

        // A service on the Connections page: one line with its name and how it stands ("Connected", "Off", the place),
        // which opens its setup underneath. Closed at first, so the page is a short list.
        UIElement Connection(string key, string title, UIElement setup)
        {
            var body = setup as StackPanel;
            if (body != null && body.Children.Count > 0)
            {
                var first = body.Children[0] as TextBlock;
                if (first != null && first.Text == title) body.Children.RemoveAt(0);   // the line above names it already
            }
            setup.Visibility = Visibility.Collapsed;
            var status = CardView.MakeText("", 12, Palette.Secondary, FontWeights.Normal);
            status.VerticalAlignment = VerticalAlignment.Center;
            connectionStatus[key] = status;
            var chevron = new TextBlock { Text = "\uE76C", FontFamily = new FontFamily(IconFont), FontSize = 10, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0), Foreground = NotchView.Brush(Palette.Secondary) };
            var line = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(chevron, Dock.Right);
            DockPanel.SetDock(status, Dock.Right);
            line.Children.Add(chevron);
            line.Children.Add(status);
            TextBlock name = CardView.MakeText(title, 13, Palette.Text, FontWeights.SemiBold);
            name.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(name);
            Action<bool> show = open =>
            {
                setup.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                chevron.Text = open ? "\uE70D" : "\uE76C";
                RaiseResized();
            };
            connectionOpen[key] = show;
            Border row = Button(line, delegate { show(setup.Visibility != Visibility.Visible); }, Brushes.Transparent, NotchView.Brush(Palette.Track), new Thickness(11, 9, 11, 10));
            System.Windows.Automation.AutomationProperties.SetName(row, title);
            row.CornerRadius = new CornerRadius(11);
            ((FrameworkElement)setup).Margin = new Thickness(11, 0, 11, 11);
            var box = new StackPanel();
            box.Children.Add(row);
            box.Children.Add(setup);
            var tile = new Border { Child = box, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Margin = new Thickness(Pad, 0, Pad, 8) };
            connectionRestyle.Add(delegate
            {
                Theme theme = Theme.Current;
                tile.Background = theme.Brush(theme.Tile);
                tile.BorderBrush = theme.Brush(theme.TileRim);
                name.Foreground = NotchView.Brush(Palette.Text);
                status.Foreground = chevron.Foreground = NotchView.Brush(Palette.Secondary);
            });
            return tile;
        }

        // Every page at once, each service open: the previews and the tests read the settings as one list.
        internal void ShowEverySetting()
        {
            foreach (StackPanel page in new[] { generalPage, connectionsPage, keysPage }) page.Visibility = Visibility.Visible;
            foreach (UIElement c in connectionsPage.Children)
            {
                var box = ((Border)c).Child as StackPanel;
                if (box != null && box.Children.Count == 2) box.Children[1].Visibility = Visibility.Visible;
            }
            RaiseResized();
        }

        // The Connections page with one service's setup open, as when the calendar tile says to connect it.
        public void OpenConnection(string key)
        {
            ShowSettingsPage("connections");
            Action<bool> show;
            if (connectionOpen.TryGetValue(key, out show)) show(true);
        }

        void SetConnectionStatus(string key, string text)
        {
            TextBlock status;
            if (connectionStatus.TryGetValue(key, out status)) status.Text = text;
        }

        // A choice as a row of pills, for a ComboBox that stays hidden and keeps the value (and its SelectionChanged).
        // A WPF ComboBox draws a white Windows box that matched nothing else in Capsule.
        UIElement Pills(ComboBox box)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
            Action paint = delegate
            {
                foreach (Border pill in row.Children)
                {
                    bool picked = pill.Tag == box.SelectedItem;
                    pill.Background = NotchView.Brush(picked ? Palette.Track : "#00000000");
                    pill.BorderBrush = NotchView.Brush(picked ? Palette.Text : Palette.Track);
                    ((TextBlock)pill.Child).Foreground = NotchView.Brush(picked ? Palette.Text : Palette.Secondary);
                }
            };
            foreach (ComboBoxItem item in box.Items)
            {
                ComboBoxItem choice = item;
                var pill = new Border { Child = CardView.MakeText((string)item.Content, 12.5, Palette.Text, FontWeights.SemiBold), Tag = item,
                    CornerRadius = new CornerRadius(10), Padding = new Thickness(11, 4, 11, 5), Margin = new Thickness(0, 0, 6, 6),
                    BorderThickness = new Thickness(1), Cursor = Cursors.Hand };
                System.Windows.Automation.AutomationProperties.SetName(pill, (string)item.Content);
                pill.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e) { e.Handled = true; box.SelectedItem = choice; };
                row.Children.Add(pill);
            }
            box.SelectionChanged += delegate { paint(); };
            paint();
            return row;
        }

        UIElement BuildGitHubSettings()
        {
            var section = new StackPanel { Margin = new Thickness(Pad + 4, 0, Pad + 4, 8) };
            section.Children.Add(Section("GitHub checks"));
            section.Children.Add(Label("Public repository (owner/repo, or its GitHub link)"));
            Plain(githubRepoBox);
            githubRepoBox.MaxLength = 160;
            AutomationProperties.SetName(githubRepoBox, "Public GitHub repository (owner/repo)");
            var field = new Border();
            Field(field, githubRepoBox);
            section.Children.Add(field);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            githubSave.Content = "Save repository";
            githubSave.Click += delegate { if (GitHubRepoSaved != null) GitHubRepoSaved(githubRepoBox.Text); };
            githubOff.Content = "Turn off";
            githubOff.Click += delegate { if (GitHubRepoSaved != null) GitHubRepoSaved(null); };
            buttons.Children.Add(githubSave);
            buttons.Children.Add(githubOff);
            section.Children.Add(buttons);
            githubSettingsResult.FontSize = 11;
            section.Children.Add(githubSettingsResult);
            ShowGitHubSettings("");
            return section;
        }

        internal void ShowGitHubSettings(string repo)
        {
            githubRepoBox.Text = repo;
            SetConnectionStatus("github", repo != "" ? repo : "Off");
            githubOff.Visibility = repo != "" ? Visibility.Visible : Visibility.Collapsed;   // a disabled button draws white
            ShowGitHubSettingsResult(repo == "" ? "Off. Capsule checks only public repositories." : "Saved. Capsule checks this repository without signing in.", true);
        }

        internal void ShowGitHubSettingsResult(string text, bool ok)
        {
            githubSettingsResult.Text = text;
            githubSettingsResult.Foreground = NotchView.Brush(ok ? Palette.Secondary : Palette.Amber);
            RaiseResized();
        }

        void OnShortcutKey(object sender, KeyEventArgs e)
        {
            if (!capturing || e.Key == Key.Escape) return;   // Esc still closes the panel
            e.Handled = true;
            uint modifiers, key;
            if (!HotkeyText.FromKeys(e.Key, e.SystemKey, Keyboard.Modifiers, out modifiers, out key)) return;   // only modifiers so far
            capturing = false;
            string refusal = HotkeyText.Refusal(modifiers, key);
            if (refusal != null)
            {
                ShowShortcutResult(false, shortcut, refusal);
                return;
            }
            if (ShortcutChosen != null) ShortcutChosen(HotkeyText.Format(modifiers, key));
        }

        // The pasted secret stays in the box until the Controller has kept it (SecretSaved): a save that fails, or a link
        // that is refused, must not lose it.
        void SaveNotion()
        {
            if (NotionSaved != null) NotionSaved(secretBox.Password, linkBox.Text);
        }

        // Opens the settings with what is saved now. The secret itself is never shown: only whether one is saved. The Google
        // Calendar section follows with ShowGoogle.
        public void ShowSettings(bool secretSaved, string databaseId, string currentShortcut, string currentCaptureShortcut = "Ctrl+Alt+S", bool captureRegistered = true)
        {
            secretBox.Clear();
            clientSecretBox.Clear();
            calendarLinkBox.Clear();
            SetConnectionStatus("notion", secretSaved && databaseId != "" ? "Connected" : secretSaved ? "No database yet" : "Off");
            clientOpen = false;
            clientIdFresh = true;
            secretHint.Text = secretSaved
                ? SecretSavedHint
                : "Your connection's secret, from app.notion.com/developers (Configuration tab).";
            linkBox.Text = databaseId != "" ? "https://app.notion.com/p/" + databaseId : "";
            notionResult.Text = "";
            panelHomeResult.Text = "";
            shortcut = currentShortcut;
            shortcutText.Text = currentShortcut;
            shortcutResult.Text = "Click, then press a new shortcut.";
            shortcutResult.Foreground = NotchView.Brush(Palette.Secondary);
            captureShortcut = currentCaptureShortcut;
            captureShortcutText.Text = currentCaptureShortcut;
            captureShortcutResult.Text = captureRegistered ? "Registered. Click, then press a new shortcut." : "Shortcut unavailable. Choose another shortcut.";
            captureShortcutResult.Foreground = NotchView.Brush(captureRegistered ? Palette.Green : Palette.Amber);
            if (ShowingUsage)
            {
                usage.Visibility = Visibility.Collapsed;
                if (UsageClosed != null) UsageClosed();
            }
            board.Visibility = Visibility.Collapsed;
            settings.Visibility = Visibility.Visible;
            TellMonth();
            ShowSettingsPage("general");
        }

        public void ShowBoard()
        {
            // Explicitly leaving settings hands over the client draft before clearing the secret fields.
            if (ShowingSettings && googleClient.Visibility == Visibility.Visible && (clientIdBox.Text.Trim() != "" || clientSecretBox.Password.Trim() != "") && GoogleClientDraft != null)
                GoogleClientDraft(clientIdBox.Text, clientSecretBox.Password);
            capturing = false;
            captureShortcutRecording = false;
            secretBox.Clear();
            clientSecretBox.Clear();
            calendarLinkBox.Clear();
            if (ShowingUsage)
            {
                usage.Visibility = Visibility.Collapsed;
                board.Visibility = Visibility.Visible;
                if (UsageClosed != null) UsageClosed();
                TellMonth();
                RaiseResized();
                return;
            }
            if (!ShowingSettings) return;
            ClearWeatherSearch();
            settings.Visibility = Visibility.Collapsed;
            board.Visibility = Visibility.Visible;
            TellMonth();
            RaiseResized();
        }

        // The Controller kept the pasted secret: the write-only box empties, and the hint says one is saved.
        public void SecretSaved()
        {
            secretBox.Clear();
            secretHint.Text = SecretSavedHint;
            RaiseResized();
        }

        // ok: null while a test runs.
        public void ShowNotionResult(bool? ok, string text)
        {
            notionResult.Text = (ok == true ? "✓ " : "") + text;
            notionResult.Foreground = NotchView.Brush(ok == true ? Palette.Green : ok == false ? Palette.Amber : Palette.Secondary);
            RaiseResized();
        }

        public void ShowShortcutResult(bool ok, string current, string text)
        {
            shortcut = current;
            shortcutText.Text = current;
            shortcutResult.Text = text;
            shortcutResult.Foreground = NotchView.Brush(ok ? Palette.Green : Palette.Amber);
            RaiseResized();
        }

        public void ShowCaptureShortcutResult(bool ok, string current, string text)
        {
            captureShortcut = current;
            captureShortcutText.Text = current;
            captureShortcutResult.Text = text;
            captureShortcutResult.Foreground = NotchView.Brush(ok ? Palette.Green : Palette.Amber);
            RaiseResized();
        }

        void RaiseResized() { if (Resized != null) Resized(); }

        // ---- Google Calendar settings (calendar spec §2) ----

        readonly StackPanel builtInBlock = new StackPanel();        // Sign in with Google, when this build has Capsule's own client
        readonly Border builtInButtonHost = new Border();
        readonly TextBlock builtInHint = new TextBlock();
        readonly StackPanel calendarLinkBlock = new StackPanel();   // the calendar's iCal address: the quick way, read-only
        readonly PasswordBox calendarLinkBox = new PasswordBox();   // write-only: the address is a secret
        readonly TextBlock calendarLinkHint = new TextBlock();
        readonly StackPanel calendarLinkButtons = new StackPanel { Orientation = Orientation.Horizontal };
        readonly Border ownClientHost = new Border();               // "Use your own Google client instead", while that part is hidden
        readonly StackPanel googleClient = new StackPanel();    // the client's fields and Sign in: until signed in, or after Change client
        readonly TextBox clientIdBox = new TextBox();
        readonly PasswordBox clientSecretBox = new PasswordBox();
        readonly TextBlock clientSecretHint = new TextBlock();
        readonly Border googleButtonHost = new Border();        // Sign in with Google, or Cancel while the browser is open
        readonly StackPanel googleSignedIn = new StackPanel();  // the account, Sign out and Change client
        readonly TextBlock googleAccount = new TextBlock();
        readonly Border googleSignOutHost = new Border();
        readonly Border signInAgainHost = new Border();         // "Sign in again", when the sign-in predates adding
        readonly Border changeClientHost = new Border();
        readonly StackPanel calendarChoices = new StackPanel();
        readonly TextBlock googleResult = new TextBlock();
        GoogleSettings google = new GoogleSettings();
        bool clientOpen;      // Change client was clicked: the client's fields show while signed in
        bool clientIdFresh;   // the settings just opened: the next ShowGoogle fills in the saved client ID

        public TextBox ClientIdBox { get { return clientIdBox; } }
        public PasswordBox ClientSecretBox { get { return clientSecretBox; } }
        public PasswordBox CalendarLinkBox { get { return calendarLinkBox; } }

        // ---- Higgsfield credits: the MCP server's balance tool, behind a sign-in in the browser ----

        public event Action HiggsfieldSignInClicked, HiggsfieldSignInCancelled, HiggsfieldSignOutClicked;

        readonly Border higgsfieldButtonHost = new Border { HorizontalAlignment = HorizontalAlignment.Left };
        readonly TextBlock higgsfieldResult = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        bool higgsfieldSignedIn, higgsfieldSigningIn;
        string higgsfieldStatus = "";

        StackPanel BuildHiggsfield()
        {
            var h = new StackPanel { Margin = new Thickness(Pad + 4, 0, Pad + 4, 6) };
            h.Children.Add(Section("Higgsfield credits"));
            TextBlock about = Hint("Shows the credits left on your Higgsfield plan, read from Higgsfield's MCP server with your own account. Higgsfield opens in your browser to sign in; Capsule never sees your password.");
            about.Margin = new Thickness(0, 0, 0, 8);
            h.Children.Add(about);
            h.Children.Add(higgsfieldButtonHost);
            higgsfieldResult.Foreground = NotchView.Brush(Palette.Secondary);
            h.Children.Add(higgsfieldResult);
            RenderHiggsfield();
            return h;
        }

        public void ShowHiggsfield(bool signedIn, bool signingIn, string status)
        {
            higgsfieldSignedIn = signedIn;
            higgsfieldSigningIn = signingIn;
            higgsfieldStatus = status ?? "";
            RenderHiggsfield();
        }

        void RenderHiggsfield()
        {
            higgsfieldButtonHost.Child = higgsfieldSigningIn
                ? PillButton("Cancel", delegate { if (HiggsfieldSignInCancelled != null) HiggsfieldSignInCancelled(); })
                : higgsfieldSignedIn
                    ? PillButton("Sign out", delegate { if (HiggsfieldSignOutClicked != null) HiggsfieldSignOutClicked(); })
                    : PillButton("Sign in to Higgsfield", delegate { if (HiggsfieldSignInClicked != null) HiggsfieldSignInClicked(); });
            higgsfieldResult.Text = higgsfieldStatus != "" ? higgsfieldStatus : higgsfieldSignedIn ? "Signed in. Its switch is under Rings, on the General page." : "";
            higgsfieldResult.Visibility = higgsfieldResult.Text != "" ? Visibility.Visible : Visibility.Collapsed;
            SetConnectionStatus("higgsfield", higgsfieldSignedIn ? "Connected" : "");
            RaiseResized();
        }

        StackPanel BuildGoogle()
        {
            var g = new StackPanel { Margin = new Thickness(Pad + 4, 0, Pad + 4, 6) };
            g.Children.Add(Section("Google Calendar"));
            builtInButtonHost.HorizontalAlignment = HorizontalAlignment.Left;
            builtInBlock.Children.Add(builtInButtonHost);
            builtInHint.FontSize = 11;
            builtInHint.TextWrapping = TextWrapping.Wrap;
            builtInHint.Margin = new Thickness(0, 3, 0, 10);
            builtInHint.Text = "All your calendars, your events and tasks, and adding and editing them. Google opens in your browser.";
            builtInBlock.Children.Add(builtInHint);
            g.Children.Add(builtInBlock);
            calendarLinkBlock.Children.Add(Label("Calendar link"));
            Plain(calendarLinkBox);
            var calendarLinkField = new Border();
            Field(calendarLinkField, calendarLinkBox);
            calendarLinkBlock.Children.Add(calendarLinkField);
            calendarLinkHint.FontSize = 11;
            calendarLinkHint.TextWrapping = TextWrapping.Wrap;
            calendarLinkHint.Margin = new Thickness(0, 3, 0, 8);
            calendarLinkBlock.Children.Add(calendarLinkHint);
            calendarLinkButtons.Margin = new Thickness(0, 0, 0, 6);
            calendarLinkBlock.Children.Add(calendarLinkButtons);
            g.Children.Add(calendarLinkBlock);
            ownClientHost.HorizontalAlignment = HorizontalAlignment.Left;
            ownClientHost.Margin = new Thickness(-4, 0, 0, 6);
            g.Children.Add(ownClientHost);
            googleClient.Children.Add(Label("Client ID"));
            Plain(clientIdBox);
            DataObject.AddPastingHandler(clientIdBox, OnClientIdPasting);
            var idField = new Border();
            Field(idField, clientIdBox);
            idField.Margin = new Thickness(0, 0, 0, 6);
            googleClient.Children.Add(idField);
            googleClient.Children.Add(Label("Client secret"));
            Plain(clientSecretBox);
            var secretField = new Border();
            Field(secretField, clientSecretBox);
            googleClient.Children.Add(secretField);
            clientSecretHint.FontSize = 11;
            clientSecretHint.TextWrapping = TextWrapping.Wrap;
            clientSecretHint.Margin = new Thickness(0, 3, 0, 8);
            googleClient.Children.Add(clientSecretHint);
            googleButtonHost.HorizontalAlignment = HorizontalAlignment.Left;
            googleButtonHost.Margin = new Thickness(0, 0, 0, 6);
            googleClient.Children.Add(googleButtonHost);
            g.Children.Add(googleClient);

            googleAccount.FontSize = 12.5;
            googleAccount.TextWrapping = TextWrapping.Wrap;
            googleAccount.Margin = new Thickness(0, 0, 0, 6);
            googleSignedIn.Children.Add(googleAccount);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            signInAgainHost.Margin = new Thickness(0, 0, 8, 0);
            buttons.Children.Add(signInAgainHost);
            buttons.Children.Add(googleSignOutHost);
            changeClientHost.Margin = new Thickness(8, 0, 0, 0);
            changeClientHost.VerticalAlignment = VerticalAlignment.Center;
            buttons.Children.Add(changeClientHost);
            googleSignedIn.Children.Add(buttons);
            g.Children.Add(googleSignedIn);

            g.Children.Add(calendarChoices);
            googleResult.FontSize = 11.5;
            googleResult.TextWrapping = TextWrapping.Wrap;
            googleResult.Margin = new Thickness(0, 2, 0, 4);
            g.Children.Add(googleResult);
            return g;
        }

        // The Google Calendar section as the module has it now: called when the settings open, and whenever the module
        // changes while they show. The client ID box is filled in only when the settings have just opened, so what is
        // being typed in it is never overwritten. The client secret is never shown: only whether one is saved.
        public void ShowGoogle(GoogleSettings s)
        {
            if (s.SignedIn && !google.SignedIn) clientOpen = false;   // a sign-in just worked: the client's fields fold away
            google = s;
            SetConnectionStatus("google", s.SignedIn ? (s.Account != "" ? s.Account : "Signed in") : s.LinkSaved ? "Calendar link" : "Off");
            if (clientIdFresh)
            {
                clientIdBox.Text = s.UsingBuiltIn ? "" : s.ClientId;   // Capsule's own client is never shown as yours
                clientIdFresh = false;
            }
            RenderGoogle();
            RaiseResized();
        }

        // The client's downloaded JSON pasted into Client ID: the ID goes in the box and both are handed over at once. Any
        // other paste is left as it is.
        void OnClientIdPasting(object sender, DataObjectPastingEventArgs e)
        {
            string text = e.DataObject.GetDataPresent(DataFormats.UnicodeText) ? e.DataObject.GetData(DataFormats.UnicodeText) as string : null;
            string id, secret;
            if (!GoogleClientFile.Parse(text, out id, out secret)) return;
            e.CancelCommand();
            clientIdBox.Text = id;
            clientSecretBox.Clear();
            if (GoogleClientDraft != null) GoogleClientDraft(id, secret);
        }

        // The module kept the pasted calendar link: the write-only box empties.
        public void LinkKept()
        {
            calendarLinkBox.Clear();
            RenderGoogle();
            RaiseResized();
        }

        // The module kept the pasted client secret (the sign-in with it worked): the write-only box empties.
        public void ClientSecretKept()
        {
            clientSecretBox.Clear();
            RenderGoogle();
            RaiseResized();
        }

        // Signed out: the client's fields and Sign in with Google. Signing in: the same, with Cancel. Signed in: the account
        // with Sign out and Change client, then a check box per calendar.
        void RenderGoogle()
        {
            // The calendar link first, unless signed in (the sign-in then wins). Your own client shows once it is set up, or
            // asked for.
            calendarLinkBlock.Visibility = google.SignedIn ? Visibility.Collapsed : Visibility.Visible;
            calendarLinkHint.Text = !google.LinkSaved ? LinkHint
                : "Link saved" + (google.LinkName != "" ? ": showing " + google.LinkName : "") + ". Read-only events, no Google Tasks. Paste a new one to replace it.";
            calendarLinkButtons.Children.Clear();
            calendarLinkButtons.Children.Add(PillButton("Get link", delegate { if (GoogleLinkFetch != null) GoogleLinkFetch(); }));
            Border save = PillButton("Save link", delegate { if (GoogleLinkSaved != null) GoogleLinkSaved(calendarLinkBox.Password); });
            save.Margin = new Thickness(8, 0, 0, 0);
            calendarLinkButtons.Children.Add(save);
            if (google.LinkSaved)
            {
                Border remove = PillButton("Remove link", delegate { if (GoogleLinkRemoved != null) GoogleLinkRemoved(); });
                remove.Margin = new Thickness(8, 0, 0, 0);
                calendarLinkButtons.Children.Add(remove);
            }
            // Capsule's own client first, when this build has one: one click. Signed in or signing in with it, your own
            // client's fields stay folded away until Change client.
            builtInBlock.Visibility = google.BuiltInAvailable && !google.SignedIn && !clientOpen ? Visibility.Visible : Visibility.Collapsed;
            builtInButtonHost.Child = google.SigningIn && google.UsingBuiltIn
                ? PillButton("Cancel", delegate { if (GoogleSignInCancelled != null) GoogleSignInCancelled(); })
                : PillButton("Sign in with Google", delegate { if (GoogleQuickSignIn != null) GoogleQuickSignIn(); });
            bool ownClient = clientOpen || !google.UsingBuiltIn && (google.SignedIn || google.SigningIn || google.ClientId != "" || google.SecretSaved);
            ownClientHost.Child = ownClient ? null : LinkButton("Use your own Google client instead", delegate
            {
                clientOpen = true;
                RenderGoogle();
                RaiseResized();
            });
            ownClientHost.Visibility = ownClient ? Visibility.Collapsed : Visibility.Visible;
            googleClient.Visibility = ownClient && (!google.SignedIn || clientOpen || google.SigningIn) ? Visibility.Visible : Visibility.Collapsed;
            googleSignedIn.Visibility = google.SignedIn ? Visibility.Visible : Visibility.Collapsed;
            clientSecretHint.Text = google.SecretPending ? ClientSecretPendingHint : google.SecretSaved ? ClientSecretSavedHint : ClientHint;
            googleButtonHost.Child = google.SigningIn
                ? PillButton("Cancel", delegate { if (GoogleSignInCancelled != null) GoogleSignInCancelled(); })
                : PillButton("Sign in with Google", delegate { if (GoogleSignInClicked != null) GoogleSignInClicked(clientIdBox.Text, clientSecretBox.Password); });
            googleAccount.Text = (google.Account != "" ? "Signed in as " + google.Account : "Signed in")
                + (google.NeedsSignInAgain ? ". Sign in again to let Capsule add events and tasks." : "");
            googleSignOutHost.Child = PillButton("Sign out", delegate { if (GoogleSignOutClicked != null) GoogleSignOutClicked(); });
            // A sign-in from before adding existed reads, but may not add: a new one asks Google for that too.
            signInAgainHost.Child = google.NeedsSignInAgain && !google.SigningIn
                ? PillButton("Sign in again", delegate { if (GoogleSignInClicked != null) GoogleSignInClicked("", ""); })
                : null;
            signInAgainHost.Visibility = signInAgainHost.Child != null ? Visibility.Visible : Visibility.Collapsed;
            changeClientHost.Child = LinkButton("Change client", delegate
            {
                clientOpen = true;
                RenderGoogle();
                RaiseResized();
            });
            changeClientHost.Visibility = clientOpen ? Visibility.Collapsed : Visibility.Visible;
            calendarChoices.Children.Clear();
            if (google.SignedIn && google.Calendars.Count > 0)
            {
                TextBlock label = CardView.MakeText("Calendars", 12, Palette.Secondary, FontWeights.Normal);
                label.Margin = new Thickness(0, 4, 0, 3);
                calendarChoices.Children.Add(label);
                foreach (CalendarChoice c in google.Calendars) calendarChoices.Children.Add(CalendarBox(c));
            }
            googleResult.Text = google.Status;
            googleResult.Foreground = NotchView.Brush(google.SigningIn ? Palette.Secondary : Palette.Amber);
            googleResult.Visibility = google.Status != "" ? Visibility.Visible : Visibility.Collapsed;
        }

        // A calendar's check box: its colour dot and its name, cut with "…" when it doesn't fit.
        UIElement CalendarBox(CalendarChoice c)
        {
            var label = new DockPanel();
            // The month page's small box, not Windows' own white one.
            var tick = new TextBlock();
            Border mark = MonthView.Mark(tick, c.Shown);
            mark.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(mark, Dock.Left);
            label.Children.Add(mark);
            var dot = new WEllipse { Width = 8, Height = 8, Fill = NotchView.Brush(c.Color), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(dot, Dock.Left);
            label.Children.Add(dot);
            label.Children.Add(CardView.MakeText(c.Name, 12.5, Palette.Text, FontWeights.Normal));
            var box = new CheckBox
            {
                Content = label,
                IsChecked = c.Shown,
                Template = MonthView.MakePlainCheckBox(),
                Cursor = Cursors.Hand,
                Margin = new Thickness(0, 2, 0, 2),
                VerticalContentAlignment = VerticalAlignment.Center,
                FocusVisualStyle = null,
            };
            box.Checked += delegate { tick.Text = "\uE73E"; };
            box.Unchecked += delegate { tick.Text = ""; };
            System.Windows.Automation.AutomationProperties.SetName(box, c.Name);
            string id = c.Id;
            box.Click += delegate { if (CalendarToggled != null) CalendarToggled(id, box.IsChecked == true); };
            return box;
        }

        // A quiet text button: underlined, lighting up under the mouse.
        static Border LinkButton(string text, Action click)
        {
            TextBlock t = CardView.MakeText(text, 12, Palette.Secondary, FontWeights.Normal);
            t.TextDecorations = TextDecorations.Underline;
            Border b = Button(t, click, Brushes.Transparent, NotchView.Brush(Palette.Track), new Thickness(4, 2, 4, 2));
            System.Windows.Automation.AutomationProperties.SetName(b, text);
            return b;
        }

        TextBlock Section(string text)
        {
            TextBlock t = CardView.MakeText(text, 12, Palette.Secondary, FontWeights.SemiBold);
            t.Margin = new Thickness(0, 6, 0, 6);
            settingsLabels.Add(t);
            return t;
        }

        TextBlock Label(string text)
        {
            TextBlock t = CardView.MakeText(text, 12, Palette.Secondary, FontWeights.Normal);
            t.Margin = new Thickness(0, 0, 0, 3);
            settingsLabels.Add(t);
            return t;
        }

        TextBlock Hint(string text)
        {
            TextBlock t = CardView.Wrap(CardView.MakeText(text, 11, Palette.Secondary, FontWeights.Normal));
            settingsLabels.Add(t);
            return t;
        }

        // A text box without WPF's default frame, for drawing inside a glass field.
        public static void Plain(Control box)
        {
            box.Background = Brushes.Transparent;
            box.BorderThickness = new Thickness(0);
            box.Padding = new Thickness(0);
            box.FontSize = 13;
            box.FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            box.FocusVisualStyle = null;
        }

        static void Field(Border field, UIElement content)
        {
            field.CornerRadius = new CornerRadius(10);
            field.Padding = new Thickness(10, 6, 10, 6);
            field.Child = content;
        }

        // ---- Tiles ----

        void UpdateNeedsYou(NeedsYouTile model)
        {
            needsYouHasSources = model != null && (model.HasEnabledAgent || model.Requests.Count > 0 || model.GitHub != null);
            if (model == null)
            {
                shownReviews.Clear();
                reviewRows.Children.Clear();
                reviewTimes.Clear();
                shownGitHub = null;
                githubRows.Children.Clear();
                return;
            }

            bool sameRows = shownReviews.Count == model.Requests.Count &&
                shownReviews.Zip(model.Requests, (a, b) => a.Provider == b.Provider && a.Id == b.Id && a.Queued == b.Queued).All(same => same);
            if (!sameRows || reviewRows.Children.Count == 0)
            {
                reviewRows.Children.Clear();
                reviewTimes.Clear();
                shownReviews.Clear();
                shownReviews.AddRange(model.Requests);
                if (shownReviews.Count == 0) reviewRows.Children.Add(NeedsText("No pending requests"));
                foreach (PendingReview row in shownReviews)
                {
                    var content = new StackPanel();
                    content.Children.Add(CardView.Wrap(CardView.MakeText(row.ProviderName + " · " + row.Project, 12.5, Palette.Text, FontWeights.SemiBold)));
                    TextBlock time = NeedsText("");
                    content.Children.Add(time);
                    reviewTimes.Add(time);
                    Button button = NeedsAction("Review", "Review " + row.ProviderName + " request for " + row.Project,
                        delegate { if (ReviewRequested != null) ReviewRequested(row); });
                    reviewRows.Children.Add(NeedsRow(content, button));
                }
            }
            for (int i = 0; i < shownReviews.Count; i++)
            {
                PendingReview row = shownReviews[i];
                reviewTimes[i].Text = row.Type + " · " + row.Wait(model.Now) + (row.Queued > 0 ? " · " + row.Queued + " queued" : "");
            }
            if (shownGitHub == model.GitHub) return;
            shownGitHub = model.GitHub;
            githubRows.Children.Clear();
            if (shownGitHub == null) return;
            TextBlock title = TileHeader("GitHub checks");
            title.Margin = new Thickness(0, 8, 0, 3);
            githubRows.Children.Add(title);
            githubRows.Children.Add(NeedsText(shownGitHub.Repo));
            if (shownGitHub.Status != null) githubRows.Children.Add(NeedsText(shownGitHub.Status));
            else if (shownGitHub.Failures.Count == 0 && shownGitHub.Uncertain.Count == 0 && !shownGitHub.MorePulls)
                githubRows.Children.Add(NeedsText("No failing runs found."));
            foreach (GitHubFailure failure in shownGitHub.Failures)
            {
                string pull = "PR #" + failure.Pull;
                string workflow = PromptCardModel.Shorten(PromptCardModel.Safe(failure.Workflow), 80);
                string label = workflow == "" ? pull : pull + " · " + workflow;
                string conclusion = failure.Conclusion == "timed_out" ? "Timed out" : failure.Conclusion == "startup_failure" ? "Failed to start" : "Failed";
                string repo = shownGitHub.Repo;
                long run = failure.Run;
                Button button = NeedsAction("Open run", "Open " + label + " on GitHub",
                    delegate { if (GitHubRunOpened != null) GitHubRunOpened(repo, run); });
                githubRows.Children.Add(NeedsRow(NeedsText(label + " · " + conclusion), button));
            }
            foreach (long pull in shownGitHub.Uncertain)
                githubRows.Children.Add(NeedsText("PR #" + pull + " · Couldn't see the latest run."));
            if (shownGitHub.MorePulls) githubRows.Children.Add(NeedsText("Capsule checked only the 30 newest open PRs."));
            if (shownGitHub.LastChecked > 0)
                githubRows.Children.Add(NeedsText("Last checked " + Clock.FromMs(shownGitHub.LastChecked).ToLocalTime().ToString("g", CultureInfo.CurrentCulture)));
        }

        internal void ShowReviewExpired()
        {
            reviewResult.Text = "This request is no longer pending.";
            reviewResult.Visibility = Visibility.Visible;
            RaiseResized();
        }

        internal void ClearReviewResult()
        {
            reviewResult.Visibility = Visibility.Collapsed;
        }

        static TextBlock NeedsText(string text)
        {
            return CardView.Wrap(CardView.MakeText(text, 11.5, Palette.Secondary, FontWeights.Normal));
        }

        static DockPanel NeedsRow(UIElement content, Button button)
        {
            var line = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            DockPanel.SetDock(button, Dock.Right);
            line.Children.Add(button);
            line.Children.Add(content);
            return line;
        }

        static Button NeedsAction(string label, string name, Action action)
        {
            var button = new Button { Content = label };
            AutomationProperties.SetName(button, name);
            StyleAction(button);
            button.Click += delegate { action(); };
            return button;
        }

        static void StyleAction(Button button)
        {
            button.Background = NotchView.Brush(Palette.Track);
            button.Foreground = NotchView.Brush(Palette.Text);
            button.Padding = new Thickness(12, 4, 12, 5);
            button.Margin = new Thickness(0, 4, 6, 4);
            button.VerticalAlignment = VerticalAlignment.Center;
            button.FontSize = 12.5;
            button.FontWeight = FontWeights.SemiBold;
            button.Cursor = Cursors.Hand;
            if (button.Template != null && button.Template.Resources.Contains("CapsulePill")) return;
            // Capsule's pill, as PillButton draws it, in place of Windows' grey box.
            var surface = new FrameworkElementFactory(typeof(Border), "Surface");
            surface.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            surface.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            surface.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            surface.AppendChild(content);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = surface };
            template.Resources.Add("CapsulePill", true);
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.8, "Surface"));
            template.Triggers.Add(hover);
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(UIElement.OpacityProperty, 0.8, "Surface"));
            template.Triggers.Add(focus);
            var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.4, "Surface"));
            template.Triggers.Add(off);
            button.Template = template;
        }

        UIElement UsageContent(UsageTile t)
        {
            var box = new StackPanel();
            var top = new DockPanel { LastChildFill = false };
            string provider = t.Provider;
            Border refresh = IconButton(RefreshGlyph, "Refresh", delegate { if (RefreshClicked != null) RefreshClicked(provider); });
            refresh.Margin = new Thickness(0, -4, -6, 0);
            DockPanel.SetDock(refresh, Dock.Right);
            top.Children.Add(refresh);
            top.Children.Add(new WPath
            {
                Data = Logos.For(t.Provider),
                Fill = NotchView.Brush(Palette.Text),
                Stretch = Stretch.Uniform,
                Width = 14,
                Height = 14,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
            });
            TextBlock name = CardView.MakeText(t.Title, 13, Palette.Text, FontWeights.SemiBold);
            name.VerticalAlignment = VerticalAlignment.Center;
            top.Children.Add(name);
            if (t.Plan != "") top.Children.Add(Badge(t.Plan));
            box.Children.Add(top);
            if (t.SignIn)
            {
                Border signIn = PillButton("Sign in", delegate { if (SignInClicked != null) SignInClicked(); });
                signIn.Margin = new Thickness(0, 10, 0, 4);
                signIn.HorizontalAlignment = HorizontalAlignment.Left;
                box.Children.Add(signIn);
            }
            else
            {
                var usageLine = new WrapPanel { Margin = new Thickness(0, 2, 0, 0), Opacity = t.Dimmed ? 0.45 : 1 };
                usageLine.Children.Add(CardView.BigNumber(t.Percent, 26));
                box.Children.Add(usageLine);
                // The window's name, and "high" or "near limit" at the end of its line, so both tiles' bars stay level.
                var windowLine = new DockPanel();
                string warning = Palette.UsedWarning(t.Used);
                if (warning != "")
                {
                    TextBlock word = CardView.MakeText(warning, 11, Palette.Amber, FontWeights.SemiBold);
                    word.Margin = new Thickness(6, 0, 0, 0);
                    DockPanel.SetDock(word, Dock.Right);
                    windowLine.Children.Add(word);
                }
                windowLine.Children.Add(CardView.MakeText(t.WindowLabel, 11.5, Palette.Secondary, FontWeights.Normal));
                if (warning != "" || t.WindowLabel != "") box.Children.Add(windowLine);
                if (t.ShowBar) box.Children.Add(CardView.Bar(t.Used, t.Color));
                if (t.ResetText != "") box.Children.Add(CardView.MakeText(t.ResetText, 11.5, Palette.Secondary, FontWeights.Normal));
                if (t.Freshness != "") box.Children.Add(CardView.Wrap(CardView.MakeText(t.Freshness, 10.5, Palette.Secondary, FontWeights.Normal)));
            }
            if (t.Note != "")
            {
                TextBlock note = CardView.Wrap(CardView.MakeText(t.Note, 11, Palette.Secondary, FontWeights.Normal));
                note.Margin = new Thickness(0, 4, 0, 0);
                box.Children.Add(note);
            }
            return box;
        }

        // The Calendar tile (calendar spec §2): today's events, then tomorrow's under its label, or a hint; the last list
        // dims when it is old and Google can't be reached, with why. Connected, the month is on the tile under it.
        public event Action<string> JoinClicked;   // a meeting's join link

        public const long JoinEarlyMs = 10 * 60 * 1000;   // Join shows from ten minutes before a meeting until it ends

        // A Calendar tile row, with Join beside a video meeting that is on or about to start.
        UIElement EventWithJoin(CalendarRow row)
        {
            Border line = CardView.EventLine(row);
            long now = Clock.NowMs();
            bool soon = now <= row.EndMs && row.StartMs - now <= JoinEarlyMs;
            if (row.JoinUrl == "" || !(row.Current || soon)) return line;
            var grid = new DockPanel { LastChildFill = true };
            string url = row.JoinUrl;
            Border join = PillButton("Join", delegate { if (JoinClicked != null) JoinClicked(url); });
            join.ToolTip = "Join on " + MeetingLink.Service(url);
            join.Margin = new Thickness(6, 1, 0, 1);
            line.Margin = new Thickness(-6, 0, 0, 0);   // its highlight stops short of the button
            DockPanel.SetDock(join, Dock.Right);
            grid.Children.Add(join);
            grid.Children.Add(line);
            return grid;
        }

        UIElement CalendarContent(CalendarTile t)
        {
            var box = new StackPanel();
            var top = new DockPanel { LastChildFill = false };
            TextBlock where = CardView.MakeText("Google", 11.5, Palette.Secondary, FontWeights.Normal);
            DockPanel.SetDock(where, Dock.Right);
            top.Children.Add(where);
            top.Children.Add(TileHeader("Calendar"));
            box.Children.Add(top);
            if (t.Hint != "") box.Children.Add(CardView.Wrap(CardView.MakeText(t.Hint, 12, Palette.Secondary, FontWeights.Normal)));
            var rows = new StackPanel();
            if (t.Dimmed) rows.Opacity = 0.45;
            foreach (CalendarRow row in t.Today) rows.Children.Add(EventWithJoin(row));
            if (t.Tomorrow.Count > 0)
            {
                TextBlock tomorrow = CardView.MakeText("Tomorrow", 11, Palette.Secondary, FontWeights.SemiBold);
                tomorrow.Margin = new Thickness(0, t.Today.Count > 0 ? 6 : 0, 0, 2);
                rows.Children.Add(tomorrow);
                foreach (CalendarRow row in t.Tomorrow) rows.Children.Add(CardView.EventLine(row));
            }
            box.Children.Add(rows);
            if (t.Note != "")
            {
                TextBlock note = CardView.Wrap(CardView.MakeText(t.Note, 11, Palette.Secondary, FontWeights.Normal));
                note.Margin = new Thickness(0, 4, 0, 0);
                box.Children.Add(note);
            }
            return box;
        }

        bool finishedOpen;   // the folded "2 finished" line opened

        public event Action<SessionRow> SessionClicked;   // a waiting one: its request; any other: the session in its app

        // A session's row, which a click opens.
        UIElement SessionButton(SessionRow s)
        {
            UIElement row = CardView.SessionLine(s, s.SessionId != "");
            if (s.SessionId == "" || s.Queued) return row;
            var b = (FrameworkElement)row;
            b.Cursor = Cursors.Hand;
            if (s.State != States.Waiting) b.ToolTip = (s.Tip != "" ? s.Tip + "\n" : "") + "Click to open it in " + (s.Provider == "codex" ? "Codex" : "Claude");
            b.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e) { e.Handled = true; if (SessionClicked != null) SessionClicked(s); };
            return row;
        }

        // Waiting, working and stopped sessions each get a row; finished ones fold into one line that opens on a click.
        UIElement SessionsContent(SessionsTile t)
        {
            var box = new StackPanel();
            box.Children.Add(TileHeader("Sessions"));
            if (t.Hint != "") box.Children.Add(CardView.Wrap(CardView.MakeText(t.Hint, 12, Palette.Secondary, FontWeights.Normal)));
            if (t.CodexHint != "") box.Children.Add(CardView.Wrap(CardView.MakeText(t.CodexHint, 12, Palette.Secondary, FontWeights.Normal)));
            var finished = new List<SessionRow>();
            foreach (SessionRow s in t.Rows)
            {
                if (s.Finished) { finished.Add(s); continue; }
                box.Children.Add(SessionButton(s));
            }
            if (finished.Count > 0)
            {
                bool fold = finished.Count >= 2 && finished.Count < t.Rows.Count;   // one, or nothing else to show: no need to fold
                bool open = !fold || finishedOpen;
                var names = string.Join(", ", finished.Select(f => f.Project).Distinct().Take(3));
                var line = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 3, 0, 2), Background = Brushes.Transparent, Cursor = Cursors.Hand };
                var chevron = new TextBlock { Text = open ? "\uE70E" : "\uE70D", FontFamily = new FontFamily(IconFont), FontSize = 10,
                    Foreground = NotchView.Brush(Palette.Secondary), VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(chevron, Dock.Right);
                line.Children.Add(chevron);
                line.Children.Add(CardView.MakeText(finished.Count + " finished \u00B7 " + names, 12, Palette.Secondary, FontWeights.Normal));
                System.Windows.Automation.AutomationProperties.SetName(line, finished.Count + " finished sessions");
                if (fold)
                {
                    line.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
                    {
                        e.Handled = true;
                        finishedOpen = !finishedOpen;
                        sessionsTile.Child = SessionsContent(t);
                        RaiseResized();
                    };
                    box.Children.Add(line);
                }
                if (open) foreach (SessionRow f in finished) box.Children.Add(SessionButton(f));
            }
            if (t.More > 0) box.Children.Add(CardView.MakeText("+" + t.More + " more", 12, Palette.Secondary, FontWeights.Normal));
            return box;
        }

        void BuildIdeas(IdeasTile t)
        {
            ideasRows.Children.Clear();
            foreach (IdeaRow row in t.Rows) ideasRows.Children.Add(IdeaLine(row));
            ideasFooter.Children.Clear();
            if (t.Configured && t.Waiting > 0)
                ideasFooter.Children.Add(CardView.MakeText(t.Waiting + " waiting to sync", 11.5, Palette.Secondary, FontWeights.Normal));
            if (t.Note != "")
            {
                TextBlock note = CardView.Wrap(CardView.MakeText(t.Note, 11.5, t.Configured ? Palette.Amber : Palette.Secondary, FontWeights.Normal));
                note.Margin = new Thickness(0, 4, 0, 0);
                ideasFooter.Children.Add(note);
            }
            if (t.DiskNote != "")   // ideas not safe on disk yet: amber even while Notion isn't set up
            {
                TextBlock disk = CardView.Wrap(CardView.MakeText(t.DiskNote, 11.5, Palette.Amber, FontWeights.Normal));
                disk.Margin = new Thickness(0, 4, 0, 0);
                ideasFooter.Children.Add(disk);
            }
            if (t.CanDiscard)
            {
                Border discard = PillButton("Discard it", delegate { if (DiscardClicked != null) DiscardClicked(); });
                discard.Margin = new Thickness(0, 6, 0, 0);
                discard.HorizontalAlignment = HorizontalAlignment.Left;
                ideasFooter.Children.Add(discard);
            }
        }

        UIElement IdeaLine(IdeaRow row)
        {
            var line = new Grid { Margin = new Thickness(0, 2, 0, 2), Background = Brushes.Transparent };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.Children.Add(CardView.MakeText(row.Text, 12.5, Palette.Text, FontWeights.Normal));
            bool asks;
            if (wanted.TryGetValue(askTile, out asks) && asks)   // the Ask box goes with the Claude ring
            {
                string idea = row.Text;
                Border ask = LinkButton("Ask", delegate { AskIdea(idea); });
                ask.ToolTip = "Put it in the Ask Claude box";
                ask.Margin = new Thickness(6, 0, 0, 0);
                ask.Padding = new Thickness(4, 0, 4, 0);   // no taller than the row's own text
                ask.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(ask, 2);
                line.Children.Add(ask);
            }
            string mark = "", color = Palette.Secondary;
            if (row.State == IdeaRow.Saving) mark = "saving…";
            else if (row.State == IdeaRow.Waiting) { mark = "waiting"; color = Palette.Amber; }
            else if (row.State == IdeaRow.Saved) { mark = "✓"; color = Palette.Green; }
            else if (row.State == IdeaRow.Rejected) { mark = "refused"; color = Palette.Red; }
            if (mark != "")
            {
                TextBlock m = CardView.MakeText(mark, 11.5, color, FontWeights.SemiBold);
                m.Margin = new Thickness(8, 0, 0, 0);
                Grid.SetColumn(m, 1);
                line.Children.Add(m);
            }
            if (row.Url != "")
            {
                string url = row.Url;
                line.Cursor = Cursors.Hand;
                line.ToolTip = "Open in Notion";
                line.MouseLeftButtonUp += delegate { if (IdeaOpened != null) IdeaOpened(url); };
            }
            return line;
        }

        // The Focus tile: the part and its round, the time left, and the buttons that fit the timer's state.
        UIElement FocusContent(FocusTile t)
        {
            var box = new StackPanel();
            var top = new DockPanel { LastChildFill = false };
            TextBlock heading = CardView.MakeText(t.Heading, 11.5, Palette.Secondary, FontWeights.Normal);
            DockPanel.SetDock(heading, Dock.Right);
            top.Children.Add(heading);
            top.Children.Add(TileHeader("Focus"));
            box.Children.Add(top);
            var row = new DockPanel { LastChildFill = false };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (!t.Active) buttons.Children.Add(FocusButton("Start", "start"));
            else
            {
                buttons.Children.Add(t.Paused ? FocusButton("Resume", "resume") : FocusButton("Pause", "pause"));
                buttons.Children.Add(FocusButton("Skip", "skip"));
                buttons.Children.Add(FocusButton("Stop", "stop"));
            }
            DockPanel.SetDock(buttons, Dock.Right);
            row.Children.Add(buttons);
            TextBlock time = CardView.MakeText(t.Time, 26, t.Active ? t.Color : Palette.Text, FontWeights.SemiBold);
            if (t.Paused) time.Opacity = 0.45;
            row.Children.Add(time);
            box.Children.Add(row);
            box.Children.Add(CardView.Wrap(CardView.MakeText(t.Note, 11.5, Palette.Secondary, FontWeights.Normal)));
            return box;
        }

        Border FocusButton(string text, string command)
        {
            Border b = PillButton(text, delegate { if (FocusCommand != null) FocusCommand(command); });
            b.Margin = new Thickness(6, 0, 0, 0);
            return b;
        }

        // The copies the filter and the search leave.
        List<ClipItem> ClipMatches()
        {
            string search = clipSearch.Text.Trim();
            return clipModel.Items.FindAll(i => ClipboardHistory.Matches(i.Kind, clipFilter) && ClipboardHistory.Contains(i, search));
        }

        // How many of them show: the pinned ones and ClipRows others, or all.
        int ClipShown(List<ClipItem> list) { return clipExpanded ? list.Count : Math.Min(ClipRows + list.Count(i => i.Pinned), list.Count); }

        void FillClipRows(long copiedHold)
        {
            clipRows.Children.Clear();
            List<ClipItem> list = ClipMatches();
            int shown = ClipShown(list), folded = ClipRows + list.Count(i => i.Pinned);
            if (list.Count == 0)
                clipRows.Children.Add(CardView.MakeText(clipSearch.Text.Trim() != "" ? "No copies match" : "None of this kind yet", 12, Palette.Secondary, FontWeights.Normal));
            for (int i = 0; i < shown; i++) clipRows.Children.Add(ClipLine(list[i], list[i].Key == copiedClipKey ? copiedHold : 0));
            if (list.Count <= folded) return;
            Border more = LinkButton(clipExpanded ? "Show fewer" : "Show all " + list.Count, delegate
            {
                clipExpanded = !clipExpanded;
                UpdateClipboard(clipModel);
                RaiseResized();
            });
            more.HorizontalAlignment = HorizontalAlignment.Left;
            more.Margin = new Thickness(-4, 2, 0, 0);
            clipRows.Children.Add(more);
        }

        // The Clipboard tile: Clear, a filter by kind, a search once there are more copies than fit, and the copies, each
        // copied back by a click.
        UIElement ClipboardContent(ClipboardTile t)
        {
            var box = new StackPanel();
            var top = new DockPanel { LastChildFill = false };
            if (t.Items.Any(i => !i.Pinned))
            {
                Border clear = LinkButton("Clear", delegate { if (ClipClearRequested != null) ClipClearRequested(); });
                clear.Margin = new Thickness(0, -3, -4, 0);
                DockPanel.SetDock(clear, Dock.Right);
                top.Children.Add(clear);
            }
            top.Children.Add(TileHeader("Clipboard"));
            List<ClipItem> list = ClipMatches();
            int shown = ClipShown(list);
            long hold = copiedClipUntil - Clock.NowMs();
            bool showCopied = copiedClipKey != null && hold > 0;
            if (showCopied && !list.Take(shown).Any(i => i.Key == copiedClipKey)) top.Children.Add(ClipboardCopied(hold));
            box.Children.Add(top);
            if (t.Items.Count == 0)
            {
                box.Children.Add(CardView.Wrap(CardView.MakeText("Copy something and it shows here. Kept in memory only, never saved.", 12, Palette.Secondary, FontWeights.Normal)));
                return box;
            }
            var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            chips.Children.Add(Chip("All", null));
            chips.Children.Add(Chip("Links", ClipKind.Link));
            chips.Children.Add(Chip("Images", ClipKind.Image));
            chips.Children.Add(Chip("Code", ClipKind.Code));
            chips.Children.Add(Chip("Text", ClipKind.Text));
            box.Children.Add(chips);
            if (t.Items.Count > ClipRows || clipSearch.Text != "")
            {
                var content = new Grid();
                content.Children.Add(clipSearchHint);
                content.Children.Add(clipSearch);
                var field = new Border { Background = NotchView.Brush(Palette.Track), Margin = new Thickness(0, 2, 0, 6) };
                Field(field, content);
                box.Children.Add(field);
            }
            clipRows = new StackPanel();
            FillClipRows(showCopied ? hold : 0);
            box.Children.Add(clipRows);
            return box;
        }

        Border Chip(string text, ClipKind? kind)
        {
            bool on = clipFilter == kind;
            TextBlock label = CardView.MakeText(text, 11.5, on ? Palette.Text : Palette.Secondary, on ? FontWeights.SemiBold : FontWeights.Normal);
            Border chip = Button(label, delegate
            {
                clipFilter = kind;
                clipExpanded = false;
                UpdateClipboard(clipModel);
                RaiseResized();
            }, on ? NotchView.Brush(Palette.Track) : Brushes.Transparent, NotchView.Brush(Palette.Track), new Thickness(8, 2, 8, 3));
            chip.Margin = new Thickness(0, 0, 4, 2);
            System.Windows.Automation.AutomationProperties.SetName(chip, text);
            return chip;
        }

        static TextBlock ClipboardCopied(long hold)
        {
            TextBlock label = CardView.MakeText("Copied", 11.5, Palette.Secondary, FontWeights.SemiBold);
            label.Margin = new Thickness(8, 0, 2, 0);
            label.VerticalAlignment = VerticalAlignment.Center;
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(160)) { BeginTime = TimeSpan.FromMilliseconds(hold) };
            fade.Completed += delegate { label.Visibility = Visibility.Collapsed; };
            label.BeginAnimation(OpacityProperty, fade);
            return label;
        }

        UIElement ClipLine(ClipItem item, long copiedHold)
        {
            var line = new DockPanel { LastChildFill = true };
            Border pin = IconButton(item.Pinned ? PinnedGlyph : PinGlyph, item.Pinned ? "Unpin" : "Pin: keep it on top", delegate { if (ClipPinToggled != null) ClipPinToggled(item); });
            pin.Padding = new Thickness(5, 2, 5, 2);
            pin.Opacity = item.Pinned ? 1 : 0;   // the others' pins show under the pointer
            System.Windows.Automation.AutomationProperties.SetName(pin, (item.Pinned ? "Unpin " : "Pin ") + item.Preview);
            DockPanel.SetDock(pin, Dock.Right);
            line.Children.Add(pin);
            if (copiedHold > 0)
            {
                TextBlock copied = ClipboardCopied(copiedHold);
                DockPanel.SetDock(copied, Dock.Right);
                line.Children.Add(copied);
            }
            FrameworkElement mark;
            if (item.Kind == ClipKind.Image)
                mark = new Image { Source = item.Thumb, Height = 36, MaxWidth = 96, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left };
            else if (item.Kind == ClipKind.Colour)
                mark = new WEllipse { Width = 14, Height = 14, Fill = NotchView.Brush(item.Swatch), Stroke = NotchView.Brush(Palette.Track), StrokeThickness = 1 };
            else
                mark = new TextBlock
                {
                    Text = item.Kind == ClipKind.Link ? LinkGlyph : item.Kind == ClipKind.Code ? CodeGlyph : TextGlyph,
                    FontFamily = new FontFamily(IconFont),
                    FontSize = 12,
                    Foreground = NotchView.Brush(Palette.Secondary),
                    Width = 14,
                };
            mark.Margin = new Thickness(0, 0, 8, 0);
            mark.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(mark, Dock.Left);
            line.Children.Add(mark);
            TextBlock text = CardView.MakeText(item.Preview, 12.5, Palette.Text, FontWeights.Normal);
            if (item.Kind == ClipKind.Code) text.FontFamily = new FontFamily("Cascadia Mono, Consolas");
            text.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(text);
            Border row = Button(line, delegate { if (ClipCopyRequested != null) ClipCopyRequested(item); }, Brushes.Transparent, NotchView.Brush(Palette.Track), new Thickness(4, 3, 4, 3));
            row.Margin = new Thickness(-4, 0, -4, 0);
            row.ToolTip = "Copy";
            if (!item.Pinned)
            {
                row.MouseEnter += delegate { pin.Opacity = 1; };
                row.MouseLeave += delegate { pin.Opacity = 0; };
            }
            System.Windows.Automation.AutomationProperties.SetName(row, "Copy " + (item.Kind == ClipKind.Image ? "image " : "") + item.Preview);
            return row;
        }

        // ---- Rings settings ----

        readonly StackPanel ringsBox = new StackPanel();

        // The ring switches, Clipboard history, and the focus lengths, as config.json has them now.
        public void ShowRings(Config c)
        {
            StackPanel rings = SettingsGroup(ringsBox, "Rings", true);
            string[] labels = { "Claude", "Codex", "Higgsfield", "Calendar", "Music", "Focus timer" };
            for (int i = 0; i < Config.RingNames.Length; i++)
            {
                string name = Config.RingNames[i];
                bool on = c.RingOn(name);
                bool can = !on || c.CanTurnOff(name);
                rings.Children.Add(SwitchRow(labels[i], on, can, !can ? "One ring stays on" : name == "higgsfield" ? "Shows once you sign in under Connections" : null, delegate { if (RingToggled != null) RingToggled(name, !on); }));
            }
            bool renew = c.RenewClaudeSignIn;
            rings.Children.Insert(1, SwitchRow("Renew Claude sign-in in the background", renew, true, null,
                delegate { if (ClaudeRenewalToggled != null) ClaudeRenewalToggled(!renew); }));
            StackPanel capsule = SettingsGroup(capsuleBox, "The capsule", true);
            bool slimOn = c.SlimCapsule;
            capsule.Children.Add(SwitchRow("Slim capsule", slimOn, true, "A thin line on the screen edge until you point at it", delegate { if (SlimToggled != null) SlimToggled(!slimOn); }));
            bool autostart = AutostartOn();
            capsule.Children.Add(SwitchRow("Start with Windows", autostart, true, null, delegate { if (OptionToggled != null) OptionToggled("autostart", !autostart); }));
            bool sounds = c.Sounds;
            capsule.Children.Add(SwitchRow("Sounds", sounds, true, "A short chime when a session needs you or finishes", delegate { if (OptionToggled != null) OptionToggled("sounds", !sounds); }));
            bool daily = c.DailyQuote;
            capsule.Children.Add(SwitchRow("Quote of the day", daily, true, "A line from an old book at the foot of the panel", delegate { if (OptionToggled != null) OptionToggled("daily_quote", !daily); }));
            bool alerts = c.LimitAlerts;
            capsule.Children.Add(SwitchRow("Limit alerts", alerts, true, "A notification as a limit nears, or is on pace to run out", delegate { if (OptionToggled != null) OptionToggled("limit_alerts", !alerts); }));
            bool unused = c.UnusedAlerts;
            capsule.Children.Add(SwitchRow("Remind me of an unused weekly limit", unused, true, "A day before it resets, if less than half is used", delegate { if (OptionToggled != null) OptionToggled("unused_alerts", !unused); }));
            bool finished = c.FinishedAlerts;
            capsule.Children.Add(SwitchRow("Notify when long turns finish", finished, true, null, delegate { if (OptionToggled != null) OptionToggled("finished_alerts", !finished); }));
            bool device = c.DeviceLight;
            capsule.Children.Add(SwitchRow("Show when the mic or camera is in use", device, true, "A ring while any app is using them, as Windows records it", delegate { if (OptionToggled != null) OptionToggled("device_light", !device); }));
            bool hide = c.HideFromCapture;
            capsule.Children.Add(SwitchRow("Hide from screen sharing", hide, true, "The panel, cards and news stay out of screen shares, recordings and screenshots", delegate { if (OptionToggled != null) OptionToggled("hide_from_capture", !hide); }));
            bool clip = c.ClipboardHistory;
            capsule.Children.Add(SwitchRow("Clipboard history", clip, true, "The last 25 copies, in memory only", delegate { if (ClipboardToggled != null) ClipboardToggled(!clip); }));
            if (c.RingOn("focus"))
            {
                StackPanel lengths = SettingsGroup(ringsBox, "Focus lengths", false);
                lengths.Children.Add(StepperRow("Focus", c.FocusMinutes, 5, 5, Config.MaxFocusMinutes, "focus"));
                lengths.Children.Add(StepperRow("Short break", c.ShortBreakMinutes, 1, 1, Config.MaxBreakMinutes, "short"));
                lengths.Children.Add(StepperRow("Long break, after " + FocusTimer.RoundsPerSet, c.LongBreakMinutes, 5, 5, Config.MaxBreakMinutes, "long"));
                bool quiet = c.FocusQuiet;
                lengths.Children.Add(SwitchRow("Quiet while focusing", quiet, true, "Capsule's sounds and limit alerts wait for the break", delegate { if (FocusQuietToggled != null) FocusQuietToggled(!quiet); }));
            }
            RaiseResized();
        }

        // ---- The theme gallery ----

        // Three to a row: each theme as a small panel in its own colours, for the light or dark mode Windows is in now.
        void BuildLooks()
        {
            string focused = null;   // picking one redraws them all, and the keyboard stays on it
            foreach (object old in looksBox.Children)
            {
                var was = old as Grid;
                if (was != null) foreach (FrameworkElement b in was.Children) if (b.IsKeyboardFocused) focused = (string)b.Tag;
            }
            looksBox.Children.Clear();
            TextBlock heading = SettingsHeading("Theme");
            heading.Margin = new Thickness(4, 6, 0, 4);
            looksBox.Children.Add(heading);
            var grid = new Grid();
            for (int i = 0; i < 3; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int i = 0; i < Theme.Looks.Length; i++)
            {
                if (i % 3 == 0) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Border swatch = Swatch(Theme.Looks[i]);
                Grid.SetRow(swatch, i / 3);
                Grid.SetColumn(swatch, i % 3);
                grid.Children.Add(swatch);
                if ((string)swatch.Tag == focused) swatch.Loaded += delegate { Keyboard.Focus(swatch); };
            }
            looksBox.Children.Add(grid);
        }

        Border Swatch(Theme.Look look)
        {
            Theme now = Theme.Current, theme = Theme.For(now.Light, false, look.Key);
            bool picked = look.Key == now.Key;
            string key = look.Key;

            // The panel in small: its name, two tiles with a number and a bar, and the wide one under them.
            var small = new Grid();
            small.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            small.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            small.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            small.RowDefinitions.Add(new RowDefinition());
            small.RowDefinitions.Add(new RowDefinition());
            Border first = SmallTile(theme, Bar(theme.Text, 16), SmallBar(theme, Palette.Yellow, 0.7)), second = SmallTile(theme, Bar(theme.Text, 16), SmallBar(theme, Palette.Green, 0.35));
            Grid.SetColumn(second, 2);
            Border wide = SmallTile(theme, Bar(theme.Text, 30), Bar(theme.Secondary, 48));
            wide.Margin = new Thickness(0, 5, 0, 0);
            Grid.SetRow(wide, 1);
            Grid.SetColumnSpan(wide, 3);
            small.Children.Add(first);
            small.Children.Add(second);
            small.Children.Add(wide);
            var face = new Border { Child = small, Background = theme.SurfaceBrush(), BorderBrush = theme.Brush(theme.TileRim), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10), Padding = new Thickness(7) };
            var name = CardView.MakeText(look.Name, 11.5, picked ? Palette.Text : Palette.Secondary, picked ? FontWeights.SemiBold : FontWeights.Normal);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            name.Margin = new Thickness(0, 4, 0, 0);
            Brush rest = picked ? NotchView.Brush(Palette.Text) : Brushes.Transparent;
            var ring = new Border { Child = face, BorderBrush = rest, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(14), Padding = new Thickness(2) };
            var body = new StackPanel();
            body.Children.Add(ring);
            body.Children.Add(name);

            // The picked one is outlined; the keyboard's place is, more faintly.
            var swatch = new Border { Child = body, Tag = key, Background = Brushes.Transparent, Padding = new Thickness(1, 0, 1, 6), Cursor = Cursors.Hand, Focusable = true, FocusVisualStyle = null };
            System.Windows.Automation.AutomationProperties.SetName(swatch, look.Name + " theme" + (picked ? ", on" : ""));
            Action choose = delegate { if (key != Theme.Current.Key && LookChosen != null) LookChosen(key); };
            swatch.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e) { e.Handled = true; choose(); };
            swatch.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Enter && e.Key != Key.Space) return;
                e.Handled = true;
                choose();
            };
            swatch.GotKeyboardFocus += delegate { ring.BorderBrush = NotchView.Brush(picked ? Palette.Text : Palette.Secondary); };
            swatch.LostKeyboardFocus += delegate { ring.BorderBrush = rest; };
            return swatch;
        }

        static Border SmallTile(Theme theme, UIElement top, UIElement bottom)
        {
            var rows = new StackPanel();
            rows.Children.Add(top);
            rows.Children.Add(bottom);
            return new Border { Child = rows, Background = theme.Brush(theme.Tile), BorderBrush = theme.Brush(theme.TileRim), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5),
                Padding = new Thickness(5, 1, 5, 6) };
        }

        static Grid SmallBar(Theme theme, string color, double used)
        {
            var bar = new Grid { Height = 4, Margin = new Thickness(0, 5, 0, 0) };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(used, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - used, GridUnitType.Star) });
            var track = new Border { Background = theme.Brush(theme.Track), CornerRadius = new CornerRadius(2) };
            Grid.SetColumnSpan(track, 2);
            bar.Children.Add(track);
            bar.Children.Add(new Border { Background = theme.Brush(color), CornerRadius = new CornerRadius(2) });
            return bar;
        }

        static Border Bar(Color color, double width)
        {
            return new Border { Width = width, Height = 4, CornerRadius = new CornerRadius(2), Background = Theme.Current.Brush(color), HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 5, 0, 0) };
        }

        // A heading and its rows on one tile, like the panel's own tiles. first clears what the box showed before.
        static StackPanel SettingsGroup(StackPanel box, string heading, bool first)
        {
            if (first) box.Children.Clear();
            box.Children.Add(SettingsHeading(heading));
            Theme theme = Theme.Current;
            var rows = new StackPanel();
            box.Children.Add(new Border
            {
                Child = rows,
                Background = theme.Brush(theme.Tile),
                BorderBrush = theme.Brush(theme.TileRim),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 5, 12, 5),
                Margin = new Thickness(-4, 0, -4, 6),
            });
            return rows;
        }

        static TextBlock SettingsHeading(string text)
        {
            TextBlock t = CardView.MakeText(text, 12, Palette.Secondary, FontWeights.SemiBold);
            t.Margin = new Thickness(0, 6, 0, 4);
            return t;
        }

        static UIElement SwitchRow(string label, bool on, bool enabled, string tip, Action toggle)
        {
            var row = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 3, 0, 3) };
            Border s = Switch(label, on, enabled, toggle);
            DockPanel.SetDock(s, Dock.Right);
            row.Children.Add(s);
            TextBlock text = CardView.MakeText(label, 12.5, Palette.Text, FontWeights.Normal);
            text.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(text);
            if (tip != null) row.ToolTip = tip;
            return row;
        }

        // An on/off switch: green with its knob on the right when on.
        static Border Switch(string label, bool on, bool enabled, Action toggle)
        {
            var knob = new WEllipse
            {
                Width = 14,
                Height = 14,
                Fill = on ? Brushes.White : NotchView.Brush(Palette.Secondary),
                Margin = new Thickness(2),
                HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            };
            var track = new Border
            {
                Width = 34,
                Height = 18,
                CornerRadius = new CornerRadius(9),
                Background = NotchView.Brush(on ? Palette.Green : Palette.Track),
                Child = knob,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = enabled ? 1 : 0.4,
                Cursor = enabled ? Cursors.Hand : Cursors.Arrow,
            };
            System.Windows.Automation.AutomationProperties.SetName(track, label + (on ? ", on" : ", off"));
            if (enabled) track.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e) { e.Handled = true; toggle(); };
            return track;
        }

        UIElement StepperRow(string label, int minutes, int step, int min, int max, string which)
        {
            var row = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 2, 0, 2) };
            var stepper = new StackPanel { Orientation = Orientation.Horizontal };
            Border less = PillButton(MinusSign, delegate { if (FocusLengthChanged != null) FocusLengthChanged(which, Math.Max(min, minutes - step)); });
            Border more = PillButton("+", delegate { if (FocusLengthChanged != null) FocusLengthChanged(which, Math.Min(max, minutes + step)); });
            System.Windows.Automation.AutomationProperties.SetName(less, "Shorter " + label);
            System.Windows.Automation.AutomationProperties.SetName(more, "Longer " + label);
            TextBlock value = CardView.MakeText(minutes + " min", 12.5, Palette.Text, FontWeights.SemiBold);
            value.Width = 52;
            value.TextAlignment = TextAlignment.Center;
            value.VerticalAlignment = VerticalAlignment.Center;
            stepper.Children.Add(less);
            stepper.Children.Add(value);
            stepper.Children.Add(more);
            DockPanel.SetDock(stepper, Dock.Right);
            row.Children.Add(stepper);
            TextBlock text = CardView.MakeText(label, 12.5, Palette.Text, FontWeights.Normal);
            text.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(text);
            return row;
        }

        static TextBlock TileHeader(string text)
        {
            TextBlock t = CardView.MakeText(text, 12, Palette.Secondary, FontWeights.SemiBold);
            t.Margin = new Thickness(0, 0, 0, 6);
            return t;
        }

        static Border Badge(string text)
        {
            return new Border
            {
                Background = NotchView.Brush(Palette.Track),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(5, 0, 5, 1),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = CardView.MakeText(text, 10.5, Palette.Secondary, FontWeights.Normal),
            };
        }

        // A flat button that lights up under the mouse.
        public static Border Button(UIElement content, Action click, Brush rest, Brush hover, Thickness padding)
        {
            var b = new Border { Child = content, CornerRadius = new CornerRadius(8), Padding = padding, Background = rest, Cursor = Cursors.Hand };
            b.MouseEnter += delegate { b.Background = hover; };
            b.MouseLeave += delegate { b.Background = b.Tag as Brush ?? rest; };
            b.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
            {
                e.Handled = true;
                click();
            };
            return b;
        }

        static Border IconButton(string glyph, string tip, Action click)
        {
            var icon = new TextBlock
            {
                Text = glyph,
                FontFamily = new FontFamily(IconFont),
                FontSize = 12,
                Foreground = NotchView.Brush(Palette.Secondary),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Border b = Button(icon, click, Brushes.Transparent, NotchView.Brush(Palette.Track), new Thickness(6, 5, 6, 5));
            b.ToolTip = tip;
            return b;
        }

        public static Border PillButton(string text, Action click) { return PillButton(text, click, Button); }

        // The pill's look (its colours, text and padding) on any button maker with Button's shape: the card's request view
        // makes its own, which fires only on the release that ends its own press.
        public static Border PillButton(string text, Action click, Func<UIElement, Action, Brush, Brush, Thickness, Border> button)
        {
            Color ink = Theme.Current.Text;
            Brush hover = Theme.Current.Brush(Color.FromArgb(0x60, ink.R, ink.G, ink.B));
            Border pill = button(CardView.MakeText(text, 12.5, Palette.Text, FontWeights.SemiBold), click, NotchView.Brush(Palette.Track), hover, new Thickness(12, 4, 12, 5));
            System.Windows.Automation.AutomationProperties.SetName(pill, text);   // screen readers read the text, not "Border"
            return pill;
        }
    }
}
