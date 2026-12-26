using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace Capsule
{
    // config.json: where the notch sits, whether it shows, where ideas go, and which Google client and calendars to use.
    public sealed class Config
    {
        public string Edge = "right";   // "left", "right" or "top"
        public string Monitor = "";     // device name such as \\.\DISPLAY2; "" = the primary monitor
        public double Y = 0.5;          // centre of the notch along the edge: 0 = top, 1 = bottom
        public bool ShowNotch = true;
        public bool FirstRunDone;
        public string NotionDatabase = "";   // the ideas database's id (32 hex digits); "" = not set up
        public string Hotkey = HotkeyText.Default;   // the global shortcut that opens the panel on the Ideas box
        public string CaptureHotkey = "Ctrl+Alt+S";
        public string MicHotkey = "Ctrl+Alt+M";   // mutes and unmutes the microphone in every app
        public string PanelHome = "default";
        public string Look = "default";      // the theme picked in Settings: a key of Theme.Looks
        public WeatherPlace WeatherPlace;
        public string WeatherUnits = "automatic";
        public string GitHubRepo = "";   // one public owner/repo; "" means off
        public bool CheckUpdates = true;     // a release build looks for a newer release once a day
        public bool UsageByProject;
        public bool LimitAlerts = true;      // notifications as a limit nears, or is on pace to run out before it resets
        public bool FinishedAlerts;
        public bool UnusedAlerts;            // a notification when most of a weekly limit is about to go unused
        public bool RenewClaudeSignIn = true;
        public bool SlimCapsule;   // a thin line on the screen edge until the pointer comes to it
        public bool HideFromCapture;      // the panel, cards and news stay out of screen shares, recordings and screenshots
        public bool DeviceLight = true;   // a ring while an app uses the microphone or camera
        public bool CodexTrustPending;
        public long LastCodexRequestMs;
        public bool DailyQuote = true;       // the quote of the day at the foot of the panel
        public bool Sounds = true;           // a short sound when a session needs you or finishes
        public string GoogleClientId = "";   // the user's own OAuth client (Desktop app); "" = not set up. Its secret is in google-client-secret.bin
        // Calendars whose box the user changed: calendar id -> shown. The others follow Google's own "selected". Ids
        // only, never names.
        public Dictionary<string, bool> CalendarChoices = new Dictionary<string, bool>();
        // The rings switched off in Settings: name -> on. A ring that isn't listed is on.
        public Dictionary<string, bool> Rings = new Dictionary<string, bool>();
        // The tile files switched on in Settings, by name without .json. A file that isn't listed is off.
        public HashSet<string> TileFiles = new HashSet<string>();
        public bool ClipboardHistory;   // the last copies, in memory only
        public bool FocusQuiet = true;         // Capsule's own sounds and alerts wait for the break while you focus
        public int FocusMinutes = 25, ShortBreakMinutes = 5, LongBreakMinutes = 15;

        public static readonly string[] RingNames = { "claude", "codex", "higgsfield", "calendar", "music", "focus" };
        public const int MaxFocusMinutes = 120, MaxBreakMinutes = 60;

        public bool RingOn(string name)
        {
            bool on;
            return !Rings.TryGetValue(name, out on) || on;
        }

        // A ring may go off only while another one stays on, so the capsule always has something it can show. Higgsfield's
        // doesn't count: it shows only after a sign-in.
        public bool CanTurnOff(string name)
        {
            foreach (string other in RingNames) if (other != name && other != "higgsfield" && RingOn(other)) return true;
            return false;
        }

        public static Config Load(string path)
        {
            var c = new Config();
            string text = Files.ReadSaved(path);
            var o = Json.Obj(Json.TryParse(text));
            if (o == null)
            {
                if (text != null) Files.SetAside(path);
                if (text != null || System.IO.File.Exists(path)) Log.Info("The settings couldn't be read; starting with the defaults");
                return c;
            }
            string edge = Json.Str(Json.Get(o, "edge"));
            if (edge == "left" || edge == "right" || edge == "top") c.Edge = edge;
            c.Monitor = Json.Str(Json.Get(o, "monitor")) ?? "";
            double? y = Json.Num(Json.Get(o, "y"));
            if (y.HasValue && !double.IsNaN(y.Value)) c.Y = Math.Max(0, Math.Min(1, y.Value));
            c.ShowNotch = Json.Get(o, "show_notch") as bool? ?? true;
            c.FirstRunDone = Json.Get(o, "first_run_done") as bool? ?? false;
            c.NotionDatabase = Json.Str(Json.Get(o, "notion_database")) ?? "";
            uint modifiers, key;
            if (HotkeyText.TryParse(Json.Str(Json.Get(o, "hotkey")), out modifiers, out key)) c.Hotkey = HotkeyText.Format(modifiers, key);
            if (HotkeyText.TryParse(Json.Str(Json.Get(o, "capture_hotkey")), out modifiers, out key)) c.CaptureHotkey = HotkeyText.Format(modifiers, key);
            if (HotkeyText.TryParse(Json.Str(Json.Get(o, "mic_hotkey")), out modifiers, out key)) c.MicHotkey = HotkeyText.Format(modifiers, key);
            c.PanelHome = NormalizePanelHome(Json.Str(Json.Get(o, "panel_home")));
            c.Look = Theme.NormalizeLook(Json.Str(Json.Get(o, "theme")));
            c.WeatherPlace = WeatherPlace.From(Json.Str(Json.Get(o, "weather_place")), Json.Get(o, "weather_lat"), Json.Get(o, "weather_lon"));
            c.WeatherUnits = WeatherApi.NormalizeUnits(Json.Str(Json.Get(o, "weather_units")));
            c.GitHubRepo = GitHubMonitor.NormalizeRepo(Json.Str(Json.Get(o, "github_repo")));
            c.CheckUpdates = Json.Get(o, "check_updates") as bool? ?? true;
            c.UsageByProject = Json.Get(o, "usage_by_project") as bool? ?? false;
            c.LimitAlerts = Json.Get(o, "limit_alerts") as bool? ?? true;
            c.FinishedAlerts = Json.Get(o, "finished_alerts") as bool? ?? false;
            c.UnusedAlerts = Json.Get(o, "unused_alerts") as bool? ?? false;
            c.DailyQuote = Json.Get(o, "daily_quote") as bool? ?? true;
            c.Sounds = Json.Get(o, "sounds") as bool? ?? true;
            c.RenewClaudeSignIn = Json.Get(o, "renew_claude_sign_in") as bool? ?? true;
            c.SlimCapsule = Json.Get(o, "slim_capsule") as bool? ?? false;
            c.HideFromCapture = Json.Get(o, "hide_from_capture") as bool? ?? false;
            c.DeviceLight = Json.Get(o, "device_light") as bool? ?? true;
            c.CodexTrustPending = Json.Get(o, "codex_trust_pending") as bool? ?? false;
            double? lastCodexRequest = Json.Num(Json.Get(o, "last_codex_request_ms"));
            if (lastCodexRequest > 0 && lastCodexRequest < long.MaxValue)
                c.LastCodexRequestMs = (long)lastCodexRequest.Value;
            c.GoogleClientId = (Json.Str(Json.Get(o, "google_client_id")) ?? "").Trim();
            Dictionary<string, object> choices = Json.Obj(Json.Get(o, "google_calendars"));
            if (choices != null)
                foreach (KeyValuePair<string, object> choice in choices)
                    if (choice.Key != "" && choice.Value is bool) c.CalendarChoices[choice.Key] = (bool)choice.Value;
            Dictionary<string, object> rings = Json.Obj(Json.Get(o, "rings"));
            if (rings != null)
                foreach (string name in RingNames)
                    if (rings.ContainsKey(name) && rings[name] is bool) c.Rings[name] = (bool)rings[name];
            if (!c.RingOn("claude") && !c.CanTurnOff("claude")) c.Rings["claude"] = true;   // all off, by hand: Claude comes back
            foreach (object id in Json.Arr(Json.Get(o, "tile_files")) ?? new object[0])
                if (id is string && TileFolder.IsId((string)id)) c.TileFiles.Add((string)id);
            c.ClipboardHistory = Json.Get(o, "clipboard_history") as bool? ?? true;
            c.FocusQuiet = Json.Get(o, "focus_quiet") as bool? ?? true;
            c.FocusMinutes = Minutes(Json.Get(o, "focus_minutes"), 25, MaxFocusMinutes);
            c.ShortBreakMinutes = Minutes(Json.Get(o, "short_break_minutes"), 5, MaxBreakMinutes);
            c.LongBreakMinutes = Minutes(Json.Get(o, "long_break_minutes"), 15, MaxBreakMinutes);
            return c;
        }

        // False when config.json couldn't be written.
        public bool Save(string path)
        {
            var d = new Dictionary<string, object>();
            d["edge"] = Edge;
            d["monitor"] = Monitor;
            d["y"] = Y;
            d["show_notch"] = ShowNotch;
            d["first_run_done"] = FirstRunDone;
            d["notion_database"] = NotionDatabase;
            d["hotkey"] = Hotkey;
            d["capture_hotkey"] = CaptureHotkey;
            d["mic_hotkey"] = MicHotkey;
            d["panel_home"] = NormalizePanelHome(PanelHome);
            d["theme"] = Theme.NormalizeLook(Look);
            if (WeatherPlace != null)
            {
                d["weather_place"] = WeatherPlace.Label;
                d["weather_lat"] = WeatherPlace.Latitude;
                d["weather_lon"] = WeatherPlace.Longitude;
            }
            d["weather_units"] = WeatherUnits;
            d["github_repo"] = GitHubMonitor.NormalizeRepo(GitHubRepo);
            d["check_updates"] = CheckUpdates;
            d["usage_by_project"] = UsageByProject;
            d["limit_alerts"] = LimitAlerts;
            d["finished_alerts"] = FinishedAlerts;
            d["unused_alerts"] = UnusedAlerts;
            d["daily_quote"] = DailyQuote;
            d["sounds"] = Sounds;
            d["renew_claude_sign_in"] = RenewClaudeSignIn;
            d["slim_capsule"] = SlimCapsule;
            d["hide_from_capture"] = HideFromCapture;
            d["device_light"] = DeviceLight;
            d["codex_trust_pending"] = CodexTrustPending;
            d["last_codex_request_ms"] = LastCodexRequestMs;
            d["google_client_id"] = GoogleClientId;
            var choices = new Dictionary<string, object>();
            foreach (KeyValuePair<string, bool> choice in CalendarChoices) choices[choice.Key] = choice.Value;
            d["google_calendars"] = choices;
            var rings = new Dictionary<string, object>();
            foreach (KeyValuePair<string, bool> ring in Rings) rings[ring.Key] = ring.Value;
            d["rings"] = rings;
            var files = new List<string>(TileFiles);
            files.Sort(StringComparer.Ordinal);
            d["tile_files"] = files.ToArray();
            d["clipboard_history"] = ClipboardHistory;
            d["focus_quiet"] = FocusQuiet;
            d["focus_minutes"] = FocusMinutes;
            d["short_break_minutes"] = ShortBreakMinutes;
            d["long_break_minutes"] = LongBreakMinutes;
            return Files.WriteAtomic(path, Json.Write(d));
        }

        internal static string NormalizePanelHome(string value)
        {
            return value == "calendar" || value == "weather" || value == "clipboard" || value == "needs_you" ? value : "default";
        }

        // A whole number of minutes from 1 to max, or the default.
        static int Minutes(object value, int fallback, int max)
        {
            double? n = Json.Num(value);
            if (!n.HasValue || double.IsNaN(n.Value)) return fallback;
            return (int)Math.Max(1, Math.Min(max, Math.Round(n.Value)));
        }
    }

    // Start with Windows: a per-user Run value, so no admin rights are needed.
    public static class Autostart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "Capsule";

        public static bool IsEnabled()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
                return key != null && key.GetValue(ValueName) != null;
        }

        public static void Set(bool on, string exePath)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) key.SetValue(ValueName, "\"" + exePath + "\"");
                else if (key.GetValue(ValueName) != null) key.DeleteValue(ValueName);
                // The app was called UsageNotch; its old value would otherwise start a stale copy at logon.
                key.DeleteValue("UsageNotch", false);
            }
        }
    }
}
