using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Capsule
{
    // Everything the panel shows, tile by tile, in a fixed order: Claude, Codex, Sessions, Calendar, Weather, Music, Focus,
    // Clipboard, Ideas and Needs you. A tile whose ring is switched off (or that has nothing to show) is null, and isn't shown.
    public sealed class PanelModel
    {
        public string PanelHome = "default";
        public UsageTile Claude;
        public UsageTile Codex;
        public UsageTile Higgsfield;    // null until signed in to Higgsfield in the settings
        public SessionsTile Sessions;   // null while Claude is off
        public CalendarTile Calendar;
        public WeatherTile Weather;
        public MusicSnapshot Music;
        public FocusTile Focus;
        public ClipboardTile Clipboard;
        public IdeasTile Ideas;
        internal NeedsYouTile NeedsYou;
        public TileFilesModel TileFiles;   // the tiles that other people wrote, as files
        public Quote Quote;             // the line at the foot of the panel; null when switched off
    }

    // The Clipboard tile: the copies kept, newest first.
    public sealed class ClipboardTile
    {
        public List<ClipItem> Items = new List<ClipItem>();
    }

    // What the panel's Claude or Codex tile shows (spec §2), as plain text and numbers. Built here; drawn by PanelView.
    public sealed class UsageTile
    {
        public string Provider = "";
        public string Title = "";
        public string Plan = "";
        public string Percent = "–";
        public double Used;
        public string Color = Palette.Green;
        public bool ShowBar;
        public string ResetText = "";
        public string WindowLabel = "", Freshness = "";
        public string Note = "";     // why numbers are old or missing
        public bool Dimmed;
        public bool SignIn;          // Claude needs signing in: the tile shows a Sign in button
        public bool Missing;         // Codex isn't set up on this PC

        public static UsageTile From(Reading r, long now, CultureInfo culture)
        {
            var t = new UsageTile();
            t.Provider = r.Provider;
            t.Title = r.Provider == "codex" ? "Codex" : r.Provider == "higgsfield" ? "Higgsfield" : "Claude";
            t.Plan = r.Plan;
            if (r.Provider == "higgsfield") return Credits(t, r, now, culture);
            if (r.Status == "signin")
            {
                t.SignIn = r.Provider == "claude";
                t.Note = r.Note != "" ? r.Note : "Sign in needed";
                return t;
            }
            if (r.Status == "none")
            {
                t.Missing = r.Provider == "codex";
                t.Note = t.Missing ? "Codex isn't set up on this PC" : "Checking…";
                return t;
            }
            LimitWindow headline = r.DisplayWindow;
            if (headline != null)
            {
                t.Percent = Format.Percent(headline) + " used";
                t.ShowBar = true;
                t.Used = headline.Used;
                t.Color = Palette.ForUsed(headline.Used);
                t.WindowLabel = headline.Label;
                t.ResetText = headline.Note != "" ? headline.Note : Format.ResetText(headline.ResetsAtMs, now, culture);
            }
            t.Note = r.Note;
            if (r.DataAtMs > 0) t.Freshness = (r.FromLogs ? "Logs" : r.LastCheckFailed ? "Cached API" : "API") + " · " + Format.Ago(r.DataAtMs, now);
            t.Dimmed = r.IsDimmed(now);
            return t;
        }

        // Higgsfield: the credits left, big; under it the month's use, when the balance tool gave the allowance.
        static UsageTile Credits(UsageTile t, Reading r, long now, CultureInfo culture)
        {
            if (r.Summary == "")
            {
                t.Note = r.Status == "signin" || r.Status == "error" ? r.Note : "Checking…";
                if (t.Note == "") t.Note = "Checking…";
                return t;
            }
            t.Percent = r.Summary + " credits left";
            LimitWindow w = r.Headline ?? (r.Windows.Count > 0 ? r.Windows[0] : null);
            if (w != null)
            {
                t.WindowLabel = w.Label;
                if (w.Id == "monthly")
                {
                    t.ShowBar = true;
                    t.Used = w.Used;
                    t.Color = Palette.ForUsed(w.Used);
                }
                t.ResetText = Format.ResetText(w.ResetsAtMs, now, culture);
            }
            t.Note = r.LastCheckFailed ? r.Note : "";
            if (r.DataAtMs > 0) t.Freshness = (r.LastCheckFailed ? "Cached" : "MCP") + " · " + Format.Ago(r.DataAtMs, now);
            t.Dimmed = r.LastCheckFailed && now - r.DataAtMs > 10 * 60 * 1000;
            return t;
        }
    }

    // One line of the Ideas tile.
    public sealed class IdeaRow
    {
        public const string Saving = "saving", Waiting = "waiting", Saved = "saved", Rejected = "rejected";
        public string Text = "";
        public string State = "";   // one of the above, or "" for an idea read back from Notion
        public string Url = "";     // its Notion page, once it has one
    }

    // What the panel's Ideas tile shows (spec §2 and §4).
    public sealed class IdeasTile
    {
        public List<IdeaRow> Rows = new List<IdeaRow>();   // at most 5, newest first, except that a refused idea always leads
        public bool Configured;    // a Notion secret and database are set
        public int Waiting;        // ideas Notion hasn't confirmed yet
        public string Note = "";       // what went wrong, or how to set up: one line per thing to say
        public string DiskNote = "";   // ideas that aren't safe on disk yet, a line per reason: always amber (polish spec §4.3)
        public bool CanDiscard;        // Notion refused a waiting idea (it is the first row): offer to drop it
    }

    // What the panel's Sessions tile shows: the card's rules, up to 5 rows and then "+N more".
    public sealed class SessionsTile
    {
        public List<SessionRow> Rows = new List<SessionRow>();
        public int More;
        public string Hint = "";   // instead of rows: hooks not connected, or nothing to show
        public string CodexHint = "";

        public static SessionsTile From(IList<SessionStatus> sessions, bool hooksConnected, long now, System.Func<string, SessionUse> use = null)
        {
            var t = new SessionsTile();
            if (!hooksConnected)
            {
                t.Hint = "Connect to Claude Code (tray menu) to see your sessions here";
                return t;
            }
            int more;
            t.Rows = SessionRow.ListFor(sessions ?? new List<SessionStatus>(), now, out more, use);
            t.More = more;
            if (t.Rows.Count == 0) t.Hint = NoSessions;
            return t;
        }

        const string NoSessions = "No active sessions";

        // Codex's chats among Claude's sessions, in the same order (waiting, working, stopped, finished; newest first) and
        // under the same limit. Each says it's Codex's on its second line.
        public void AddCodex(List<SessionRow> chats)
        {
            if (chats.Count == 0) return;
            foreach (SessionRow c in chats) c.Line = "Codex \u00B7 " + c.Line;
            List<SessionRow> all = Rows.Concat(chats).OrderBy(r => Sessions.Rank(r.State)).ThenByDescending(r => r.At).ToList();
            More += Math.Max(0, all.Count - Sessions.MaxRows);
            Rows = all.Take(Sessions.MaxRows).ToList();
            if (Hint == NoSessions) Hint = "";
        }
    }
}
