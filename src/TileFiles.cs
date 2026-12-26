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
        const int MaxTitle = 40, MaxText = 80, MaxValue = 24, MaxNote = 160, MaxLink = 500;

        public string Id = "";         // the file's name without .json: what Settings switches on, and what the tile's corner says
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
                    row.Host = link.IdnHost;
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
        // only to mislead.
        internal static Uri SafeLink(string text)
        {
            Uri uri;
            if (string.IsNullOrEmpty(text) || text.Length > MaxLink || !Uri.TryCreate(text, UriKind.Absolute, out uri)) return null;
            return uri.Scheme == Uri.UriSchemeHttps && uri.HostNameType == UriHostNameType.Dns && uri.UserInfo == "" ? uri : null;
        }

        // A text or a number as one line of at most max characters, without control characters or the invisible marks that can
        // turn text round.
        internal static string Clean(object value, int max)
        {
            double? n = Json.Num(value);
            string s = n.HasValue ? n.Value.ToString("0.##", CultureInfo.InvariantCulture) : Json.Str(value) ?? "";
            var line = new StringBuilder();
            foreach (char c in s)
            {
                if (char.IsWhiteSpace(c))
                {
                    if (line.Length > 0 && line[line.Length - 1] != ' ') line.Append(' ');
                }
                else if (!char.IsControl(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format) line.Append(c);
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

        // Every tile file there is, in the order of their names, switched on or not. force: look now, however recently it was.
        public List<TileFile> Read(long now, bool force = false)
        {
            if (!force && now >= readMs && now - readMs < RecheckMs) return tiles;
            readMs = now;
            var next = new Dictionary<string, Seen>();
            try
            {
                if (Directory.Exists(dir))
                    foreach (FileInfo file in new DirectoryInfo(dir).GetFiles("*.json").Where(f => f.Extension.ToLowerInvariant() == ".json" && IsId(IdOf(f))).OrderBy(f => f.Name, StringComparer.Ordinal).Take(MaxFiles))
                        next[IdOf(file)] = Look(file);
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
            if ((file.Attributes & FileAttributes.ReparsePoint) != 0) s.Tile = new TileFile { Id = id, Title = id }.Broken("This is a link to another file");
            else if (file.Length > MaxBytes) s.Tile = new TileFile { Id = id, Title = id }.Broken("This file is over 32 KB");
            else
            {
                string text = Files.ReadText(file.FullName);
                if (text == null && old != null) return old;        // being written: look again next time
                s.Tile = TileFile.Parse(id, text);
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
        public long Now;
    }
}
