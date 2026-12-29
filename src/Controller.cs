using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Capsule
{
    // Runs the app on the UI thread: ticks the modules (Claude and Codex usage, Claude Code sessions, Google Calendar,
    // ideas), and keeps the notch, the hover card and the tray icon up to date. It also holds Claude Code's permission
    // prompts that the hook passes on, and shows the oldest on Claude's card (act-from-notch spec §3).
    public sealed class Controller : IDisposable
    {
        const long ClaudeActiveMs = 60 * 1000, ClaudeIdleMs = 300 * 1000, CodexEveryMs = 300 * 1000, HiggsfieldEveryMs = 600 * 1000;
        const int CmdRefresh = 1, CmdShow = 2, CmdHooks = 3, CmdAutostart = 4, CmdFolder = 5, CmdQuit = 6, CmdUpdate = 7, CmdCheckUpdates = 8, CmdCodexHooks = 9, CmdLimitAlerts = 10, CmdSounds = 11, CmdFocus = 12, CmdCapture = 13;
        const int CmdFinishedAlerts = 14, CmdWelcome = 15;
        const string ScoopUpdateCommand = "scoop update capsule";

        readonly Application app;
        Config config;
        UsageModule claude, codex;
        ClaudeUsage claudeUsage;
        SessionsModule sessions;
        IdeasModule ideas;
        CalendarModule calendar;
        WeatherModule weather;
        MusicModule music;
        GitHubMonitor github;
        UpdateCheck updates;   // a release build's once-a-day look for a newer release
        bool scoopInstall;
        CodexActivity codexActivity;
        UsageHistory history;        // token use per day and model, from the Claude Code and Codex logs
        SampleStore samples;         // the limit readings behind the pace forecast, and the alerts already shown
        UsagePeriod usagePeriod = UsagePeriod.Heat;
        int usageOffset;             // the Usage page's period: 0 now, -1 the one before
        List<IModule> modules;
        UsageModule higgsfield;                // Higgsfield's credits, once signed in to it in the settings
        HiggsfieldConnection higgsfieldLink;
        bool higgsfieldOn;                     // signed in: read once and on each change, not on every redraw
        NotchWindow notch;
        HoverCard card;
        PanelWindow panel;
        GlobalHotkey shortcut;
        GlobalHotkey micKey;     // mutes and unmutes the microphone in every app
        readonly NewsPill news = new NewsPill();   // news from the capsule itself, instead of a Windows notification
        bool attention;          // something waits on you or the mic is muted: the slim capsule stays full
        string newsTrack = "";   // the song last announced
        bool micRegistered;
        CaptureCoordinator capture;
        bool captureHidden;
        Tray tray;
        MenuOwner menuOwner;
        PromptBroker prompts;        // the requests held, and their rules
        PromptBroker codexPrompts;
        PromptServer promptServer;   // the pipe the hook asks through
        DispatcherTimer tick, screenCheck, openCard, closeCard, codexCheck, promptTick, musicTick, focusTick, clipRead, linkWatchEnd;
        bool refreshHooks = true;
        string hookProblem;
        bool codexHooksConnected;
        readonly HookHealth claudeHookHealth = new HookHealth();
        readonly TimingCounter tickTime = new TimingCounter("tick"), screenTime = new TimingCounter("screenCheck"),
            codexTime = new TimingCounter("codexCheck"), musicTime = new TimingCounter("musicTick"),
            focusTime = new TimingCounter("focusTick"), promptTime = new TimingCounter("promptTick"),
            moduleTime = new TimingCounter("modules"), folderTime = new TimingCounter("codexFolders");
        long nextTimingLog;
        bool linkWatch;   // Get link was clicked: a copied iCal address is saved, for a few minutes
        readonly FocusTimer focus = new FocusTimer();
        readonly ClipboardHistory clips = new ClipboardHistory();   // in memory only
        readonly Shelf shelf = new Shelf();
        ClipboardWatcher clipWatcher;
        long clipIgnoreUntil;   // a copy from Capsule isn't read as a new copy
        int clipRetries;        // reads tried again while another app held the clipboard
        SessionTally tally;     // each session's model and tokens, from its transcript
        readonly SessionAlerts sessionAlerts = new SessionAlerts();   // context nearly full, a waiting session's cache nearly cold
        int heldNeeds, heldDone;                              // sounds held while you focus
        readonly List<string> heldAlerts = new List<string>();   // provider usage alerts held while you focus
        bool tallyBusy;
        List<UsageModule> shown = new List<UsageModule>();
        List<CellModel> notchCells;
        string lastActivity;
        readonly SessionCues cues = new SessionCues();   // which sound a change in the sessions calls for
        FinishedAlerts finishedAlerts;
        bool fullscreen, signInOpen, menuOpen;
        bool codexWorking, codexChecking;   // a Codex turn is running; a check of Codex's logs is under way
        string codexFault;                  // the exception type the last logged fault of that check had: logged once, not every 2 s
        int notionChecks;   // counts the clicks on Save and test, so that only the latest one's result is shown
        readonly TileFolder tileFolder = new TileFolder(Paths.TilesDir);
        bool blurWorks;   // live blur is available on this PC and its windows could be made
        bool disposed;    // on the way out: nothing is drawn any more
        int hoverCell = -1, cardCell = -1;
        int calendarCell = -1;   // the calendar's cell on the capsule, under the usage cells; -1 while signed out
        int musicCell = -1;      // the music's cell on the capsule; -1 while nothing plays
        int focusCell = -1;      // the focus timer's cell; -1 while it isn't running or paused
        long musicPlayedMs;      // the last time any player was playing
        int monthYear, monthMonth;   // the month page's month, while it shows
        DateTime monthDay;           // and its selected day

        public Controller(Application app) { this.app = app; }

        public void Start()
        {
            config = Config.Load(Paths.ConfigFile);
            bool firstRun = !config.FirstRunDone;
            if (firstRun)
            {
                config.FirstRunDone = true;
                config.Save(Paths.ConfigFile);
            }
            Dictionary<string, Reading> cached = ReadingsCache.Load(Paths.ReadingsFile);
            Reading cachedClaude, cachedCodex;
            cached.TryGetValue("claude", out cachedClaude);
            cached.TryGetValue("codex", out cachedCodex);
            tally = new SessionTally(Paths.ClaudeDir);
            sessions = new SessionsModule(Paths.SessionsDir, Paths.ClaudeSettings, tally);
            finishedAlerts = new FinishedAlerts(sessions.All);
            sessions.Changed += OnSessionsChanged;
            ReadClaudeHookHealth();
            codexHooksConnected = HookSetup.IsConnected(Paths.CodexHooks);
            nextTimingLog = Clock.NowMs() + TimingCounter.HourMs;
            claudeUsage = new ClaudeUsage(Paths.ClaudeCredentials, cachedClaude) { BackgroundRenewal = config.RenewClaudeSignIn };
            claude = new UsageModule(claudeUsage, () => sessions.Activity != null ? ClaudeActiveMs : ClaudeIdleMs);
            codex = new UsageModule(new CodexUsage(Paths.CodexHome, cachedCodex), () => CodexEveryMs);
            claude.Changed += OnUsageChecked;
            codex.Changed += OnUsageChecked;
            var higgsfieldAuth = new HiggsfieldAuth();
            higgsfieldLink = new HiggsfieldConnection(Paths.HiggsfieldTokenFile, higgsfieldAuth);
            higgsfieldOn = higgsfieldLink.SignedIn;
            higgsfield = new UsageModule(new HiggsfieldUsage(Paths.HiggsfieldTokenFile, higgsfieldAuth, new HiggsfieldMcp()), () => HiggsfieldEveryMs);
            higgsfield.Changed += delegate { Guard("render", Render); };
            higgsfieldLink.Changed += delegate
            {
                higgsfieldOn = higgsfieldLink.SignedIn;
                ShowHiggsfieldIfOpen();
                Guard("render", Render);
            };
            higgsfieldLink.Signed += delegate { higgsfield.Refresh(); };
            ideas = new IdeasModule(Paths.IdeasQueueFile, Paths.IdeasDiscardedFile, Paths.NotionSecretFile, () => config.NotionDatabase, TaskScheduler.FromCurrentSynchronizationContext());
            ideas.Changed += delegate { if (panel.IsOpen) panel.Refresh(PanelNow()); };
            calendar = new CalendarModule(Paths.GoogleTokenFile, Paths.GoogleClientSecretFile, Paths.GoogleLinkFile, () => config.GoogleClientId, () => config.CalendarChoices, TaskScheduler.FromCurrentSynchronizationContext());
            calendar.Changed += delegate
            {
                Guard("render", Render);
                ShowGoogleIfOpen();
                Guard("month", ShowMonthIfOpen);
            };
            calendar.SignedOutByGoogle += delegate { tray.Balloon("Capsule", "Google ended Capsule's access to your calendar. Sign in again in Capsule's settings (⚙ in the panel)."); };
            calendar.SignedInWith += OnGoogleSignedIn;
            calendar.ClientIdChosen += OnGoogleClientIdChosen;
            weather = new WeatherModule(config.WeatherPlace, config.WeatherUnits, TaskScheduler.FromCurrentSynchronizationContext());
            weather.Changed += delegate { if (!disposed && panel.IsOpen) panel.Refresh(PanelNow()); };
            history = new UsageHistory(Paths.UsageHistoryFile, Paths.UsageDetailFile, () => UsageScanner.Discover(Paths.ClaudeDir, Paths.CodexHome));
            history.Changed += delegate { Guard("usage", ShowUsageIfOpen); };
            samples = SampleStore.Load(Paths.UsageSamplesFile);
            music = new MusicModule(new WindowsMusicSource(), TaskScheduler.FromCurrentSynchronizationContext());
            music.Changed += delegate { Guard("music render", RenderMusic); };
            modules = new List<IModule> { sessions, claude, codex, higgsfield, calendar, weather, ideas, history, music };
            scoopInstall = Updates.InstalledWithScoop(Paths.ExeDir);
            updates = new UpdateCheck(AppVersion.Current, Clock.NowMs(), TaskScheduler.FromCurrentSynchronizationContext()) { Enabled = config.CheckUpdates };
            updates.Found += delegate
            {
                if (!disposed) tray.Balloon("Capsule", "Capsule " + updates.Available + " is available. Choose it in Capsule's menu to "
                    + (scoopInstall ? "copy the update command." : "open its download page."));
            };
            codexActivity = new CodexActivity(Paths.CodexHome, folderTime);
            focus.SetLengths(config.FocusMinutes, config.ShortBreakMinutes, config.LongBreakMinutes);
            lastActivity = sessions.Activity;
            blurWorks = GlassLayer.Supported;   // asked here, on the UI thread, which then runs the blur
            Theme.Choose(config.Look);
            Theme.Refresh(blurWorks);
            Theme.Changed += OnThemeChanged;
            GlassLayer.Failed += OnGlassLayerFailed;

            openCard = NewTimer(110, OpenCard);   // long enough to pass over a ring without opening its card
            closeCard = NewTimer(200, CloseCardIfAway);
            tick = NewTimer(5000, Tick, tickTime);
            screenCheck = NewTimer(2000, CheckScreen, screenTime);
            codexCheck = NewTimer(2000, CheckCodex, codexTime);
            promptTick = NewTimer(250, delegate { Guard("prompts", PromptTick); }, promptTime);   // runs only while a request is held
            musicTick = NewTimer(1000, delegate { music.Tick(Clock.NowMs()); }, musicTime);
            focusTick = NewTimer(1000, delegate { Guard("focus", FocusTick); }, focusTime);   // runs only while the timer does
            clipRead = NewTimer(100, delegate { clipRead.Stop(); Guard("clipboard", ReadClipboard); });   // once the copying app has let go
            linkWatchEnd = NewTimer(LinkWatchMs, delegate { Guard("calendar link", EndLinkWatch); });
            clipWatcher = new ClipboardWatcher();
            clipWatcher.Changed += delegate { clipRead.Stop(); clipRead.Start(); };

            // Capsule steps aside while the Claude app's window is in front, and while the capsule is hidden (turned off,
            // or under a fullscreen app): the card can't be seen then, and holding would only delay the app's own prompt.
            prompts = new PromptBroker(() => captureHidden || !config.RingOn("claude") || !notch.IsVisible || ClaudeApp.IsInFront());
            prompts.Changed += delegate { Guard("prompts", OnPromptsChanged); };
            codexPrompts = new PromptBroker(() => captureHidden || !config.RingOn("codex") || !notch.IsVisible || CodexApp.IsInFront());
            codexPrompts.Changed += delegate { Guard("prompts", OnPromptsChanged); };

            menuOwner = new MenuOwner();
            tray = new Tray();
            tray.LeftClick += delegate { Guard("tray click", ToggleNotch); };
            tray.RightClick += delegate { Guard("tray menu", ShowMenu); };
            card = new HoverCard();
            card.View.Music.Commanded += OnMusicCommand;
            card.View.Music.SourceSelected += delegate(string key) { music.Select(key); };
            card.MouseEnter += delegate
            {
                closeCard.Stop();
                if (card.IsClosing && cardCell >= 0) Guard("card", delegate { ShowCard(cardCell); });   // back onto a folding card: it turns round
            };
            card.MouseLeave += delegate { closeCard.Start(); };
            card.Deactivated += delegate { closeCard.Start(); };   // it had the keyboard for Other…, and you clicked elsewhere
            card.View.Prompt.Acted += delegate(PromptAction action) { Guard("prompts", delegate { OnPromptActed(action); }); };
            notch = new NotchWindow();
            notch.Clicked += delegate { Guard("panel", TogglePanel); };
            notch.HoverChanged += OnHover;
            notch.RightClicked += ShowMenu;
            notch.Moved += OnMoved;
            card.Joined += notch.Join;
            panel = new PanelWindow();
            panel.View.PanelHomeChanged += value => Guard("panel opening", delegate
            {
                string previous = config.PanelHome;
                config.PanelHome = Config.NormalizePanelHome(value);
                bool saved = config.Save(Paths.ConfigFile);
                if (!saved) config.PanelHome = previous;
                panel.View.SetPanelHome(config.PanelHome);
                panel.View.ShowPanelHomeResult(saved);
            });
            github = new GitHubMonitor(TaskScheduler.FromCurrentSynchronizationContext());
            github.SetRepo(config.GitHubRepo);
            github.Changed += delegate { if (!disposed && panel.IsOpen) panel.Refresh(PanelNow()); };
            panel.View.ReviewRequested += delegate(PendingReview row) { Guard("review", delegate { ReviewPending(row); }); };
            panel.View.GitHubRunOpened += delegate(string repo, long run) { Guard("GitHub run", delegate { OpenGitHubRun(repo, run); }); };
            panel.View.GitHubRepoSaved += delegate(string repo) { Guard("GitHub settings", delegate { SaveGitHubRepo(repo); }); };
            panel.View.ShelfTile.Bind(shelf);
            notch.FileDragOver += delegate
            {
                if (!captureHidden && panel.BeginFileDragAtNotch()) Guard("shelf", delegate { OpenPanel(false, true); });
            };
            notch.FileDragLeft += panel.FileDragLeft;
            panel.View.Music.Commanded += OnMusicCommand;
            panel.View.Music.SourceSelected += delegate(string key) { music.Select(key); };
            panel.View.RefreshAllClicked += delegate { Guard("refresh", RefreshAll); };
            panel.View.RefreshClicked += delegate(string provider) { (provider == "codex" ? codex : provider == "higgsfield" ? higgsfield : claude).Refresh(); };
            panel.View.HiggsfieldSignInClicked += delegate { Guard("higgsfield sign-in", higgsfieldLink.SignIn); };
            panel.View.HiggsfieldSignInCancelled += delegate { higgsfieldLink.Cancel(); };
            panel.View.HiggsfieldSignOutClicked += delegate { Guard("higgsfield sign-out", higgsfieldLink.SignOut); };
            panel.View.SignInClicked += SignIn;
            panel.View.IdeaSubmitted += OnIdeaSubmitted;
            panel.View.IdeaOpened += OpenIdea;
            panel.View.DiscardClicked += delegate { ideas.Discard(); };
            panel.View.FocusCommand += delegate(string command) { Guard("focus", delegate { OnFocusCommand(command); }); };
            panel.View.ClipCopyRequested += delegate(ClipItem item) { Guard("clipboard", delegate { CopyBack(item); }); };
            panel.View.ClipClearRequested += delegate
            {
                clips.ClearUnpinned();
                panel.View.UpdateClipboard(ClipTile(), cleared: true);
            };
            panel.View.ClipPinToggled += item => Guard("clipboard", delegate
            {
                if (!clips.TogglePin(item))
                    tray.Balloon("Capsule", "You can pin " + ClipboardHistory.MaxPinned + " copies, " + ClipboardHistory.MaxPinnedImages + " of them images. Unpin one first.");
                panel.View.UpdateClipboard(ClipTile());
            });
            panel.View.RingToggled += delegate(string name, bool on) { Guard("rings", delegate { OnRingToggled(name, on); }); };
            panel.View.ClipboardToggled += delegate(bool on) { Guard("clipboard", delegate { OnClipboardToggled(on); }); };
            panel.View.ClaudeRenewalToggled += on => Guard("Claude renewal setting", delegate
            {
                config.RenewClaudeSignIn = claudeUsage.BackgroundRenewal = on;
                config.Save(Paths.ConfigFile);
                panel.View.ShowRings(config);
                if (config.RingOn("claude")) claude.Refresh();
            });
            panel.View.FocusLengthChanged += delegate(string which, int minutes) { Guard("focus", delegate { OnFocusLength(which, minutes); }); };
            panel.View.FocusQuietToggled += delegate(bool on) { Guard("focus", delegate { OnFocusQuiet(on); }); };
            card.View.FocusCommand += delegate(string command) { Guard("focus", delegate { OnFocusCommand(command); }); };
            panel.View.SettingsClicked += ShowSettings;
            panel.View.AskClaude += delegate(string text, bool code) { Guard("ask claude", delegate { OnAskClaude(text, code); }); };
            panel.View.AutostartOn = delegate
            {
                try { return Autostart.IsEnabled(); }
                catch (Exception) { return false; }
            };
            panel.View.TileFileToggled += (id, on) => Guard("tiles", delegate
            {
                if (on) config.TileFiles.Add(id);
                else config.TileFiles.Remove(id);
                if (!config.Save(Paths.ConfigFile)) Log.Info("tiles: couldn't write config.json; the switch holds only until Capsule restarts");
                if (panel.IsOpen) panel.Refresh(PanelNow());
            });
            panel.View.TileLinkClicked += row => Guard("tile link", delegate
            {
                Uri uri = TileFile.SafeLink(row.Link);   // https only, checked again right before it opens
                if (uri != null) System.Diagnostics.Process.Start(uri.AbsoluteUri);
            });
            panel.View.TilesFolderClicked += () => Guard("tiles folder", delegate
            {
                System.IO.Directory.CreateDirectory(Paths.TilesDir);
                System.Diagnostics.Process.Start("explorer.exe", "\"" + Paths.TilesDir + "\"");
            });
            panel.View.SampleTileClicked += () => Guard("sample tile", delegate
            {
                if (!tileFolder.AddSample()) { Log.Info("tiles: couldn't write the sample"); return; }
                config.TileFiles.Add("sample");   // you asked for this one, so it's on at once
                if (!config.Save(Paths.ConfigFile)) Log.Info("tiles: couldn't write config.json; the switch holds only until Capsule restarts");
                tileFolder.Read(Clock.NowMs(), true, config.TileFiles);
                if (panel.IsOpen) panel.Refresh(PanelNow());
            });
            panel.View.LookChosen += look => Guard("theme", delegate
            {
                config.Look = Theme.NormalizeLook(look);
                if (!config.Save(Paths.ConfigFile)) Log.Info("theme: couldn't write config.json; the theme holds only until Capsule restarts");
                Theme.Choose(config.Look);
                Theme.Refresh(blurWorks);   // raises Changed, which redraws everything
                panel.View.ShowRings(config);   // the switches' tiles are drawn with the settings, not by Restyle
            });
            panel.View.OptionToggled += (name, on) => Guard("settings", delegate { OnOptionToggled(name, on); });
            panel.View.JoinClicked += url => Guard("join", delegate { OpenJoin(url); });
            panel.View.SessionClicked += row => Guard("session", delegate { OpenSession(row); });
            panel.View.MicShortcut.Chosen += delegate(string text) { Guard("mic shortcut", delegate { OnMicShortcutChosen(text); }); };
            panel.View.NotionSaved += OnNotionSaved;
            panel.View.ShortcutChosen += OnShortcutChosen;
            panel.View.CaptureClicked += delegate { capture.Open(); };
            panel.View.CaptureShortcutChosen += OnCaptureShortcutChosen;
            panel.View.GoogleSignInClicked += delegate(string id, string secret) { Guard("calendar sign-in", delegate { calendar.SignIn(id, secret); }); };
            panel.View.GoogleSignInCancelled += delegate
            {
                calendar.CancelSignIn();
                ShowGoogleIfOpen();
            };
            panel.View.GoogleSignOutClicked += delegate { Guard("calendar sign-out", calendar.SignOut); };
            panel.View.CalendarToggled += OnCalendarToggled;
            panel.View.WeatherSearch += delegate(string text)
            {
                Guard("weather search", delegate
                {
                    weather.Search(text, CultureInfo.CurrentUICulture, delegate(List<WeatherPlace> places, string note)
                    {
                        if (panel.IsOpen && panel.View.ShowingSettings) panel.View.ShowWeatherPlaces(places, note);
                    });
                });
            };
            panel.View.WeatherSearchCancelled += weather.CancelSearch;
            panel.View.WeatherPlaceChosen += delegate(WeatherPlace place) { SaveWeather(place, config.WeatherUnits); };
            panel.View.WeatherUnitsChosen += delegate(string units) { SaveWeather(config.WeatherPlace, units); };
            panel.View.WeatherAttributionClicked += delegate
            {
                Guard("weather attribution", delegate { System.Diagnostics.Process.Start(WeatherApi.AttributionUrl); });
            };
            panel.View.MonthOpened += delegate { Guard("month", delegate { OpenMonth(panel.View.Month.FormOpen); }); };
            panel.View.UsageClicked += delegate { Guard("usage", OpenUsage); };
            panel.View.Usage.PeriodChosen += delegate(UsagePeriod p) { Guard("usage", delegate { usagePeriod = p; usageOffset = 0; ShowUsage(); }); };
            panel.View.Usage.GroupingChosen += delegate(bool byProject) { Guard("usage", delegate { SetUsageGrouping(byProject); }); };
            panel.View.Usage.ShareClicked += delegate { Guard("share card", ShowShareCard); };
            panel.View.Usage.PreviousClicked += delegate { Guard("usage", delegate { usageOffset--; ShowUsage(); }); };
            panel.View.Usage.NextClicked += delegate { Guard("usage", delegate { if (usageOffset < 0) usageOffset++; ShowUsage(); }); };
            panel.View.MonthClosed += delegate { calendar.CloseMonth(); };
            MonthView page = panel.View.Month;
            page.PreviousClicked += delegate { Guard("month", delegate { MoveMonth(-1); }); };
            page.NextClicked += delegate { Guard("month", delegate { MoveMonth(1); }); };
            page.TodayClicked += delegate { Guard("month", delegate { OpenMonth(false); }); };
            page.DaySelected += delegate(DateTime d) { Guard("month", delegate { SelectDay(d); }); };
            page.AddEventRequested += delegate(string title, bool allDay, string start, string end, string calendarId) { Guard("month", delegate { AddEvent(title, allDay, start, end, calendarId); }); };
            page.AddTaskRequested += delegate(string title, string listId) { Guard("month", delegate { AddTask(title, listId); }); };
            page.TaskToggled += delegate(string listId, string taskId, bool done) { Guard("month", delegate { calendar.SetTaskDone(listId, taskId, done, RowResult); }); };
            page.EditEventRequested += delegate(string calendarId, string eventId, string title, bool allDay, string start, string end) { Guard("month", delegate { EditEvent(calendarId, eventId, title, allDay, start, end); }); };
            page.EditTaskRequested += delegate(string listId, string taskId, string title) { Guard("month", delegate { if (calendar.RenameTask(listId, taskId, title, FormResult)) panel.View.Month.FormBusy(); }); };
            page.DeleteEventRequested += delegate(string calendarId, string eventId) { Guard("month", delegate { calendar.DeleteEvent(calendarId, eventId, RowResult); }); };
            page.DeleteTaskRequested += delegate(string listId, string taskId) { Guard("month", delegate { calendar.DeleteTask(listId, taskId, RowResult); }); };
            panel.View.GoogleLinkSaved += delegate(string text) { Guard("calendar link", delegate { if (calendar.SaveLink(text)) panel.View.LinkKept(); }); };
            panel.View.GoogleLinkRemoved += delegate { Guard("calendar link", calendar.RemoveLink); };
            panel.View.GoogleLinkFetch += delegate { Guard("calendar link", StartLinkWatch); };
            panel.View.GoogleQuickSignIn += delegate { Guard("calendar sign-in", delegate { calendar.SignInWithCapsule(); }); };
            panel.View.GoogleClientDraft += delegate(string id, string secret) { Guard("calendar client", delegate { calendar.KeepClient(id, secret); }); };
            shortcut = new GlobalHotkey();
            shortcut.Pressed += delegate { Guard("shortcut", OpenFromShortcut); };
            RegisterShortcut(config.Hotkey);
            capture = new CaptureCoordinator(CaptureVisibilityChanged);
            capture.KeepOnShelf = shelf.Keep;
            capture.Pin = PinCapture;
            capture.ShowQr = contents =>
            {
                var qrCard = new QrResultWindow(contents);
                qrCard.OpenRequested += url => Guard("qr open", delegate
                {
                    Uri uri;
                    if (Uri.TryCreate(url, UriKind.Absolute, out uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                        System.Diagnostics.Process.Start(uri.AbsoluteUri);
                });
                qrCard.CopyRequested += text => Guard("qr copy", delegate
                {
                    CaptureCoordinator.SetText(text);
                    ShowNews(CopyGlyph, "Copied", "From the QR code", 0);
                });
                Guard("capture privacy", delegate { if (config.HideFromCapture) Native.ExcludeFromCapture(new System.Windows.Interop.WindowInteropHelper(qrCard).EnsureHandle(), true); });
                qrCard.Show();
            };
            capture.TextCopied = lines =>
            {
                string copied = "Copied " + lines + (lines == 1 ? " line" : " lines") + " of text";
                if (!ShowNews(CopyGlyph, copied, "From the screen", 0)) tray.Balloon("Capsule", copied + ".");
            };
            notch.SlimWhenIdle = config.SlimCapsule;
            notch.KeepWide = () => attention || card.IsVisible || panel.IsOpen;
            panel.View.SlimToggled += on => Guard("slim capsule", delegate
            {
                config.SlimCapsule = notch.SlimWhenIdle = on;
                config.Save(Paths.ConfigFile);
                panel.View.ShowRings(config);
                notch.UpdateSlim();
            });
            if (!capture.RegisterShortcut(config.CaptureHotkey))
            {
                Log.Info("capture shortcut: " + config.CaptureHotkey + " is taken by another app");
                tray.Balloon("Capsule", config.CaptureHotkey + " is already used by another app. Pick another capture shortcut in Capsule's settings (⚙ in the panel).");
            }
            micKey = new GlobalHotkey();
            micKey.Pressed += delegate { Guard("mic", ToggleMic); };
            micRegistered = RegisterMicShortcut(config.MicHotkey);
            Guard("capture privacy", ApplyCapturePrivacy);
            if (!micRegistered) tray.Balloon("Capsule", config.MicHotkey + " is already used by another app. Pick another mute shortcut in Capsule's settings (⚙ in the panel).");
            if (sessions.HooksConnected && HookSetup.NeedsUpdate(Paths.ClaudeSettings))
            {
                // Its permission hook is stopped after 5 s: a request would leave the card before it could be answered.
                Log.Info("hooks: connected by an earlier Capsule; Reconnect to answer Claude from the capsule");
                tray.Balloon("Capsule", "To answer Claude from the capsule, choose Reconnect to Claude Code in Capsule's menu.");
            }

            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            NetworkChange.NetworkAvailabilityChanged += OnNetworkAvailabilityChanged;

            notch.Create();
            Render();
            notch.Place(config.Edge, config.Monitor, config.Y);
            ApplyGlass();
            ApplyVisibility();
            tick.Start();
            screenCheck.Start();
            if (config.RingOn("codex")) codexCheck.Start();
            if (config.RingOn("music")) musicTick.Start();
            if (config.ClipboardHistory && !clipWatcher.Start()) Log.Info("clipboard: Windows didn't let Capsule watch the clipboard");
            RestoreFocus();
            Tick();
            promptServer = new PromptServer(PromptPipe.Name, OnPromptArrived);
            Log.Info(promptServer.Start() ? "prompts: listening" : "prompts: not listening; Claude asks in the app as usual");
            Log.Info("started");
            if (firstRun) Guard("welcome", ShowWelcome);
        }

        WelcomeWindow welcome;

        // The welcome: on the first run, or from the menu. Its buttons do what the menu's own items do.
        void ShowWelcome()
        {
            if (welcome != null) { welcome.Activate(); return; }
            welcome = new WelcomeWindow(WelcomeNow(), config.Hotkey);
            welcome.Connect = provider =>
            {
                if (provider == "codex") { if (!HookSetup.IsConnected(Paths.CodexHooks)) ToggleCodexHooks(); }
                else if (!sessions.HooksConnected) ToggleHooks(false);
                return WelcomeNow();
            };
            welcome.SetAutostart = on =>
            {
                try { Autostart.Set(on, ExePath()); }
                catch (Exception e) { Log.Error("start with Windows", e); }
                return WelcomeNow();
            };
            welcome.SettingsRequested += () => Guard("welcome", delegate
            {
                welcome.Close();
                OpenPanel(false);
                ShowSettings();
                panel.View.ShowSettingsPage("connections");
            });
            welcome.Closed += delegate { welcome = null; };
            welcome.Show();
        }

        WelcomeState WelcomeNow()
        {
            bool autostart = false;
            try { autostart = Autostart.IsEnabled(); }
            catch (Exception) { }
            codexHooksConnected = HookSetup.ConnectedState(Paths.CodexHooks) ?? codexHooksConnected;
            return new WelcomeState
            {
                ClaudeHere = Directory.Exists(Paths.ClaudeDir), ClaudeConnected = sessions.HooksConnected,
                CodexHere = Directory.Exists(Paths.CodexHome), CodexConnected = codexHooksConnected, Autostart = autostart,
            };
        }

        void ShowSettings()
        {
            panel.View.ShowRings(config);
            panel.View.ShowSettings(SecretStore.Exists(Paths.NotionSecretFile), config.NotionDatabase, config.Hotkey, config.CaptureHotkey, capture.ShortcutRegistered);
            panel.View.ShowGoogle(calendar.Settings());
            ShowHiggsfieldIfOpen();
            panel.View.ShowWeatherSettings(config.WeatherPlace, config.WeatherUnits, true);
            panel.View.ShowGitHubSettings(config.GitHubRepo);
            panel.View.MicShortcut.Show(config.MicHotkey, micRegistered);
        }

        static DispatcherTimer NewTimer(int ms, Action action, TimingCounter timing = null)
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            timer.Tick += delegate
            {
                if (timing == null) { action(); return; }
                long started = TimingCounter.Start();
                try { action(); }
                finally { timing.Stop(started); }
            };
            return timer;
        }

        // Tray clicks arrive through NotifyIcon's window procedure, and check results through a task continuation;
        // an exception in either would vanish without a log line.
        internal static void Guard(string what, Action action)
        {
            try { action(); }
            catch (Exception e) { Log.Error(what, e); }
        }

        void SaveCodexHookHealth()
        {
            Guard("Codex hook health", delegate
            {
                if (!config.Save(Paths.ConfigFile)) Log.Info("Codex hook health: couldn't save config");
            });
        }

        void ReadClaudeHookHealth()
        {
            foreach (SessionStatus status in sessions.All) claudeHookHealth.Record(status.At);
        }

        void OnSessionsChanged()
        {
            ReadClaudeHookHealth();
            // A session just started working: check Claude every minute from now on, not in five.
            string activity = sessions.Activity;
            if (lastActivity == null && activity != null) claude.CheckBy(Clock.NowMs() + ClaudeActiveMs);
            lastActivity = activity;
            prompts.SessionsChanged(sessions.All);   // a session that moved on was answered in the app: Capsule lets go
            PlayCue(cues.Next(ClaudeSessionsForCues()));
            Guard("finished alerts", CheckFinishedAlerts);
            UpdateTally();
            Render();
        }

        // Claude's sessions count for sounds only while its hooks are connected and its ring is on.
        List<SessionStatus> ClaudeSessionsForCues()
        {
            return sessions.HooksConnected && config.RingOn("claude") ? sessions.All : new List<SessionStatus>();
        }

        bool HiggsfieldShown { get { return higgsfieldOn && config.RingOn("higgsfield"); } }

        // A module whose ring is off does no work: no checks, no reads.
        bool ModuleOn(IModule m)
        {
            if (m == claude) return config.RingOn("claude");
            if (m == codex) return config.RingOn("codex");
            if (m == higgsfield) return HiggsfieldShown;   // no sign-in, no checks
            if (m == calendar) return config.RingOn("calendar");
            if (m == music) return config.RingOn("music");
            if (m == history) return config.RingOn("claude") || config.RingOn("codex");   // the Usage page opens from their tiles
            return true;
        }

        // Reads what is new in the sessions' transcripts, on a worker thread; their rows are drawn again if it changed.
        void UpdateTally()
        {
            if (tallyBusy || !config.RingOn("claude") || !sessions.HooksConnected) return;
            tallyBusy = true;
            var list = new List<SessionStatus>(sessions.All);
            long now = Clock.NowMs();
            Task.Run(() => tally.Update(list, now)).ContinueWith(t =>
            {
                tallyBusy = false;
                if (!t.IsFaulted && t.Result) Guard("render", Render);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        // A sound for what needs you, unless Sounds is off. Claude's sessions count only while its hooks are connected.
        internal static bool ShouldPlayCue(Cue cue, bool appInFront)
        {
            return cue != Capsule.Cue.None && (cue != Capsule.Cue.Attention || !appInFront);
        }

        void PlayCue(Cue cue, bool forCodex = false)
        {
            if (!ShouldPlayCue(cue, cue == Capsule.Cue.Attention &&
                (forCodex ? CodexApp.IsInFront() : ClaudeApp.IsInFront()))) return;
            if (Quiet)
            {
                if (cue == Capsule.Cue.Attention) heldNeeds++;
                else heldDone++;
                return;
            }
            if (config.Sounds) Sounds.Play(cue, Clock.NowMs());
        }

        // While you focus, Capsule's own sounds and limit alerts wait for the break (the rings still glow and spin).
        bool Quiet { get { return config.FocusQuiet && config.RingOn("focus") && focus.Running && focus.Phase == FocusPhase.Focus; } }

        // What waited while you focused, in one line, or null; the count starts again.
        string HeldSummary(long now)
        {
            var parts = new List<string>();
            if (heldNeeds > 0) parts.Add(heldNeeds == 1 ? "1 request needed you" : heldNeeds + " requests needed you");
            if (heldDone > 0) parts.Add(heldDone == 1 ? "1 session finished" : heldDone + " sessions finished");
            string text = parts.Count > 0 ? "While you focused: " + string.Join(", ", parts) + "." : null;
            string alerts = string.Join("\n", heldAlerts.Concat(SessionAlertTexts(now)));
            if (alerts.Length > 0) text = (text == null ? "" : text + "\n") + alerts;
            Cue cue = heldNeeds > 0 ? Capsule.Cue.Attention : heldDone > 0 ? Capsule.Cue.Done : Capsule.Cue.None;
            heldNeeds = heldDone = 0;
            heldAlerts.Clear();
            if (text != null && cue != Capsule.Cue.None && config.Sounds) Sounds.Play(cue, now);
            return text;
        }

        // Focus is over (paused, skipped, stopped, or switched off): what waited is told now.
        void ReleaseHeld()
        {
            if (Quiet) return;
            string text = HeldSummary(Clock.NowMs());
            if (text != null) tray.Balloon("Capsule", text, OpenAlertPanel);
        }

        void SaveFocus()
        {
            if (!Files.WriteAtomic(Paths.FocusFile, Json.Write(focus.State()))) Log.Info("focus: couldn't save the timer");
        }

        // A timer that was running when Capsule closed picks up where it was (one that ran out meanwhile is let go).
        void RestoreFocus()
        {
            if (!config.RingOn("focus")) return;
            long now = Clock.NowMs();
            FocusPhase? ended = focus.Restore(Json.Obj(Json.TryParse(Files.ReadSaved(Paths.FocusFile))), now);
            if (focus.Running) focusTick.Start();
            if (ended.HasValue) tray.Balloon("Capsule", focus.EndedText(ended.Value));
            if (focus.Active) Log.Info("focus: picked up where it was");
            SaveFocus();
        }

        void OnFocusQuiet(bool on)
        {
            config.FocusQuiet = on;
            config.Save(Paths.ConfigFile);
            panel.View.ShowRings(config);
            ReleaseHeld();
        }

        void OnUsageChecked()
        {
            SaveReadings();
            Guard("limits", CheckLimits);
            Guard("render", Render);
        }

        void Tick()
        {
            Guard("meeting heads-up", MeetingHeadsUp);
            if (refreshHooks)
            {
                try
                {
                    bool codexMigrated = HookInstall.RefreshConnected();
                    refreshHooks = false;
                    if (codexMigrated)
                    {
                        if (HookHealth.SetCodexTrustPending(config, true)) SaveCodexHookHealth();
                        tray.Balloon("Capsule", "Capsule moved its Codex hook to a fixed folder. Open /hooks in Codex and trust it again to answer from the capsule.", OpenAlertPanel);
                    }
                }
                catch (Exception e)
                {
                    refreshHooks = e is IOException;
                    if (hookProblem != e.Message) Log.Error("hook staging", e);   // tried again every tick: logged once
                    hookProblem = e.Message;
                }
            }
            long now = Clock.NowMs();
            foreach (IModule m in modules)
                if (ModuleOn(m))
                {
                    long started = TimingCounter.Start();
                    try { Guard(m == claude ? "claude" : m == codex ? "codex" : m.GetType().Name, delegate { m.Tick(now); }); }
                    finally { moduleTime.Stop(started); }
                }
            ReadClaudeHookHealth();
            codexHooksConnected = HookSetup.ConnectedState(Paths.CodexHooks) ?? codexHooksConnected;
            if (now >= nextTimingLog)
            {
                nextTimingLog = now + TimingCounter.HourMs;
                Log.Info("idle timing: " + string.Join(" ", new[] { tickTime, screenTime, codexTime, musicTime, focusTime,
                    promptTime, moduleTime, folderTime }.Select(counter => counter.Take())));
            }
            Guard("updates", delegate { updates.Tick(now); });
            Guard("GitHub checks", delegate { github.Tick(now); });
            lastActivity = sessions.Activity;
            prompts.SessionsChanged(sessions.All);
            PlayCue(cues.Next(ClaudeSessionsForCues()));
            Guard("finished alerts", CheckFinishedAlerts);
            tally.Subscription = claude.Current == null || claude.Current.Plan != "" || claude.Current.Status != "signin";   // signed in to a plan, or not known yet
            UpdateTally();
            Guard("limit resets", delegate { CheckLimitResets(now); });
            Guard("session alerts", delegate { CheckSessionAlerts(now); });
            Render();
        }

        // A hook's request, on the pipe's worker thread: held (or passed straight back) on the UI thread. If anything
        // fails on the way, it goes back to the app.
        void OnPromptArrived(PromptRequest request, PromptLink link)
        {
            app.Dispatcher.BeginInvoke(new Action(delegate
            {
                try
                {
                    if (disposed)
                    {
                        link.Send(PromptReply.Passing());
                        return;
                    }
                    bool forCodex = request.Provider == "codex";
                    long now = Clock.NowMs();
                    if (forCodex)
                    {
                        if (HookHealth.RecordCodexRequest(config, now)) SaveCodexHookHealth();
                    }
                    else claudeHookHealth.Record(now);
                    PromptBroker broker = forCodex ? codexPrompts : prompts;
                    HeldPrompt held = broker.Arrive(request, delegate(PromptReply reply)
                    {
                        if (link.Send(reply) && broker == prompts && reply.Kind != PromptReply.Pass)
                            HookEvents.MarkAnswered(sessions.All.Find(s => s.SessionId == request.SessionId), request.At, Clock.NowMs());
                    }, now);
                    if (held == null) return;
                    if (broker == codexPrompts) PlayCue(Capsule.Cue.Attention, forCodex: true);
                    int id = held.Id;
                    link.WhenGone(delegate { app.Dispatcher.BeginInvoke(new Action(delegate { Guard("prompts", delegate { broker.Gone(id); }); })); });
                }
                catch (Exception e)
                {
                    Log.Error("prompts: a request couldn't be held (" + e.GetType().Name + ")", null);
                    link.Send(PromptReply.Passing());
                }
            }));
        }

        // The requests held changed: the countdown runs while there are any, and Claude's open card shows the oldest, or
        // its usage again once none is left.
        void OnPromptsChanged()
        {
            int count = prompts.Count + codexPrompts.Count;
            if (count == 0) promptTick.Stop();
            else if (!promptTick.IsEnabled) promptTick.Start();
            if (disposed) return;
            card.RequestsHeld = count > 0;
            if (count == 0 && !card.IsVisible) card.View.Prompt.Clear();
            Render();
            if (card.IsOpen && cardCell >= 0 && cardCell < shown.Count) ShowCard(cardCell);
        }

        // Every 250 ms while a request is held: the Claude app coming to the front, or a countdown ending, sends requests to
        // the app; the card's countdown line follows.
        void PromptTick()
        {
            long now = Clock.NowMs();
            prompts.Tick(now);
            codexPrompts.Tick(now);
            ShowCountdown(now);
        }

        void ShowCountdown(long now)
        {
            PromptCardModel model = card.View.Prompt.Model;
            PromptBroker broker = model != null && model.Provider == "codex" ? codexPrompts : prompts;
            if (card.IsOpen && card.View.ShowingPrompt && broker.Current != null)
                card.View.Prompt.SetCountdown(PromptCardModel.CountdownText(broker.MsLeft(now), model.AppName));
        }

        // Something done on the card, passed on exactly as the card raised it: it names the request it was built for, and
        // the broker ignores it when that is no longer the one shown. The broker redraws the card when the request
        // changes; Other… then takes the keyboard, and typing only relights Next or Send. Those two are only for the
        // request the action named, never for whichever request has come to the front since.
        void OnPromptActed(PromptAction action)
        {
            long now = Clock.NowMs();
            PromptCardModel model = card.View.Prompt.Model;
            if (model == null) return;
            PromptBroker broker = model.Provider == "codex" ? codexPrompts : prompts;
            broker.Act(action, now);
            HeldPrompt held = broker.Current;
            QuestionFlow flow = held != null && held.Id == action.Target ? held.Flow : null;
            bool typing = flow != null ? flow.OtherOpen : held != null && held.Id == action.Target && held.IsPlan && held.FeedbackOpen;
            if (action.Kind == PromptAction.Other && typing) card.TakeFocus();
            if (action.Kind == PromptAction.OtherText && flow != null) card.View.Prompt.SetCanAdvance(flow.CanAdvance);
            // Every other action redraws the card (a new request, the next question, a choice), which brings its own
            // countdown; only these two restart it without a redraw.
            if (action.Kind == PromptAction.Touch || action.Kind == PromptAction.OtherText) ShowCountdown(now);
        }

        // Every 2 s, on a worker thread: whether a Codex turn is running, from the turn events in Codex's session logs
        // (polish spec §3). Codex's ring spins while one is.
        void CheckCodex()
        {
            if (codexChecking) return;   // the last check is still reading
            codexChecking = true;
            long now = Clock.NowMs();
            Task.Run(() => codexActivity.Check(now)).ContinueWith(t =>
            {
                codexChecking = false;
                if (t.IsFaulted)   // Check doesn't throw; if it ever did, the log gets the type only, the first time and when it changes
                {
                    string type = t.Exception.GetBaseException().GetType().Name;
                    if (type != codexFault)
                    {
                        codexFault = type;
                        Log.Error("codex activity: " + type, null);
                    }
                    return;   // the last answer stands
                }
                Guard("codex finished alerts", CheckCodexFinished);
                string shape = string.Join("|", codexActivity.Chats.Select(c => c.Id + c.State));
                if (t.Result == codexWorking && shape == codexShape) return;
                codexShape = shape;
                if (codexWorking && !t.Result && codexActivity.TurnCompleted) PlayCue(Capsule.Cue.Done);
                codexWorking = t.Result;
                Guard("render", Render);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        string codexShape = "";   // which chats there are and what each is doing, to redraw when that changes
        readonly FinishedAlerts codexFinished = new FinishedAlerts(new SessionStatus[0]);

        // Each Codex chat's own "finished after 12 min", as Claude's sessions have.
        void CheckCodexFinished()
        {
            var chats = codexActivity.Chats.Where(c => c.Id != "").Select(c => new SessionStatus
                { SessionId = c.Id, State = c.State, At = c.AtMs, Project = c.Project != "" ? c.Project : "Codex" });
            foreach (string text in codexFinished.Check(chats, config.FinishedAlerts, Quiet, CodexApp.IsInFront))
            {
                tray.Balloon("Capsule", text, OpenAlertPanel);
                Log.Info("codex: finished alert shown");
            }
        }

        List<SessionRow> CodexRows(long now) { return SessionRow.ListForCodex(codexActivity.Chats, now, id => codexPrompts.HeldFor(id) != null); }

        // The network is back (Wi-Fi reconnecting after sleep, say): modules whose last try got no reply try again now.
        void OnNetworkAvailabilityChanged(object sender, NetworkAvailabilityEventArgs e)
        {
            if (!e.IsAvailable) return;
            app.Dispatcher.BeginInvoke(new Action(delegate
            {
                foreach (IModule m in modules) m.NetworkBack();
            }));
        }

        void SaveReadings()
        {
            try { ReadingsCache.Save(Paths.ReadingsFile, new[] { claude.Current, codex.Current }); }
            catch (Exception e) { Log.Error("save readings", e); }
        }

        void Render()
        {
            if (disposed) return;   // a check that ends while the way out pumps the dispatcher (GlassLayer.Stop)
            long now = Clock.NowMs();
            string activity = sessions.Activity;
            shown = new List<UsageModule>();
            if (config.RingOn("claude")) shown.Add(claude);
            if (config.RingOn("codex") && (codex.Current.Status != "none" || codexPrompts.Count > 0)) shown.Add(codex);
            string codexActivityNow = codexPrompts.Count > 0 ? States.Waiting : codexWorking ? States.Working : null;
            List<CellModel> cells = shown.Select(m => m.Cell(m == codex ? codexActivityNow : activity, now)).ToList();
            if (HiggsfieldShown && higgsfield.Current.Status != "none") cells.Add(higgsfield.Cell(null, now));   // after Claude and Codex; no card of its own
            calendarCell = -1;
            if (config.RingOn("calendar") && calendar.Connected)   // under Claude and Codex, while there is a link or a sign-in (calendar spec §2)
            {
                calendarCell = cells.Count;
                cells.Add(calendar.Cell(now, CultureInfo.CurrentCulture));
            }
            musicCell = -1;
            if (MusicShown(now))
            {
                musicCell = cells.Count;
                cells.Add(music.Current.Cell());
            }
            focusCell = -1;
            if (config.RingOn("focus") && focus.Active)
            {
                focusCell = cells.Count;
                cells.Add(focus.Cell(now));
            }
            bool micMuted;
            if (SystemVolume.TryReadMic(out micMuted) && micMuted)   // read every time: Windows or another app may have changed it
                cells.Add(new CellModel { Provider = "mic", Glyph = MicOffGlyph, Text = "Muted", ShowArc = true, Used = 100, ArcColor = Palette.Red });
            else micMuted = false;
            deviceCell = -1;
            deviceNow = config.DeviceLight ? DeviceUse.Read() : new DeviceUse.Now();
            if (deviceNow.Any)
            {
                // An amber ring while an app is using the mic or camera; hover it for which.
                deviceCell = cells.Count;
                bool camera = deviceNow.Camera.Count > 0;
                cells.Add(new CellModel { Provider = "device", Glyph = camera ? VideoGlyph : MicGlyph, Text = camera ? "Cam" : "Mic", ShowArc = true, Used = 100, ArcColor = Palette.Amber });
            }
            attention = micMuted || activity == States.Waiting || codexPrompts.Count > 0 || prompts.Current != null;
            if (card.IsVisible && cardCell >= cells.Count) HideCard();   // its cell is gone (signed out, say)
            notchCells = cells;
            notch.SetCells(cells);
            LimitWindow headline = config.RingOn("claude") ? claude.Current.DisplayWindow : null;
            tray.Update(headline != null ? (double?)headline.Used : null, TrayText());
            // Not while it folds: that would turn it round. Nor while it shows a request: OnPromptsChanged redraws that.
            if (card.IsOpen && cardCell >= 0 && !card.View.ShowingPrompt) ShowCard(cardCell);
            if (panel.IsOpen) panel.Refresh(PanelNow());
            notch.UpdateSlim();
        }

        // The one-second music update changes only its faces; the rest of the board keeps its controls and focus.
        void RenderMusic()
        {
            if (disposed || notchCells == null) return;
            // Music started, or stopped long enough ago: the cell comes or goes, and the capsule is laid out again.
            if (MusicShown(Clock.NowMs()) != (musicCell >= 0)) { Render(); return; }
            if (panel.IsOpen && config.RingOn("music")) panel.RefreshMusic(music.Current);
            if (musicCell < 0 || musicCell >= notchCells.Count) return;
            AnnounceTrack();
            notchCells[musicCell] = music.Current.Cell();
            notch.SetCells(notchCells);
            if (card.IsOpen && cardCell == musicCell) ShowCard(musicCell);
        }

        // A song that starts playing gets a moment beside its ring: its title and artist. Not while focusing quietly.
        void AnnounceTrack()
        {
            MusicTrack t = music.Current.Selected;
            if (t == null || !t.Playing || t.Title == "") return;
            string key = t.Source + "\n" + t.Title + "\n" + t.Artist;
            if (key == newsTrack) return;
            newsTrack = key;
            if (!Quiet) ShowNews(MusicGlyph, t.Title, t.Artist, musicCell);
        }

        const string CopyGlyph = "\uE8C8", MusicGlyph = "\uE8D6", MicGlyph = "\uE720";   // Copy, Audio, Microphone in the icon fonts

        // News beside a ring, unfolding from it. False, and nothing shown, while the capsule is hidden or its card or the
        // panel is open: a request or the panel always comes first.
        bool ShowNews(string glyph, string title, string detail, int cell, Action action = null, int showMs = NewsPill.ShowMs)
        {
            if (disposed || captureHidden || !notch.IsVisible || card.IsVisible || panel.IsOpen || notchCells == null || notchCells.Count == 0) return false;
            if (cell < 0 || cell >= notchCells.Count) cell = 0;
            news.Show(glyph, title, detail, notch.CellScreenRect(cell), notch.LeftEdge, notch.Monitor, action, showMs, notch.TopEdge);
            return true;
        }

        bool MusicShown(long now)
        {
            if (!config.RingOn("music")) return false;
            if (music.Current.Tracks.Exists(t => t.Playing)) musicPlayedMs = now;
            return MusicSelection.ShowCell(music.Current, now, musicPlayedMs);
        }

        // The capsule back above the panel and the card. Their shadow room reaches over its inner edge, and a window that
        // was just shown or activated sits above the capsule until this runs, so a click on that edge would hit the
        // shadow instead of the capsule. Not while its menu is open: that would lift it over the menu.
        void NotchOnTop()
        {
            if (notch.IsVisible && !menuOpen) notch.KeepOnTop();
        }

        PanelModel PanelNow()
        {
            long now = Clock.NowMs();
            return new PanelModel
            {
                PanelHome = config.PanelHome,
                Claude = config.RingOn("claude") ? claude.Tile(now, CultureInfo.CurrentCulture) : null,
                Codex = config.RingOn("codex") ? codex.Tile(now, CultureInfo.CurrentCulture) : null,
                Higgsfield = HiggsfieldShown ? higgsfield.Tile(now, CultureInfo.CurrentCulture) : null,
                Sessions = PanelSessions(now),
                Calendar = config.RingOn("calendar") ? calendar.Tile(now, CultureInfo.CurrentCulture) : null,
                Weather = weather.Tile(now),
                Music = config.RingOn("music") ? music.Current : null,
                Focus = config.RingOn("focus") ? FocusTile.From(focus, now, CultureInfo.CurrentCulture) : null,
                Clipboard = ClipTile(),
                Ideas = ideas.Tile(),
                NeedsYou = NeedsYouTile.From(config.RingOn("claude") ? prompts : null, config.RingOn("codex") ? codexPrompts : null, github.Current, now),
                TileFiles = new TileFilesModel { Files = tileFolder.Read(now, false, config.TileFiles), On = config.TileFiles, Left = tileFolder.Left, Now = now },
                Quote = config.DailyQuote ? Quotes.ForDay(DateTime.Today) : null,
            };
        }

        SessionsTile PanelSessions(long now)
        {
            SessionsTile tile = config.RingOn("claude") ? sessions.Tile(now, tally.For) : null;
            if (tile != null && sessions.HooksConnected && claudeHookHealth.NeedsPanelHint(now))
                tile.Hint = "Claude: " + claudeHookHealth.Text(now);
            if (config.RingOn("codex"))
            {
                List<SessionRow> chats = CodexRows(now);
                if (tile == null && chats.Count > 0) tile = new SessionsTile();
                if (tile != null) tile.AddCodex(chats);
            }
            string codexHint = HookHealth.CodexPanelHint(config);
            if (config.RingOn("codex") && codexHooksConnected && codexHint != "")
            {
                if (tile == null) tile = new SessionsTile();
                tile.CodexHint = "Codex: " + codexHint;
            }
            if (tile != null)
                foreach (SessionRow row in tile.Rows)
                    row.BindReview(row.Provider == "codex" ? codexPrompts : prompts);
            return tile;
        }

        ClipboardTile ClipTile()
        {
            return config.ClipboardHistory ? new ClipboardTile { Items = clips.Listed() } : null;
        }

        // ---- Rings, the focus timer and the clipboard ----

        // A switch in Settings. Off, the ring's work stops too, and requests it holds go to the app.
        void OnRingToggled(string name, bool on)
        {
            if (!on && !config.CanTurnOff(name)) return;
            config.Rings[name] = on;
            if (!config.Save(Paths.ConfigFile)) Log.Info("rings: couldn't write config.json; the switch holds only until Capsule restarts");
            Log.Info("rings: " + name + (on ? " on" : " off"));
            switch (name)
            {
                case "claude":
                    if (on) claude.Refresh();
                    else prompts.ReleaseAll();
                    break;
                case "codex":
                    if (on)
                    {
                        codexCheck.Start();
                        codex.Refresh();
                    }
                    else
                    {
                        codexCheck.Stop();
                        codexWorking = false;
                        codexPrompts.ReleaseAll();
                    }
                    break;
                case "higgsfield":
                    if (on && higgsfieldOn) higgsfield.Refresh();
                    break;
                case "calendar":
                    if (on) calendar.Refresh();
                    break;
                case "music":
                    if (on)
                    {
                        musicTick.Start();
                        music.Refresh();
                    }
                    else musicTick.Stop();
                    break;
                case "focus":
                    if (!on)
                    {
                        focus.Stop();
                        focusTick.Stop();
                        SaveFocus();
                        ReleaseHeld();
                    }
                    break;
            }
            panel.View.ShowRings(config);
            Render();
        }

        void OnClipboardToggled(bool on)
        {
            config.ClipboardHistory = on;
            if (!config.Save(Paths.ConfigFile)) Log.Info("clipboard: couldn't write config.json; the switch holds only until Capsule restarts");
            if (on)
            {
                if (!clipWatcher.Start()) Log.Info("clipboard: Windows didn't let Capsule watch the clipboard");
            }
            else
            {
                clipWatcher.Stop();
                clipRead.Stop();
                clips.Clear();
            }
            panel.View.ShowRings(config);
            Render();
        }

        void OnFocusLength(string which, int minutes)
        {
            if (which == "focus") config.FocusMinutes = Math.Max(1, Math.Min(Config.MaxFocusMinutes, minutes));
            else if (which == "short") config.ShortBreakMinutes = Math.Max(1, Math.Min(Config.MaxBreakMinutes, minutes));
            else if (which == "long") config.LongBreakMinutes = Math.Max(1, Math.Min(Config.MaxBreakMinutes, minutes));
            else return;
            config.Save(Paths.ConfigFile);
            focus.SetLengths(config.FocusMinutes, config.ShortBreakMinutes, config.LongBreakMinutes);
            panel.View.ShowRings(config);
            Render();
        }

        void OnFocusCommand(string command)
        {
            long now = Clock.NowMs();
            switch (command)
            {
                case "start": focus.Start(now); break;
                case "pause": focus.Pause(now); break;
                case "resume": focus.Resume(now); break;
                case "skip": focus.Skip(now); break;
                case "stop": focus.Stop(); break;
                default: return;
            }
            if (focus.Running) focusTick.Start();
            else focusTick.Stop();
            SaveFocus();
            ReleaseHeld();
            Render();
            if (card.IsOpen && cardCell >= 0 && cardCell == focusCell) ShowCard(focusCell);
        }

        // Every second while the timer runs: a part that ended is marked by a sound and a notification, and the ring and
        // the open Focus tile count down. Nothing else is redrawn.
        void FocusTick()
        {
            long now = Clock.NowMs();
            FocusPhase? ended = focus.Tick(now);
            if (ended.HasValue)
            {
                // The end of focus also tells what waited meanwhile; its chime is the one sound for both.
                string held = ended.Value == FocusPhase.Focus ? HeldSummary(now) : null;
                if (held == null) PlayCue(Capsule.Cue.Done);
                tray.Balloon("Capsule", focus.EndedText(ended.Value) + (held != null ? "\n" + held : ""),
                    held != null ? (Action)OpenAlertPanel : null);
                SaveFocus();
            }
            if (notchCells != null && focusCell >= 0 && focusCell < notchCells.Count)
            {
                notchCells[focusCell] = focus.Cell(now);
                notch.SetCells(notchCells);
            }
            if (panel.IsOpen && !panel.View.ShowingSettings) panel.View.UpdateFocus(FocusTile.From(focus, now, CultureInfo.CurrentCulture));
            if (card.IsOpen && cardCell >= 0 && cardCell == focusCell) ShowCard(focusCell);
        }

        // The clipboard changed: what is on it now joins the history, unless it is private or was copied by Capsule.
        // Nothing about it is logged but the type of a failure.
        void ReadClipboard() { ReadClipboard(ClipboardHistory.Read); }

        internal void ReadClipboard(Func<long, ClipItem> read)
        {
            if (linkWatch && CatchCalendarLink()) return;
            if (!config.ClipboardHistory) return;
            long now = Clock.NowMs();
            if (now < clipIgnoreUntil) return;
            ClipItem item;
            try { item = read(now); }
            catch (Exception e)
            {
                // Another app still holds it: try again a little later, a few times.
                if (clipRetries++ < 3) clipRead.Start();
                else
                {
                    clipRetries = 0;
                    Log.Info("clipboard: couldn't read a copy (" + e.GetType().Name + ")");
                }
                return;
            }
            clipRetries = 0;
            if (clips.Add(item) && panel.IsOpen) panel.View.UpdateClipboard(ClipTile());
        }

        const string GoogleSettingsPage = "https://calendar.google.com/calendar/r/settings";
        const int LinkWatchMs = 5 * 60 * 1000;

        // Get link: Google Calendar's settings open in the browser, and for the next few minutes the clipboard is watched
        // for the calendar's secret iCal address. Copying it there is all that's left: it is saved at once.
        void StartLinkWatch()
        {
            try { System.Diagnostics.Process.Start(GoogleSettingsPage); }
            catch (Exception e) { Log.Error("open google calendar", e); return; }
            if (!clipWatcher.Start())
            {
                Log.Info("calendar link: Windows didn't let Capsule watch the clipboard");   // pasting into the box still works
                return;
            }
            linkWatch = true;
            linkWatchEnd.Stop();
            linkWatchEnd.Start();
        }

        void EndLinkWatch()
        {
            linkWatchEnd.Stop();
            linkWatch = false;
            if (!config.ClipboardHistory) clipWatcher.Stop();
        }

        // While Get link waits: a copied iCal address is saved, the wait ends, and a balloon says so. True when the copy
        // was handled here (or the clipboard was busy), so it doesn't go on to the history. The address is never logged.
        bool CatchCalendarLink()
        {
            string text;
            try { text = Clipboard.ContainsText() ? Clipboard.GetText() : null; }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                if (clipRetries++ < 3) clipRead.Start();
                else clipRetries = 0;
                return true;
            }
            clipRetries = 0;
            if (IcsLink.Normalize(text) == null) return false;
            EndLinkWatch();
            if (!calendar.SaveLink(text)) return true;   // its status says why, in the settings
            panel.View.LinkKept();
            tray.Balloon("Capsule", config.RingOn("calendar")
                ? "Google Calendar connected. Your events show on the capsule in a moment."
                : "Google Calendar connected. Turn on the Calendar ring in Settings to see it.");
            return true;
        }

        bool CopyToClipboard(ClipItem item)
        {
            clipIgnoreUntil = Clock.NowMs() + 500;
            if (ClipboardHistory.CopyBack(item))
            {
                clipIgnoreUntil = Clock.NowMs() + 500;
                return true;
            }
            clipIgnoreUntil = 0;
            tray.Balloon("Capsule", "Another app is using the clipboard. Try again in a moment.");
            return false;
        }

        void CopyBack(ClipItem item)
        {
            if (!CopyToClipboard(item)) return;
            clips.Add(item);   // to the top
            panel.View.UpdateClipboard(ClipTile(), item);
        }

        void TogglePanel()
        {
            if (panel.IsOpen) panel.Dismiss();
            else OpenPanel(false);
        }

        // Beside the capsule, wherever it is (even hidden under a fullscreen app, for the shortcut).
        void OpenPanel(bool byShortcut, bool forFileDrag = false)
        {
            if (captureHidden) return;
            HideCard();
            news.Dismiss();
            panel.View.ClearReviewResult();
            RECT capsule;
            Native.GetWindowRect(notch.Handle, out capsule);
            panel.Open(PanelNow(), capsule, notch.LeftEdge, notch.Monitor, byShortcut, forFileDrag, notch.TopEdge);
            NotchOnTop();
            weather.PanelOpened(Clock.NowMs());
            if (forFileDrag) return;
            ideas.PanelOpened();
            calendar.PanelOpened(Clock.NowMs());
        }

        // The unused reminder's click: your saved ideas, each with Ask, or Home and its Ask box when there are none.
        void OpenSomethingToRun()
        {
            if (disposed) return;
            Guard("unused reminder", delegate
            {
                OpenPanel(false);
                IdeasTile saved = ideas.Tile();   // connected but empty: Notion is only read once the panel opens
                if (saved.Configured || saved.Rows.Count > 0) panel.View.SelectTab("ideas");
            });
        }

        void OpenAlertPanel()
        {
            if (!disposed) Guard("alert panel", delegate { OpenPanel(false); });
        }

        void OpenPromptOrPanel(PromptBroker broker, HeldPrompt held)
        {
            if (disposed || captureHidden) return;
            Guard("prompt alert", delegate
            {
                if (!OpenHeldPrompt(broker, held, Clock.NowMs())) OpenPanel(false);
            });
        }

        internal static PromptBroker ShortcutPrompt(PromptBroker claude, PromptBroker codex)
        {
            HeldPrompt a = claude.Current, b = codex.Current;
            if (a == null) return b == null ? null : codex;
            return b == null || a.Arrived <= b.Arrived ? claude : codex;
        }

        void OpenFromShortcut()
        {
            if (captureHidden) return;
            PromptBroker broker = ShortcutPrompt(prompts, codexPrompts);
            if (broker != null && OpenHeldPrompt(broker, broker.Current, Clock.NowMs()))
                card.TakePromptKeyboard();
            else OpenPanel(true);
        }

        bool OpenHeldPrompt(PromptBroker broker, HeldPrompt held, long now)
        {
            int cell = shown.IndexOf(broker == codexPrompts ? codex : claude);
            if (held == null || cell < 0 || !notch.IsVisible || broker.Current != held) return false;
            panel.Dismiss();
            openCard.Stop();
            closeCard.Stop();
            cardCell = cell;
            ShowPromptCard(held, broker, now, cell);
            NotchOnTop();
            return true;
        }

        void ReviewPending(PendingReview row)
        {
            if (!panel.IsOpen || panel.View.ShowingSettings) return;
            long now = Clock.NowMs();
            HeldPrompt held = NeedsYouTile.Review(row, prompts, codexPrompts, now);
            int cell = shown.IndexOf(row.Provider == "codex" ? codex : claude);
            if (held == null || !config.RingOn(row.Provider) || cell < 0)
            {
                panel.Refresh(PanelNow());
                panel.View.ShowReviewExpired();
                return;
            }
            panel.View.ClearReviewResult();
            panel.Dismiss();
            openCard.Stop();
            closeCard.Stop();
            cardCell = cell;
            ShowPromptCard(held, row.Provider == "codex" ? codexPrompts : prompts, now, cell);
            NotchOnTop();
        }

        void SaveGitHubRepo(string text)
        {
            string repo = GitHubMonitor.RepoFromInput(text);
            if (text != null && repo == "")
            {
                panel.View.ShowGitHubSettingsResult("Enter a public repository as owner/repo, or paste its GitHub link.", false);
                return;
            }
            string old = config.GitHubRepo;
            config.GitHubRepo = repo;
            if (!config.Save(Paths.ConfigFile))
            {
                config.GitHubRepo = old;
                panel.View.ShowGitHubSettingsResult("Couldn't save GitHub settings.", false);
                return;
            }
            github.SetRepo(repo);
            github.Tick(Clock.NowMs());
            panel.View.ShowGitHubSettings(repo);
        }

        void OpenGitHubRun(string repo, long run)
        {
            if (!string.Equals(repo, config.GitHubRepo, StringComparison.OrdinalIgnoreCase)) return;
            string url = GitHubMonitor.RunUrl(repo, run);
            if (url != null) System.Diagnostics.Process.Start(url);
        }

        void RefreshAll()
        {
            foreach (IModule m in modules) if (ModuleOn(m)) m.Refresh();
            Render();
        }

        // Enter in the Ideas box: queue the idea. A quick capture (the panel was opened by the shortcut) then closes
        // the panel; opened by a click, it stays open.
        void OnIdeaSubmitted(string text)
        {
            if (!ideas.Add(text)) return;
            panel.View.ClearIdea();
            if (panel.OpenedByShortcut) panel.Dismiss();
        }

        // Settings' Save and test: keep a new secret (encrypted) and the database, then check them with Notion. The secret
        // is kept first and on its own: a link that is refused must not lose a secret pasted along with it.
        void OnNotionSaved(string secret, string link)
        {
            int check = ++notionChecks;   // a slower test that ends after a newer click mustn't show its result over that click's
            bool newSecret = secret.Trim() != "";
            if (newSecret)
            {
                if (!SecretStore.Save(Paths.NotionSecretFile, secret.Trim()))
                {
                    panel.View.ShowNotionResult(false, "Couldn't save the secret");   // the box keeps what was pasted
                    return;
                }
                Log.Info("notion: secret saved");
                panel.View.SecretSaved();
            }
            string id = NotionLink.DatabaseId(link);
            if (link.Trim() != "" && id == null)
            {
                if (newSecret) ideas.SettingsChanged();   // the new secret goes with the database that was already set up
                panel.View.ShowNotionResult(false, "That isn't a link to a Notion database");
                return;
            }
            if (id != null && id != config.NotionDatabase)
            {
                string previous = config.NotionDatabase;
                config.NotionDatabase = id;
                if (!config.Save(Paths.ConfigFile))
                {
                    config.NotionDatabase = previous;   // not kept on disk, so not used either: the sheet and the next start must agree
                    Log.Info("notion: couldn't write config.json; the database was not saved");
                    if (newSecret) ideas.SettingsChanged();
                    panel.View.ShowNotionResult(false, "Couldn't save the database link. Try again");
                    return;
                }
                Log.Info("notion: database saved");
            }
            string saved = SecretStore.Load(Paths.NotionSecretFile);
            if (saved == null)
            {
                panel.View.ShowNotionResult(false, "Paste your Notion connection's secret");
                return;
            }
            if (config.NotionDatabase == "")
            {
                panel.View.ShowNotionResult(false, "Paste the link to your ideas database");
                return;
            }
            ideas.SettingsChanged();
            panel.View.ShowNotionResult(null, "Testing…");
            string databaseId = config.NotionDatabase;
            Task.Run(() => TestNotion(saved, databaseId)).ContinueWith(t =>
            {
                Guard("notion test", delegate   // an exception in a continuation would vanish without a log line
                {
                    if (check != notionChecks) return;   // clicked again since: that click's result is the one to show
                    Tuple<bool, string> result = t.IsFaulted ? Tuple.Create(false, "Couldn't test the connection") : t.Result;
                    Log.Info("notion: test " + (result.Item1 ? "ok" : "failed: " + result.Item2));
                    panel.View.ShowNotionResult(result.Item1, result.Item2);
                });
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        // Reads the database's name with the secret: proof both work. The message is for the settings sheet.
        static Tuple<bool, string> TestNotion(string secret, string databaseId)
        {
            var client = new NotionClient(secret);
            NotionDatabase db = client.Describe(databaseId);
            if (db != null) return Tuple.Create(true, "Connected to “" + db.Name + "”");
            return Tuple.Create(false, NotionClient.Problem(client.LastFailure, false));
        }

        // ---- The month on the Calendar tab (month spec) ----

        // Shows the month on today, or goes back to today's month. With an event half typed the day stays: another day
        // would close the form and lose it.
        void OpenMonth(bool keepDay)
        {
            if (!keepDay || monthYear == 0) monthDay = DateTime.Today;
            monthYear = monthDay.Year;
            monthMonth = monthDay.Month;
            calendar.OpenMonth(monthYear, monthMonth, CultureInfo.CurrentCulture);
            ShowMonth();
        }

        void MoveMonth(int by)
        {
            var first = new DateTime(monthYear, monthMonth, 1).AddMonths(by);
            monthYear = first.Year;
            monthMonth = first.Month;
            monthDay = first.Year == DateTime.Today.Year && first.Month == DateTime.Today.Month ? DateTime.Today : first;
            calendar.OpenMonth(monthYear, monthMonth, CultureInfo.CurrentCulture);
            ShowMonth();
        }

        // A day of another month (dimmed in the grid) goes to its month.
        void SelectDay(DateTime d)
        {
            monthDay = d.Date;
            if (d.Year != monthYear || d.Month != monthMonth)
            {
                monthYear = d.Year;
                monthMonth = d.Month;
                calendar.OpenMonth(monthYear, monthMonth, CultureInfo.CurrentCulture);
            }
            ShowMonth();
        }

        void ShowMonth()
        {
            if (monthYear == 0) return;
            panel.View.ShowMonth(calendar.Month(monthYear, monthMonth, monthDay, Clock.NowMs(), CultureInfo.CurrentCulture));
        }

        // A fresh reading becomes a pace sample, and may bring a limit alert (usage history spec §2).
        void CheckLimits()
        {
            long now = Clock.NowMs();
            bool changed = false;
            foreach (UsageModule m in new[] { claude, codex })
            {
                if (!config.RingOn(m == claude ? "claude" : "codex")) continue;
                Reading r = m.Current;
                if (!samples.Record(r, now)) continue;
                changed = true;
                foreach (string text in LimitAlerts.Check(samples, r, config.LimitAlerts, now, CultureInfo.CurrentCulture))
                {
                    if (Quiet)
                    {
                        Log.Info("limits: alert held for the break");
                        heldAlerts.Add(text);
                        continue;
                    }
                    Log.Info("limits: alert shown");
                    tray.Balloon("Capsule", text, OpenAlertPanel);
                }
                string unused = LimitAlerts.Unused(samples, r, config.UnusedAlerts, now, CultureInfo.CurrentCulture);
                if (unused == null) continue;
                Log.Info("limits: unused reminder " + (Quiet ? "held for the break" : "shown"));
                if (Quiet) heldAlerts.Add(unused);
                else tray.Balloon("Capsule", unused, OpenSomethingToRun);
            }
            if (changed) samples.Save(Paths.UsageSamplesFile);
            ShowUsageIfOpen();
        }

        void CheckLimitResets(long now)
        {
            int sent = samples.Sent.Count;
            List<string> messages = LimitAlerts.Resets(samples, provider => provider == "claude" ? claude.Current : codex.Current,
                config.LimitAlerts, config.RingOn, now);
            if (samples.Sent.Count != sent) samples.Save(Paths.UsageSamplesFile);
            List<SessionStatus> cutOff = messages.Count > 0 && sessions.HooksConnected ? LimitAlerts.CutOff(sessions.All) : new List<SessionStatus>();
            foreach (string message in messages)
            {
                bool ofClaude = message.StartsWith(LimitAlerts.Owner("claude"), StringComparison.Ordinal);
                string text = ofClaude ? LimitAlerts.WithCutOff(message, cutOff) : message;
                if (Quiet)
                {
                    Log.Info("limits: reset alert held for the break");
                    heldAlerts.Add(text);
                    continue;
                }
                Log.Info("limits: reset alert shown");
                // One session cut off: a click goes back to it. Otherwise the panel, which lists them.
                string only = ofClaude && cutOff.Count == 1 ? cutOff[0].SessionId : null;
                tray.Balloon("Capsule", text, only != null ? delegate { OpenInApp("claude", only); } : (Action)OpenAlertPanel);
            }
        }

        // Recheck session warnings at the break so the balloon describes the current context and cache.
        IEnumerable<string> SessionAlertTexts(long now)
        {
            if (!config.RingOn("claude") || !sessions.HooksConnected) return Enumerable.Empty<string>();
            bool enabled = config.LimitAlerts;
            var texts = sessionAlerts.Check(sessions.All, tally.For, now, defer: enabled && Quiet);
            return enabled ? texts : Enumerable.Empty<string>();
        }

        void CheckSessionAlerts(long now)
        {
            foreach (string text in SessionAlertTexts(now))
            {
                Log.Info("sessions: alert shown");
                tray.Balloon("Capsule", text, OpenAlertPanel);
            }
        }

        void CheckFinishedAlerts()
        {
            foreach (string text in finishedAlerts.Check(sessions.All, config.FinishedAlerts && sessions.HooksConnected, Quiet, ClaudeApp.IsInFront))
            {
                tray.Balloon("Capsule", text, OpenAlertPanel);
                Log.Info("sessions: finished alert shown");
            }
        }

        Forecast PaceFor(Reading r, LimitWindow w) { return Pace.Shown(samples, r, w, Clock.NowMs()); }

        void OpenUsage()
        {
            usageOffset = 0;
            history.Refresh();
            ShowUsage();
        }

        void SetUsageGrouping(bool byProject)
        {
            if (config.UsageByProject == byProject) return;
            config.UsageByProject = byProject;
            if (!config.Save(Paths.ConfigFile)) Log.Info("usage: couldn't write config.json; the choice holds only until Capsule restarts");
            ShowUsage();
        }

        void ShowUsage()
        {
            UsageModel m = UsageModel.Build(history.Snapshot, history.DetailSnapshot, usagePeriod, usageOffset, DateTime.Today,
                CultureInfo.CurrentCulture, !Theme.Current.Light, config.UsageByProject);
            long now = Clock.NowMs();
            foreach (UsageModule u in new[] { claude, codex })
            {
                if (!config.RingOn(u == claude ? "claude" : "codex")) continue;
                Reading r = u.Current;
                LimitWindow w = r.DisplayWindow;
                if (r.Status != "ok" || w == null) continue;
                m.Pace.Add(PaceLineFor(r.Provider, w, PaceFor(r, w), now, CultureInfo.CurrentCulture));
            }
            panel.View.ShowUsage(m);
        }

        // "Claude · 5-hour · 73% · full at 4:10 PM".
        internal static PaceLine PaceLineFor(string provider, LimitWindow w, Forecast f, long now, CultureInfo culture)
        {
            string name = LimitAlerts.Name(provider, w);
            if (name.EndsWith(" limit", StringComparison.Ordinal)) name = name.Substring(0, name.Length - " limit".Length);
            string head = (provider == "codex" ? "Codex" : "Claude") + " · " + name + " · " + Format.Percent(w) + " · ";
            bool day = f.LengthMs > Pace.Day;
            switch (f.Kind)
            {
                case ForecastKind.Full: return new PaceLine { Text = head + "full " + (day ? "" : "at ") + Pace.When(f.FullAtMs, day, culture), Warn = true };
                case ForecastKind.AtReset: return new PaceLine { Text = head + "about " + f.AtResetPercent + "% at reset" };
                case ForecastKind.Reached: return new PaceLine { Text = head + "limit reached", Warn = true };
                default:
                    string reset = Format.ResetText(w.ResetsAtMs, now, culture);
                    return new PaceLine { Text = head + (reset == "" ? "no forecast yet" : char.ToLowerInvariant(reset[0]) + reset.Substring(1)) };
            }
        }

        ShareCardWindow shareCard;

        void ShowShareCard()
        {
            if (shareCard != null) { shareCard.Activate(); return; }
            ShareCardModel m = ShareCardModel.Build(history.Snapshot, history.DetailSnapshot, DateTime.Today, CultureInfo.CurrentCulture);
            if (m == null) return;
            shareCard = new ShareCardWindow(m, CultureInfo.CurrentCulture);
            shareCard.Closed += delegate { shareCard = null; };
            shareCard.Show();
        }

        void ShowUsageIfOpen()
        {
            if (!disposed && panel.IsOpen && panel.View.ShowingUsage) ShowUsage();
        }

        void ShowMonthIfOpen()
        {
            if (!disposed && panel.IsOpen && panel.View.ShowingMonth) ShowMonth();
        }

        void AddEvent(string title, bool allDay, string start, string end, string calendarId)
        {
            TimeSpan from, to;
            string why = CalendarMonth.CheckEvent(title, allDay, start, end, CultureInfo.CurrentCulture, out from, out to);
            if (why != null)
            {
                panel.View.Month.FormError(why);
                return;
            }
            string body = CalendarMonth.EventBody(title, monthDay, allDay, from, to, TimeZoneInfo.Local);
            if (calendar.AddEvent(calendarId, body, FormResult)) panel.View.Month.FormBusy();
        }

        void EditEvent(string calendarId, string eventId, string title, bool allDay, string start, string end)
        {
            TimeSpan from, to;
            string why = CalendarMonth.CheckEvent(title, allDay, start, end, CultureInfo.CurrentCulture, out from, out to);
            if (why != null)
            {
                panel.View.Month.FormError(why);
                return;
            }
            string body = CalendarMonth.EventBody(title, monthDay, allDay, from, to, TimeZoneInfo.Local, true);
            CalendarEvent changed = CalendarMonth.EditedEvent(title, monthDay, allDay, from, to, TimeZoneInfo.Local);
            if (calendar.EditEvent(calendarId, eventId, body, changed, FormResult)) panel.View.Month.FormBusy();
        }

        void AddTask(string title, string listId)
        {
            if (calendar.AddTask(listId, title, monthDay, FormResult)) panel.View.Month.FormBusy();
        }

        // How the form's add or save went: done closes the form; otherwise a line says why not, in that form, under the day,
        // or in a balloon once the page is gone.
        void FormResult(string why)
        {
            if (disposed) return;
            MonthView page = panel.View.Month;
            if (why == null) page.ChangeDone(true);
            else if (page.FormOpen) page.FormError(why);
            else if (panel.IsOpen && panel.View.ShowingMonth) page.ShowProblem(why);
            else tray.Balloon("Capsule", why);
            ShowMonthIfOpen();
        }

        // How a tick or a delete went: a form open meanwhile is left alone; why not goes under the day, or in a balloon.
        void RowResult(string why)
        {
            if (disposed) return;
            MonthView page = panel.View.Month;
            if (why == null) page.ChangeDone(false);
            else if (panel.IsOpen && panel.View.ShowingMonth) page.ShowProblem(why);
            else tray.Balloon("Capsule", why);
            ShowMonthIfOpen();
        }

        // The settings' Higgsfield section follows the sign-in while the settings show.
        void ShowHiggsfieldIfOpen()
        {
            if (!disposed && panel.IsOpen && panel.View.ShowingSettings)
                panel.View.ShowHiggsfield(higgsfieldLink.SignedIn, higgsfieldLink.SigningIn, higgsfieldLink.Status);
        }

        // The settings' Google Calendar section follows the module while the settings show.
        void ShowGoogleIfOpen()
        {
            if (!disposed && panel.IsOpen && panel.View.ShowingSettings) panel.View.ShowGoogle(calendar.Settings());
        }

        // A sign-in worked with this client: config.json keeps its ID (its secret is kept, encrypted, by the module).
        void OnGoogleSignedIn(string clientId)
        {
            config.GoogleClientId = clientId;
            if (!config.Save(Paths.ConfigFile)) Log.Info("calendar: couldn't write config.json; the client ID is kept only until Capsule restarts");
            panel.View.ClientSecretKept();
        }

        // A client ID typed in while signed out: config.json keeps it, so it is there when the settings open again.
        void OnGoogleClientIdChosen(string clientId)
        {
            config.GoogleClientId = clientId;
            if (!config.Save(Paths.ConfigFile)) Log.Info("calendar: couldn't write config.json; the client ID is kept only until Capsule restarts");
        }

        void SaveWeather(WeatherPlace place, string units)
        {
            WeatherPlace oldPlace = config.WeatherPlace;
            string oldUnits = config.WeatherUnits;
            config.WeatherPlace = place;
            config.WeatherUnits = units;
            if (!config.Save(Paths.ConfigFile))
            {
                config.WeatherPlace = oldPlace;
                config.WeatherUnits = oldUnits;
                panel.View.ShowWeatherSettings(oldPlace, oldUnits, false);
                return;
            }
            weather.Configure(place, units);
            panel.View.ShowWeatherSettings(place, units, true);
        }

        // A calendar's box in the settings: kept in config.json (its id only), and the calendars read again.
        void OnCalendarToggled(string id, bool on)
        {
            config.CalendarChoices[id] = on;
            if (!config.Save(Paths.ConfigFile)) Log.Info("calendar: couldn't write config.json; the choice is kept only until Capsule restarts");
            calendar.ChoicesChanged();
        }

        // Settings' shortcut box: use the new shortcut if Windows lets Capsule have it, otherwise keep the old one.
        void OnShortcutChosen(string text)
        {
            uint modifiers, key;
            if (!HotkeyText.TryParse(text, out modifiers, out key)) return;
            if (shortcut.Register(modifiers, key))
            {
                config.Hotkey = text;
                bool kept = config.Save(Paths.ConfigFile);
                Log.Info("shortcut: " + text + (kept ? "" : " (couldn't write config.json: only until Capsule restarts)"));
                if (kept) panel.View.ShowShortcutResult(true, text, "Saved");
                else panel.View.ShowShortcutResult(false, text, "Works now, but couldn't be saved: it will be gone when Capsule restarts");
                return;
            }
            Log.Info("shortcut: " + text + " is taken by another app");
            uint oldModifiers, oldKey;
            if (HotkeyText.TryParse(config.Hotkey, out oldModifiers, out oldKey)) shortcut.Register(oldModifiers, oldKey);
            panel.View.ShowShortcutResult(false, config.Hotkey, text + " is used by another app. Try another.");
        }

        // Ask Claude: the Claude app opens a new chat, or a Claude Code session, with the prompt filled in for you to send.
        // The prompt goes only into the link handed to Windows; it's never logged or kept.
        void OnAskClaude(string text, bool code)
        {
            string link = AskLink(text, code);
            if (link.Length > AskLinkMax)
            {
                panel.View.AskResult(false, "That's too long to hand to the Claude app. Shorten it, or paste it into Claude.");
                return;
            }
            try
            {
                System.Diagnostics.Process.Start(link);
                panel.View.AskResult(true, code ? "Opened in Claude Code. Check the prompt and send it." : "Opened in Claude. Check the prompt and send it.");
            }
            catch (Exception e)
            {
                Log.Info("ask claude: the Claude app didn't open (" + e.GetType().Name + ")");
                panel.View.AskResult(false, "The Claude app didn't open. Install it from claude.ai/download, then try again.");
            }
        }

        // Windows starts the Claude app with the link on its command line, which holds 32,767 characters. Escaped, a
        // character takes up to 9 (Chinese, for one), so a long prompt in some languages won't fit.
        internal const int AskLinkMax = 32000;

        internal static string AskLink(string text, bool code)
        {
            if (text.Length > PanelView.AskMaxChars) text = text.Substring(0, PanelView.AskMaxChars - (char.IsHighSurrogate(text[PanelView.AskMaxChars - 1]) ? 1 : 0));
            return (code ? "claude://code/new?q=" : "claude://claude.ai/new?q=") + Uri.EscapeDataString(text);
        }

        // The switches on Settings' General page that the menu has too: the same settings, saved the same way.
        void OnOptionToggled(string name, bool on)
        {
            if (name == "autostart")
            {
                try { Autostart.Set(on, ExePath()); }
                catch (Exception e) { Log.Error("start with Windows", e); }
            }
            else if (name == "sounds")
            {
                config.Sounds = on;
                if (on) Sounds.Play(Capsule.Cue.Attention, Clock.NowMs());   // so you hear what it sounds like
            }
            else if (name == "limit_alerts") config.LimitAlerts = on;
            else if (name == "finished_alerts") config.FinishedAlerts = on;
            else if (name == "unused_alerts") config.UnusedAlerts = on;
            else if (name == "daily_quote") { config.DailyQuote = on; Render(); }
            else if (name == "device_light") { config.DeviceLight = on; Render(); }
            else if (name == "hide_from_capture") { config.HideFromCapture = on; ApplyCapturePrivacy(); }
            if (name != "autostart") config.Save(Paths.ConfigFile);
            panel.View.ShowRings(config);
        }

        // A session clicked in the panel: the request Capsule holds for it, on the card, as Needs you's Review does; with
        // none held (it's working or finished, or it asked in the app itself), the session in its own app.
        void OpenSession(SessionRow row)
        {
            if (row.Queued) return;
            if (row.Review != null) ReviewPending(row.Review);
            else OpenInApp(row.Provider, row.SessionId);
        }

        void OpenInApp(string provider, string sessionId)
        {
            string url = SessionLink.Url(provider, sessionId);
            if (url == null) return;
            try { System.Diagnostics.Process.Start(url); }
            catch (Exception e)   // no app takes these links
            {
                Log.Info("sessions: couldn't open one (" + e.GetType().Name + ")");
                tray.Balloon("Capsule", "Opening a session needs the " + (provider == "codex" ? "Codex" : "Claude") + " desktop app.");
            }
        }

        // Hide from screen sharing: the windows that show prompts, projects and notes stay out of captures. The capsule's
        // rings show only percentages and stay visible.
        void ApplyCapturePrivacy()
        {
            foreach (Window w in new Window[] { panel, card, news })
            {
                IntPtr h = new System.Windows.Interop.WindowInteropHelper(w).EnsureHandle();
                Native.ExcludeFromCapture(h, config.HideFromCapture);
            }
            foreach (PinnedImageWindow pin in app.Windows.OfType<PinnedImageWindow>())
                Native.ExcludeFromCapture(new System.Windows.Interop.WindowInteropHelper(pin).Handle, config.HideFromCapture);
        }

        // Keeps a capture on the screen, above other windows: where it was taken, or in the middle of the pointer's screen.
        void PinCapture(CaptureFrame frame, RECT? area)
        {
            POINT at;
            Native.GetCursorPos(out at);
            if (area.HasValue) at = new POINT { X = (area.Value.Left + area.Value.Right) / 2, Y = (area.Value.Top + area.Value.Bottom) / 2 };
            MonitorInfo monitor = Native.MonitorAt(at) ?? Native.Primary();
            if (monitor == null) return;
            var pin = new PinnedImageWindow(frame, PinnedImageWindow.FirstPlace(frame.Width, frame.Height, area ?? monitor.Work, monitor.Work));
            Native.ExcludeFromCapture(new System.Windows.Interop.WindowInteropHelper(pin).EnsureHandle(), config.HideFromCapture);
            pin.Show();
        }

        int deviceCell = -1;          // the mic-and-camera ring, or -1
        DeviceUse.Now deviceNow = new DeviceUse.Now();

        readonly HashSet<string> announcedMeetings = new HashSet<string>();

        // A minute before a video meeting: a pill beside the calendar ring with its title, which joins it on a click.
        void MeetingHeadsUp()
        {
            if (!config.RingOn("calendar") || !calendar.Connected) return;
            long now = Clock.NowMs();
            CalendarEvent e = calendar.MeetingStarting(now, 70 * 1000);
            if (e == null || !announcedMeetings.Add(e.CalendarId + "|" + e.Id + "|" + e.StartMs)) return;
            string url = e.JoinUrl;
            ShowNews(VideoGlyph, e.Title, "Starts in a minute \u00B7 click to join", calendarCell, delegate { OpenJoin(url); }, 15000);
        }

        // Opens a meeting's join link, only one MeetingLink recognised: Meet, Zoom, Teams or Webex over https.
        void OpenJoin(string url)
        {
            if (MeetingLink.Find(url) != url) return;
            try { System.Diagnostics.Process.Start(url); }
            catch (Exception e) { Log.Error("join", e); }
        }

        const string VideoGlyph = "\uE714";   // Video, in the icon fonts

        const string MicOffGlyph = "";   // U+EC54 MicOff in the Segoe icon fonts

        // The mute shortcut: every default microphone muted, or every one unmuted, and the capsule shows it at once.
        void ToggleMic()
        {
            bool muted;
            bool known = SystemVolume.TryReadMic(out muted);
            if (!known || !SystemVolume.TrySetMic(!muted)) { tray.Balloon("Capsule", "No microphone to mute."); return; }
            Log.Info("mic: " + (muted ? "unmuted" : "muted"));
            Render();
            int micCell = notchCells != null ? notchCells.FindIndex(c => c.Provider == "mic") : -1;
            ShowNews(muted ? MicGlyph : MicOffGlyph, muted ? "Mic on" : "Mic muted", "In every app", micCell);
        }

        bool RegisterMicShortcut(string text)
        {
            uint modifiers, key;
            return HotkeyText.TryParse(text, out modifiers, out key) && micKey.Register(modifiers, key);
        }

        void OnMicShortcutChosen(string text)
        {
            if (RegisterMicShortcut(text))
            {
                micRegistered = true;
                config.MicHotkey = text;
                bool saved = config.Save(Paths.ConfigFile);
                panel.View.MicShortcut.Result(saved, text, saved ? "Saved" : "Works now, but could not save the shortcut.");
                return;
            }
            micRegistered = RegisterMicShortcut(config.MicHotkey);
            panel.View.MicShortcut.Result(false, config.MicHotkey, text + " is unavailable. Try another shortcut.");
        }

        void OnCaptureShortcutChosen(string text)
        {
            if (capture.RegisterShortcut(text))
            {
                config.CaptureHotkey = text;
                bool saved = config.Save(Paths.ConfigFile);
                panel.View.ShowCaptureShortcutResult(saved, text, saved ? "Saved" : "Works now, but could not save the shortcut.");
            }
            else panel.View.ShowCaptureShortcutResult(false, config.CaptureHotkey, text + " is unavailable. Try another shortcut.");
        }

        // The configured shortcut, registered with Windows. A balloon says so when another app has it.
        bool RegisterShortcut(string text)
        {
            uint modifiers, key;
            if (!HotkeyText.TryParse(text, out modifiers, out key))
            {
                Log.Info("shortcut: the saved shortcut isn't one Capsule accepts, so none is registered");
                return false;
            }
            if (shortcut.Register(modifiers, key))
            {
                Log.Info("shortcut: " + text);
                return true;
            }
            Log.Info("shortcut: " + text + " is taken by another app");
            tray.Balloon("Capsule", text + " is already used by another app. Pick another shortcut in Capsule's settings (⚙ in the panel).");
            return false;
        }

        // An idea's page, in the browser or the Notion app. Only Notion's own https links are opened, in their escaped
        // absolute form, not as the raw string.
        void OpenIdea(string url)
        {
            string page = NotionLink.PageUrl(url);
            if (page == null) return;
            try { System.Diagnostics.Process.Start(page); }
            catch (Exception e) { Log.Error("open idea", e); }
        }

        string TrayText()
        {
            var parts = new List<string>();
            foreach (UsageModule m in shown)
            {
                Reading r = m.Current;
                parts.Add((r.Provider == "codex" ? "Codex " : "Claude ") + (r.Status == "signin" ? "sign in" : Format.Percent(r.DisplayWindow)));
            }
            return string.Join(" · ", parts);
        }

        void OnHover(int cell)
        {
            hoverCell = cell;
            if (panel.IsOpen || card.HasPromptKeyboard) return;
            if (cell < 0)
            {
                openCard.Stop();
                closeCard.Start();
                return;
            }
            closeCard.Stop();
            if (card.IsVisible) ShowCard(cell);
            else
            {
                openCard.Stop();
                openCard.Start();
            }
        }

        void OpenCard()
        {
            openCard.Stop();
            if (hoverCell >= 0) ShowCard(hoverCell);
        }

        // The mouse left the ring and the card: the card folds back into its ring. cardCell stays, so coming back during the
        // fold (onto a ring, or onto the card) turns it round.
        void CloseCardIfAway()
        {
            closeCard.Stop();
            if (hoverCell >= 0 || card.IsMouseOver || card.IsTyping || card.HasPromptKeyboard) return;
            openCard.Stop();
            card.Fold();
        }

        void ShowCard(int cell)
        {
            if (cell >= 0 && cell == deviceCell)
            {
                var parts = new List<string>();
                if (deviceNow.Camera.Count > 0) parts.Add("Camera: " + string.Join(", ", deviceNow.Camera));
                if (deviceNow.Microphone.Count > 0) parts.Add("Mic: " + string.Join(", ", deviceNow.Microphone));
                ShowNews(deviceNow.Camera.Count > 0 ? VideoGlyph : MicGlyph, "In use now", string.Join(" \u00B7 ", parts), cell);
                return;
            }
            news.Dismiss();
            if (!notch.IsVisible) return;
            long now = Clock.NowMs();
            if (cell >= 0 && cell == focusCell)
            {
                cardCell = cell;
                card.ShowFocusBeside(FocusTile.From(focus, now, CultureInfo.CurrentCulture), notch.CellScreenRect(cell), notch.LeftEdge, notch.Monitor, notch.TopEdge);
                NotchOnTop();
                return;
            }
            if (cell >= 0 && cell == musicCell)
            {
                cardCell = cell;
                card.ShowMusicBeside(music.Current, notch.CellScreenRect(cell), notch.LeftEdge, notch.Monitor, notch.TopEdge);
                NotchOnTop();
                return;
            }
            if (cell >= 0 && cell == calendarCell)
            {
                cardCell = cell;
                card.ShowCalendarBeside(calendar.Card(now, CultureInfo.CurrentCulture), notch.CellScreenRect(cell), notch.LeftEdge, notch.Monitor, notch.TopEdge);
                NotchOnTop();
                return;
            }
            if (cell < 0 || cell >= shown.Count) return;
            cardCell = cell;
            PromptBroker broker = shown[cell] == codex ? codexPrompts : prompts;
            if (broker.Current != null)
                ShowPromptCard(broker.Current, broker, now, cell);
            else
            {
                CardModel model = shown[cell].Card(sessions, now, CultureInfo.CurrentCulture, w => PaceFor(shown[cell].Current, w), tally.For);
                CodexChat latest = codexActivity.Latest;
                if (shown[cell] == codex && latest != null)
                {
                    // Its chats now, or the last one when none is running.
                    List<SessionRow> chats = CodexRows(now).Where(c => !c.Finished && !c.Cancelled).ToList();
                    if (chats.Count == 0)
                    {
                        model.SessionsTitle = "Latest chat";
                        chats.Add(SessionRow.ForCodex(latest, now));
                    }
                    model.SessionRows = chats.Take(Sessions.MaxRows).ToList();
                    model.MoreSessions = chats.Count - model.SessionRows.Count;
                }
                card.ShowBeside(model, notch.CellScreenRect(cell), notch.LeftEdge, notch.Monitor, notch.TopEdge);
            }
            NotchOnTop();
        }

        void ShowPromptCard(HeldPrompt held, PromptBroker broker, long now, int cell)
        {
            card.ShowPromptBeside(PromptCardModel.From(held, broker.Count, broker.MsLeft(now)), notch.CellScreenRect(cell), notch.LeftEdge, notch.Monitor, notch.TopEdge);
        }

        void OnMusicCommand(string key, MusicCommand command)
        {
            Guard("music control", delegate { music.Command(key, command); });
        }

        // At once, without folding: the panel opens, the capsule moves or hides, its menu opens.
        void HideCard()
        {
            openCard.Stop();
            card.HideNow();
            cardCell = -1;
        }

        // The Claude tile's Sign in: a console window running `claude auth login`; Claude is checked again when it closes.
        void SignIn()
        {
            if (signInOpen) return;   // its console window is still open
            try
            {
                signInOpen = ClaudeUsage.StartSignIn(delegate
                {
                    app.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        signInOpen = false;
                        claude.Refresh();
                    }));
                });
                if (!signInOpen) tray.Balloon("Capsule", "Couldn't find the Claude CLI (claude.exe) to sign in with.");
            }
            catch (Exception e)
            {
                signInOpen = false;
                Log.Error("sign in", e);
                tray.Balloon("Capsule", "Couldn't start the Claude CLI to sign in: " + e.Message);
            }
        }

        void OnMoved(string edge, string device, double y)
        {
            HideCard();
            panel.Dismiss();
            config.Edge = edge;
            config.Monitor = device;
            config.Y = y;
            config.Save(Paths.ConfigFile);
        }

        void ShowMenu()
        {
            HideCard();
            sessions.ReadHookState();
            bool reconnect = sessions.HooksConnected && HookSetup.NeedsUpdate(Paths.ClaudeSettings);
            codexHooksConnected = HookSetup.ConnectedState(Paths.CodexHooks) ?? codexHooksConnected;
            long now = Clock.NowMs();
            bool autostart = false;
            try { autostart = Autostart.IsEnabled(); }
            catch (Exception) { }
            var items = new List<MenuItemSpec>();
            if (updates.Available != null)
            {
                string action = scoopInstall ? ": copy update command" : "…";
                items.Add(new MenuItemSpec { Id = CmdUpdate, Text = "Capsule " + updates.Available + " is available" + action });
                items.Add(new MenuItemSpec { Separator = true });
            }
            items.AddRange(new List<MenuItemSpec>
            {
                new MenuItemSpec { Id = CmdRefresh, Text = "Refresh now" },
                new MenuItemSpec { Id = CmdCapture, Text = "Capture..." },
                new MenuItemSpec { Id = CmdShow, Text = "Show notch", Checked = config.ShowNotch },
                new MenuItemSpec { Separator = true },
                new MenuItemSpec { Id = CmdHooks, Text = HookSetup.MenuText(sessions.HooksConnected, reconnect) },
                new MenuItemSpec { Disabled = true, Text = sessions.HooksConnected ? claudeHookHealth.Text(now) : "Hooks disconnected" },
                new MenuItemSpec { Id = CmdCodexHooks, Text = codexHooksConnected ? "Disconnect from Codex / Work" : "Connect to Codex / Work" },
                new MenuItemSpec { Disabled = true, Text = codexHooksConnected ? HookHealth.CodexMenuText(config, now) : "Hooks disconnected" },
                new MenuItemSpec { Id = CmdAutostart, Text = "Start with Windows", Checked = autostart },
                new MenuItemSpec { Id = CmdFolder, Text = "Open data folder" },
                new MenuItemSpec { Id = CmdWelcome, Text = "How Capsule works" },
            });
            items.Add(new MenuItemSpec { Id = CmdLimitAlerts, Text = "Limit alerts", Checked = config.LimitAlerts });
            items.Add(new MenuItemSpec { Id = CmdSounds, Text = "Sounds", Checked = config.Sounds });
            items.Add(new MenuItemSpec { Id = CmdFinishedAlerts, Text = "Notify when long turns finish", Checked = config.FinishedAlerts });
            if (config.RingOn("focus")) items.Add(new MenuItemSpec { Id = CmdFocus, Text = focus.Active ? "Stop focus" : "Start focus" });
            if (updates.CanCheck) items.Add(new MenuItemSpec { Id = CmdCheckUpdates, Text = "Check for updates", Checked = config.CheckUpdates });   // a release build only
            items.Add(new MenuItemSpec { Separator = true });
            items.Add(new MenuItemSpec { Id = CmdQuit, Text = "Quit Capsule" });
            int choice;
            menuOpen = true;   // CheckScreen's KeepOnTop would otherwise lift the notch over its own menu
            try { choice = NativeMenu.Show(menuOwner.Handle, items); }
            finally { menuOpen = false; }
            switch (choice)
            {
                case CmdCapture:
                    capture.Open();
                    break;
                case CmdRefresh:
                    RefreshAll();
                    break;
                case CmdShow:
                    ToggleNotch();
                    break;
                case CmdHooks:
                    ToggleHooks(reconnect);
                    break;
                case CmdCodexHooks:
                    ToggleCodexHooks();
                    break;
                case CmdAutostart:
                    try { Autostart.Set(!autostart, ExePath()); }
                    catch (Exception e) { Log.Error("start with Windows", e); }
                    break;
                case CmdWelcome:
                    ShowWelcome();
                    break;
                case CmdFolder:
                    System.Diagnostics.Process.Start("explorer.exe", "\"" + Paths.DataDir + "\"");
                    break;
                case CmdUpdate:
                    if (scoopInstall)
                    {
                        if (CopyToClipboard(new ClipItem { Kind = ClipKind.Text, Text = ScoopUpdateCommand }))
                            tray.Balloon("Capsule", "Copied `" + ScoopUpdateCommand + "`. Run it in a terminal.");
                    }
                    else
                    {
                        try { System.Diagnostics.Process.Start(updates.PageUrl); }   // github.com, built from the checked version
                        catch (Exception e) { Log.Error("updates: opening the release page", e); }
                    }
                    break;
                case CmdCheckUpdates:
                    config.CheckUpdates = !config.CheckUpdates;
                    config.Save(Paths.ConfigFile);
                    updates.Enabled = config.CheckUpdates;
                    break;
                case CmdSounds:
                    config.Sounds = !config.Sounds;
                    config.Save(Paths.ConfigFile);
                    if (config.Sounds) Sounds.Play(Capsule.Cue.Attention, Clock.NowMs());   // so you hear what it sounds like
                    break;
                case CmdFocus:
                    OnFocusCommand(focus.Active ? "stop" : "start");
                    break;
                case CmdLimitAlerts:
                    config.LimitAlerts = !config.LimitAlerts;
                    config.Save(Paths.ConfigFile);
                    break;
                case CmdFinishedAlerts:
                    config.FinishedAlerts = !config.FinishedAlerts;
                    config.Save(Paths.ConfigFile);
                    break;
                case CmdQuit:
                    app.Shutdown();
                    break;
            }
        }

        // Connect, disconnect, or connect again over an earlier Capsule's entries (reconnect), which Connect replaces.
        void ToggleHooks(bool reconnect)
        {
            string hookExe = Path.Combine(Paths.ExeDir, "capsule-hook.exe");
            bool connect = !sessions.HooksConnected || reconnect;
            if (connect && !File.Exists(hookExe))
            {
                // A hook pointing at a missing file would make every Claude Code session report hook errors.
                Log.Info("hooks: not connected, capsule-hook.exe is missing");
                tray.Balloon("Capsule", "Can't connect: capsule-hook.exe is missing next to Capsule.exe.");
                return;
            }
            try
            {
                string result = connect
                    ? HookSetup.Connect(Paths.ClaudeSettings, HookInstall.Prepare(), HookEvents.Wiring, new string[0], HookSetup.UseShellForm, DateTime.Now)
                    : HookSetup.Disconnect(Paths.ClaudeSettings, DateTime.Now);
                Log.Info("hooks: " + result);
                sessions.ReadHookState();
                tray.Balloon("Capsule", sessions.HooksConnected
                    ? "Connected. Claude Code sessions will show when they're working, and you can answer Claude from the capsule."
                    : "Disconnected from Claude Code.");
            }
            catch (Exception e)
            {
                if (connect && e is IOException) refreshHooks = true;
                Log.Error("hooks", e);
                tray.Balloon("Capsule", "Couldn't change Claude Code's settings.json: " + e.Message);
            }
            Render();
        }

        void ToggleCodexHooks()
        {
            string hookExe = Path.Combine(Paths.ExeDir, "capsule-hook.exe");
            if (!HookSetup.IsConnected(Paths.CodexHooks) && !File.Exists(hookExe))
            {
                tray.Balloon("Capsule", "Can't connect: capsule-hook.exe is missing next to Capsule.exe.");
                return;
            }
            try
            {
                bool connected = HookSetup.IsConnected(Paths.CodexHooks);
                string result = connected ? HookSetup.Disconnect(Paths.CodexHooks, DateTime.Now)
                    : HookSetup.ConnectCodex(Paths.CodexHooks, HookInstall.Prepare(codex: true), DateTime.Now);
                Log.Info("Codex hooks: " + result);
                codexHooksConnected = !connected;
                if (HookHealth.SetCodexTrustPending(config, !connected)) SaveCodexHookHealth();
                if (connected) codexPrompts.ReleaseAll();
                tray.Balloon("Capsule", connected ? "Disconnected from Codex / Work."
                    : "Connected. Review and trust Capsule's hooks in Codex / Work, then start a new local chat. Command approvals and questions can use the capsule.");
            }
            catch (Exception e)
            {
                if (e is IOException) refreshHooks = true;
                Log.Error("Codex hooks (" + e.GetType().Name + ")", null);
                tray.Balloon("Capsule", "Couldn't change Codex / Work hooks.json: " + e.Message);
            }
        }

        void ToggleNotch()
        {
            config.ShowNotch = !config.ShowNotch;
            config.Save(Paths.ConfigFile);
            ApplyVisibility();
        }

        internal bool CapsuleVisible { get { return config.ShowNotch && !fullscreen && !captureHidden; } }

        internal void CaptureVisibilityChanged(bool hidden)
        {
            captureHidden = hidden;
            if (hidden)
            {
                panel.Dismiss();
                panel.Hide();
                HideCard();
                prompts.ReleaseAll();
                codexPrompts.ReleaseAll();
            }
            if (!disposed) ApplyVisibility();
        }

        void ApplyVisibility()
        {
            bool visible = CapsuleVisible;
            if (visible && !notch.IsVisible)
            {
                notch.Show();
                notch.Reposition();
                Log.Info("notch shown");
            }
            if (!visible && notch.IsVisible)
            {
                HideCard();
                notch.Hide();
                Log.Info("notch hidden (" + (captureHidden ? "capture" : config.ShowNotch ? "fullscreen" : "turned off") + ")");
            }
        }

        // Every 2 s: hide under a fullscreen app on the notch's monitor, and stay above other topmost windows.
        void CheckScreen()
        {
            if (notch.Handle == IntPtr.Zero) return;
            bool? covered = Native.IsFullscreenOn(notch.Monitor, notch.Handle, card.Handle, panel.Handle, menuOwner.Handle);
            if (covered.HasValue && covered.Value != fullscreen)
            {
                fullscreen = covered.Value;
                Log.Info(fullscreen ? "fullscreen window: " + Native.ForegroundDescription() : "fullscreen window gone");
                ApplyVisibility();
            }
            NotchOnTop();
        }

        void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode != PowerModes.Resume) return;
            app.Dispatcher.BeginInvoke(new Action(delegate
            {
                foreach (IModule m in modules) m.Resumed();
                Tick();
            }));
        }

        void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            app.Dispatcher.BeginInvoke(new Action(delegate
            {
                HideCard();
                panel.Dismiss();
                notch.Reposition();
            }));
        }

        // Light or dark mode, or Transparency effects, may have changed: Theme raises Changed if so.
        void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            app.Dispatcher.BeginInvoke(new Action(delegate { Theme.Refresh(blurWorks); }));
        }

        void OnThemeChanged()
        {
            Log.Info("theme: " + (Theme.Current.Light ? "light" : "dark") + (Theme.Current.Glass ? ", glass, " : ", solid, ") + Theme.Current.Key);
            ApplyGlass();
            notch.Restyle();
            panel.Restyle(PanelNow());
            ShowMonthIfOpen();
            Render();
        }

        // Live blur on or off under every glass window, as the theme says. If a blur window can't be made, live
        // blur is given up until the next start, and the theme falls back to solid glass.
        void ApplyGlass()
        {
            bool on = Theme.Current.Glass;
            if (notch.SetGlass(on) && card.SetGlass(on) && panel.SetGlass(on)) return;
            Log.Info("glass: couldn't make a blur window; using solid glass");
            FallBackToSolid();
        }

        // A blur window broke while it was in use (a shape couldn't be applied; the layer has hidden itself). That can
        // happen in the middle of a move or a redraw, so the fallback waits until that call is over. If ApplyGlass has
        // already given the blur up (a first shape failing at start-up does both), there is nothing left to do.
        void OnGlassLayerFailed()
        {
            app.Dispatcher.BeginInvoke(new Action(delegate
            {
                Guard("glass fallback", delegate
                {
                    if (!blurWorks || disposed) return;
                    Log.Info("glass: a blur window failed; using solid glass");
                    FallBackToSolid();
                });
            }));
        }

        // Live blur is given up until the next start: every glass window loses its blur, and the theme turns solid.
        void FallBackToSolid()
        {
            blurWorks = false;
            notch.SetGlass(false);
            card.SetGlass(false);
            panel.SetGlass(false);
            Theme.Refresh(false);   // raises Changed, which restyles everything as solid
        }

        static string ExePath() { return Assembly.GetEntryAssembly().Location; }

        // The way out, from Application.Exit: WPF has closed the windows and its dispatcher still runs. The blur windows and
        // the visual layer go now (spec §4.7): left until the dispatcher had stopped, they made Quit end the process with
        // 0xC000041D instead of 0. Also after a start that failed halfway. A second call does nothing.
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (github != null) github.SetRepo("");
            if (higgsfieldLink != null) higgsfieldLink.Cancel();   // a sign-in waiting for the browser stops listening
            foreach (DispatcherTimer timer in new[] { tick, screenCheck, openCard, closeCard, codexCheck, promptTick, musicTick, focusTick, clipRead, linkWatchEnd }) if (timer != null) timer.Stop();
            try { if (capture != null) capture.Dispose(); }
            finally { shelf.Dispose(); }
            if (clipWatcher != null) clipWatcher.Dispose();
            if (music != null) music.Dispose();
            if (weather != null) weather.Dispose();
            if (calendar != null) calendar.CancelSignIn();   // a sign-in waiting for the browser stops listening
            // Every request held goes to the app. A reply still being written when the process ends reaches the hook as a
            // closed pipe, which it takes as a pass too.
            try
            {
                if (prompts != null) prompts.ReleaseAll();
                if (codexPrompts != null) codexPrompts.ReleaseAll();
                if (promptServer != null) promptServer.Dispose();
            }
            catch (Exception e) { Log.Error("stop prompts (" + e.GetType().Name + ")", null); }
            Theme.Changed -= OnThemeChanged;
            GlassLayer.Failed -= OnGlassLayerFailed;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            NetworkChange.NetworkAvailabilityChanged -= OnNetworkAvailabilityChanged;
            try
            {
                if (sessions != null) sessions.Dispose();
                if (shortcut != null) shortcut.Dispose();
                if (micKey != null) micKey.Dispose();
                news.Close();
                if (tray != null) tray.Dispose();
                if (menuOwner != null) menuOwner.Dispose();
            }
            finally
            {
                // A throw above must not skip the blur's teardown: left running, the visual layer makes Quit end the process badly.
                try
                {
                    if (notch != null) notch.SetGlass(false);
                    if (card != null) card.SetGlass(false);
                    if (panel != null) panel.SetGlass(false);
                }
                finally { GlassLayer.Stop(); }
            }
        }
    }
}
