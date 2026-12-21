using System;

namespace Capsule
{
    // The link that opens one session in its own app: Codex's thread link, or Claude's resume link, which goes to the
    // session when the app already has it and otherwise brings a terminal session into the app. Null for an id that
    // isn't a UUID: ids come from files on disk, and nothing else may reach a link.
    public static class SessionLink
    {
        public static string Url(string provider, string id)
        {
            Guid guid;
            if (!Guid.TryParseExact(id ?? "", "D", out guid)) return null;
            return provider == "codex" ? "codex://threads/" + guid.ToString("D") : "claude://resume?session=" + guid.ToString("D");
        }
    }
}
