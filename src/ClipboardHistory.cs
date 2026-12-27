using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Capsule
{
    public enum ClipKind { Text, Link, Colour, Image, Code }

    // One copy. Kept in memory only: never written to disk, never logged.
    public sealed class ClipItem
    {
        public ClipKind Kind;
        public string Text;          // what was copied, whole; null for an image
        public string Preview = "";  // one line: the text, a link's host and path, the colour as typed
        public string Swatch;        // a colour's #RRGGBB
        public byte[] Png;           // an image, as PNG: a screenshot is far smaller so than as pixels
        public ImageSource Thumb;    // and its thumbnail, frozen
        public string Key = "";      // the same copy again has the same key
        public long AtMs;
        public bool Pinned;          // on top, and kept by Clear and by the limits
    }

    // The last copies, newest first: MaxItems in all, MaxImages of them images. Copying something again moves it to the
    // top. Pinned ones never make way for newer copies, so only some of the room can be pinned. Not thread-safe: the UI thread only.
    public sealed class ClipboardHistory
    {
        public const int MaxItems = 25, MaxImages = 5, MaxTextChars = 100000, PreviewChars = 120;
        public const int MaxImagePixels = 16000000, MaxImageBytes = 8 * 1024 * 1024, MaxTotalImageBytes = 32 * 1024 * 1024;
        public const int MaxPinned = 10, MaxPinnedImages = 3;
        const double ThumbWidth = 96, ThumbHeight = 36;

        static readonly Regex Hex = new Regex(@"^#([0-9a-fA-F]{3}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$");
        static readonly Regex Rgb = new Regex(@"^rgba?\(\s*(\d{1,3})\s*,\s*(\d{1,3})\s*,\s*(\d{1,3})\s*(,\s*[\d.]+%?\s*)?\)$", RegexOptions.IgnoreCase);
        static readonly Regex Spaces = new Regex(@"\s+");
        static readonly string[] LineBreaks = { "\r\n", "\n", "\r" };
        static readonly Regex CodeLineStart = new Regex(
            @"^(?:(?:def|class|function|const|let|var|import|from|export|return|if|for|while|public|private|using|namespace|package|fn|#include|" +
            @"select|insert|update|delete[ \t]+from|SELECT|INSERT|UPDATE|DELETE[ \t]+FROM)\b|<(?:\?|[A-Za-z]))");
        static readonly Regex ShellCommand = new Regex(
            @"^(?:git|npm|npx|pnpm|yarn|dotnet|cargo|docker|kubectl|curl|winget|scoop|gh)\b");
        // A trailing period counts only as a standalone path argument.
        static readonly Regex ShellCommandWithArgument = new Regex(
            @"^(?:go|cat|echo|cd|ls|python|node|pip)[ \t].*(?:[-/\\='""]|\.(?!$)|(?<=[ \t])\.$)");
        static readonly Regex PowerShellCommand = new Regex(
            @"^(?:Add|Approve|Assert|Backup|Block|Build|Checkpoint|Clear|Close|Compare|Complete|Compress|Confirm|Connect|Convert|" +
            @"ConvertFrom|ConvertTo|Copy|Debug|Deny|Deploy|Disable|Disconnect|Dismount|Edit|Enable|Enter|Exit|Expand|Export|Find|" +
            @"ForEach|Format|Get|Grant|Group|Hide|Import|Initialize|Install|Invoke|Join|Limit|Lock|Measure|Merge|Mount|Move|New|Open|Optimize|" +
            @"Out|Ping|Pop|Protect|Publish|Push|Read|Receive|Redo|Register|Remove|Rename|Repair|Request|Reset|Resize|Resolve|Restart|" +
            @"Restore|Resume|Revoke|Save|Search|Select|Send|Set|Show|Skip|Sort|Split|Start|Step|Stop|Submit|Suspend|Switch|Sync|Tee|Test|Trace|" +
            @"Unblock|Undo|Uninstall|Unlock|Unprotect|Unpublish|Unregister|Update|Use|Wait|Watch|Where|Write)-[A-Z][A-Za-z0-9]*\b");
        static readonly Regex SqlSelect = new Regex(@"^(select)[ \t]+\S.*?[ \t](from)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly string[] CodeOperators = { "=>", "();", "::", "!=", "===" };

        readonly List<ClipItem> items = new List<ClipItem>();

        public IList<ClipItem> Items { get { return items.AsReadOnly(); } }

        // True when the list changed.
        public bool Add(ClipItem item)
        {
            if (item == null || (item.Kind == ClipKind.Image && (item.Png == null || item.Png.Length == 0 || item.Png.Length > MaxImageBytes))) return false;
            if (items.Count > 0 && items[0].Key == item.Key) return false;   // copied again: already on top
            ClipItem before = items.Find(i => i.Key == item.Key);
            if (before != null)
            {
                item.Pinned = before.Pinned;
                items.Remove(before);
            }
            items.Insert(0, item);
            int images = 0;
            long imageBytes = 0;
            foreach (ClipItem kept in items)
            {
                if (kept.Kind != ClipKind.Image) continue;
                images++;
                imageBytes += kept.Png.Length;
            }
            for (int i = items.Count - 1; i >= 0 && (images > MaxImages || imageBytes > MaxTotalImageBytes); i--)
            {
                if (items[i].Kind != ClipKind.Image || items[i].Pinned) continue;
                imageBytes -= items[i].Png.Length;
                images--;
                items.RemoveAt(i);
            }
            for (int i = items.Count - 1; i >= 0 && items.Count > MaxItems; i--) if (!items[i].Pinned) items.RemoveAt(i);
            return true;
        }

        public void Clear() { items.Clear(); }

        public void ClearUnpinned() { items.RemoveAll(i => !i.Pinned); }

        // Pins a copy, or unpins it. False when no more can be pinned.
        public bool TogglePin(ClipItem item)
        {
            ClipItem kept = items.Find(i => i.Key == item.Key);
            if (kept == null) return true;   // gone meanwhile
            if (!kept.Pinned && (items.FindAll(i => i.Pinned).Count >= MaxPinned ||
                (kept.Kind == ClipKind.Image && items.FindAll(i => i.Pinned && i.Kind == ClipKind.Image).Count >= MaxPinnedImages))) return false;
            kept.Pinned = !kept.Pinned;
            return true;
        }

        // As the tile lists them: pinned first, each part newest first.
        public List<ClipItem> Listed()
        {
            List<ClipItem> list = items.FindAll(i => i.Pinned);
            list.AddRange(items.FindAll(i => !i.Pinned));
            return list;
        }

        // Whether a copy has what is searched for anywhere in it, not just in its preview.
        internal static bool Contains(ClipItem item, string search)
        {
            return search == "" || (item.Text ?? item.Preview).IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public List<ClipItem> Filtered(ClipKind? kind)
        {
            return items.FindAll(i => Matches(i.Kind, kind));
        }

        internal static bool Matches(ClipKind kind, ClipKind? filter)
        {
            return !filter.HasValue || kind == filter.Value || (filter.Value == ClipKind.Text && kind == ClipKind.Colour);
        }

        // A link, colour, code or plain text. Null when empty, private or too long to keep.
        public static ClipItem FromText(string text, long now)
        {
            if (text == null || text.Length > MaxTextChars) return null;
            string t = text.Trim();
            if (t == "") return null;
            if (IcsLink.Normalize(t) != null) return null;   // a calendar's secret iCal address: anyone with it can read the calendar
            var item = new ClipItem { Kind = ClipKind.Text, Text = text, AtMs = now, Key = "t:" + text };
            Uri uri;
            if (t.IndexOfAny(new[] { ' ', '\t', '\r', '\n' }) < 0 && Uri.TryCreate(t, UriKind.Absolute, out uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            {
                item.Kind = ClipKind.Link;
                string path = uri.AbsolutePath.TrimEnd('/');
                item.Preview = Shorten(uri.Host + path);   // the host and path: no query, so no tracking codes
                return item;
            }
            string swatch = Colour(t);
            if (swatch != null)
            {
                item.Kind = ClipKind.Colour;
                item.Swatch = swatch;
                item.Preview = t;
                return item;
            }
            if (LooksLikeCode(text))
            {
                item.Kind = ClipKind.Code;
                string first = Array.Find(text.Split(LineBreaks, StringSplitOptions.RemoveEmptyEntries), line => !string.IsNullOrWhiteSpace(line));
                item.Preview = Shorten(first.Trim());
            }
            else item.Preview = Shorten(Spaces.Replace(t, " "));
            return item;
        }

        public static bool LooksLikeCode(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            int lines = 0, codeLines = 0;
            string last = "";
            foreach (string raw in text.Split(LineBreaks, StringSplitOptions.RemoveEmptyEntries))
            {
                if (raw.StartsWith("```", StringComparison.Ordinal)) return true;
                string line = raw.Trim();
                if (line.Length == 0) continue;
                lines++;
                last = line;
                if (";{}])".IndexOf(line[line.Length - 1]) >= 0 ||
                    raw[0] == '\t' || raw.StartsWith("  ", StringComparison.Ordinal) || CodeLineStart.IsMatch(line))
                    codeLines++;
            }
            if (lines > 1) return codeLines >= 2 && codeLines > lines / 2;
            if (ShellCommand.IsMatch(last) || ShellCommandWithArgument.IsMatch(last) || PowerShellCommand.IsMatch(last) ||
                Array.Exists(CodeOperators, marker => last.Contains(marker)) || (last.Contains("{") && last.Contains("}"))) return true;

            Match sql = SqlSelect.Match(last);
            return sql.Success && ((sql.Groups[1].Value == "SELECT" && sql.Groups[2].Value == "FROM") ||
                last.Contains("*") || last.EndsWith(";", StringComparison.Ordinal));
        }

        // #RGB, #RRGGBB, #RRGGBBAA or rgb()/rgba() as #RRGGBB; null for anything else.
        public static string Colour(string t)
        {
            if (Hex.IsMatch(t))
            {
                string h = t.Substring(1);
                if (h.Length == 3) h = new string(new[] { h[0], h[0], h[1], h[1], h[2], h[2] });
                return "#" + h.Substring(0, 6).ToUpperInvariant();
            }
            Match m = Rgb.Match(t);
            if (!m.Success) return null;
            var parts = new int[3];
            for (int i = 0; i < 3; i++)
            {
                parts[i] = int.Parse(m.Groups[i + 1].Value, CultureInfo.InvariantCulture);
                if (parts[i] > 255) return null;
            }
            return "#" + parts[0].ToString("X2") + parts[1].ToString("X2") + parts[2].ToString("X2");
        }

        public static ClipItem FromImage(BitmapSource image, long now)
        {
            if (image == null || image.PixelWidth == 0 || image.PixelHeight == 0 || (long)image.PixelWidth * image.PixelHeight > MaxImagePixels) return null;
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            byte[] png;
            using (var stream = new MemoryStream())
            {
                encoder.Save(stream);
                if (stream.Length > MaxImageBytes) return null;
                png = stream.ToArray();
            }
            string key;
            using (var sha = SHA1.Create()) key = "i:" + Convert.ToBase64String(sha.ComputeHash(png));
            double scale = Math.Min(1, Math.Min(ThumbWidth * 2 / image.PixelWidth, ThumbHeight * 2 / image.PixelHeight));
            int width = Math.Max(1, (int)Math.Ceiling(image.PixelWidth * scale));
            int height = Math.Max(1, (int)Math.Ceiling(image.PixelHeight * scale));
            var visual = new DrawingVisual();
            using (DrawingContext drawing = visual.RenderOpen()) drawing.DrawImage(image, new Rect(0, 0, width, height));
            var thumb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            thumb.Render(visual);   // independent pixels, so history never retains the full-size source
            thumb.Freeze();
            return new ClipItem
            {
                Kind = ClipKind.Image,
                Png = png,
                Thumb = thumb,
                Key = key,
                AtMs = now,
                Preview = image.PixelWidth + " × " + image.PixelHeight,
            };
        }

        public static BitmapSource Decode(byte[] png)
        {
            var decoder = new PngBitmapDecoder(new MemoryStream(png), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            BitmapSource frame = decoder.Frames[0];
            frame.Freeze();
            return frame;
        }

        // What password managers and other apps put on a copy that is theirs alone: such a copy is never kept.
        public static bool Private(ICollection<string> formats, Func<string, object> read)
        {
            if (formats.Contains("ExcludeClipboardContentFromMonitorProcessing") || formats.Contains("Clipboard Viewer Ignore")) return true;
            if (!formats.Contains("CanIncludeInClipboardHistory")) return false;
            try
            {
                var stream = read("CanIncludeInClipboardHistory") as MemoryStream;
                if (stream == null || stream.Length < 4) return true;
                return BitConverter.ToInt32(stream.ToArray(), 0) == 0;
            }
            catch (Exception) { return true; }   // can't tell: better skipped
        }

        static string Shorten(string s)
        {
            if (s.Length <= PreviewChars) return s;
            // Leave room for the ellipsis without splitting a surrogate pair or a combining sequence.
            TextElementEnumerator elements = StringInfo.GetTextElementEnumerator(s);
            int cut = 0, regionalCount = 0;
            while (elements.MoveNext() && elements.ElementIndex < PreviewChars)
            {
                // .NET Framework treats joined emoji, modifiers and the two halves of a flag as separate elements.
                int i = elements.ElementIndex;
                int code = char.IsSurrogatePair(s, i) ? char.ConvertToUtf32(s, i) : s[i];
                regionalCount = code >= 0x1F1E6 && code <= 0x1F1FF ? regionalCount + 1 : 0;
                if (regionalCount > 0 && regionalCount % 2 == 0) continue;
                if (s[i] == '\u200D' || (i > 0 && s[i - 1] == '\u200D')) continue;
                if (code >= 0x1F3FB && code <= 0x1F3FF) continue;   // skin tone
                if (code >= 0xE0020 && code <= 0xE007F) continue;   // flag tags
                cut = i;
            }
            return s.Substring(0, cut) + "…";
        }

        // Reads the clipboard into an item: null when there is nothing to keep, or it is private. May throw while another
        // app holds the clipboard.
        public static ClipItem Read(long now)
        {
            IDataObject data = Clipboard.GetDataObject();
            if (data == null) return null;
            var formats = new HashSet<string>(data.GetFormats(false));
            if (Private(formats, f => data.GetData(f))) return null;
            if (data.GetDataPresent(DataFormats.UnicodeText)) return FromText(data.GetData(DataFormats.UnicodeText) as string, now);
            if (data.GetDataPresent(DataFormats.Bitmap)) return FromImage(Clipboard.GetImage(), now);
            return null;   // files and other kinds: not kept
        }

        // Puts an item back on the clipboard. False while another app holds it.
        public static bool CopyBack(ClipItem item)
        {
            try
            {
                if (item.Kind == ClipKind.Image) Clipboard.SetImage(Decode(item.Png));
                else Clipboard.SetText(item.Text);
                return true;
            }
            catch (COMException) { return false; }
            catch (ExternalException) { return false; }
        }
    }

    // A message-only window Windows tells each time the clipboard changes: nothing is polled.
    public sealed class ClipboardWatcher : IDisposable
    {
        const int WM_CLIPBOARDUPDATE = 0x031D;
        static readonly IntPtr HWND_MESSAGE = new IntPtr(-3);

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool AddClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

        HwndSource source;

        public event Action Changed;

        public bool Start()
        {
            if (source != null) return true;
            source = new HwndSource(new HwndSourceParameters("Capsule clipboard") { ParentWindow = HWND_MESSAGE, WindowStyle = 0 });
            source.AddHook(Hook);
            if (AddClipboardFormatListener(source.Handle)) return true;
            Stop();
            return false;
        }

        public void Stop()
        {
            if (source == null) return;
            RemoveClipboardFormatListener(source.Handle);
            source.RemoveHook(Hook);
            source.Dispose();
            source = null;
        }

        IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_CLIPBOARDUPDATE && Changed != null) Changed();
            return IntPtr.Zero;
        }

        public void Dispose() { Stop(); }
    }
}
