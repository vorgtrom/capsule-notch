using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WEllipse = System.Windows.Shapes.Ellipse;
using WPath = System.Windows.Shapes.Path;

namespace Capsule
{
    // The hover card: a glass panel listing each limit window (and, for Claude, its sessions), with a small neck
    // on the side that faces the notch, and room around it for its shadow. While Claude waits on a request Capsule holds,
    // Claude's card shows the request instead (PromptView). The calendar's card lists the rest of today and tomorrow.
    public sealed class CardView : Grid
    {
        public const double CardWidth = 280, PointerWidth = 8, PointerHeight = 24, Radius = 14, Inset = 14;
        public const double ShadowMargin = 16;       // room around the card for its shadow
        public const double ProjectMaxWidth = 120;   // a session row's project name gets at most this; its status takes the rest

        readonly GlassSurface glass = new GlassSurface();
        readonly Border panel = new Border();
        readonly StackPanel content = new StackPanel();
        readonly PromptView prompt = new PromptView();
        readonly MusicView music = new MusicView();
        bool pointRight = true;

        public CardView()
        {
            UseLayoutRounding = true;   // bar and text edges land on whole pixels, so they stay crisp
            Margin = new Thickness(ShadowMargin);
            panel.Padding = new Thickness(Inset, 12, Inset, 12);
            panel.Width = CardWidth;
            panel.HorizontalAlignment = HorizontalAlignment.Left;
            panel.Child = content;
            Children.Add(glass);
            Children.Add(panel);
        }

        // The card and its neck, from the card's top-left (inside the shadow margin): the shape of its glass.
        public Geometry Outline { get { return glass.Outline; } }

        public PromptView Prompt { get { return prompt; } }
        public MusicView Music { get { return music; } }
        public bool ShowingPrompt { get { return panel.Child == prompt; } }
        public event Action<string> FocusCommand;   // "start", "pause", "resume", "skip" or "stop", from the Focus card

        // pointRight: the notch is to the card's right (a right-edge notch), so the neck goes on the right.
        public void Show(CardModel model, bool pointRight)
        {
            prompt.Clear();   // a request that was shown leaves no text behind
            Build(model);
            panel.Child = content;
            Point(pointRight);
        }

        // The calendar's card (calendar spec §2).
        public void ShowCalendar(CalendarCardModel model, bool pointRight)
        {
            prompt.Clear();
            BuildCalendar(model);
            panel.Child = content;
            Point(pointRight);
        }

        public void ShowMusic(MusicSnapshot model, bool pointRight)
        {
            prompt.Clear();
            music.Restyle();
            music.Update(model);
            panel.Child = music;
            Point(pointRight);
        }

        // The Focus ring's card: the part and round, the time left, and the timer's buttons.
        public void ShowFocus(FocusTile t, bool pointRight)
        {
            prompt.Clear();
            content.Children.Clear();
            var title = new DockPanel { Margin = new Thickness(0, 0, 0, 6), LastChildFill = false };
            var mark = new TextBlock { Text = FocusTimer.Glyph, FontFamily = new FontFamily(PanelView.IconFont), FontSize = 15, Foreground = NotchView.Brush(Palette.Text), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            title.Children.Add(mark);
            TextBlock name = MakeText("Focus", 15, Palette.Text, FontWeights.SemiBold);
            name.VerticalAlignment = VerticalAlignment.Center;
            title.Children.Add(name);
            TextBlock heading = MakeText(t.Heading, 11.5, Palette.Secondary, FontWeights.Normal);
            heading.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(heading, Dock.Right);
            title.Children.Insert(0, heading);
            content.Children.Add(title);
            TextBlock time = MakeText(t.Time, 34, t.Active ? t.Color : Palette.Text, FontWeights.SemiBold);
            if (t.Paused) time.Opacity = 0.45;
            content.Children.Add(time);
            content.Children.Add(Wrap(MakeText(t.Note, 11.5, Palette.Secondary, FontWeights.Normal)));
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            Action<string, string> add = (text, command) =>
            {
                Border b = PanelView.PillButton(text, delegate { if (FocusCommand != null) FocusCommand(command); });
                b.Margin = new Thickness(0, 0, 6, 0);
                buttons.Children.Add(b);
            };
            if (!t.Active) add("Start", "start");
            else
            {
                add(t.Paused ? "Resume" : "Pause", t.Paused ? "resume" : "pause");
                add("Skip", "skip");
                add("Stop", "stop");
            }
            content.Children.Add(buttons);
            panel.Child = content;
            Point(pointRight);
        }

        // A held request in place of the usage (act-from-notch spec §3).
        public void ShowPrompt(PromptCardModel model, bool pointRight)
        {
            prompt.Show(model);
            panel.Child = prompt;
            Point(pointRight);
        }

        public bool NoPointer;   // the capsule is on the top edge: the card hangs below its ring, plain

        void Point(bool pointRight)
        {
            this.pointRight = pointRight;
            panel.Margin = NoPointer ? new Thickness(0) : new Thickness(pointRight ? 0 : PointerWidth, 0, pointRight ? PointerWidth : 0, 0);
            SetPointer(Radius + PointerHeight / 2);
        }

        public double PointerY { get; private set; }   // the neck's middle, in DIPs below the card's top

        // Moves the neck so its middle sits y DIPs below the card's top, and redraws the glass around it.
        public void SetPointer(double y)
        {
            UpdateLayout();   // a change deep in the card reaches its size only once laid out
            Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double height = Math.Max(DesiredSize.Height - 2 * ShadowMargin, 2 * Radius);
            PointerY = NoPointer ? 0 : y;
            if (NoPointer)
            {
                var plain = new RectangleGeometry(new Rect(0, 0, CardWidth, height), Radius, Radius);
                plain.Freeze();
                glass.Apply(plain, null, ShadowMargin);
                return;
            }
            glass.Apply(MakeOutline(height, pointRight, y), MakeOutline(height, pointRight, y, false), ShadowMargin, pointRight ? Dock.Right : Dock.Left, PointerWidth);
        }

        // The card and its neck, y DIPs down: a waist with the curves the capsule has at the screen edge, PointerHeight tall
        // where it meets the capsule. closed: the whole shape, or the rim's line, open where the neck meets the capsule.
        public static Geometry MakeOutline(double height, bool pointRight, double y, bool closed = true)
        {
            double left = PointerWidth, right = PointerWidth + CardWidth, half = PointerHeight / 2, bend = PointerWidth / 2;
            Size corner = new Size(Radius, Radius), curve = new Size(bend, bend);
            // Mirrored point by point, not with a Transform: the blur's cut sets its own (HoverCard.Place).
            Func<double, double, Point> at = (x, down) => new Point(pointRight ? right - x : x, down);
            SweepDirection with = pointRight ? SweepDirection.Counterclockwise : SweepDirection.Clockwise;
            SweepDirection against = pointRight ? SweepDirection.Clockwise : SweepDirection.Counterclockwise;
            var g = new StreamGeometry();
            using (StreamGeometryContext ctx = g.Open())   // measured from the capsule's side
            {
                ctx.BeginFigure(at(0, y - half), closed, closed);
                ctx.ArcTo(at(bend, y - half + bend), curve, 0, false, against, true, false);
                ctx.ArcTo(at(left, y - half), curve, 0, false, against, true, false);
                ctx.LineTo(at(left, Radius), true, false);
                ctx.ArcTo(at(left + Radius, 0), corner, 0, false, with, true, false);
                ctx.LineTo(at(right - Radius, 0), true, false);
                ctx.ArcTo(at(right, Radius), corner, 0, false, with, true, false);
                ctx.LineTo(at(right, height - Radius), true, false);
                ctx.ArcTo(at(right - Radius, height), corner, 0, false, with, true, false);
                ctx.LineTo(at(left + Radius, height), true, false);
                ctx.ArcTo(at(left, height - Radius), corner, 0, false, with, true, false);
                ctx.LineTo(at(left, y + half), true, false);
                ctx.ArcTo(at(bend, y + half - bend), curve, 0, false, against, true, false);
                ctx.ArcTo(at(0, y + half), curve, 0, false, against, true, false);
            }
            g.Freeze();
            return g;
        }

        void Build(CardModel m)
        {
            content.Children.Clear();

            var title = new DockPanel { Margin = new Thickness(0, 0, 0, 8), LastChildFill = false };
            var logo = new WPath
            {
                Data = Logos.For(m.Provider),
                Fill = NotchView.Brush(Palette.Text),
                Stretch = Stretch.Uniform,
                Width = 16,
                Height = 16,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            title.Children.Add(logo);
            TextBlock name = MakeText(m.Title, 15, Palette.Text, FontWeights.SemiBold);
            name.VerticalAlignment = VerticalAlignment.Center;
            title.Children.Add(name);
            if (m.Plan != "")
            {
                var badge = new Border
                {
                    Background = NotchView.Brush(Palette.Track),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(6, 1, 6, 2),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                badge.Child = MakeText(m.Plan, 11, Palette.Secondary, FontWeights.Normal);
                title.Children.Add(badge);
            }
            content.Children.Add(title);

            foreach (CardRow row in m.Rows) content.Children.Add(row.Headline ? HeadlineRow(row) : Row(row));

            if (m.SessionRows != null)
            {
                TextBlock header = MakeText(m.SessionsTitle, 11, Palette.Secondary, FontWeights.SemiBold);
                header.Margin = new Thickness(0, 4, 0, 4);
                content.Children.Add(header);
                if (m.SessionsHint != "") content.Children.Add(Wrap(MakeText(m.SessionsHint, 12, Palette.Secondary, FontWeights.Normal)));
                else if (m.SessionRows.Count == 0) content.Children.Add(MakeText("No active sessions", 12, Palette.Secondary, FontWeights.Normal));
                foreach (SessionRow s in m.SessionRows) content.Children.Add(SessionLine(s));
                if (m.MoreSessions > 0) content.Children.Add(MakeText("+" + m.MoreSessions + " more", 12, Palette.Secondary, FontWeights.Normal));
            }

            TextBlock footer = Wrap(MakeText(m.Footer, 11, Palette.Secondary, FontWeights.Normal));
            footer.Margin = new Thickness(0, 8, 0, 0);
            content.Children.Add(footer);
        }

        void BuildCalendar(CalendarCardModel m)
        {
            content.Children.Clear();
            var title = new DockPanel { Margin = new Thickness(0, 0, 0, 8), LastChildFill = false };
            var mark = new TextBlock
            {
                Text = CalendarDay.Glyph,
                FontFamily = new FontFamily(PanelView.IconFont),
                FontSize = 15,
                Foreground = NotchView.Brush(Palette.Text),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            title.Children.Add(mark);
            TextBlock name = MakeText("Calendar", 15, Palette.Text, FontWeights.SemiBold);
            name.VerticalAlignment = VerticalAlignment.Center;
            title.Children.Add(name);
            content.Children.Add(title);
            foreach (CalendarSection section in m.Sections)
            {
                TextBlock header = MakeText(section.Heading, 11, Palette.Secondary, FontWeights.SemiBold);
                header.Margin = new Thickness(0, 4, 0, 4);
                content.Children.Add(header);
                if (section.Rows.Count == 0 && section.Empty != "") content.Children.Add(MakeText(section.Empty, 12, Palette.Secondary, FontWeights.Normal));
                foreach (CalendarRow row in section.Rows) content.Children.Add(EventLine(row));
            }
            if (m.Footer != "")
            {
                TextBlock footer = Wrap(MakeText(m.Footer, 11.5, Palette.Secondary, FontWeights.Normal));
                footer.Margin = new Thickness(0, 10, 0, 0);
                content.Children.Add(footer);
            }
        }

        // One event: its calendar's colour dot, its times (or All day), and its title, cut with "…" when it doesn't fit.
        // The event happening now sits on a highlight. Shared with the panel's Calendar tile.
        public static Border EventLine(CalendarRow row)
        {
            var line = new Grid();
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var dot = new WEllipse
            {
                Width = 8,
                Height = 8,
                Fill = NotchView.Brush(row.Color),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            line.Children.Add(dot);
            TextBlock time = MakeText(row.Time, 12, row.Current ? Palette.Text : Palette.Secondary, FontWeights.Normal);
            time.Margin = new Thickness(0, 0, 8, 0);
            time.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(time, 1);
            line.Children.Add(time);
            TextBlock title = MakeText(row.Title, 12.5, Palette.Text, row.Current ? FontWeights.SemiBold : FontWeights.Normal);
            title.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(title, 2);
            line.Children.Add(title);
            // The highlight reaches into the card's padding, so the dots of every row stay in one column.
            return new Border
            {
                Child = line,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(-6, 0, -6, 0),
                Background = row.Current ? NotchView.Brush(Palette.Track) : Brushes.Transparent,
            };
        }

        // The limit the ring shows, large: the one answer most looks at the card are for.
        static UIElement HeadlineRow(CardRow row)
        {
            var box = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            var top = new DockPanel();
            string warning = Palette.UsedWarning(row.Used);
            if (warning != "")
            {
                TextBlock note = MakeText(warning, 12, Palette.Amber, FontWeights.SemiBold);
                note.VerticalAlignment = VerticalAlignment.Bottom;
                note.Margin = new Thickness(8, 0, 0, 5);
                DockPanel.SetDock(note, Dock.Right);
                top.Children.Add(note);
            }
            top.Children.Add(BigNumber(row.UsedText, 30));
            box.Children.Add(top);
            string reset = Lower(row.ResetText);
            box.Children.Add(MakeText(reset == "" ? row.Label : row.Label + " · " + reset, 12, Palette.Secondary, FontWeights.Normal));
            box.Children.Add(Bar(row.Used, row.Color));
            AddPace(box, row);
            return box;
        }

        // Another limit, on one line over a thin bar; what needs a warning says so below it.
        static UIElement Row(CardRow row)
        {
            var box = new StackPanel { Margin = new Thickness(0, 1, 0, 7) };
            var top = new DockPanel();
            string until = row.ResetText.StartsWith("Resets ", System.StringComparison.Ordinal) && !row.ResetText.StartsWith("Resets in ", System.StringComparison.Ordinal)
                ? " until " + row.ResetText.Substring(7) : row.ResetText == "" ? "" : " · " + Lower(row.ResetText);
            string used = row.UsedText.EndsWith(" used", System.StringComparison.Ordinal) ? row.UsedText.Substring(0, row.UsedText.Length - 5) : row.UsedText;
            TextBlock right = MakeText(used + until, 12, Palette.Text, FontWeights.Normal);
            right.Margin = new Thickness(8, 0, 0, 0);   // keeps a trimmed label off it
            DockPanel.SetDock(right, Dock.Right);
            top.Children.Add(right);
            top.Children.Add(MakeText(row.Label, 12, Palette.Secondary, FontWeights.Normal));
            box.Children.Add(top);
            Grid bar = Bar(row.Used, row.Color);
            bar.Height = 3;
            bar.Margin = new Thickness(0, 4, 0, 2);
            box.Children.Add(bar);
            string warning = Palette.UsedWarning(row.Used);
            if (warning != "") box.Children.Add(MakeText(char.ToUpperInvariant(warning[0]) + warning.Substring(1), 11, Palette.Amber, FontWeights.SemiBold));
            AddPace(box, row);
            return box;
        }

        static void AddPace(StackPanel box, CardRow row)
        {
            if (row.Pace != "") box.Children.Add(MakeText(row.Pace, 11.5, row.PaceWarn ? Palette.Amber : Palette.Secondary, row.PaceWarn ? FontWeights.SemiBold : FontWeights.Normal));
        }

        static string Lower(string text) { return text == "" ? "" : char.ToLowerInvariant(text[0]) + text.Substring(1); }

        // A usage bar: the track, and the used part in its colour. Shared with the panel's tiles.
        public static Grid Bar(double used, string color)
        {
            var bar = new Grid { Height = 6, Margin = new Thickness(0, 6, 0, 5) };
            double fraction = Math.Max(0, Math.Min(100, used)) / 100;
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(fraction, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - fraction, GridUnitType.Star) });
            var track = new Border { Background = NotchView.Brush(Palette.Track), CornerRadius = new CornerRadius(3) };
            Grid.SetColumnSpan(track, 2);
            bar.Children.Add(track);
            if (fraction > 0)
            {
                bar.Children.Add(new Border
                {
                    Background = NotchView.Brush(color),
                    CornerRadius = new CornerRadius(3),
                    MinWidth = 6,
                });
            }
            return bar;
        }

        // The project on the left, at its natural width up to ProjectMaxWidth; the status right-aligned in the
        // rest. Each ends in "…" when it doesn't fit, so a long status can't squeeze out the project name.
        // One session (sessions redesign): a dot for its state, the project, a short note on the right, then one line of
        // what it is doing, and its context as a thin bar under it. The prompt and the usage numbers are in the hover tip.
        // reviewable: a waiting row says "Review ›" (the panel, where a click opens it); elsewhere it says "waiting".
        public static UIElement SessionLine(SessionRow s, bool reviewable = false)
        {
            bool failed = s.State == States.Stopped && !s.Cancelled;
            var box = new StackPanel { Margin = new Thickness(0, 3, 0, 4), Background = Brushes.Transparent };
            var top = new DockPanel { LastChildFill = true };
            var dot = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 8, 0) };
            if (s.State == States.Working)
            {
                dot.Stroke = NotchView.Brush(Palette.Text);
                dot.StrokeThickness = 1.5;
            }
            else dot.Fill = NotchView.Brush(s.State == States.Waiting ? Palette.Amber : failed ? Palette.Red : Palette.Track);
            DockPanel.SetDock(dot, Dock.Left);
            top.Children.Add(dot);
            string rightColor = s.State == States.Waiting ? Palette.Amber : failed ? Palette.Red : Palette.Secondary;
            string note = s.State == States.Waiting && !reviewable ? "waiting" : s.Right != "" ? s.Right : s.Status;
            TextBlock right = MakeText(note, 12, rightColor, s.State == States.Waiting ? FontWeights.SemiBold : FontWeights.Normal);
            right.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(right, Dock.Right);
            top.Children.Add(right);
            TextBlock project = MakeText(s.Project, 12.5, Palette.Text, FontWeights.SemiBold);
            project.Opacity = s.Finished ? 0.7 : 1;
            top.Children.Add(project);
            box.Children.Add(top);
            if (s.Line != "")
            {
                TextBlock line = MakeText(s.Line, 11.5, failed ? Palette.Red : Palette.Secondary, FontWeights.Normal);
                line.Margin = new Thickness(16, 1, 0, 0);
                box.Children.Add(line);
            }
            if (s.ContextPercent >= 0 && !s.Finished)
            {
                // Context as a thin bar, amber from SessionContext.WarnPercent.
                var track = new Grid { Height = 3, Margin = new Thickness(16, 4, 0, 0) };
                track.Children.Add(new Border { Background = NotchView.Brush(Palette.Track), CornerRadius = new CornerRadius(1.5) });
                track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, Math.Min(100, s.ContextPercent)), GridUnitType.Star) });
                track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, 100 - Math.Min(100, s.ContextPercent)), GridUnitType.Star) });
                Grid.SetColumnSpan(track.Children[0], 2);
                var fill = new Border { Background = NotchView.Brush(s.ContextHigh ? Palette.Amber : Palette.Secondary), CornerRadius = new CornerRadius(1.5) };
                track.Children.Add(fill);
                box.Children.Add(track);
            }
            if (s.Tip != "") box.ToolTip = s.Tip;
            System.Windows.Automation.AutomationProperties.SetName(box, s.Project + ", " + note);
            return box;
        }

        // "73% used": the number large, what it counts small and quiet beside it on the same line.
        public static TextBlock BigNumber(string text, double size)
        {
            TextBlock t = MakeText("", size, Palette.Text, FontWeights.SemiBold);
            System.Windows.Automation.AutomationProperties.SetName(t, text);   // drawn in two pieces, read out as one
            int space = text.IndexOf(' ');
            t.Inlines.Add(new System.Windows.Documents.Run(space < 0 ? text : text.Substring(0, space)));
            if (space > 0) t.Inlines.Add(new System.Windows.Documents.Run(text.Substring(space)) { FontSize = Math.Round(size / 2), FontWeight = FontWeights.Normal, Foreground = NotchView.Brush(Palette.Secondary) });
            return t;
        }

        public static TextBlock MakeText(string text, double size, string color, FontWeight weight)
        {
            return new TextBlock
            {
                Text = text ?? "",
                FontSize = size,
                Foreground = NotchView.Brush(color),
                FontWeight = weight,
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
        }

        public static TextBlock Wrap(TextBlock t)
        {
            t.TextWrapping = TextWrapping.Wrap;
            t.TextTrimming = TextTrimming.None;
            return t;
        }
    }
}
