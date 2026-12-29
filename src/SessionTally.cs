using System;
using System.Collections.Generic;
using System.IO;

namespace Capsule
{
    // A session's model and token use so far, for its row: "Opus 4.8 · 1.2M tokens", then how full its context window
    // is and how long its prompt cache is likely to stay warm: "ctx 64%", "cache 41m" (SessionContext).
    public sealed class SessionUse
    {
        public string Model = "";   // the model of its latest reply
        public long Tokens;         // input, output and cache writes, as the Usage page counts them: no cache reads
        public long Context;        // the latest reply's input, cache writes and cache reads
        public long LastReplyMs;    // when the latest reply was written; 0 before one
        public long CacheTtlMs;     // the cache lifetime the session's writes used, or 0 when they haven't said
        public long FallbackTtlMs = SessionContext.HourMs;   // when they haven't: an hour on a Claude plan, 5 minutes with an API key
        public bool LongContext;    // the configured model is a 1M-context one
        public long WindowLimit;    // an auto-compact window, or 0

        public int ContextPercent { get { return SessionContext.Percent(Context, SessionContext.WindowFor(Model, Context, LongContext, WindowLimit)); } }
        public string ContextText { get { int p = ContextPercent; return p < 0 ? "" : "ctx " + p + "%"; } }
        public bool ContextHigh { get { return ContextPercent >= SessionContext.WarnPercent; } }
        public long CacheTtlUsedMs { get { return CacheTtlMs > 0 ? CacheTtlMs : FallbackTtlMs; } }
        public string CacheText(long now) { return SessionContext.CacheText(LastReplyMs, CacheTtlUsedMs, now); }

        public string Text
        {
            get
            {
                if (Model == "" && Tokens == 0) return "";
                string tokens = Format.Tokens(Tokens) + " tokens";
                return Model == "" ? tokens : UsageModel.ModelName(Model) + " · " + tokens;
            }
        }
    }

    // Each Claude Code session's use, read from its own transcript (~/.claude/projects/<project>/<session id>.jsonl).
    // Token counts use new lines only. For a submitted prompt, also check the end of the log for a missing stop
    // event. Update runs on one worker thread at a time. Readers take the lock only for in-memory data.
    public sealed class SessionTally
    {
        public const long EveryMs = 10 * 1000;
        const long BudgetBytes = 8L * 1024 * 1024;   // per read: a long session's first read takes a few turns of this
        const long SettingsEveryMs = 60 * 1000;

        sealed class Entry
        {
            public string Path;      // null until found
            public long Offset, ReadAtMs, SeenAt = -1;
            public long PromptAt, CheckedAt, CheckedLength;
            public DateTime CheckedWrite;
            public string Outcome;
            public readonly HashSet<string> Keys = new HashSet<string>();   // a reply is written as several lines with the same usage
            public readonly SessionUse Use = new SessionUse();
        }

        readonly string projectsDir, settingsPath;
        readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
        readonly object gate = new object();
        bool longContext;
        long windowLimit, settingsReadAtMs = -SettingsEveryMs;

        // False when Claude Code is used with an API key rather than a Claude plan: its cache lasts 5 minutes, not an hour.
        public volatile bool Subscription = true;

        public SessionTally(string claudeDir)
        {
            projectsDir = Path.Combine(claudeDir, "projects");
            settingsPath = Path.Combine(claudeDir, "settings.json");
        }

        public SessionUse For(string sessionId)
        {
            lock (gate)
            {
                Entry e;
                if (sessionId == null || !entries.TryGetValue(sessionId, out e)) return null;
                return new SessionUse
                {
                    Model = e.Use.Model, Tokens = e.Use.Tokens, Context = e.Use.Context, LastReplyMs = e.Use.LastReplyMs, CacheTtlMs = e.Use.CacheTtlMs,
                    FallbackTtlMs = Subscription ? SessionContext.HourMs : SessionContext.FiveMinutesMs,
                    LongContext = longContext, WindowLimit = windowLimit,
                };
            }
        }

        // Reads what is due. True when a row would change. Never throws.
        public bool Update(IList<SessionStatus> sessions, long now)
        {
            bool changed = false;
            if (now - settingsReadAtMs >= SettingsEveryMs)
            {
                settingsReadAtMs = now;
                bool wasLong = longContext;
                long wasLimit = windowLimit;
                try
                {
                    bool l; long w;
                    SessionContext.ReadSettings(File.Exists(settingsPath) ? File.ReadAllText(settingsPath) : null,
                        Environment.GetEnvironmentVariable("CLAUDE_CODE_AUTO_COMPACT_WINDOW"), out l, out w);
                    lock (gate) { longContext = l; windowLimit = w; }
                }
                catch (Exception) { }   // unreadable now: keep what was read before
                changed |= wasLong != longContext || wasLimit != windowLimit;
            }
            var live = new HashSet<string>();
            foreach (SessionStatus s in sessions)
            {
                if (!SafeId(s.SessionId)) continue;
                live.Add(s.SessionId);
                Entry e;
                lock (gate)
                {
                    if (!entries.TryGetValue(s.SessionId, out e)) entries[s.SessionId] = e = new Entry();
                }
                bool due = e.SeenAt != s.At && (now - e.ReadAtMs >= EveryMs || s.State != States.Working);
                // Claude can append the outcome after the hook fires, with no further hook to trigger a read.
                bool check = s.Event == "UserPromptSubmit" && now - s.At <= Sessions.StaleMs &&
                    (due || now - e.CheckedAt >= EveryMs);
                if (!due && !check) continue;
                if (due) { e.SeenAt = s.At; e.ReadAtMs = now; }
                if (check) e.CheckedAt = now;
                try
                {
                    if (e.Path == null) e.Path = Find(s.SessionId);
                    if (e.Path == null) continue;
                    if (check) changed |= CheckPrompt(s, e);
                    if (due) changed |= Read(e);
                }
                catch (Exception) { }   // the transcript may still be opening
            }
            lock (gate)
            {
                var gone = new List<string>();
                foreach (string id in entries.Keys) if (!live.Contains(id)) gone.Add(id);
                foreach (string id in gone) entries.Remove(id);
            }
            return changed;
        }

        internal string PromptOutcome(SessionStatus s)
        {
            lock (gate)
            {
                Entry e;
                return entries.TryGetValue(s.SessionId, out e) && e.PromptAt == s.At ? e.Outcome : null;
            }
        }

        bool CheckPrompt(SessionStatus s, Entry e)
        {
            var file = new FileInfo(e.Path);
            long length = file.Length;
            DateTime written = file.LastWriteTimeUtc;
            if (e.PromptAt == s.At && e.CheckedLength == length && e.CheckedWrite == written) return false;
            string tail = Files.ReadTail(e.Path, 64 * 1024);
            if (tail == null) return false;
            string result = ReadPromptOutcome(tail, s);
            e.CheckedLength = length;
            e.CheckedWrite = written;
            lock (gate)
            {
                bool changed = result != e.Outcome;
                e.PromptAt = s.At;
                e.Outcome = result;
                return changed;
            }
        }

        // Only explicit outcomes for this submission count. A full usage ring alone cannot tell us a turn stopped.
        static string ReadPromptOutcome(string tail, SessionStatus s)
        {
            string[] lines = tail.Split('\n');
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                string line = lines[i];
                if (!line.Contains("\"assistant\"") && !line.Contains("\"startedNoTurn\"")) continue;
                object row = Json.TryParse(line);
                if (Json.Str(Json.Get(row, "sessionId")) != s.SessionId || Json.Get(row, "isSidechain") as bool? == true) continue;
                long at = Clock.ParseIsoMs(Json.Str(Json.Get(row, "timestamp")));
                if (at < s.At) continue;
                string type = Json.Str(Json.Get(row, "type"));
                if (type == "assistant")
                    return Json.Get(row, "isApiErrorMessage") as bool? == true && Json.Str(Json.Get(row, "error")) == "rate_limit"
                        ? States.Stopped : null;
                if (type == "attachment" && Json.Get(row, "startedNoTurn") as bool? == true &&
                    Json.Str(Json.Get(row, "attachment", "hookEvent")) == "UserPromptSubmit") return States.Idle;
            }
            return null;
        }

        bool Read(Entry e)
        {
            long length = new FileInfo(e.Path).Length;
            if (length < e.Offset)   // rewritten: count again from the start
            {
                lock (gate)
                {
                    e.Offset = 0;
                    e.Keys.Clear();
                    e.Use.Tokens = 0;
                    e.Use.Model = "";
                    e.Use.Context = 0;
                    e.Use.LastReplyMs = 0;
                    e.Use.CacheTtlMs = 0;
                }
            }
            bool changed = false;
            while (e.Offset < length)
            {
                List<string> lines;
                long consumed = UsageScanner.ReadLines(e.Path, e.Offset, BudgetBytes, UsageLogs.MayBeClaude, out lines);
                if (consumed <= 0) break;   // unreadable now, or no complete line yet
                lock (gate)
                {
                    e.Offset += consumed;
                    foreach (string line in lines)
                    {
                        UsageEntry u = UsageLogs.ParseClaude(line, false);
                        if (u == null || !e.Keys.Add(u.Key)) continue;
                        e.Use.Tokens += u.Tokens;
                        e.Use.Model = u.Model;
                        e.Use.Context = u.Context;
                        e.Use.LastReplyMs = u.AtMs;
                        if (u.CacheTtlMs > 0) e.Use.CacheTtlMs = u.CacheTtlMs;
                        changed = true;
                    }
                }
            }
            return changed;
        }

        string Find(string id)
        {
            if (!Directory.Exists(projectsDir)) return null;
            foreach (string dir in Directory.EnumerateDirectories(projectsDir))
            {
                string path = Path.Combine(dir, id + ".jsonl");
                if (File.Exists(path)) return path;
            }
            return null;
        }

        // A session id names a file: letters, digits and dashes only, so it can't point anywhere else.
        internal static bool SafeId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 100) return false;
            foreach (char c in id) if (!(char.IsLetterOrDigit(c) && c < 128) && c != '-') return false;
            return true;
        }
    }
}
