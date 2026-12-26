using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Capsule
{
    // The Tiles tab, and its part of Settings' Connections page (tile files design). Everything here is drawn by Capsule
    // from a TileFile's text, numbers and links.
    public sealed partial class PanelView
    {
        readonly StackPanel tileFiles = new StackPanel();        // the Tiles tab: a tile for each file that is on
        readonly StackPanel tileFilesList = new StackPanel();    // Settings: every file, with its switch
        TileFilesModel tileFilesModel = new TileFilesModel();
        string tileFilesListed;                                  // what tileFilesList was drawn from
        readonly List<TileFile> tilesDrawn = new List<TileFile>();       // what each tile on the tab was drawn from,
        readonly List<TextBlock> tileFoots = new List<TextBlock>();      // and its last line, whose age moves on
        Theme tilesTheme;

        public event Action<string, bool> TileFileToggled;       // a file's id, and whether it is now on
        public event Action<TileFileRow> TileLinkClicked;
        public event Action TilesFolderClicked;
        public event Action SampleTileClicked;

        void PlaceTileFiles(int row)
        {
            Grid.SetRow(tileFiles, row);
            Grid.SetColumnSpan(tileFiles, 3);
            tileFiles.Visibility = Visibility.Collapsed;
            tiles.Children.Add(tileFiles);
            tileTab[tileFiles] = "tiles";
        }

        void UpdateTileFiles(TileFilesModel m)
        {
            tileFilesModel = m ?? new TileFilesModel();
            Theme theme = Theme.Current;
            if (theme != tilesTheme) CutTileFiles(0);
            tilesTheme = theme;
            // This runs every few seconds while the panel is open. Only a tile whose file changed is drawn again, so the
            // others keep the keyboard's place and what the pointer is on.
            List<TileFile> show = tileFilesModel.Files.Where(f => tileFilesModel.On.Contains(f.Id)).ToList();
            int same = 0;
            while (same < show.Count && same < tilesDrawn.Count && (show[same] == tilesDrawn[same] || show[same].Id == tilesDrawn[same].Id)) same++;
            CutTileFiles(same);
            for (int i = 0; i < show.Count; i++)
            {
                TileFile t = show[i];
                if (i < same && t == tilesDrawn[i])
                {
                    string foot = TileFoot(t, tileFilesModel.Now);
                    if (tileFoots[i].Text != foot) tileFoots[i].Text = foot;
                    continue;
                }
                TextBlock last;
                var tile = new Border
                {
                    Child = TileFileContent(t, tileFilesModel.Now, out last),
                    CornerRadius = new CornerRadius(TileRadius),
                    Padding = new Thickness(TilePad),
                    BorderThickness = new Thickness(1),
                    Background = theme.Brush(theme.Tile),
                    BorderBrush = theme.Brush(theme.TileRim),
                    Margin = new Thickness(0, i > 0 ? Gap : 0, 0, 0),
                };
                if (i < same)
                {
                    tileFiles.Children.RemoveAt(i);
                    tileFiles.Children.Insert(i, tile);
                    tilesDrawn[i] = t;
                    tileFoots[i] = last;
                    continue;
                }
                tileFiles.Children.Add(tile);
                tilesDrawn.Add(t);
                tileFoots.Add(last);
            }
            Show(tileFiles, tileFiles.Children.Count > 0);
            FixGaps();
            ListTileFiles();
        }

        void CutTileFiles(int from)
        {
            int count = tilesDrawn.Count - from;
            tileFiles.Children.RemoveRange(from, count);
            tilesDrawn.RemoveRange(from, count);
            tileFoots.RemoveRange(from, count);
        }

        static string TileFoot(TileFile t, long now)
        {
            string foot = t.By != "" ? "By " + t.By : "";
            if (t.UpdatedMs > 0) foot += (foot != "" ? " \u00B7 " : "") + "Updated " + Format.Ago(t.UpdatedMs, now);
            return foot;
        }

        UIElement TileFileContent(TileFile t, long now, out TextBlock last)
        {
            last = CardView.MakeText(TileFoot(t, now), 11, Palette.Secondary, FontWeights.Normal);
            var box = new StackPanel();
            var head = new DockPanel { LastChildFill = true };
            bool broken = t.Problem != "";
            TextBlock file = CardView.MakeText(broken ? "" : t.File, 11, Palette.Secondary, FontWeights.Normal);   // Capsule's own words: whose tile this is
            file.ToolTip = "A tile from a file in your tiles folder, not from Capsule";
            DockPanel.SetDock(file, Dock.Right);
            file.Margin = new Thickness(8, 0, 0, 0);
            head.Children.Add(file);
            TextBlock title = CardView.MakeText(broken ? t.File : t.Title, 13, Palette.Text, FontWeights.SemiBold);
            title.Margin = new Thickness(0, 0, 0, 5);
            head.Children.Add(title);
            box.Children.Add(head);
            if (broken)
            {
                box.Children.Add(CardView.Wrap(CardView.MakeText(t.Problem, 12, Palette.Secondary, FontWeights.Normal)));
                return box;
            }
            foreach (TileFileRow row in t.Rows) box.Children.Add(row == t.Rows[0] && Leads(row) ? TileFileLead(row) : TileFileLine(row));
            if (t.Rows.Count > 0 && (t.Note != "" || t.By != "" || t.UpdatedMs > 0))
                box.Children.Add(new Border { Height = 1, Background = NotchView.Brush(Palette.Track), Margin = new Thickness(0, 5, 0, 2) });
            if (t.Note != "")
            {
                TextBlock note = CardView.Wrap(CardView.MakeText(t.Note, 11.5, Palette.Secondary, FontWeights.Normal));
                note.Margin = new Thickness(0, 4, 0, 0);
                box.Children.Add(note);
            }
            last.Margin = new Thickness(0, 4, 0, 0);
            if (last.Text != "") box.Children.Add(last);
            return box;
        }

        // A tile's first row leads when its value is a number: drawn large, as Claude's and Codex's tiles draw theirs.
        static bool Leads(TileFileRow row)
        {
            return row.Link == "" && row.Value.Length <= 18 && row.Value.Substring(0, Math.Min(2, row.Value.Length)).Any(char.IsDigit);
        }

        static UIElement TileFileLead(TileFileRow row)
        {
            var box = new StackPanel { Margin = new Thickness(0, -4, 0, row.Bar.HasValue ? 4 : 8) };
            box.Children.Add(CardView.Wrap(CardView.BigNumber(row.Value, 26)));
            box.Children.Add(CardView.Wrap(CardView.MakeText(row.Text, 11.5, Palette.Secondary, FontWeights.Normal)));
            if (row.Bar.HasValue) box.Children.Add(CardView.Bar(row.Bar.Value, row.Color));
            return box;
        }

        UIElement TileFileLine(TileFileRow row)
        {
            var line = new DockPanel { LastChildFill = true };
            if (row.Value != "")
            {
                TextBlock value = CardView.Wrap(CardView.MakeText(row.Value, 13, Palette.Text, FontWeights.SemiBold));
                if (row.Text != "") value.MaxWidth = PanelWidth / 2;   // the text beside it keeps its room
                value.TextAlignment = TextAlignment.Right;
                value.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(value, Dock.Right);
                line.Children.Add(value);
            }
            line.Children.Add(CardView.Wrap(CardView.MakeText(row.Text, 13, Palette.Text, FontWeights.Normal)));
            var box = new StackPanel();
            box.Children.Add(line);
            if (row.Bar.HasValue) box.Children.Add(CardView.Bar(row.Bar.Value, row.Color));
            if (row.Link == "")
            {
                box.Margin = new Thickness(0, 2, 0, 3);
                return box;
            }
            // The site comes from the address, not from the tile's text, so a link can't claim to go somewhere else.
            TextBlock host = CardView.MakeText("Opens " + row.Host, 11, Palette.Secondary, FontWeights.Normal);
            host.TextTrimming = TextTrimming.None;
            host.TextWrapping = TextWrapping.Wrap;
            box.Children.Add(host);
            var line2 = new DockPanel { LastChildFill = true };
            var arrow = new TextBlock { Text = "\uE76C", FontFamily = new System.Windows.Media.FontFamily(IconFont), FontSize = 9, Foreground = NotchView.Brush(Palette.Secondary), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 1, 0) };
            DockPanel.SetDock(arrow, Dock.Right);
            line2.Children.Add(arrow);
            line2.Children.Add(box);
            Border b = Button(line2, delegate { if (TileLinkClicked != null) TileLinkClicked(row); }, System.Windows.Media.Brushes.Transparent, NotchView.Brush(Palette.Track), new Thickness(6, 3, 6, 4));
            b.Margin = new Thickness(-6, 0, -6, 0);
            b.ToolTip = row.Link;
            b.Focusable = true;
            b.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Enter && e.Key != Key.Space) return;
                e.Handled = true;
                if (TileLinkClicked != null) TileLinkClicked(row);
            };
            AutomationProperties.SetName(b, row.Text + ", opens " + row.Host);
            return b;
        }

        StackPanel BuildTileFiles()
        {
            var h = new StackPanel { Margin = new Thickness(Pad + 4, 0, Pad + 4, 6) };
            h.Children.Add(Section("Tiles"));
            TextBlock about = Hint("Files in your tiles folder, by you or other people. A tile only shows what its file says: it can't run anything or reach your sign-ins. New ones are off until you switch them on.");
            about.Margin = new Thickness(0, 0, 0, 6);
            h.Children.Add(about);
            h.Children.Add(tileFilesList);
            ListTileFiles();
            return h;
        }

        // Redrawn only when something in it changed, so a switch isn't swapped from under the pointer.
        void ListTileFiles()
        {
            TileFilesModel m = tileFilesModel;
            string now = Theme.Current.GetHashCode() + "|" + string.Join("|", m.Files.Select(f => f.Id + (m.On.Contains(f.Id) ? "+" : "-") + f.Title + "\n" + f.By + "\n" + f.Problem)) + "|" + m.Left;
            if (now == tileFilesListed) return;
            tileFilesListed = now;
            tileFilesList.Children.Clear();
            foreach (TileFile t in m.Files)
            {
                string id = t.Id;
                bool on = m.On.Contains(id), broken = t.Problem != "";
                // The name the tile gives itself, then its file, which only the person who put it there chose.
                var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                words.Children.Add(CardView.MakeText(broken ? t.File : t.Title, 12.5, Palette.Text, FontWeights.Normal));
                words.Children.Add(CardView.Wrap(broken ? CardView.MakeText(t.Problem, 11, Palette.Amber, FontWeights.Normal)
                    : CardView.MakeText(t.File + (t.By != "" ? " \u00B7 By " + t.By : ""), 11, Palette.Secondary, FontWeights.Normal)));
                var row = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 4, 0, 4) };
                Border s = Switch(broken ? t.File : t.Title + " (" + t.File + ")", on, on || !broken, delegate { if (TileFileToggled != null) TileFileToggled(id, !on); });
                DockPanel.SetDock(s, Dock.Right);
                row.Children.Add(s);
                row.Children.Add(words);
                tileFilesList.Children.Add(row);
            }
            if (m.Left > 0) tileFilesList.Children.Add(CardView.Wrap(CardView.MakeText("Capsule reads up to " + TileFolder.MaxFiles + " tile files. Not read: " + m.Left, 11, Palette.Amber, FontWeights.Normal)));
            if (m.Files.Count == 0) tileFilesList.Children.Add(CardView.MakeText("No tile files yet", 12, Palette.Secondary, FontWeights.Normal));
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 4) };
            buttons.Children.Add(PillButton("Open the folder", delegate { if (TilesFolderClicked != null) TilesFolderClicked(); }));
            if (!m.Files.Exists(f => f.Id == "sample")) {
                Border sample = PillButton("Add a sample", delegate { if (SampleTileClicked != null) SampleTileClicked(); });
                sample.Margin = new Thickness(8, 0, 0, 0);
                buttons.Children.Add(sample);
            }
            tileFilesList.Children.Add(buttons);
            int count = m.Files.Count(f => m.On.Contains(f.Id));
            SetConnectionStatus("tiles", count > 0 ? count.ToString(CultureInfo.CurrentCulture) + " on" : "Off");
            RaiseResized();
        }
    }
}
