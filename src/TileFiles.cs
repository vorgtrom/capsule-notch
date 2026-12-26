using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Capsule
{
    // One line of a tile that came from a file.
    public sealed class TileFileRow
    {
        public string Text = "", Value = "";
        public double? Bar;                      // 0 to 100
        public string Color = Palette.Secondary;
        public string Link = "", Host = "";      // an https address, and the site it really opens
    }

    // A tile that someone other than Capsule wrote, as a file in the tiles folder (tile files design). It is only ever
    // data: this reads text, numbers and https links from it, and nothing in it is run, fetched or opened by itself.
    public sealed class TileFile
    {
        public const int Version = 1, MaxRows = 8;
        const int MaxTitle = 40, MaxMarks = 4, MaxText = 80, MaxValue = 24, MaxNote = 160, MaxLink = 500;

        public string Id = "";         // the file's name without .json: what Settings switches on, and what the tile's corner says
        public string File { get { return Clean(Id, MaxTitle) + ".json"; } }   // to show: a refused name can hold anything
        public string Title = "", By = "", Note = "";
        public long UpdatedMs;         // 0: the file doesn't say
        public string Problem = "";    // why it can't be shown, or ""
        public readonly List<TileFileRow> Rows = new List<TileFileRow>();

        public static TileFile Parse(string id, string text)
        {
            var t = new TileFile { Id = id, Title = id };
            Dictionary<string, object> o = Json.Obj(Json.TryParse(text));
            if (o == null) return t.Broken("This file isn't readable JSON");
            double? version = Json.Num(Json.Get(o, "capsule_tile"));
            if (!version.HasValue) return t.Broken("This file doesn't say \"capsule_tile\": 1");
            if (version > Version) return t.Broken("This tile needs a newer Capsule");
            string title = Clean(Json.Get(o, "title"), MaxTitle);
            if (title == "") return t.Broken("This tile has no title");
            t.Title = title;
            t.By = Clean(Json.Get(o, "by"), MaxTitle);
            t.Note = Clean(Json.Get(o, "note"), MaxNote);
            t.UpdatedMs = Math.Max(0, Clock.ParseIsoMs(Json.Str(Json.Get(o, "updated"))));
            foreach (object item in Json.Arr(Json.Get(o, "rows")) ?? new object[0])
            {
                if (t.Rows.Count == MaxRows) break;
                Dictionary<string, object> r = Json.Obj(item);
                if (r == null) continue;
                var row = new TileFileRow { Text = Clean(Json.Get(r, "text"), MaxText), Value = Clean(Json.Get(r, "value"), MaxValue) };
                double? bar = Json.Num(Json.Get(r, "bar"));
                if (bar.HasValue && !double.IsNaN(bar.Value)) row.Bar = Math.Max(0, Math.Min(100, bar.Value));
                row.Color = ColorNamed(Json.Str(Json.Get(r, "color")));
                Uri link = SafeLink(Json.Str(Json.Get(r, "link")));
                if (link != null)
                {
                    row.Link = link.AbsoluteUri;
                    row.Host = link.Host;
                }
                if (row.Text != "" || row.Value != "") t.Rows.Add(row);
            }
            return t;
        }

        internal TileFile Broken(string why)
        {
            Problem = why;
            return this;
        }

        // Amber isn't offered: it means something waits on you, and only Capsule may say that.
        static string ColorNamed(string name)
        {
            return name == "green" ? Palette.Green : name == "yellow" ? Palette.Yellow : name == "red" ? Palette.Red : Palette.Secondary;
        }

        // An https link to a site by its name, or null. No user name in it ("https://bank.com@evil.com"), which is there
        // only to mislead. The address it returns has the site's name in ASCII, so what is shown is what the browser gets.
        internal static Uri SafeLink(string text)
        {
            Uri uri;
            if (string.IsNullOrEmpty(text) || text.Length > MaxLink || !Uri.TryCreate(text, UriKind.Absolute, out uri)) return null;
            if (uri.Scheme != Uri.UriSchemeHttps || uri.HostNameType != UriHostNameType.Dns || uri.UserInfo != "") return null;
            if (uri.Host.All(c => c < 128)) return Plain(uri);
            try
            {
                // .NET turns some letters into others (stra\u00DFe.de into strasse.de) where a browser goes to another site: only
                // a name that comes back the same is opened.
                string ascii = uri.IdnHost;
                if (!ascii.All(c => c < 128) || new IdnMapping().GetUnicode(ascii) != uri.Host) return null;
                return Plain(new UriBuilder(uri) { Host = ascii }.Uri);
            }
            catch (UriFormatException) { return null; }   // a name with a letter that no site's name can have
            catch (ArgumentException) { return null; }
        }

        // The link when its address starts with the site's name, in the characters such a name has, or null. Its length is
        // checked as written out, which is what a click checks again.
        static Uri Plain(Uri uri)
        {
            return uri.AbsoluteUri.Length <= MaxLink && uri.Host.All(c => c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-' || c == '_' || c == '.')
                && uri.AbsoluteUri.StartsWith("https://" + uri.Host, StringComparison.Ordinal) ? uri : null;
        }

        // A text or a number as one line of at most max characters, without control characters or the invisible marks that can
        // turn text round, and with no more than MaxMarks accents on a letter (Burmese needs four): a pile of
        // them covers the lines around it.
        internal static string Clean(object value, int max)
        {
            double? n = Json.Num(value);
            string s = n.HasValue ? n.Value.ToString("0.##", CultureInfo.InvariantCulture) : Json.Str(value) ?? "";
            var line = new StringBuilder();
            int marks = 0;
            foreach (char c in s)
            {
                UnicodeCategory kind = char.GetUnicodeCategory(c);
                if (char.IsControl(c) && !char.IsWhiteSpace(c) || kind == UnicodeCategory.Format) continue;   // before the count: it can't split a pile
                marks = kind == UnicodeCategory.NonSpacingMark || kind == UnicodeCategory.EnclosingMark ? marks + 1 : 0;
                if (marks > MaxMarks) continue;
                if (char.IsWhiteSpace(c))
                {
                    if (line.Length > 0 && line[line.Length - 1] != ' ') line.Append(' ');
                }
                else line.Append(c);
                if (line.Length > max + 1) break;
            }
            string t = line.ToString().TrimEnd();
            if (t.Length <= max) return t;
            int cut = char.IsHighSurrogate(t[max - 2]) ? max - 2 : max - 1;
            return t.Substring(0, cut).TrimEnd() + "\u2026";
        }
    }

    // The tiles folder, read again when a file in it changes. Nothing watches it: the panel asks while it's open.
    public sealed class TileFolder
    {
        public const int MaxFiles = 20, MaxBytes = 32 * 1024;
        const int RecheckMs = 2000;

        sealed class Seen
        {
            public DateTime Written;
            public long Length;
            public TileFile Tile;
        }

        readonly string dir;
        Dictionary<string, Seen> seen = new Dictionary<string, Seen>();
        List<TileFile> tiles = new List<TileFile>();
        long readMs = long.MinValue / 2;

        public TileFolder(string dir) { this.dir = dir; }

        public int Left { get; private set; }   // how many files there are past the first MaxFiles

        // Every tile file there is, in the order of their names, switched on or not. With more than MaxFiles, the ones in `on`
        // come first, then the ones with a name that can be used. force: look now, however recently it was.
        public List<TileFile> Read(long now, bool force = false, ICollection<string> on = null)
        {
            if (!force && now >= readMs && now - readMs < RecheckMs) return tiles;
            readMs = now;
            var next = new Dictionary<string, Seen>();
            try
            {
                int left = 0;
                if (Directory.Exists(dir))
                {
                    List<FileInfo> files = new DirectoryInfo(dir).GetFiles("*.json").Where(f => f.Extension.ToLowerInvariant() == ".json").ToList();
                    foreach (FileInfo file in files.OrderBy(f => on != null && on.Contains(IdOf(f)) ? 0 : IsId(IdOf(f)) ? 1 : 2).ThenBy(f => f.Name, StringComparer.Ordinal)
                        .Take(MaxFiles).OrderBy(f => f.Name, StringComparer.Ordinal))
                        next[IdOf(file)] = Look(file);
                    left = Math.Max(0, files.Count - MaxFiles);
                }
                Left = left;
            }
            catch (IOException) { return tiles; }                   // busy just now: what was read last stays
            catch (UnauthorizedAccessException) { return tiles; }
            seen = next;
            tiles = next.Values.Select(s => s.Tile).ToList();
            return tiles;
        }

        Seen Look(FileInfo file)
        {
            string id = IdOf(file);
            Seen old;
            if (seen.TryGetValue(id, out old) && old.Written == file.LastWriteTimeUtc && old.Length == file.Length) return old;
            var s = new Seen { Written = file.LastWriteTimeUtc, Length = file.Length };
            if (!IsId(id)) s.Tile = new TileFile { Id = id, Title = id }.Broken("Rename this file: only letters, digits, - and _, up to 40");
            else if ((file.Attributes & FileAttributes.ReparsePoint) != 0) s.Tile = new TileFile { Id = id, Title = id }.Broken("This is a link to another file");
            else if (file.Length > MaxBytes) s.Tile = new TileFile { Id = id, Title = id }.Broken("This file is over 32 KB");
            else
            {
                string text = Files.ReadText(file.FullName);
                if (text == null && old != null) return old;        // being written: look again next time
                if (text == null)
                {
                    s.Length = -1;                                  // no file's length, so this one is looked at again too
                    s.Tile = new TileFile { Id = id, Title = id }.Broken("Another program is using this file");
                    return s;
                }
                // Whatever is in it, one file never keeps the panel from opening.
                try { s.Tile = TileFile.Parse(id, text); }
                catch (Exception) { s.Tile = new TileFile { Id = id, Title = id }.Broken("This file can't be read"); }
            }
            return s;
        }

        static string IdOf(FileInfo file) { return Path.GetFileNameWithoutExtension(file.Name).ToLowerInvariant(); }

        // Letters, digits, - and _: the name is shown on the tile and kept in config.json.
        internal static bool IsId(string id)
        {
            return id.Length > 0 && id.Length <= 40 && id.All(c => c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-' || c == '_');
        }

        // The sample from Settings, unless there is one already. False when it couldn't be written.
        public bool AddSample()
        {
            try
            {
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "sample.json");
                return File.Exists(path) || Files.WriteAtomic(path, Sample);
            }
            catch (Exception) { return false; }
        }

        // The same as samples/tiles/sample.json, which the README points at.
        internal const string Sample =
            "{\n" +
            "  \"capsule_tile\": 1,\n" +
            "  \"title\": \"Golf\",\n" +
            "  \"by\": \"the Capsule project\",\n" +
            "  \"rows\": [\n" +
            "    { \"text\": \"Handicap\", \"value\": \"18.2\" },\n" +
            "    { \"text\": \"Range sessions this week\", \"value\": \"3 of 5\", \"bar\": 60, \"color\": \"green\" },\n" +
            "    { \"text\": \"How to make a tile\", \"link\": \"https://github.com/vorgtrom/capsule-notch#tiles-from-other-people\" }\n" +
            "  ],\n" +
            "  \"note\": \"Edit sample.json in the tiles folder and this tile changes.\"\n" +
            "}\n";
    }

    // What the panel knows about tile files: all of them for Settings, and which ones are on.
    public sealed class TileFilesModel
    {
        public List<TileFile> Files = new List<TileFile>();
        public HashSet<string> On = new HashSet<string>();
        public int Left;               // files past the most Capsule reads
        public long Now;
    }
}
