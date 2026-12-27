using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Capsule
{
    // One look at a limit: how full it was, when, and when it resets.
    public sealed class UsageSample
    {
        public string Provider = "", Window = "";
        public long AtMs, ResetMs;
        public double Used;
    }

    // Even: no pace yet, only how the use so far compares with spreading the limit evenly over its window.
    public enum ForecastKind { None, Full, AtReset, Reached, Even }

    public sealed class Forecast
    {
        public ForecastKind Kind;
        public long FullAtMs;        // Full: when it reaches 100%
        public int AtResetPercent;   // AtReset: about how full at the reset
        public double EvenRatio;     // Even: percent used / percent of the window gone; 1 is even
        public int GonePercent;      // Even: how much of the window has passed
        public long ResetMs;
        public long LengthMs;
    }

    // The samples behind the pace forecast, and which alerts have been shown (spec: usage history §2). Saved as
    // usage-samples.json. Used on the UI thread only.
    public sealed class SampleStore
    {
        public const long KeepMs = 8L * 24 * 3600 * 1000;
        public List<UsageSample> Samples = new List<UsageSample>();
        public HashSet<string> Sent = new HashSet<string>();
        public Dictionary<string, int> FullStreak = new Dictionary<string, int>();   // window instance -> consecutive Full forecasts

        // Records a fresh reading's windows. Returns false (and records nothing) for a stale reading or numbers already
        // recorded.
        public bool Record(Reading r, long now)
        {
            if (!IsFresh(r, now)) return false;
            bool added = false;
            foreach (LimitWindow w in r.Windows)
            {
                if (w.ResetsAtMs <= 0) continue;
                long minute = Minute(w.ResetsAtMs);
                if (Samples.Any(s => s.Provider == r.Provider && s.Window == w.Id && s.AtMs == r.DataAtMs
                    && Minute(s.ResetMs) == minute)) continue;
                Samples.Add(new UsageSample { Provider = r.Provider, Window = w.Id, AtMs = r.DataAtMs, ResetMs = w.ResetsAtMs, Used = w.Used });
                added = true;
            }
            Prune(now);
            return added;
        }

        // Numbers worth forecasting from: a successful check, or a Codex log snapshot that isn't dimmed yet.
        public static bool IsFresh(Reading r, long now)
        {
            return r != null && r.Status == "ok" && r.DataAtMs > 0 && !r.LastCheckFailed && !r.IsDimmed(now);
        }

        public void Prune(long now)
        {
            Samples.RemoveAll(s => s.AtMs < now - KeepMs);
            Sent.RemoveWhere(k => { long reset; return long.TryParse(k.Split('|')[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out reset) && reset * 60000 < now - KeepMs; });
        }

        // A reset's nearest minute, which tells one limit window from the next: replies give the same reset a fraction of a
        // second before or after the minute.
        public static long Minute(long resetMs) { return (resetMs + 30000) / 60000; }

        public List<UsageSample> For(string provider, string window, long resetMs)
        {
            long minute = Minute(resetMs);
            return Samples.Where(s => s.Provider == provider && s.Window == window && Minute(s.ResetMs) == minute).OrderBy(s => s.AtMs).ToList();
        }

        public Dictionary<string, object> ToJson()
        {
            var d = new Dictionary<string, object>();
            d["version"] = 1;
            d["samples"] = Samples.Select(s => (object)new object[] { s.Provider, s.Window, s.AtMs, s.Used, s.ResetMs }).ToList();
            d["sent"] = Sent.OrderBy(k => k, StringComparer.Ordinal).ToList();
            return d;
        }

        public static SampleStore Load(string path)
        {
            var s = new SampleStore();
            string text = Files.ReadSaved(path);
            if (text == null) return s;
            object o = Json.TryParse(text);
            if (Json.Num(Json.Get(o, "version")) != 1)
            {
                Files.SetAside(path);
                Log.Info("Usage samples were damaged; starting again");
                return s;
            }
            foreach (object item in Json.Arr(Json.Get(o, "samples")) ?? new object[0])
            {
                object[] v = Json.Arr(item);
                if (v == null || v.Length != 5) continue;
                s.Samples.Add(new UsageSample { Provider = Json.Str(v[0]) ?? "", Window = Json.Str(v[1]) ?? "", AtMs = (long)(Json.Num(v[2]) ?? 0), Used = Json.Num(v[3]) ?? 0, ResetMs = (long)(Json.Num(v[4]) ?? 0) });
            }
            foreach (object k in Json.Arr(Json.Get(o, "sent")) ?? new object[0]) if (k is string) s.Sent.Add((string)k);
            return s;
        }

        public void Save(string path) { Files.WriteAtomic(path, Json.WriteCompact(ToJson())); }
    }

    public static class Pace
    {
        public const long Hour = 3600L * 1000, Day = 24 * Hour;

        // How long a limit window lasts: from Claude's ids, or Codex's labels. 0 when unknown.
        public static long LengthMs(string provider, LimitWindow w)
        {
            if (provider == "claude")
            {
                if (w.Id == "five_hour") return 5 * Hour;
                if (w.Id.StartsWith("seven_day", StringComparison.Ordinal)) return 7 * Day;
                return 0;
            }
            string label = (w.Label ?? "").ToLowerInvariant();
            if (label == "weekly limit") return 7 * Day;
            if (label == "monthly limit") return 30 * Day;
            int n;
            int dash = label.IndexOf('-');
            if (dash > 0 && int.TryParse(label.Substring(0, dash), NumberStyles.None, CultureInfo.InvariantCulture, out n))
            {
                if (label.Substring(dash).StartsWith("-hour", StringComparison.Ordinal)) return n * Hour;
                if (label.Substring(dash).StartsWith("-day", StringComparison.Ordinal)) return n * Day;
            }
            return 0;
        }

        // The forecast for one window from its samples (oldest first, this window instance only).
        public static Forecast For(List<UsageSample> samples, LimitWindow w, long lengthMs, long now)
        {
            var f = new Forecast { ResetMs = w.ResetsAtMs, LengthMs = lengthMs };
            if (w.Used >= 100) { f.Kind = ForecastKind.Reached; return f; }
            if (samples.Count < 2 || w.ResetsAtMs <= now) return f;
            bool longWindow = lengthMs > Day;
            long span = longWindow ? Day : Hour;
            long minSpan = longWindow ? 2 * Hour : 15 * 60 * 1000;
            double minRise = longWindow ? 1 : 2;
            UsageSample latest = samples[samples.Count - 1];
            long start = lengthMs > 0 ? w.ResetsAtMs - lengthMs : long.MinValue;
            UsageSample reference = samples.LastOrDefault(s => s.AtMs <= latest.AtMs - span && s.AtMs >= start) ?? samples.FirstOrDefault(s => s.AtMs >= start);
            if (reference == null || latest.AtMs - reference.AtMs < minSpan || latest.Used - reference.Used < minRise) return f;
            double rate = (latest.Used - reference.Used) / (latest.AtMs - reference.AtMs);   // points per ms
            double fullAt = latest.AtMs + (100 - latest.Used) / rate;
            if (fullAt < w.ResetsAtMs)
            {
                f.Kind = ForecastKind.Full;
                f.FullAtMs = (long)Math.Max(now, fullAt);
            }
            else
            {
                f.Kind = ForecastKind.AtReset;
                f.AtResetPercent = (int)Math.Round(Math.Min(100, latest.Used + rate * (w.ResetsAtMs - latest.AtMs)));
            }
            return f;
        }

        // The forecast to show for a reading's window: none while its numbers are stale (a failed check, an old log
        // snapshot), since the pace behind it may no longer hold.
        public static Forecast Shown(SampleStore store, Reading r, LimitWindow w, long now)
        {
            if (!SampleStore.IsFresh(r, now)) return new Forecast { Kind = ForecastKind.None, ResetMs = w.ResetsAtMs, LengthMs = LengthMs(r.Provider, w) };
            Forecast f = For(store, r.Provider, w, now);
            return f.Kind == ForecastKind.None ? Even(f, w, now) : f;
        }

        // Without a pace, how the use so far compares with an even spread: 85% used with 81% of the window gone is
        // 1.05x. Nothing for an unused limit, or in the first 5% of a window, where the ratio swings wildly.
        // ponytail: a fixed 5% floor; scale it per window length if 5-hour ratios still jump early on.
        public static Forecast Even(Forecast f, LimitWindow w, long now)
        {
            if (f.LengthMs <= 0 || w.ResetsAtMs <= now || w.Used < 1) return f;
            double gone = 1 - (w.ResetsAtMs - now) / (double)f.LengthMs;
            if (gone < 0.05 || gone > 1) return f;
            f.Kind = ForecastKind.Even;
            f.EvenRatio = w.Used / (gone * 100);
            f.GonePercent = (int)Math.Round(gone * 100);
            return f;
        }

        public static Forecast For(SampleStore store, string provider, LimitWindow w, long now)
        {
            long length = LengthMs(provider, w);
            return For(store.For(provider, w.Id, w.ResetsAtMs), w, length, now);
        }

        // A clock time, with the day for windows longer than a day: "4:10 PM", "Thu 2:00 PM".
        public static string When(long ms, bool withDay, CultureInfo culture)
        {
            DateTime t = Clock.FromMs(ms).ToLocalTime();
            string time = t.ToString(culture.DateTimeFormat.ShortTimePattern, culture);
            return withDay ? t.ToString("ddd", culture) + " " + time : time;
        }

        // The hover card's line: "At this pace: full at 4:10 PM · locked 41 min", or null.
        public static string CardLine(Forecast f, CultureInfo culture)
        {
            bool day = f.LengthMs > Day;
            switch (f.Kind)
            {
                case ForecastKind.Full:
                    string full = "At this pace: full " + (day ? "" : "at ") + When(f.FullAtMs, day, culture);
                    return f.ResetMs > f.FullAtMs ? full + " · locked " + LimitAlerts.Gap(f.ResetMs - f.FullAtMs) : full;
                case ForecastKind.AtReset: return "At this pace: about " + f.AtResetPercent + "% at reset";
                case ForecastKind.Reached: return "Limit reached · resets " + When(f.ResetMs, day, culture);
                case ForecastKind.Even: return f.GonePercent + "% of the window gone · " + f.EvenRatio.ToString("0.0", culture) + "× even pace";
                default: return null;
            }
        }
    }

    // Which limit alerts to show (spec: usage history §2). Pure apart from the store's bookkeeping.
    public static class LimitAlerts
    {
        // The messages due for one fresh reading, marking them sent. Nothing when alerts are off or the reading is stale.
        public static List<string> Check(SampleStore store, Reading r, bool enabled, long now, CultureInfo culture)
        {
            var messages = new List<string>();
            if (!enabled || !SampleStore.IsFresh(r, now)) return messages;
            foreach (LimitWindow w in r.Windows)
            {
                if (w.ResetsAtMs <= 0) continue;
                string instance = r.Provider + "|" + w.Id + "|" + SampleStore.Minute(w.ResetsAtMs).ToString(CultureInfo.InvariantCulture);
                long length = Pace.LengthMs(r.Provider, w);
                bool day = length > Pace.Day;
                string name = Owner(r.Provider) + " " + Name(r.Provider, w);
                if (w.Used >= 95 && store.Sent.Add(instance + "|95"))
                {
                    store.Sent.Add(instance + "|80");
                    messages.Add(name + " is at " + (int)Math.Floor(w.Used) + "%. It resets " + (day ? "" : "at ") + Pace.When(w.ResetsAtMs, day, culture) + ".");
                }
                else if (w.Used >= 80 && w.Used < 95 && store.Sent.Add(instance + "|80"))
                    messages.Add(name + " is at " + (int)Math.Floor(w.Used) + "%. It resets " + (day ? "" : "at ") + Pace.When(w.ResetsAtMs, day, culture) + ".");

                Forecast f = Pace.For(store, r.Provider, w, now);
                int streak;
                store.FullStreak.TryGetValue(instance, out streak);
                streak = f.Kind == ForecastKind.Full ? streak + 1 : 0;
                store.FullStreak[instance] = streak;
                if (streak >= 2 && w.Used >= 30 && w.Used < 95 && !store.Sent.Contains(instance + "|pace"))
                {
                    store.Sent.Add(instance + "|pace");
                    messages.Add("At this pace you'll hit " + name + " " + (day ? "on " : "at ") + Pace.When(f.FullAtMs, day, culture) + ", " + Gap(w.ResetsAtMs - f.FullAtMs) + " before it resets.");
                }
            }
            return messages;
        }

        // The reminder that most of a weekly (or longer) limit is about to go unused, once per window, or null. A day ahead,
        // since the 5-hour limit keeps the rest from being used in one go. Not for one model's weekly limit: the main one
        // says it.
        internal static string Unused(SampleStore store, Reading r, bool enabled, long now, CultureInfo culture)
        {
            if (!enabled || !SampleStore.IsFresh(r, now)) return null;
            foreach (LimitWindow w in r.Windows)
            {
                if (Pace.LengthMs(r.Provider, w) <= Pace.Day || w.Id.StartsWith("seven_day_", StringComparison.Ordinal)) continue;
                if (w.Used >= 50 || w.ResetsAtMs <= now || w.ResetsAtMs - now > Pace.Day) continue;
                if (!store.Sent.Add(r.Provider + "|" + w.Id + "|" + SampleStore.Minute(w.ResetsAtMs).ToString(CultureInfo.InvariantCulture) + "|unused")) continue;
                return Owner(r.Provider) + " " + Name(r.Provider, w) + " still has " + (int)Math.Floor(100 - w.Used) + "% left. It resets " +
                    Pace.When(w.ResetsAtMs, true, culture) + ", in " + Gap(w.ResetsAtMs - now) + ".";
            }
            return null;
        }

        internal static List<string> Resets(SampleStore store, Func<string, Reading> current, bool enabled,
            Func<string, bool> ringOn, long now)
        {
            var messages = new List<string>();
            if (!enabled) return messages;
            var marked = new HashSet<string>();
            foreach (string key in store.Sent)
            {
                if (!key.EndsWith("|80", StringComparison.Ordinal) && !key.EndsWith("|95", StringComparison.Ordinal)) continue;
                string[] parts = key.Split('|');
                long minute;
                if (parts.Length != 4 || (parts[0] != "claude" && parts[0] != "codex") || parts[1] == "" ||
                    !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out minute) ||
                    minute <= 0 || minute > now / 60000 || !ringOn(parts[0])) continue;

                string resetKey = key.Substring(0, key.Length - 3) + "|reset";
                if (store.Sent.Contains(resetKey) || !marked.Add(resetKey)) continue;
                if (now - minute * 60000 > Pace.Hour) continue;

                Reading reading = current(parts[0]);
                // Another window of the same kind can reset later. Prefer the one that triggered the warning.
                LimitWindow window = reading == null ? null :
                    reading.Windows.Find(w => w.Id == parts[1] && SampleStore.Minute(w.ResetsAtMs) == minute)
                    ?? reading.Windows.Find(w => w.Id == parts[1]);
                // The saved minute identifies the window even when the reading includes seconds.
                if (window != null && SampleStore.IsFresh(reading, now) && window.Used >= 80 &&
                    window.ResetsAtMs > now && SampleStore.Minute(window.ResetsAtMs) != minute) continue;

                if (window == null || (parts[0] == "codex" && string.IsNullOrWhiteSpace(window.Label)))
                    window = new LimitWindow { Id = parts[1], Label = "limit" };
                messages.Add(Owner(parts[0]) + " " + Name(parts[0], window) + " has reset.");
            }
            store.Sent.UnionWith(marked);
            return messages;
        }

        // Claude's reset message with the sessions its limit cut off: "Claude's 5-hour limit has reset. capsule-notch was cut
        // off and can carry on."
        internal static string WithCutOff(string text, IList<SessionStatus> cutOff)
        {
            if (cutOff.Count == 0) return text;
            List<string> names = cutOff.Select(s => s.Project != "" ? s.Project : "A Claude session").Distinct().ToList();
            if (cutOff.Count == 1) return text + " " + names[0] + " was cut off and can carry on.";
            return text + " " + cutOff.Count + " sessions were cut off and can carry on: " + string.Join(", ", names.Take(3)) + (names.Count > 3 ? "\u2026" : ".");
        }

        // The sessions stopped by a limit.
        internal static List<SessionStatus> CutOff(IEnumerable<SessionStatus> sessions)
        {
            return sessions.Where(s => s.State == States.Stopped && s.Reason == HookEvents.RateLimited).OrderByDescending(s => s.At).ToList();
        }

        internal static string Owner(string provider) { return provider == "claude" ? "Claude's" : "Codex's"; }

        // "5-hour limit", "weekly limit", "weekly Opus limit".
        public static string Name(string provider, LimitWindow w)
        {
            if (provider == "claude")
            {
                if (w.Id == "five_hour") return "5-hour limit";
                if (w.Id == "seven_day") return "weekly limit";
                if (w.Id.StartsWith("seven_day_", StringComparison.Ordinal))
                {
                    string model = w.Id.Substring("seven_day_".Length).Replace('_', ' ');
                    return "weekly " + CultureInfo.InvariantCulture.TextInfo.ToTitleCase(model) + " limit";
                }
                return "limit";
            }
            return (w.Label ?? "limit").ToLowerInvariant();
        }

        // "41 min", "3 hr", "a day", "2 days".
        public static string Gap(long ms)
        {
            long min = Math.Max(1, (long)Math.Round(ms / 60000.0));
            if (min < 60) return min + " min";
            long hr = (long)Math.Round(min / 60.0);
            if (hr < 24) return hr + " hr";
            long days = (long)Math.Round(hr / 24.0);
            return days == 1 ? "a day" : days + " days";
        }
    }
}
