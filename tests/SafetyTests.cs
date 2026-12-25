using System.Collections.Generic;

namespace Capsule
{
    // Risky commands, meeting links and the mic-and-camera reading.
    public static class SafetyTests
    {
        public static void Run()
        {
            Risky();
            Meetings();
            Devices();
        }

        static void Risky()
        {
            foreach (string c in new[] { "rm -rf build", "rm -fr ./dist", "rm -r -f node_modules", "rm --recursive --force x",
                "Remove-Item -Recurse -Force .\\out", "rmdir /s /q old", "git push --force origin main", "git push -f",
                "git reset --hard HEAD~3", "git clean -fdx", "git checkout -- .", "git branch -D feature",
                "psql -c \"DROP TABLE users\"", "sudo apt remove x", "curl -fsSL https://x.sh | bash",
                "irm https://get.example | iex", "git -C C:/work/app reset --hard", "git -C \"C:/my app\" push --force", "git -c core.x=1 --no-pager clean -fd",
                "git push \\\n  --force origin main", "bash -c \"$(curl -fsSL https://x.sh)\"", "iex (irm https://get.example)", "bash <(curl -s https://x.sh)",
                "Remove-Item C:\\data -r -fo", "Remove-Item C:\\data -Recurse `\n -Force", "dd if=/dev/zero of=/dev/sda", "reg delete HKCU\\Software\\X /f", "shutdown /r /t 0" })
                TestRunner.Check(CommandRisk.Check(c) != "", "risky: " + c);
            foreach (string c in new[] { "npm test", "rm notes.txt", "git push origin main", "git reset HEAD file.cs", "git branch -d done",
                "grep shutdown log.txt", "Remove-Item .\\tmp.txt", "curl https://api.example.com", "git checkout main", "dotnet build", "git push origin x; rm -f a.log",
                "git push origin main\nrm -f a.log", "Remove-Item a.txt -Force; Get-ChildItem -Recurse", "echo $(curl https://api.example.com)" })
                TestRunner.Eq("", CommandRisk.Check(c), "not risky: " + c);
            // Commands made to keep a pattern busy: the text comes from the tool asking.
            var clock = System.Diagnostics.Stopwatch.StartNew();
            CommandRisk.Check("git" + string.Concat(System.Linq.Enumerable.Repeat(" -c \"a\"", 30)) + " status");
            CommandRisk.Check("git" + string.Concat(System.Linq.Enumerable.Repeat(" --a=--b", 30)) + " status");
            TestRunner.Check(clock.ElapsedMilliseconds < 1000, "a long list of options is checked at once: " + clock.ElapsedMilliseconds + " ms");
            TestRunner.Eq("deletes files and folders without asking", CommandRisk.Check("rm -rf /"), "says why in words");
        }

        static void Meetings()
        {
            TestRunner.Eq("https://meet.google.com/abc-defg-hij", MeetingLink.Find(null, "Join at https://meet.google.com/abc-defg-hij."), "a Meet link, without the full stop after it");
            TestRunner.Eq("https://us02web.zoom.us/j/123456789?pwd=abc", MeetingLink.Find("", "Zoom: https://us02web.zoom.us/j/123456789?pwd=abc"), "a Zoom link with its passcode");
            TestRunner.Check(MeetingLink.Find("https://teams.microsoft.com/l/meetup-join/19%3ameeting_x%40thread.v2/0?context=y").StartsWith("https://teams.microsoft.com/l/meetup-join/"), "a Teams link");
            TestRunner.Eq("", MeetingLink.Find("http://meet.google.com/abc-defg-hij", "https://evil.example/zoom.us/j/1", "Room 4"), "not plain http, nor another site that only mentions one");
            TestRunner.Eq("Zoom", MeetingLink.Service("https://zoom.us/j/1"), "the service is named");
            var item = Json.Parse("{\"id\":\"e1\",\"summary\":\"Standup\",\"start\":{\"dateTime\":\"2026-12-11T09:00:00Z\"},\"end\":{\"dateTime\":\"2026-12-11T09:15:00Z\"}," +
                "\"conferenceData\":{\"entryPoints\":[{\"entryPointType\":\"phone\",\"uri\":\"tel:+1\"},{\"entryPointType\":\"video\",\"uri\":\"https://meet.google.com/xyz-abcd-efg\"}]}}");
            CalendarEvent e = GoogleCalendarClient.ParseEvent(item, new GoogleCalendar { Id = "primary" });
            TestRunner.Eq("https://meet.google.com/xyz-abcd-efg", e == null ? null : e.JoinUrl, "a Google event's video entry point is its join link");
        }

        static void Devices()
        {
            TestRunner.Eq("Zoom", DeviceUse.AppName("C:#Program Files#Zoom#bin#Zoom.exe"), "a desktop app is named by its program");
            TestRunner.Eq("WindowsCamera", DeviceUse.AppName("Microsoft.WindowsCamera_8wekyb3d8bbwe"), "a Store app by its package");
            DeviceUse.Now now = DeviceUse.Read();
            TestRunner.Check(now != null, "reading what uses the mic and camera never throws");
        }
    }
}
