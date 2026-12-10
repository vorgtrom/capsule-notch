using System.Text.RegularExpressions;

namespace Capsule
{
    // Commands worth a second look before approving from the capsule: they delete or overwrite things that can't be
    // brought back, run as administrator, or run a script straight from the internet. A plain hint, not a sandbox: it
    // catches the usual spellings and says why, and approving stays the user's call.
    public static class CommandRisk
    {
        const RegexOptions Opt = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        static readonly string[][] Rules =
        {
            // pattern, why (completes "Risky: ...")
            new[] { @"\brm\b(?=[^;&|]*\s(?:-[a-z]*r|--recursive\b))(?=[^;&|]*\s(?:-[a-z]*f|--force\b))", "deletes files and folders without asking" },
            new[] { @"\bremove-item\b(?=.*-recurse\b)(?=.*-force\b)|\b(?:rmdir|rd)\s+/s\b|\bdel\s+(?:/\w\s+)*/s\b", "deletes files and folders without asking" },
            new[] { @"\bgit\s+push\b.*(?:\s-f\b|--force\b|--force-with-lease\b|\s\+\S)", "overwrites the remote branch's history" },
            new[] { @"\bgit\s+reset\b.*--hard\b", "throws away uncommitted changes" },
            new[] { @"\bgit\s+clean\b.*\s-[a-z]*f", "deletes untracked files" },
            new[] { @"\bgit\s+(?:checkout|restore)\s+(?:--\s+)?\.(?:\s|$)", "throws away uncommitted changes" },
            new[] { @"\bgit\s+branch\s+(?-i:-D)\b", "deletes a branch, merged or not" },
            new[] { @"\b(?:drop\s+(?:table|database|schema)|truncate\s+table)\b", "deletes database data" },
            new[] { @"\bsudo\b|\brunas\b|-verb\s+runas\b", "runs as administrator" },
            new[] { @"\b(?:curl|wget|iwr|invoke-webrequest|irm|invoke-restmethod)\b[^|]*\|\s*(?:sudo\s+)?(?:sh|bash|zsh|iex|invoke-expression|python3?|node)\b", "runs a script straight from the internet" },
            new[] { @"\bmkfs\b|\bdd\s+[^|]*\bof=/dev/|\bformat(?:\.com)?\s+[a-z]:|\bdiskpart\b|\bclear-disk\b", "can wipe a disk" },
            new[] { @"\breg\s+delete\b|\bremove-itemproperty\b.*\bhk(?:lm|cu):", "changes the Windows registry" },
            new[] { @"(?:^|[;&|]\s*)shutdown\b|\bstop-computer\b|\brestart-computer\b", "shuts down or restarts the PC" },
            new[] { @"\bchmod\s+(?:-\S+\s+)*-R\s+777\b|\bchown\s+-R\b", "changes permissions on many files" },
        };

        // Why this command is risky, in words, or "" when nothing stands out.
        public static string Check(string command)
        {
            if (string.IsNullOrEmpty(command)) return "";
            foreach (string[] rule in Rules)
                if (Regex.IsMatch(command, rule[0], Opt)) return rule[1];
            return "";
        }
    }
}
