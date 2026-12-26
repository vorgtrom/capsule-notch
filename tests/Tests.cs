using System;
using System.IO;

namespace Capsule
{
    // Tests.exe (in bin\ for build.cmd, in bin-dev\ for build.cmd dev): a tiny assertion harness. Exit code 0 means every
    // check passed.
    public static class TestRunner
    {
        static int passed, failed;
        static string only;   // --only NotchView: run just that group
        static bool found;
        static bool groups;   // each group's count too: with --groups, and always on GitHub Actions (which sets CI=true)

        [STAThread]
        public static int Main(string[] args)
        {
            // A copy of this exe renamed Capsule.exe, started by the hook tests as a stand-in Capsule (see PromptHookTests).
            if (args.Length == 3 && args[0] == "--fake-capsule") return PromptHookTests.FakeCapsule(args[1], args[2]);
            if (args.Length == 1 && args[0] == "--music-smoke") return MusicTests.Smoke();
            if (args.Length == 1 && args[0] == "--renewal-timeout-fixture")
            {
                System.Threading.Thread.Sleep(30000);
                return 0;
            }
            if (args.Length == 1 && args[0] == "--capture-view")
            {
                Run("CaptureView", CaptureViewTests.Run);
                Console.WriteLine(passed + " passed, " + failed + " failed");
                return failed == 0 ? 0 : 1;
            }
            if (args.Length == 1 && args[0] == "--capture-integration")
            {
                Environment.SetEnvironmentVariable("CAPSULE_DATA", NewTempDir());
                Environment.SetEnvironmentVariable("CAPSULE_PIPE", "capsule-integration-" + Guid.NewGuid().ToString("N"));
                Run("CaptureIntegration", CaptureIntegrationTests.Run);
                Run("PanelView", PanelViewTests.Run);
                Run("Hotkey", HotkeyTests.Run);
                Run("RingsFocusClipboard", RingsFocusClipboardTests.Run);
                Console.WriteLine(passed + " passed, " + failed + " failed");
                return failed == 0 ? 0 : 1;
            }
            if (args.Length == 2 && args[0] == "--only") only = args[1];
            groups = only != null || (args.Length == 1 && args[0] == "--groups") || Environment.GetEnvironmentVariable("CI") == "true";
            // The hook's client only talks to a server that is Capsule.exe: for the tests, that is this process.
            PipePeer.ExpectedImageForTests = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
            // Keep everything the tests write out of the real data folder (child processes inherit this too).
            Environment.SetEnvironmentVariable("CAPSULE_DATA", NewTempDir());
            // And off the running Capsule's pipe: a hook the tests start must never reach it.
            Environment.SetEnvironmentVariable("CAPSULE_PIPE", "capsule-tests-" + Guid.NewGuid().ToString("N"));
            Run("Json", JsonTests.Run);
            Run("HookEvents", HookEventsTests.Run);
            Run("HookSetup", HookSetupTests.Run);
            Run("HookInstall", HookInstallTests.Run);
            Run("HookHealth", HookHealthTests.Run);
            Run("Readings", ReadingsTests.Run);
            Run("ClaudeUsage", ClaudeUsageTests.Run);
            Run("CodexUsage", CodexUsageTests.Run);
            Run("Higgsfield", HiggsfieldTests.Run);
            Run("CodexActivity", CodexActivityTests.Run);
            Run("Sessions", SessionsTests.Run);
            Run("NotchView", NotchViewTests.Run);
            Run("CardView", CardViewTests.Run);
            Run("Layout", LayoutTests.Run);
            Run("Native", NativeTests.Run);
            Run("Capture", CaptureTests.Run);
            Run("CaptureSession", CaptureSessionTests.Run);
            Run("CaptureView", CaptureViewTests.Run);
            Run("CaptureIntegration", CaptureIntegrationTests.Run);
            Run("GlassShape", GlassShapeTests.Run);
            Run("Shelf", ShelfTests.Run);
            Run("Theme", ThemeTests.Run);
            Run("Tray", TrayTests.Run);
            Run("Modules", ModulesTests.Run);
            Run("Music", MusicTests.Run);
            Run("Notion", NotionTests.Run);
            Run("Ideas", IdeasTests.Run);
            Run("PanelView", PanelViewTests.Run);
            Run("Quotes", QuotesTests.Run);
            Run("TileFiles", TileFilesTests.Run);
            Run("NeedsYou", NeedsYouTests.Run);
            Run("GitHubMonitor", GitHubMonitorTests.Run);
            Run("Hotkey", HotkeyTests.Run);
            Run("Safety", SafetyTests.Run);
            Run("Qr", QrTests.Run);
            Run("CardMotion", CardMotionTests.Run);
            Run("PromptPipe", PromptPipeTests.Run);
            Run("PromptMessages", PromptMessagesTests.Run);
            Run("PromptServer", PromptServerTests.Run);
            Run("PromptHook", PromptHookTests.Run);
            Run("CodexHook", CodexHookTests.Run);
            Run("ClaudeApp", ClaudeAppTests.Run);
            Run("QuestionFlow", QuestionFlowTests.Run);
            Run("PromptBroker", PromptBrokerTests.Run);
            Run("PromptBrokerOrders", PromptBrokerOrderTests.Run);
            Run("PromptCard", PromptCardTests.Run);
            Run("PromptView", PromptViewTests.Run);
            Run("GoogleAuth", GoogleAuthTests.Run);
            Run("GoogleCalendar", GoogleCalendarTests.Run);
            Run("GoogleTasks", GoogleTasksTests.Run);
            Run("CalendarDay", CalendarDayTests.Run);
            Run("CalendarMonth", CalendarMonthTests.Run);
            Run("Ics", IcsTests.Run);
            Run("CalendarModule", CalendarModuleTests.Run);
            Run("CalendarView", CalendarViewTests.Run);
            Run("Weather", WeatherTests.Run);
            Run("Updates", UpdatesTests.Run);
            Run("Log", LogTests.Run);
            Run("UsageLogs", UsageLogsTests.Run);
            Run("UsageHistory", UsageHistoryTests.Run);
            Run("Prices", PricesTests.Run);
            Run("Pace", PaceTests.Run);
            Run("LimitAlerts", LimitAlertsTests.Run);
            Run("UsageModel", UsageModelTests.Run);
            Run("UsageView", UsageViewTests.Run);
            Run("SessionRows", SessionRowsTests.Run);
            Run("SessionContext", SessionContextTests.Run);
            Run("SessionAlerts", SessionAlertsTests.Run);
            Run("Sounds", SoundsTests.Run);
            Run("ReviewCard", ReviewCardTests.Run);
            Run("RingsFocusClipboard", RingsFocusClipboardTests.Run);
            Run("FocusHeat", FocusHeatTests.Run);
            Run("ShareCard", ShareCardTests.Run);
            if (only != null && !found)
            {
                Console.WriteLine("No test group is called " + only + ". Tests.exe --groups lists them.");
                return 1;
            }
            Console.WriteLine(passed + " passed, " + failed + " failed");
            return failed == 0 ? 0 : 1;
        }

        static void Run(string name, Action group)
        {
            if (only != null && !name.Equals(only, StringComparison.OrdinalIgnoreCase)) return;
            found = true;
            int before = passed;
            try { group(); }
            catch (Exception e) { failed++; Console.WriteLine("FAIL " + name + " threw " + e); }
            if (groups) Console.WriteLine("  " + name + ": " + (passed - before) + " passed");
        }

        public static void Check(bool ok, string what)
        {
            if (ok) passed++;
            else { failed++; Console.WriteLine("FAIL " + what); }
        }

        public static void Eq(object expected, object actual, string what)
        {
            Check(Equals(expected, actual), what + " (expected <" + expected + ">, got <" + actual + ">)");
        }

        public static void Near(double expected, double actual, string what)
        {
            Check(Math.Abs(expected - actual) < 1e-6, what + " (expected " + expected + ", got " + actual + ")");
        }

        public static string NewTempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "capsule-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static string RepoRoot()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            while (dir != null && !File.Exists(Path.Combine(dir, "build.cmd"))) dir = Path.GetDirectoryName(dir.TrimEnd('\\'));
            return dir;
        }

        public static string Fixture(string name)
        {
            return File.ReadAllText(Path.Combine(RepoRoot(), "tests", "fixtures", name));
        }
    }
}
