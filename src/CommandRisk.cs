using System.Text.RegularExpressions;

namespace Capsule
{
    // Commands worth a second look before approving from the capsule: they delete or overwrite things that can't be
    // brought back, run as administrator, or run a script straight from the internet. A plain hint, not a sandbox: it
    // catches the usual spellings and says why, and approving stays the user's call.
    public static class CommandRisk
    {
        const RegexOptions Opt = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        // "git" with the options it takes before its command ("git -C folder --no-pager"), the rest of one command, and the
        // programs that fetch from the internet.
        const string Git = @"\bgit(?:\s+-c\s+(?:""[^""]*""|'[^']*'|[^\s""']\S*)|\s+--[\w-]+(?:=\S+)?)*\s+";
        const string Rest = @"[^;&|\r\n]*";
        const string Fetch = @"(?:curl|wget|iwr|invoke-webrequest|irm|invoke-restmethod)\b";

        static readonly string[][] Rules =
        {
            // pattern, why (completes "Risky: ...")
            new[] { @"\brm\b(?=[^;&|]*\s(?:-[a-z]*r|--recursive\b))(?=[^;&|]*\s(?:-[a-z]*f|--force\b))", "deletes files and folders without asking" },
            new[] { @"\bremove-item\b(?=" + Rest + @"\s-r(?:e\w*)?\b)(?=" + Rest + @"\s-fo(?:r\w*)?\b)|\b(?:rmdir|rd)\s+/s\b|\bdel\s+(?:/\w\s+)*/s\b", "deletes files and folders without asking" },
            new[] { Git + @"push\b" + Rest + @"(?:\s-f\b|--force\b|--force-with-lease\b|\s\+\S)", "overwrites the remote branch's history" },
            new[] { Git + @"reset\b" + Rest + @"--hard\b", "throws away uncommitted changes" },
            new[] { Git + @"clean\b" + Rest + @"\s-[a-z]*f", "deletes untracked files" },
            new[] { Git + @"(?:checkout|restore)\s+(?:--\s+)?\.(?:\s|$)", "throws away uncommitted changes" },
            new[] { Git + @"branch\s+(?-i:-D)\b", "deletes a branch, merged or not" },
            new[] { @"\b(?:drop\s+(?:table|database|schema)|truncate\s+table)\b", "deletes database data" },
            new[] { @"\bsudo\b|\brunas\b|-verb\s+runas\b", "runs as administrator" },
            new[] { @"\b" + Fetch + @"[^|]*\|\s*(?:sudo\s+)?(?:sh|bash|zsh|iex|invoke-expression|python3?|node)\b|\b(?:sh|bash|zsh|eval|iex|invoke-expression)\b[^;&|\r\n]{0,200}[(`]\s*" + Fetch, "runs a script straight from the internet" },
            new[] { @"\bmkfs\b|\bdd\s+[^|]*\bof=/dev/|\bformat(?:\.com)?\s+[a-z]:|\bdiskpart\b|\bclear-disk\b", "can wipe a disk" },
            new[] { @"\breg\s+delete\b|\bremove-itemproperty\b.*\bhk(?:lm|cu):", "changes the Windows registry" },
            new[] { @"(?:^|[;&|]\s*)shutdown\b|\bstop-computer\b|\brestart-computer\b", "shuts down or restarts the PC" },
            new[] { @"\bchmod\s+(?:-\S+\s+)*-R\s+777\b|\bchown\s+-R\b", "changes permissions on many files" },
        };

        // Why this command is risky, in words, or "" when nothing stands out.
        public static string Check(string command)
        {
            if (string.IsNullOrEmpty(command)) return "";
            command = Regex.Replace(command, @"[\\`^]\r?\n", " ");   // a command carried on over the next line is one
            foreach (string[] rule in Rules)
                if (Regex.IsMatch(command, rule[0], Opt)) return rule[1];
            return "";
        }
    }
}
