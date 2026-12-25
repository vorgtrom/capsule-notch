using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Capsule
{
    // The QR reader, against codes made by a standard encoder: every mode, a long one with version information, a
    // damaged one, a light-on-dark one, and a made-up screen with two codes (one turned, one scaled up unevenly).
    public static class QrTests
    {
        public static void Run()
        {
            Reads("url.png", "https://github.com/vorgtrom/capsule-notch");
            Reads("wifi.png", "WIFI:S:Home Net;T:WPA;P:pa55w0rd!;;");
            Reads("numeric.png", "0123456789012345678901234567890123456789");
            Reads("alnum.png", "HELLO WORLD 123 $%*+-./:");
            Reads("utf8.png", "Café ☕ 日本");
            Reads("inverted.png", "inverted");
            Reads("damaged.png", "damaged but readable");
            string fox = "The quick brown fox jumps over the lazy dog.";
            Reads("long.png", string.Join(" ", new[] { fox, fox, fox, fox }));
            List<QrReader.Code> screen = QrReader.Read(Frame("screen.png"));
            var texts = screen.ConvertAll(c => c.Text);
            TestRunner.Check(texts.Count == 2 && texts.Contains("second code") && texts.Contains("https://example.com/pay?id=8842"), "both codes on a busy screen, one turned and one scaled");
            QrReader.Code pay = screen.Find(c => c.Text.StartsWith("https"));
            TestRunner.Check(pay != null && pay.Left > 500 && pay.Top > 40 && pay.Right < 700, "and where each one is");
            TestRunner.Eq(0, QrReader.Read(new CaptureFrame(200, 100, Blank(200, 100))).Count, "nothing on a blank screen");
            ManySquaresDontTakeForever();
            ASheetOfCodesIsReadWhole();
            Contents();
        }

        // 240 things that look like a code's corner: trying every three of them took 21 seconds.
        static void ManySquaresDontTakeForever()
        {
            const int W = 1920, H = 1080;
            byte[] p = Blank(W, H);
            for (int n = 0; n < 240; n++)
                for (int y = 0; y < 28; y++)
                    for (int x = 0; x < 28; x++)
                    {
                        int ring = Math.Min(Math.Min(x, 27 - x), Math.Min(y, 27 - y)) / 4, at = ((n / 20 * 80 + 20 + y) * W + n % 20 * 90 + 20 + x) * 4;
                        if (ring != 1) p[at] = p[at + 1] = p[at + 2] = 0;
                    }
            int budget = QrReader.BudgetMs;
            QrReader.BudgetMs = 300;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try { QrReader.Read(new CaptureFrame(W, H, p)); }
            finally { QrReader.BudgetMs = budget; }
            TestRunner.Check(clock.ElapsedMilliseconds < 5000, "a screen full of corner-like squares is given up on in time: " + clock.ElapsedMilliseconds + " ms");
        }

        static void ASheetOfCodesIsReadWhole()
        {
            CaptureFrame one = Frame("url.png");
            int cell = Math.Max(one.Width, one.Height) + 8, w = cell * 10, h = cell * 6;
            byte[] p = Blank(w, h);
            for (int n = 0; n < 60; n++)
                for (int y = 0; y < one.Height; y++)
                    Buffer.BlockCopy(one.Pixels, y * one.Width * 4, p, ((n / 10 * cell + y) * w + n % 10 * cell) * 4, one.Width * 4);
            TestRunner.Eq(60, QrReader.Read(new CaptureFrame(w, h, p)).Count, "every code on a sheet of 60 is read");
        }

        static void Reads(string file, string expected)
        {
            List<QrReader.Code> codes = QrReader.Read(Frame(file));
            TestRunner.Check(codes.Count == 1 && codes[0].Text == expected, "reads " + file + (codes.Count == 1 ? "" : " (found " + codes.Count + ")"));
        }

        static void Contents()
        {
            QrContent link = QrContent.From("https://example.com/a?b=1");
            TestRunner.Check(link.Kind == "Link" && link.Heading == "example.com" && link.Url == "https://example.com/a?b=1", "a link shows its site and can be opened");
            QrContent script = QrContent.From("javascript:alert(1)");
            TestRunner.Check(script.Url == "" && script.Kind == "Text", "only http and https links can be opened");
            QrContent wifi = QrContent.From("WIFI:S:Caf\u00e9\\;Net;T:WPA;P:se\\;cret;;");
            TestRunner.Check(wifi.Kind == "Wi-Fi" && wifi.Heading == "Café;Net" && wifi.Password == "se;cret", "a Wi-Fi code gives its network and password, escapes undone");
        }

        static byte[] Blank(int w, int h)
        {
            var p = new byte[w * h * 4];
            for (int i = 0; i < p.Length; i++) p[i] = 255;
            return p;
        }

        static CaptureFrame Frame(string file)
        {
            string path = Path.Combine(TestRunner.RepoRoot(), "tests", "fixtures", "qr", file);
            var decoder = new PngBitmapDecoder(new Uri(path), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var bgra = new FormatConvertedBitmap(decoder.Frames[0], PixelFormats.Bgra32, null, 0);
            var pixels = new byte[bgra.PixelWidth * bgra.PixelHeight * 4];
            bgra.CopyPixels(pixels, bgra.PixelWidth * 4, 0);
            return new CaptureFrame(bgra.PixelWidth, bgra.PixelHeight, pixels);
        }
    }
}
