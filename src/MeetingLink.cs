using System;
using System.Text.RegularExpressions;

namespace Capsule
{
    // A video meeting's join link, found in an event: Google Meet, Zoom, Microsoft Teams or Webex. Only https links on
    // those services' own hosts count, so Join never opens anything else.
    public static class MeetingLink
    {
        static readonly Regex Link = new Regex(
            @"https://(?:meet\.google\.com/[a-z]{3}-[a-z]{4}-[a-z]{3}" +
            @"|(?:[\w-]+\.)?zoom\.us/(?:j|my|w)/[\w.?=&%-]+" +
            @"|teams\.microsoft\.com/l/meetup-join/[^\s""<>]+" +
            @"|teams\.live\.com/meet/[^\s""<>]+" +
            @"|(?:[\w-]+\.)?webex\.com/[^\s""<>]+)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // The first join link in these texts (the conference field first, then the location, then the notes), or "".
        public static string Find(params string[] texts)
        {
            foreach (string text in texts)
            {
                if (string.IsNullOrEmpty(text)) continue;
                Match m = Link.Match(text);
                if (m.Success) return m.Value.TrimEnd('.', ',', ')', ';');
            }
            return "";
        }

        // The service's name, for the Join button's tip.
        public static string Service(string url)
        {
            string u = (url ?? "").ToLowerInvariant();
            if (u.Contains("meet.google.com")) return "Google Meet";
            if (u.Contains("zoom.us")) return "Zoom";
            if (u.Contains("teams.")) return "Microsoft Teams";
            if (u.Contains("webex.com")) return "Webex";
            return "the meeting";
        }
    }
}
