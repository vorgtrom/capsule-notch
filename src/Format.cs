using System;
using System.Globalization;

namespace Capsule
{
    public static class Palette
    {
        // Theme tokens: Theme.Brush gives each one in the current light or dark colours.
        public const string Text = "text";
        public const string Secondary = "secondary";
        public const string Track = "track";
        public const string Amber = "amber";   // waiting on you; deeper in light mode, where it is also text
        // Accents: the same in both modes.
        public const string Green = "#30D158";
        public const string Yellow = "#FFD60A";
        public const string Red = "#FF453A";

        const double HighUsage = 50, NearLimitUsage = 70;

        // The colour and words use the same unrounded thresholds.
        public static string ForUsed(double used)
        {
            if (used >= NearLimitUsage) return Red;
            if (used >= HighUsage) return Yellow;
            return Green;
        }

        public static string UsedWarning(double used)
        {
            if (used >= NearLimitUsage) return "near limit";
            return used >= HighUsage ? "high" : "";
        }
    }

    public static class Format
    {
        public static string Percent(LimitWindow w)
        {
            if (w == null) return "–";
            return Math.Round(w.Used, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + "%";
        }

        // "Resets in 51 min", "Resets in 3 hr 5 min", or "Resets Thu 12:00 AM" once it is a day or more away.
        public static string ResetText(long resetsAtMs, long nowMs, CultureInfo culture)
        {
            if (resetsAtMs <= 0) return "";
            long ms = resetsAtMs - nowMs;
            if (ms < 60 * 1000) return "Resets in <1 min";
            long minutes = ms / (60 * 1000);
            if (minutes < 60) return "Resets in " + minutes + " min";
            if (ms < 24L * 60 * 60 * 1000)
            {
                long hours = minutes / 60, rest = minutes % 60;
                return "Resets in " + hours + " hr" + (rest > 0 ? " " + rest + " min" : "");
            }
            DateTime local = Clock.FromMs(resetsAtMs).ToLocalTime();
            return "Resets " + local.ToString("ddd", culture) + " " + local.ToString(culture.DateTimeFormat.ShortTimePattern, culture);
        }

        public static string Ago(long thenMs, long nowMs)
        {
            long minutes = Math.Max(0, nowMs - thenMs) / (60 * 1000);
            if (minutes < 1) return "just now";
            if (minutes < 60) return minutes + " min ago";
            long hours = minutes / 60;
            if (hours < 24) return hours + " hr ago";
            return (hours / 24) + " d ago";
        }

        // Short elapsed time for session rows: "<1m", "2m", "1h 5m".
        public static string Elapsed(long ms)
        {
            long minutes = Math.Max(0, ms) / (60 * 1000);
            if (minutes < 1) return "<1m";
            if (minutes < 60) return minutes + "m";
            return (minutes / 60) + "h " + (minutes % 60) + "m";
        }

        // Token counts: 950, 9.9K, 12K, 640K, 1.7M, 2.3B. One decimal under 10, none from 10.
        public static string Tokens(long n)
        {
            if (n < 1000) return Math.Max(0, n).ToString(CultureInfo.InvariantCulture);
            string[] units = { "K", "M", "B", "T" };
            double v = n;
            int u = -1;
            while (v >= 1000 && u < units.Length - 1) { v /= 1000; u++; }
            if (v < 10)
            {
                double r = Math.Round(v, 1, MidpointRounding.AwayFromZero);
                if (r < 10) return r.ToString("0.#", CultureInfo.InvariantCulture) + units[u];
                v = r;
            }
            double whole = Math.Round(v, MidpointRounding.AwayFromZero);
            if (whole >= 1000 && u < units.Length - 1) return "1" + units[u + 1];
            return whole.ToString("0", CultureInfo.InvariantCulture) + units[u];
        }

        // Token counts where the size is the point: 13.3B, 67.7M, 578M. One decimal under 100.
        public static string TokensFine(long n)
        {
            if (n < 1000) return Tokens(n);
            string[] units = { "K", "M", "B", "T" };
            double v = n;
            int u = -1;
            while (v >= 999.5 && u < units.Length - 1) { v /= 1000; u++; }
            return v.ToString(v < 99.95 ? "0.#" : "0", CultureInfo.InvariantCulture) + units[u];
        }

        public static string PlanName(string plan)
        {
            if (string.IsNullOrEmpty(plan)) return "";
            string p = plan.Replace('_', ' ').Trim();
            return p.Length == 0 ? "" : char.ToUpperInvariant(p[0]) + p.Substring(1);
        }
    }
}
