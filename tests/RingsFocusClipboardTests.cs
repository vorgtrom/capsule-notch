using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Capsule
{
    // v1.7.0: ring switches, each session's model and tokens, the focus timer, clipboard history, and the capsule left
    // alone when nothing on it changed.
    public static class RingsFocusClipboardTests
    {
        static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");
        const long Now = 1792000000000;

        public static void Run()
        {
            Rings();
            Tally();
            Focus();
            Clipboard();
            ClipboardCategories();
            ClipboardPins();
            ClipboardReleasesRows();
            Welcome();
            Panel();
            Cells();
        }

        static void Rings()
        {
            var c = new Config();
            foreach (string name in Config.RingNames) TestRunner.Check(c.RingOn(name), "a new config has every ring on: " + name);
            TestRunner.Check(!c.ClipboardHistory, "clipboard history is off by default");
            TestRunner.Eq(25, c.FocusMinutes, "25 min focus by default");

            string path = Path.Combine(TestRunner.NewTempDir(), "config.json");
            c.Rings["codex"] = false;
            c.Rings["music"] = false;
            c.ClipboardHistory = false;
            c.FocusMinutes = 50;
            c.LongBreakMinutes = 20;
            TestRunner.Check(c.Save(path), "saved");
            Config back = Config.Load(path);
            TestRunner.Check(!back.RingOn("codex") && !back.RingOn("music") && back.RingOn("claude") && back.RingOn("calendar"), "the switches survive a restart");
            TestRunner.Check(!back.ClipboardHistory, "clipboard history off survives a restart");
            TestRunner.Eq(50, back.FocusMinutes, "focus length survives a restart");
            TestRunner.Eq(20, back.LongBreakMinutes, "long break survives a restart");
            TestRunner.Eq(5, back.ShortBreakMinutes, "an untouched length keeps its default");

            var one = new Config();
            foreach (string name in Config.RingNames) if (name != "focus") one.Rings[name] = false;
            TestRunner.Check(!one.CanTurnOff("focus"), "the last ring on can't be switched off");
            TestRunner.Check(one.CanTurnOff("claude"), "a ring already off can always be asked about");
            one.Rings["higgsfield"] = true;
            TestRunner.Check(!one.CanTurnOff("focus"), "Higgsfield's doesn't count: signed out, it shows nothing");
            one.Rings["claude"] = true;
            TestRunner.Check(one.CanTurnOff("focus"), "with another ring on, it can");

            File.WriteAllText(path, "{\"rings\":{\"claude\":false,\"codex\":false,\"calendar\":false,\"music\":false,\"focus\":false},\"focus_minutes\":999,\"short_break_minutes\":0}");
            Config all = Config.Load(path);
            TestRunner.Check(all.RingOn("claude"), "every ring off by hand: Claude comes back on");
            TestRunner.Eq(Config.MaxFocusMinutes, all.FocusMinutes, "a focus length past the limit is cut to it");
            TestRunner.Eq(1, all.ShortBreakMinutes, "a break shorter than a minute becomes one");
        }

        static string Reply(string id, string request, string model, int input, int created, int output, int read)
        {
            return "{\"type\":\"assistant\",\"timestamp\":\"2026-10-19T10:00:00.000Z\",\"requestId\":\"" + request + "\",\"message\":{\"id\":\"" + id
                + "\",\"model\":\"" + model + "\",\"content\":[{\"type\":\"text\",\"text\":\"never kept\"}],\"usage\":{\"input_tokens\":" + input
                + ",\"cache_creation_input_tokens\":" + created + ",\"output_tokens\":" + output + ",\"cache_read_input_tokens\":" + read + "}}}";
        }

        static void Tally()
        {
            string claudeDir = TestRunner.NewTempDir();
            string project = Path.Combine(claudeDir, "projects", "C--work-capsule");
            Directory.CreateDirectory(project);
            const string id = "0f6c2a8e-1111-4b2c-9d3e-abcdefabcdef";
            string transcript = Path.Combine(project, id + ".jsonl");
            File.WriteAllText(transcript,
                "{\"type\":\"user\",\"message\":{\"content\":\"fix the bug\"}}\n" +
                Reply("msg_1", "req_1", "claude-sonnet-4-5-20250929", 100, 2000, 300, 50000) + "\n" +
                Reply("msg_1", "req_1", "claude-sonnet-4-5-20250929", 100, 2000, 300, 50000) + "\n" +   // the same reply, written twice
                Reply("msg_2", "req_2", "claude-opus-4-8", 10, 0, 90, 1000) + "\n");
            var tally = new SessionTally(claudeDir);
            var s = new SessionStatus { SessionId = id, State = States.Working, At = Now };
            var list = new List<SessionStatus> { s };
            TestRunner.Check(tally.Update(list, Now), "a new session's transcript is read");
            SessionUse use = tally.For(id);
            TestRunner.Eq(2500L, use.Tokens, "input, cache writes and output; no cache reads; a reply counted once");
            TestRunner.Eq("claude-opus-4-8", use.Model, "the latest reply's model");
            TestRunner.Eq("Opus 4.8 · 2.5K tokens", use.Text, "the row's text");

            File.AppendAllText(transcript, Reply("msg_3", "req_3", "claude-opus-4-8", 0, 0, 500, 0) + "\n");
            s.At = Now + 1000;
            TestRunner.Check(!tally.Update(list, Now + 1000), "while it works, not read again within 10 s");
            TestRunner.Check(tally.Update(list, Now + SessionTally.EveryMs + 1000), "read again once 10 s have passed");
            TestRunner.Eq(3000L, tally.For(id).Tokens, "only the new line is added");
            TestRunner.Check(!tally.Update(list, Now + 3 * SessionTally.EveryMs), "no event since: not read again");

            File.AppendAllText(transcript, Reply("msg_4", "req_4", "claude-opus-4-8", 0, 0, 1000, 0) + "\n");
            s.State = States.Idle;
            s.At = Now + 3 * SessionTally.EveryMs + 1;
            TestRunner.Check(tally.Update(list, Now + 3 * SessionTally.EveryMs + 2), "a session that stopped working is read at once");
            TestRunner.Eq(4000L, tally.For(id).Tokens, "with its last reply");

            TestRunner.Check(!tally.Update(new List<SessionStatus>(), Now), "nothing to read");
            TestRunner.Check(tally.For(id) == null, "a session that is gone is forgotten");
            TestRunner.Check(!SessionTally.SafeId("..\\..\\secrets"), "a session id can't climb out of the projects folder");
            TestRunner.Check(!SessionTally.SafeId(""), "an empty id names nothing");
            TestRunner.Check(SessionTally.SafeId(id), "a real session id is fine");
            var missing = new SessionStatus { SessionId = "no-such-session", State = States.Idle, At = Now };
            TestRunner.Check(!tally.Update(new List<SessionStatus> { missing }, Now), "no transcript: nothing, and no throw");
            TestRunner.Check(tally.For("no-such-session").Text == "", "and its row shows nothing extra");

            int more;
            List<SessionRow> rows = SessionRow.ListFor(new List<SessionStatus> { new SessionStatus { SessionId = "a", State = States.Working, Project = "web", At = Now, Since = Now } }, Now, out more,
                sid => new SessionUse { Model = "claude-opus-4-8", Tokens = 1200000 });
            TestRunner.Eq("Opus 4.8 · 1.2M tokens", rows[0].Usage, "a row carries its model and tokens");
            TestRunner.Check(rows[0].Tip.Contains("Opus 4.8 · 1.2M tokens"), "the row's hover tip has them");
        }

        static void Focus()
        {
            var t = new FocusTimer();
            t.SetLengths(25, 5, 15);
            TestRunner.Check(!t.Active, "a new timer is stopped");
            t.Start(Now);
            TestRunner.Check(t.Running && t.Phase == FocusPhase.Focus && t.Round == 1, "Start: focus 1");
            TestRunner.Eq(25 * 60000L, t.LeftMs(Now), "25 minutes left");
            TestRunner.Check(t.Tick(Now + 60000) == null, "nothing ends early");
            TestRunner.Eq(FocusPhase.Focus, t.Tick(Now + 25 * 60000).Value, "focus ends on time");
            TestRunner.Check(t.Phase == FocusPhase.ShortBreak && t.Running, "and the break starts by itself");
            TestRunner.Eq("Focus done. Take a 5 min break.", t.EndedText(FocusPhase.Focus), "what the notification says");
            long at = Now + 25 * 60000;
            at += 5 * 60000;
            TestRunner.Eq(FocusPhase.ShortBreak, t.Tick(at).Value, "the break ends");
            TestRunner.Check(t.Phase == FocusPhase.Focus && t.Round == 2, "focus 2 of 4");
            TestRunner.Eq("Break's over. Focus 2 of 4 has started.", t.EndedText(FocusPhase.ShortBreak), "what that notification says");
            t.Skip(at);
            t.Skip(at);
            t.Skip(at);
            t.Skip(at);
            TestRunner.Check(t.Phase == FocusPhase.Focus && t.Round == 4, "skipping moves on a part at a time");
            t.Skip(at);
            TestRunner.Eq(FocusPhase.LongBreak, t.Phase, "after the 4th focus, a long break");
            TestRunner.Eq(15 * 60000L, t.LeftMs(at), "15 minutes of it");
            t.Skip(at);
            TestRunner.Check(t.Phase == FocusPhase.Focus && t.Round == 1, "then a new set");

            t.Pause(at + 60000);
            TestRunner.Check(t.Paused && !t.Running, "paused");
            TestRunner.Eq(24 * 60000L, t.LeftMs(at + 10 * 60000), "the time left stands still while paused");
            TestRunner.Check(t.Tick(at + 60 * 60000) == null, "a paused timer never ends");
            t.Resume(at + 10 * 60000);
            TestRunner.Eq(24 * 60000L, t.LeftMs(at + 10 * 60000), "resumed with what was left");
            t.Pause(at + 10 * 60000);
            t.Skip(at + 10 * 60000);
            TestRunner.Check(t.Paused && t.Phase == FocusPhase.ShortBreak, "skipping while paused stays paused");
            TestRunner.Eq(5 * 60000L, t.LeftMs(at + 99 * 60000), "at the next part's full length");
            t.Stop();
            TestRunner.Check(!t.Active && t.Round == 1 && t.Phase == FocusPhase.Focus, "Stop: back to the start");

            TestRunner.Eq("18:42", FocusTimer.Clock(18 * 60000 + 42000), "minutes and seconds");
            TestRunner.Eq("0:01", FocusTimer.Clock(1), "a part of a second left shows as one");
            TestRunner.Eq("65m", FocusTimer.Clock(65 * 60000), "an hour or more: minutes only, to fit the ring");

            t.Start(Now);
            CellModel cell = t.Cell(Now);
            TestRunner.Eq("focus", cell.Provider, "the Focus ring");
            TestRunner.Eq(FocusTimer.Glyph, cell.Glyph, "with the stopwatch");
            TestRunner.Near(100, cell.Used, "a full arc at the start");
            TestRunner.Eq(Palette.Red, cell.ArcColor, "red while you focus");
            TestRunner.Near(50, t.Cell(Now + 750000).Used, "half the arc halfway");
            t.Skip(Now);
            TestRunner.Eq(Palette.Green, t.Cell(Now).ArcColor, "green on a break");
            t.Pause(Now);
            TestRunner.Check(t.Cell(Now).Dimmed, "dimmed while paused");

            var idle = new FocusTimer();
            FocusTile ready = FocusTile.From(idle, Now, En);
            TestRunner.Eq("Ready", ready.Heading, "a stopped timer's tile");
            TestRunner.Eq("25:00", ready.Time, "shows the focus length");
            idle.Start(Now);
            FocusTile running = FocusTile.From(idle, Now, En);
            TestRunner.Eq("1 of 4", running.Heading, "a running timer's tile names its round");
            idle.Skip(Now);
            TestRunner.Eq("Short break · 1 of 4", FocusTile.From(idle, Now, En).Heading, "and a break by name");
            TestRunner.Check(running.Note.StartsWith("until ", StringComparison.Ordinal), "and when it ends");
        }

        static void Clipboard()
        {
            ClipItem link = ClipboardHistory.FromText("https://github.com/vorgtrom/capsule-notch/pulls?utm_source=x&ref=y", Now);
            TestRunner.Eq(ClipKind.Link, link.Kind, "a URL is a link");
            TestRunner.Eq("github.com/vorgtrom/capsule-notch/pulls", link.Preview, "shown by host and path, without the query");
            TestRunner.Check(link.Text.Contains("utm_source"), "but copied back whole");
            TestRunner.Eq(ClipKind.Text, ClipboardHistory.FromText("see https://x.com later", Now).Kind, "a sentence with a link in it is text");
            TestRunner.Eq(ClipKind.Text, ClipboardHistory.FromText("ftp://files.example.com/a", Now).Kind, "only web links count as links");

            ClipItem hex = ClipboardHistory.FromText(" #30d158 ", Now);
            TestRunner.Eq(ClipKind.Colour, hex.Kind, "a hex colour");
            TestRunner.Eq("#30D158", hex.Swatch, "and its swatch");
            TestRunner.Eq("#AABBCC", ClipboardHistory.Colour("#abc"), "short hex");
            TestRunner.Eq("#112233", ClipboardHistory.Colour("#11223380"), "hex with alpha: the colour part");
            TestRunner.Eq("#FF453A", ClipboardHistory.Colour("rgb(255, 69, 58)"), "rgb()");
            TestRunner.Eq("#FF453A", ClipboardHistory.Colour("rgba(255,69,58,0.5)"), "rgba()");
            TestRunner.Check(ClipboardHistory.Colour("rgb(300,0,0)") == null, "not a colour past 255");
            TestRunner.Check(ClipboardHistory.Colour("#12345") == null, "not a colour with 5 digits");

            ClipItem text = ClipboardHistory.FromText("line one\r\n\r\n   line two", Now);
            TestRunner.Eq(ClipKind.Text, text.Kind, "one indented prose line does not make code");
            TestRunner.Eq("line one line two", text.Preview, "text is one line in the list");
            TestRunner.Check(ClipboardHistory.FromText("   ", Now) == null, "blank: not kept");
            TestRunner.Check(ClipboardHistory.FromText(new string('x', ClipboardHistory.MaxTextChars + 1), Now) == null, "too long: not kept");
            TestRunner.Check(ClipboardHistory.FromText(new string('x', 500), Now).Preview.Length <= ClipboardHistory.PreviewChars, "a long preview is cut");

            string prefix = new string('x', ClipboardHistory.PreviewChars - 2);
            string emoji = "\U0001F642";
            ClipItem cut = ClipboardHistory.FromText(prefix + emoji + "more", Now);
            TestRunner.Eq(prefix + "\u2026", cut.Preview, "no half emoji before the ellipsis");
            TestRunner.Eq(prefix + emoji + "more", cut.Text, "the full copy stays intact");
            TestRunner.Eq(prefix + emoji, ClipboardHistory.FromText(prefix + emoji, Now).Preview, "an exact fit keeps the emoji");
            TestRunner.Eq(prefix + "\u2026", ClipboardHistory.FromText(prefix + "\u2764\uFE0Fmore", Now).Preview,
                "keep the emoji variation selector with its base");
            foreach (string group in new[] { "\U0001F44D\U0001F3FD", "\U0001F1F2\U0001F1FE", "\U0001F469\u200D\U0001F4BB" })
                for (int inside = 1; inside < group.Length; inside++)
                {
                    string pad = new string('x', ClipboardHistory.PreviewChars - 1 - inside);
                    TestRunner.Eq(pad + "\u2026", ClipboardHistory.FromText(pad + group + "more", Now).Preview,
                        "keep skin tone, flag and joined emoji together at offset " + inside);
                }
            string fits = prefix.Substring(1) + emoji;
            TestRunner.Eq(fits + "\u2026", ClipboardHistory.FromText(fits + "more", Now).Preview, "a complete emoji before the ellipsis stays");

            var h = new ClipboardHistory();
            TestRunner.Check(h.Add(ClipboardHistory.FromText("a", Now)), "added");
            h.Add(ClipboardHistory.FromText("b", Now));
            TestRunner.Check(!h.Add(ClipboardHistory.FromText("b", Now)), "the same copy twice in a row: no change");
            TestRunner.Check(h.Add(ClipboardHistory.FromText("a", Now)), "an older copy again");
            TestRunner.Eq("a", h.Items[0].Text, "moves to the top");
            TestRunner.Eq(2, h.Items.Count, "and isn't listed twice");
            for (int i = 0; i < 40; i++) h.Add(ClipboardHistory.FromText("n" + i, Now));
            TestRunner.Eq(ClipboardHistory.MaxItems, h.Items.Count, "at most 25 kept");
            TestRunner.Eq("n39", h.Items[0].Text, "newest first");
            for (int i = 0; i < 8; i++) h.Add(new ClipItem { Kind = ClipKind.Image, Key = "i:" + i, Preview = "img", Png = new byte[1] });
            TestRunner.Eq(ClipboardHistory.MaxImages, h.Items.Count(i => i.Kind == ClipKind.Image), "at most 5 images");
            TestRunner.Eq("i:7", h.Items[0].Key, "the newest images stay");
            TestRunner.Eq(ClipboardHistory.MaxImages, h.Filtered(ClipKind.Image).Count, "filtered by kind");
            TestRunner.Eq(h.Items.Count, h.Filtered(null).Count, "or not at all");
            h.Clear();
            TestRunner.Eq(0, h.Items.Count, "Clear empties it");

            var none = new HashSet<string> { "UnicodeText" };
            TestRunner.Check(!ClipboardHistory.Private(none, f => null), "an ordinary copy is kept");
            TestRunner.Check(ClipboardHistory.Private(new HashSet<string> { "UnicodeText", "ExcludeClipboardContentFromMonitorProcessing" }, f => null), "a password manager's copy is skipped");
            TestRunner.Check(ClipboardHistory.Private(new HashSet<string> { "Clipboard Viewer Ignore" }, f => null), "so is one that asks viewers to ignore it");
            var marked = new HashSet<string> { "UnicodeText", "CanIncludeInClipboardHistory" };
            TestRunner.Check(ClipboardHistory.Private(marked, f => new MemoryStream(BitConverter.GetBytes(0))), "kept out of Windows' own history: skipped too");
            TestRunner.Check(!ClipboardHistory.Private(marked, f => new MemoryStream(BitConverter.GetBytes(1))), "allowed into it: kept");
            TestRunner.Check(ClipboardHistory.Private(marked, f => { throw new InvalidOperationException(); }), "can't tell: skipped");

            var pixels = new byte[8 * 6 * 4];
            for (int i = 0; i < pixels.Length; i += 4) { pixels[i] = 200; pixels[i + 3] = 255; }
            BitmapSource image = BitmapSource.Create(8, 6, 96, 96, PixelFormats.Bgra32, null, pixels, 8 * 4);
            ClipItem shot = ClipboardHistory.FromImage(image, Now);
            var wide = BitmapSource.Create(10000, 1, 96, 96, PixelFormats.Bgra32, null, new byte[40000], 40000);
            var wideThumb = (BitmapSource)ClipboardHistory.FromImage(wide, Now).Thumb;
            TestRunner.Check(wideThumb.PixelWidth <= 192 && wideThumb.PixelHeight <= 72, "extreme aspect ratio thumbnail fits both panel dimensions");
            TestRunner.Check(!(shot.Thumb is TransformedBitmap), "thumbnail does not retain a full-size transformed source");
            var large = BitmapSource.Create(4001, 4000, 96, 96, PixelFormats.Bgra32, null, new byte[4001 * 4000 * 4], 4001 * 4);
            TestRunner.Check(ClipboardHistory.FromImage(large, Now) == null, "over sixteen million pixels is not retained");
            var budget = new ClipboardHistory();
            for (int i = 0; i < 5; i++) budget.Add(new ClipItem { Kind = ClipKind.Image, Key = "budget" + i, Png = new byte[8 * 1024 * 1024] });
            TestRunner.Eq(4, budget.Items.Count, "image history evicts oldest at thirty-two MiB");
            TestRunner.Eq("budget4", budget.Items[0].Key, "byte eviction preserves newest image");
            TestRunner.Check(!budget.Add(new ClipItem { Kind = ClipKind.Image, Key = "oversize", Png = new byte[8 * 1024 * 1024 + 1] }), "PNG over eight MiB is refused before insertion");
            TestRunner.Eq(4, budget.Items.Count, "refused PNG leaves history unchanged");
            var uneven = new ClipboardHistory();
            int[] sizes = { 1, 2, 7, 8, 8, 8 };
            for (int i = 0; i < sizes.Length; i++) uneven.Add(new ClipItem { Kind = ClipKind.Image, Key = "uneven" + i, Png = new byte[sizes[i] * 1024 * 1024] });
            TestRunner.Check(uneven.Items.Count == 4 && !uneven.Items.Any(i => i.Key == "uneven0" || i.Key == "uneven1"), "uneven PNG budgets evict oldest images in order rather than retain a smaller older image");
            var noise = new byte[1800 * 1800 * 4];
            new Random(73).NextBytes(noise);
            for (int i = 3; i < noise.Length; i += 4) noise[i] = 255;
            var noisyImage = BitmapSource.Create(1800, 1800, 96, 96, PixelFormats.Bgra32, null, noise, 1800 * 4);
            TestRunner.Check(ClipboardHistory.FromImage(noisyImage, Now) == null, "PNG encoder output over eight MiB is not admitted");
            var detached = IndependentImage();
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            TestRunner.Check(!detached.Item2.IsAlive && detached.Item1.Thumb != null, "retained thumbnail releases the original BitmapSource");
            TestRunner.Eq(ClipKind.Image, shot.Kind, "an image");
            TestRunner.Eq("8 × 6", shot.Preview, "named by its size");
            TestRunner.Check(shot.Png.Length > 0 && shot.Thumb != null && shot.Thumb.IsFrozen, "kept as PNG with a frozen thumbnail");
            BitmapSource back = ClipboardHistory.Decode(shot.Png);
            TestRunner.Check(back.PixelWidth == 8 && back.PixelHeight == 6, "decodes to the same size");
            TestRunner.Eq(shot.Key, ClipboardHistory.FromImage(image, Now).Key, "the same image again has the same key");
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static Tuple<ClipItem, WeakReference> IndependentImage()
        {
            var source = BitmapSource.Create(800, 600, 96, 96, PixelFormats.Bgra32, null, new byte[800 * 600 * 4], 800 * 4);
            return Tuple.Create(ClipboardHistory.FromImage(source, Now), new WeakReference(source));
        }

        static void ClipboardCategories()
        {
            var cases = new[]
            {
                new[] { "git commit -m \"fix\"", "Code" },
                new[] { "Get-ChildItem -Recurse", "Code" },
                new[] { "sort-object -Descending", "Text" },
                new[] { "Sort-Object -Descending", "Code" },
                new[] { "Where-Object -Property Name", "Code" },
                new[] { "Set-up the meeting", "Text" },
                new[] { "Get-together tonight", "Text" },
                new[] { "get-ChildItem", "Text" },
                new[] { "const x = () => 1;", "Code" },
                new[] { "int Value() {\nreturn 1; }", "Code" },
                new[] { "def greet():\r\n  print('hello')", "Code" },
                new[] { "SELECT * FROM users WHERE id = 1", "Code" },
                new[] { "SELECT id FROM users", "Code" },
                new[] { "select * from users", "Code" },
                new[] { "select id from users;", "Code" },
                new[] { "Select one from the list", "Text" },
                new[] { "SELECT id from users", "Text" },
                new[] { "select id FROM users", "Text" },
                new[] { "example\n```text\n", "Code" },
                new[] { "Shopping list:\nmilk, eggs", "Text" },
                new[] { "Address:\n12 Main St", "Text" },
                new[] { "Name:\nAddress:", "Text" },
                new[] { "Hi Sam,\nThanks for the samples.\nBest,", "Text" },
                new[] { "plain line\r  indented line", "Text" },
                new[] { "plain line\npublic static int x\nreturn x\nordinary note", "Text" },
                new[] { "plain line\npublic static int x\nreturn x", "Code" },
                new[] { "plain line\nPUBLIC static int x\nreturn x", "Text" },
                new[] { "Update: shipped the build\nFor next week: test the shelf\nIf anything breaks, tell me", "Text" },
                new[] { "def greet():\n    return 1", "Code" },
                new[] { "SELECT id\nFROM users;", "Code" },
                new[] { "insert into archive\ndelete from users", "Code" },
                new[] { "UPDATE orders\nDELETE FROM users", "Code" },
                new[] { "INSERT INTO archive\nDELETE from users", "Text" },
                new[] { "select id\nUpdate orders", "Text" },
                new[] { "<DIV>\n<SPAN>", "Code" },
                new[] { "plain line\nprivateer info", "Text" },
                new[] { "NPM install", "Text" },
                new[] { "npm install", "Code" },
                new[] { "Go home now", "Text" },
                new[] { "Cat food is out of stock", "Text" },
                new[] { "Python is great", "Text" },
                new[] { "go home now", "Text" },
                new[] { "echo hello", "Text" },
                new[] { "echo \"hello\"", "Code" },
                new[] { "go build ./...", "Code" },
                new[] { "cat file.txt", "Code" },
                new[] { "cd to the store.", "Text" },
                new[] { "cd .", "Code" },
                new[] { "cd ..", "Code" },
                new[] { "python -m venv .venv", "Code" },
                new[] { "cd folder\\subfolder", "Code" },
                new[] { "node mode=debug", "Code" },
                new[] { "dockerized apps are common", "Text" },
                new[] { "Meeting at 3pm; bring notes.", "Text" },
                new[] { "Let's go for lunch", "Text" },
                new[] { "Hi Sam. We have the samples. Please send the date.", "Text" },
                new[] { "- First idea.\n- Second idea.", "Text" },
                new[] { "Follow-up tomorrow.", "Text" },
                new[] { "#FF5733", "Colour" },
                new[] { "https://example.com/a", "Link" },
            };
            foreach (string[] sample in cases)
                TestRunner.Eq(sample[1], ClipboardHistory.FromText(sample[0], Now).Kind.ToString(), "clipboard category for " + sample[0]);

            const string code = "\r\n  def greet():\r\n    print('hello')";
            var history = new ClipboardHistory();
            ClipItem snippet = ClipboardHistory.FromText(code, Now);
            TestRunner.Eq("def greet():", snippet.Preview, "code preview shows the first non-empty line");
            TestRunner.Eq(code, snippet.Text, "code keeps the entire copy");
            history.Add(snippet);
            history.Add(ClipboardHistory.FromText("#FF5733", Now));
            history.Add(ClipboardHistory.FromText("An ordinary note.", Now));
            TestRunner.Eq("Text,Colour", string.Join(",", history.Filtered(ClipKind.Text).Select(item => item.Kind)),
                "the Text filter keeps colour swatches and excludes code");
        }

        static void ClipboardPins()
        {
            var h = new ClipboardHistory();
            ClipItem a = ClipboardHistory.FromText("alpha\nhidden needle", Now);
            h.Add(a);
            TestRunner.Check(h.TogglePin(a) && a.Pinned, "pinned");
            for (int i = 0; i < 40; i++) h.Add(ClipboardHistory.FromText("n" + i, Now));
            TestRunner.Check(h.Items.Count == ClipboardHistory.MaxItems && h.Listed()[0].Text == a.Text && h.Listed()[1].Text == "n39", "a pin outlasts the limit and lists first");
            h.Add(ClipboardHistory.FromText(a.Text, Now));
            TestRunner.Check(h.Items[0].Pinned, "copied again, it stays pinned");
            for (int i = 0; i < ClipboardHistory.MaxPinned - 1; i++) TestRunner.Check(h.TogglePin(h.Items[i + 1]), "room for another pin");
            TestRunner.Check(!h.TogglePin(h.Items.First(i => !i.Pinned)), "no more than ten");
            h.ClearUnpinned();
            TestRunner.Eq(ClipboardHistory.MaxPinned, h.Items.Count, "Clear keeps the pinned");

            var images = new ClipboardHistory();
            for (int i = 0; i < ClipboardHistory.MaxPinnedImages; i++)
            {
                var shot = new ClipItem { Kind = ClipKind.Image, Key = "p" + i, Png = new byte[ClipboardHistory.MaxImageBytes] };
                images.Add(shot);
                TestRunner.Check(images.TogglePin(shot), "an image pinned");
            }
            var next = new ClipItem { Kind = ClipKind.Image, Key = "next", Png = new byte[ClipboardHistory.MaxImageBytes] };
            images.Add(next);
            TestRunner.Check(images.Items.Count == 4 && images.Items[0] == next && !images.TogglePin(next), "pinned images leave room for a new one, which can't be pinned too");

            TestRunner.Check(ClipboardHistory.Contains(a, "NEEDLE") && !ClipboardHistory.Contains(a, "beta"), "the search reads the whole copy, in any case");

            h.TogglePin(h.Items[1]);
            TestRunner.Eq(ClipboardHistory.MaxPinned - 1, h.Items.Count(i => i.Pinned), "unpinned");
            h.ClearUnpinned();
            var clips = new ClipboardTile { Items = h.Listed() };
            for (int i = 0; i < 8; i++) clips.Items.Add(ClipboardHistory.FromText("fresh " + i, Now));
            var view = new PanelView();
            view.Update(new PanelModel { Clipboard = clips, Ideas = new IdeasTile() });
            view.SelectTab("clipboard");
            Lay(view);
            TestRunner.Check(Texts(view).Contains("fresh 3") && !Texts(view).Contains("fresh 6"), "pins don't push the newest copies out of the first rows");
            TextBox search = All(view).OfType<TextBox>().First(b => System.Windows.Automation.AutomationProperties.GetName(b) == "Search copies");
            search.Text = "needle";
            Lay(view);
            TestRunner.Check(Texts(view).Contains("alpha hidden needle") && !Texts(view).Contains("fresh 0"), "typing narrows the list");
            view.UpdateClipboard(clips);
            Lay(view);
            TestRunner.Check(All(view).Contains(search) && search.Text == "needle", "a new copy leaves the search as it was");
            search.Text = "nothing like it";
            Lay(view);
            TestRunner.Check(Texts(view).Contains("No copies match"), "no match says so");
            view.SelectStartTab();
            TestRunner.Eq("", search.Text, "opening the panel again starts without a search");
            view.SelectTab("clipboard");
            Lay(view);
            ClipItem pinned = null;
            view.ClipPinToggled += item => pinned = item;
            ClickSwitch(view, "Pin fresh 0");
            TestRunner.Eq("fresh 0", pinned == null ? null : pinned.Text, "a row's pin asks to pin it");
        }

        static void ClipboardReleasesRows()
        {
            foreach (string action in new[] { "clear", "disable", "keep pins" })
            {
                var view = new PanelView();
                var clips = new ClipboardTile();
                for (int i = 0; i < 6; i++) clips.Items.Add(ClipboardHistory.FromText("sample " + i, Now));
                clips.Items[0].Pinned = action == "keep pins";
                view.Update(new PanelModel { Clipboard = clips, Ideas = new IdeasTile() });
                view.SelectTab("clipboard");
                Lay(view);
                var search = (TextBox)CalendarViewTests.NamedFor(view, "Search copies");
                search.Text = "sample 2";
                var row = CalendarViewTests.NamedFor(view, "Copy sample 2");
                TestRunner.Check(row != null && row.Parent != null, "the search result is attached");
                var remaining = new ClipboardTile { Items = clips.Items.FindAll(i => i.Pinned) };
                if (action == "disable") view.UpdateClipboard(null);
                else view.UpdateClipboard(remaining, cleared: true);
                TestRunner.Check(row != null && row.Parent == null, "Clear and disable release old clipboard rows");
                TestRunner.Check(search.Parent == null && search.Text == "" && !search.CanUndo, "search no longer retains the old tile or query");
                if (action == "keep pins") TestRunner.Check(Texts(view).Contains("sample 0"), "Clear leaves the pinned copy visible");
            }
        }

        static void Welcome()
        {
            string connected = null;
            var window = new WelcomeWindow(new WelcomeState { ClaudeHere = true }, "Ctrl+Alt+N");
            window.Connect = provider => { connected = provider; return new WelcomeState { ClaudeHere = true, ClaudeConnected = true, Autostart = true }; };
            var content = (FrameworkElement)window.Content;
            window.Content = null;
            Lay(content);
            TestRunner.Check(Texts(content).Contains("Claude Code") && !Texts(content).Contains("Codex") && Texts(content).Contains("Ctrl+Alt+N"), "only the apps on this PC are offered");
            Func<string, Button> button = name => All(content).OfType<Button>().FirstOrDefault(b => System.Windows.Automation.AutomationProperties.GetName(b) == name);
            TestRunner.Check(button("Start with Windows: Turn on") != null, "starting with Windows is off until turned on");
            button("Claude Code: Connect").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Lay(content);
            TestRunner.Check(connected == "claude" && Texts(content).Contains("Connected") && button("Claude Code: Connect") == null && button("Start with Windows: Turn off") != null,
                "Connect connects, and the rows show how things stand now");
            window.Close();
        }

        static void Panel()
        {
            var codex = new Reading { Provider = "codex", Status = "ok", HeadlineId = "five_hour", DataAtMs = Now };
            codex.Windows.Add(new LimitWindow { Id = "five_hour", Label = "5-hour", Used = 8, ResetsAtMs = Now + 3600000 });
            var timer = new FocusTimer();
            timer.Start(Now);
            var clips = new ClipboardTile();
            clips.Items.Add(ClipboardHistory.FromText("#30D158", Now));
            clips.Items.Add(ClipboardHistory.FromText("https://example.com/a?b=c", Now));
            const string snippet = "def greet():\n    print('hello')";
            clips.Items.Add(ClipboardHistory.FromText(snippet, Now));
            for (int i = 0; i < 6; i++) clips.Items.Add(ClipboardHistory.FromText("note " + i, Now));
            var view = new PanelView();
            view.Update(new PanelModel
            {
                Codex = UsageTile.From(codex, Now, En),
                Focus = FocusTile.From(timer, Now, En),
                Clipboard = clips,
                Ideas = new IdeasTile(),
            });
            Lay(view);
            List<string> texts = Texts(view);
            TestRunner.Check(!texts.Contains("Sessions"), "Claude off: no Sessions tile");
            TestRunner.Check(texts.Contains("Codex"), "Codex alone");
            view.SelectTab("focus");
            Lay(view);
            texts = Texts(view);
            TestRunner.Check(!texts.Contains("Codex"), "another tab hides Home's tiles");
            TestRunner.Check(texts.Contains("Focus") && texts.Contains("25:00") && texts.Contains("Pause") && texts.Contains("Skip") && texts.Contains("Stop"), "a running Focus tile with its buttons");
            string command = null;
            view.FocusCommand += delegate(string what) { command = what; };
            Click(view, "Pause");
            TestRunner.Eq("pause", command, "Pause asks the timer to pause");
            view.SelectTab("clipboard");
            Lay(view);
            texts = Texts(view);
            Border clipboard = FindTile(view, "Clipboard");
            var chips = All(clipboard).OfType<WrapPanel>().First();
            TestRunner.Eq("All,Links,Images,Code,Text", string.Join(",", chips.Children.OfType<Border>().Select(System.Windows.Automation.AutomationProperties.GetName)),
                "Clipboard chips appear in the specified order");
            TestRunner.Check(texts.Contains("Clipboard") && !texts.Contains("Colours") && texts.Contains("example.com/a"), "the Clipboard tile shows a link by host");
            TestRunner.Check(texts.Contains("Show all 9") && !texts.Contains("note 5"), "5 rows, then Show all");
            Border codexTile = FindTile(view, "Codex");
            TestRunner.Eq(3, codexTile == null ? 0 : Grid.GetColumnSpan(codexTile), "Codex alone takes the whole row");

            ClipItem copied = null;
            view.ClipCopyRequested += delegate(ClipItem item) { copied = item; };
            Click(view, "example.com/a");
            TestRunner.Check(copied != null && copied.Text == "https://example.com/a?b=c", "a click copies the whole link back");
            Click(view, "Links");
            Lay(view);
            texts = Texts(view);
            TestRunner.Check(texts.Contains("example.com/a") && !texts.Contains("note 0"), "the Links filter shows links only");
            Click(view, "Code");
            Lay(view);
            TextBlock preview = All(view).OfType<TextBlock>().FirstOrDefault(t => t.Text == "def greet():" && Shown(t));
            TestRunner.Check(preview != null && preview.FontFamily.Source == "Cascadia Mono, Consolas", "the code preview uses monospace");
            TestRunner.Check(Texts(view).Contains("\uE943") && !Texts(view).Contains("example.com/a"), "the Code chip shows only code, with its glyph");
            Click(view, "def greet():");
            TestRunner.Eq(snippet, copied == null ? null : copied.Text, "a code row copies the entire snippet");
            Click(view, "Text");
            Lay(view);
            TestRunner.Check(Texts(view).Contains("#30D158") && !Texts(view).Contains("def greet():"), "Text includes the colour row and excludes code");
            Click(view, "Images");
            Lay(view);
            TestRunner.Check(Texts(view).Contains("None of this kind yet"), "an empty category has a placeholder");

            view.Update(new PanelModel { Codex = UsageTile.From(codex, Now, En), Ideas = new IdeasTile() });
            Lay(view);
            texts = Texts(view);
            TestRunner.Check(!texts.Contains("Focus") && !texts.Contains("Clipboard"), "switched off: no Focus or Clipboard tile");

            var c = new Config();
            foreach (string name in Config.RingNames) if (name != "claude") c.Rings[name] = false;
            view.ShowRings(c);
            view.ShowSettings(false, "", HotkeyText.Default);
            view.ShowEverySetting();
            Lay(view);
            texts = Texts(view);
            TestRunner.Check(texts.Contains("Rings") && texts.Contains("Focus timer") && texts.Contains("Clipboard history"), "Settings lists the rings");
            TestRunner.Check(!texts.Contains("Short break"), "no focus lengths while the Focus ring is off");
            string toggled = null;
            view.RingToggled += delegate(string name, bool on) { toggled = name + (on ? " on" : " off"); };
            ClickSwitch(view, "Claude, on");
            TestRunner.Check(toggled == null, "the last ring on can't be switched off");
            ClickSwitch(view, "Higgsfield, off");
            TestRunner.Eq("higgsfield on", toggled, "Higgsfield has a switch too");
            ClickSwitch(view, "Music, off");
            TestRunner.Eq("music on", toggled, "a switch turns its ring on");
        }

        static void Cells()
        {
            var a = new CellModel { Provider = "claude", Text = "73%", ShowArc = true, Used = 73, ArcColor = Palette.Yellow };
            var b = new CellModel { Provider = "claude", Text = "73%", ShowArc = true, Used = 73, ArcColor = Palette.Yellow };
            TestRunner.Check(a.SameAs(b), "the same reading draws the same");
            b.Used = 74;
            TestRunner.Check(!a.SameAs(b), "a new percent doesn't");
            b.Used = 73;
            b.Activity = States.Working;
            TestRunner.Check(!a.SameAs(b), "nor does a session starting work");
            TestRunner.Check(!a.SameAs(null), "nothing drawn yet");

            var view = new NotchView { Animate = false };
            view.Update(new List<CellModel> { a }, false);
            Lay(view);
            var arc = All(view).OfType<System.Windows.Shapes.Path>().FirstOrDefault(p => p.StrokeThickness == NotchView.RingStroke && p.Visibility == Visibility.Visible);
            Geometry before = arc == null ? null : arc.Data;
            view.Update(new List<CellModel> { new CellModel { Provider = "claude", Text = "73%", ShowArc = true, Used = 73, ArcColor = Palette.Yellow } }, false);
            TestRunner.Check(before != null && ReferenceEquals(before, arc.Data), "an unchanged ring isn't drawn again");
        }

        static void Click(DependencyObject root, string text)
        {
            TextBlock t = All(root).OfType<TextBlock>().FirstOrDefault(x => x.Text == text && Shown(x));
            if (t == null) { TestRunner.Check(false, "found " + text); return; }
            DependencyObject at = t;
            while (at != null && !(at is Border && ((Border)at).Cursor == System.Windows.Input.Cursors.Hand)) at = VisualTreeHelper.GetParent(at);
            var b = at as Border;
            if (b == null) { TestRunner.Check(false, text + " is in a button"); return; }
            b.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
        }

        static void ClickSwitch(DependencyObject root, string name)
        {
            Border s = All(root).OfType<Border>().FirstOrDefault(x => System.Windows.Automation.AutomationProperties.GetName(x) == name);
            if (s == null) { TestRunner.Check(false, "found the switch " + name); return; }
            s.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
        }

        static Border FindTile(DependencyObject root, string title)
        {
            foreach (Border b in All(root).OfType<Border>())
                if (VisualTreeHelper.GetParent(b) is Grid && All(b).OfType<TextBlock>().Any(t => t.Text == title)) return b;
            return null;
        }

        static void Lay(FrameworkElement e)
        {
            e.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            e.Arrange(new Rect(e.DesiredSize));
            e.UpdateLayout();
        }

        // Every visible TextBlock's text: collapsed parts of the tree are skipped.
        static List<string> Texts(DependencyObject root)
        {
            return All(root).OfType<TextBlock>().Where(t => t.IsVisible || Shown(t)).Select(t => t.Text).ToList();
        }

        static bool Shown(DependencyObject d)
        {
            for (DependencyObject at = d; at != null; at = VisualTreeHelper.GetParent(at))
            {
                var e = at as UIElement;
                if (e != null && e.Visibility != Visibility.Visible) return false;
            }
            return true;
        }

        static IEnumerable<DependencyObject> All(DependencyObject root)
        {
            yield return root;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                foreach (DependencyObject d in All(VisualTreeHelper.GetChild(root, i))) yield return d;
        }
    }
}
