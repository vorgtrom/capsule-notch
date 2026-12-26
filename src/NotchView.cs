using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WEllipse = System.Windows.Shapes.Ellipse;
using WPath = System.Windows.Shapes.Path;

namespace Capsule
{
    // What one cell of the notch shows.
    public sealed class CellModel
    {
        public string Provider = "";
        public string Glyph;              // an icon-font glyph in place of the provider's mark (the calendar's), or null
        public ImageSource Artwork;       // local music artwork, already frozen on the reader's thread
        public string Text = "–";         // "73%", "–", "Sign in"; the calendar's "2:30", "now" or "—"
        public bool ShowArc;
        public double Used;               // percent; sets the arc length
        public string ArcColor = Palette.Green;
        public bool Dimmed;
        public bool SignIn;
        public string Activity;           // null, States.Working or States.Waiting (Codex: only Working)

        // Whether drawing o would look the same: the capsule is then left alone, so WPF has nothing to redraw.
        public bool SameAs(CellModel o)
        {
            return o != null && Provider == o.Provider && Glyph == o.Glyph && Artwork == o.Artwork && Text == o.Text && ShowArc == o.ShowArc
                && Used == o.Used && ArcColor == o.ArcColor && Dimmed == o.Dimmed && SignIn == o.SignIn && Activity == o.Activity;
        }
    }

    // The glass pill and its cells, laid out in DIPs for the right screen edge and mirrored for the left.
    // NotchWindow shows it on screen; Preview renders it to PNG.
    public sealed class NotchView : Canvas
    {
        public const double PillWidth = 56, CellHeight = 76, Pad = 10, Corner = 22, Shoulder = 18;
        public const double Ring = 40, RingStroke = 4, LogoSize = 18, TextSize = 13, SpinnerStroke = 2;
        public const int AnimationFps = 30;   // WPF defaults to 60; the slow spin and pulse look the same at half the CPU

        public const double SlimWidth = 6, SlimLength = 48;   // the slim capsule: a short line on the screen edge
        public const int StretchMs = 200;
        readonly System.Windows.Shapes.Rectangle edgeStrip = new System.Windows.Shapes.Rectangle { Fill = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), Visibility = Visibility.Collapsed };
        readonly GlassSurface glass = new GlassSurface();
        readonly Canvas cellLayer = new Canvas();   // the rings, faded out while the capsule is slim
        readonly List<CellVisual> cells = new List<CellVisual>();
        bool leftEdge, slim, top;
        bool ringsHidden;   // the capsule is slim: at opacity 0 WPF still ran the spin, about 1.5% of a core
        // Along the top edge the cells sit side by side: each this wide, and the capsule this tall.
        public const double TopCellWidth = 64, TopHeight = 80, TopRingY = 2 + 8 + Ring / 2;
        public bool Top { get { return top; } }

        // False for previews: draw a still frame instead of starting animations.
        public bool Animate = true;

        public NotchView()
        {
            Children.Add(edgeStrip);
            Children.Add(glass);
            Children.Add(cellLayer);
        }

        public bool Slim { get { return slim; } }
        internal UIElementCollection CellParts { get { return cellLayer.Children; } }   // the rings' shapes and text, for tests

        // How far the capsule is open: 0 the slim line, 1 full, and between them while it stretches from one to the other.
        static readonly DependencyProperty OpennessProperty = DependencyProperty.Register("Openness", typeof(double), typeof(NotchView),
            new PropertyMetadata(1.0, delegate(DependencyObject d, DependencyPropertyChangedEventArgs e) { ((NotchView)d).Redraw(); }));
        internal double Openness { get { return (double)GetValue(OpennessProperty); } set { SetValue(OpennessProperty, value); } }
        public event Action ShapeChanged;   // each frame of the stretch: the blur is cut to the new shape

        // The shape drawn now.
        public Geometry Shape { get { return Stretched(true); } }

        // The pill, `Openness` of the way from the slim line: its width, length, corners and shoulders all grow together,
        // about the middle. The side on the screen edge stays on it. closed: the whole outline, or the rim's open one.
        Geometry Stretched(bool closed)
        {
            double t = Math.Max(0, Math.Min(1, Openness));
            double full = top ? TopHeight : PillWidth;
            double body = top ? TopLength(cells.Count) : Math.Max(cells.Count, 1) * CellHeight + 2 * Pad;
            double w = Mix(SlimWidth, full, t), h = Mix(SlimLength, body, t), s = Shoulder * t, r = Mix(SlimWidth / 2, Corner, t);
            double along = (body - h) / 2 + Shoulder - s;
            Geometry g = Outline(w, h, s, r, closed, top || t < 1 ? double.NaN : join);
            g.Transform = new MatrixTransform(top ? new Matrix(0, -1, 1, 0, along, w)   // the screen edge is y = 0
                : leftEdge ? new Matrix(-1, 0, 0, 1, w, along) : new Matrix(1, 0, 0, 1, full - w, along));
            g.Freeze();
            return g;
        }

        internal Geometry Rim { get { return Stretched(false); } }
        double join = double.NaN;
        // The hover card's neck meets the capsule y DIPs down: its rim is left open there (NaN: nowhere).
        public void SetJoin(double y)
        {
            if (y.Equals(join)) return;
            join = y;
            glass.Apply(Shape, Stretched(false), 0);
        }

        static double Mix(double from, double to, double t) { return from + (to - from) * t; }

        void Redraw()
        {
            double t = Openness;
            Geometry shape = Shape;
            glass.Apply(shape, Stretched(false), 0);
            cellLayer.Opacity = Math.Max(0, (t - 0.4) / 0.6);   // the shape first, then the rings
            bool hidden = cellLayer.Opacity <= 0;
            if (hidden != ringsHidden)
            {
                ringsHidden = hidden;
                foreach (CellVisual cell in cells) cell.SetActivity(Animate && !hidden);
            }
            cellLayer.Clip = t < 1 ? shape : null;
            // The line is short, but the pointer finds the capsule along the whole edge it opens to: all but invisible.
            edgeStrip.Visibility = t < 1 ? Visibility.Visible : Visibility.Collapsed;
            edgeStrip.Width = top ? TopLength(cells.Count) : SlimWidth;
            edgeStrip.Height = top ? SlimWidth : ViewSize.Height - 2 * Shoulder;
            SetLeft(edgeStrip, top ? Shoulder : leftEdge ? 0 : PillWidth - SlimWidth);
            SetTop(edgeStrip, top ? 0 : Shoulder);
            if (ShapeChanged != null) ShapeChanged();
        }

        // Slim or full: the capsule stretches between the two, from wherever it is. The window keeps its size, so the
        // pointer finds the full capsule where the line was. True when it changed.
        public bool SetSlim(bool value)
        {
            if (value == slim) return false;
            slim = value;
            int ms = CardMotion.Duration(value ? CardMotion.CloseMs : StretchMs, Animate && SystemParameters.ClientAreaAnimation);
            if (ms > 0) BeginAnimation(OpennessProperty, CardMotion.Motion(value ? 0 : 1, ms));
            else
            {
                BeginAnimation(OpennessProperty, null);
                Openness = value ? 0 : 1;
            }
            return true;
        }

        public static double HeightFor(int count) { return Math.Max(count, 1) * CellHeight + 2 * Pad + 2 * Shoulder; }
        public Size ViewSize { get { return top ? new Size(TopLength(cells.Count) + 2 * Shoulder, TopHeight) : new Size(PillWidth, HeightFor(cells.Count)); } }
        static double TopLength(int count) { return Math.Max(count, 1) * TopCellWidth + 2 * Pad; }

        // The centre of a cell's ring, in this view's coordinates, for either layout.
        public Point CellCenter(int index) { return top ? new Point(Shoulder + Pad + index * TopCellWidth + TopCellWidth / 2, TopRingY) : RingCenter(index); }
        public static double CellTop(int index) { return Shoulder + Pad + index * CellHeight; }
        public static Point RingCenter(int index) { return new Point(PillWidth / 2, CellTop(index) + 8 + Ring / 2); }

        public static CellModel CellFor(Reading r, string activity, long now)
        {
            var c = new CellModel();
            c.Provider = r.Provider;
            // Claude's ring spins or pulses with its sessions. Codex's spins while a Codex turn runs, and pulses while Capsule
            // holds a Codex / Work request: the Controller passes Waiting for Codex only then.
            c.Activity = activity;
            if (r.Status == "signin")
            {
                c.SignIn = true;
                c.Text = "Sign in";
                return c;
            }
            LimitWindow headline = r.DisplayWindow;
            c.Text = Format.Percent(headline);
            // Higgsfield with no monthly allowance known: no arc, just the credits left, short enough for the ring.
            if (r.Provider == "higgsfield" && (headline == null || headline.Id != "monthly"))
            {
                c.Text = r.Summary == "" ? "–" : HiggsfieldUsage.Short(r.Summary);
                c.Dimmed = r.IsDimmed(now);
                return c;
            }
            if (headline != null)
            {
                c.ShowArc = true;
                c.Used = headline.Used;
                c.ArcColor = Palette.ForUsed(headline.Used);
            }
            c.Dimmed = r.IsDimmed(now);
            return c;
        }

        public void Update(IList<CellModel> models, bool left, bool onTop = false)
        {
            if (models.Count != cells.Count || left != leftEdge || onTop != top || glass.Outline == null)
            {
                foreach (CellVisual v in cells) v.RemoveFrom(this);
                cells.Clear();
                leftEdge = left;
                top = onTop;
                for (int i = 0; i < models.Count; i++) cells.Add(new CellVisual(this, i));
                Width = ViewSize.Width;
                Height = ViewSize.Height;
                Redraw();
            }
            for (int i = 0; i < models.Count; i++) cells[i].Apply(models[i], Animate && !ringsHidden);
        }

        // The theme changed: the next Update rebuilds the pill and its cells in the new colours.
        public void Restyle()
        {
            foreach (CellVisual v in cells) v.RemoveFrom(this);
            cells.Clear();
            glass.Apply(null, null, 0);
        }

        // The cell under a point in view coordinates, or -1.
        public int CellAt(Point p)
        {
            if (top)
            {
                if (p.Y < 0 || p.Y > TopHeight) return -1;
                double x = p.X - Shoulder - Pad;
                if (x < 0) return -1;
                int i = (int)(x / TopCellWidth);
                return i < cells.Count ? i : -1;
            }
            if (p.X < 0 || p.X > PillWidth) return -1;
            double y = p.Y - Shoulder - Pad;
            if (y < 0) return -1;
            int index = (int)(y / CellHeight);
            return index < cells.Count ? index : -1;
        }

        // The pill for the right edge: a body rounded on the screen side, with concave "shoulders" that meet the
        // screen edge (x = PillWidth) smoothly above and below it. Mirrored for the left edge.
        public static Geometry PillGeometry(int count, bool left)
        {
            Geometry g = Outline(PillWidth, Math.Max(count, 1) * CellHeight + 2 * Pad, Shoulder, Corner, true, double.NaN);
            if (left) g.Transform = new ScaleTransform(-1, 1, PillWidth / 2, 0);
            g.Freeze();
            return g;
        }

        // The capsule against a right screen edge (x = w), its body h long between two shoulders of radius s, its corners r. The rim's
        // open line also skips the hover card's neck, at join.
        static Geometry Outline(double w, double h, double s, double r, bool closed, double join)
        {
            var g = new StreamGeometry();
            using (StreamGeometryContext ctx = g.Open())
            {
                ctx.BeginFigure(new Point(w, 0), closed, closed);
                ctx.ArcTo(new Point(w - s, s), new Size(s, s), 0, false, SweepDirection.Clockwise, true, false);
                ctx.LineTo(new Point(r, s), true, false);
                ctx.ArcTo(new Point(0, s + r), new Size(r, r), 0, false, SweepDirection.Counterclockwise, true, false);
                double half = CardView.PointerHeight / 2;
                if (!closed && join - half >= s + r && join + half <= s + h - r)
                {
                    ctx.LineTo(new Point(0, join - half), true, false);
                    ctx.LineTo(new Point(0, join + half), false, false);
                }
                ctx.LineTo(new Point(0, s + h - r), true, false);
                ctx.ArcTo(new Point(r, s + h), new Size(r, r), 0, false, SweepDirection.Counterclockwise, true, false);
                ctx.LineTo(new Point(w - s, s + h), true, false);
                ctx.ArcTo(new Point(w, h + 2 * s), new Size(s, s), 0, false, SweepDirection.Clockwise, true, false);
            }
            return g;
        }

        // An arc starting at the top of a circle and running clockwise over a fraction (0-1) of it.
        public static Geometry ArcGeometry(Point center, double radius, double fraction)
        {
            if (fraction >= 0.999)
            {
                var full = new EllipseGeometry(center, radius, radius);
                full.Freeze();
                return full;
            }
            double angle = (-90 + 360 * Math.Max(0, fraction)) * Math.PI / 180;
            var start = new Point(center.X, center.Y - radius);
            var end = new Point(center.X + radius * Math.Cos(angle), center.Y + radius * Math.Sin(angle));
            var g = new StreamGeometry();
            using (StreamGeometryContext ctx = g.Open())
            {
                ctx.BeginFigure(start, false, false);
                ctx.ArcTo(end, new Size(radius, radius), 0, fraction > 0.5, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            return g;
        }

        // An accent ("#30D158") or a theme token (Palette.Text...) in the current theme's colours.
        public static SolidColorBrush Brush(string color) { return Theme.Current.Brush(color); }

        // The shapes that draw one cell: created once per layout, then updated in place.
        sealed class CellVisual
        {
            readonly int index;
            Point center;   // the ring's centre in the view
            readonly WEllipse track = new WEllipse();
            readonly WEllipse pulse = new WEllipse();
            readonly WPath arc = new WPath();
            readonly WPath spinner = new WPath();
            readonly WPath logo = new WPath();
            readonly Image artwork = new Image { Stretch = Stretch.UniformToFill, IsHitTestVisible = false };
            readonly Border glyphBox = new Border();       // holds the glyph of a cell that has one (the calendar's), centred in the ring
            readonly TextBlock glyph = new TextBlock();
            readonly TextBlock text = new TextBlock();
            readonly RotateTransform spin = new RotateTransform();
            string activity = "";   // "" = never applied, so the first Apply always sets it up
            CellModel applied;      // what the cell shows now

            public CellVisual(NotchView view, int index)
            {
                this.index = index;
                Point c = view.CellCenter(index);
                center = c;
                double d = Ring - RingStroke;   // the diameter of the ring stroke's centre line
                // An Ellipse draws its stroke inside its bounds, so the track and pulse get the ring's full size. That
                // puts their stroke on the same circle as the arc, a Path stroked on its centre line at radius d / 2.
                Place(track, c, Ring);
                track.Stroke = Brush(Palette.Track);
                track.StrokeThickness = RingStroke;
                Place(pulse, c, Ring);
                pulse.Stroke = Brush(Palette.Amber);
                pulse.StrokeThickness = RingStroke;
                pulse.Visibility = Visibility.Collapsed;
                arc.StrokeThickness = RingStroke;
                arc.StrokeStartLineCap = PenLineCap.Round;
                arc.StrokeEndLineCap = PenLineCap.Round;
                spinner.Data = ArcGeometry(c, d / 2 - RingStroke / 2 - 4, 0.25);   // inside the ring, clear of the logo
                Color ink = Theme.Current.Text;
                spinner.Stroke = Theme.Current.Brush(Color.FromArgb(0xD9, ink.R, ink.G, ink.B));
                spinner.StrokeThickness = SpinnerStroke;
                spinner.StrokeStartLineCap = PenLineCap.Round;
                spinner.StrokeEndLineCap = PenLineCap.Round;
                spin.CenterX = c.X;
                spin.CenterY = c.Y;
                spinner.RenderTransform = spin;
                spinner.Visibility = Visibility.Collapsed;
                logo.Fill = Brush(Palette.Text);
                logo.Stretch = Stretch.Uniform;
                Place(logo, c, LogoSize);
                glyph.FontFamily = new FontFamily(PanelView.IconFont);
                glyph.FontSize = LogoSize - 2;   // the icon fonts draw a glyph a little larger than its size
                glyph.Foreground = Brush(Palette.Text);
                glyph.HorizontalAlignment = HorizontalAlignment.Center;
                glyph.VerticalAlignment = VerticalAlignment.Center;
                glyphBox.Child = glyph;
                glyphBox.Visibility = Visibility.Collapsed;
                Place(glyphBox, c, Ring);
                Place(artwork, c, Ring - 12);
                artwork.Clip = new EllipseGeometry(new Point((Ring - 12) / 2, (Ring - 12) / 2), (Ring - 12) / 2, (Ring - 12) / 2);
                text.Width = view.top ? TopCellWidth : PillWidth;
                text.TextAlignment = TextAlignment.Center;
                text.Foreground = Brush(Palette.Text);
                text.FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");
                text.FontWeight = FontWeights.SemiBold;
                Canvas.SetLeft(text, c.X - text.Width / 2);
                Canvas.SetTop(text, c.Y + Ring / 2 + 3);
                foreach (UIElement e in Parts()) view.cellLayer.Children.Add(e);
            }

            IEnumerable<UIElement> Parts()
            {
                yield return track;
                yield return arc;
                yield return pulse;   // over the arc: while waiting, the whole ring pulses amber
                yield return spinner;
                yield return logo;
                yield return glyphBox;
                yield return artwork;
                yield return text;
            }

            public void RemoveFrom(NotchView view)
            {
                foreach (UIElement e in Parts()) view.cellLayer.Children.Remove(e);
            }

            static void Place(FrameworkElement e, Point center, double size)
            {
                e.Width = size;
                e.Height = size;
                Canvas.SetLeft(e, center.X - size / 2);
                Canvas.SetTop(e, center.Y - size / 2);
            }

            public void Apply(CellModel m, bool animate)
            {
                // The capsule is rebuilt every 5 s; a new arc geometry and brush each time made WPF redraw the window
                // (about 1% of a core while idle). Unchanged, nothing is touched.
                if (m.SameAs(applied)) return;
                applied = m;
                bool hasGlyph = m.Glyph != null;
                logo.Visibility = hasGlyph || m.Artwork != null ? Visibility.Collapsed : Visibility.Visible;
                glyphBox.Visibility = hasGlyph && m.Artwork == null ? Visibility.Visible : Visibility.Collapsed;
                artwork.Source = m.Artwork;
                artwork.Visibility = m.Artwork != null ? Visibility.Visible : Visibility.Collapsed;
                if (hasGlyph) glyph.Text = m.Glyph;
                else logo.Data = Logos.For(m.Provider);
                bool showArc = m.ShowArc && m.Used >= 0.5;
                arc.Visibility = showArc ? Visibility.Visible : Visibility.Collapsed;
                if (showArc)
                {
                    arc.Data = ArcGeometry(center, (Ring - RingStroke) / 2, Math.Min(m.Used, 100) / 100);
                    arc.Stroke = Brush(m.ArcColor);
                }
                text.Text = m.Text;
                text.FontSize = m.SignIn ? 11 : TextSize;
                double opacity = m.Dimmed ? 0.45 : 1;
                track.Opacity = opacity;
                arc.Opacity = opacity;
                text.Opacity = opacity;
                if (m.Activity != activity)
                {
                    activity = m.Activity;
                    SetActivity(animate);
                }
            }

            public void SetActivity(bool animate)
            {
                spin.BeginAnimation(RotateTransform.AngleProperty, null);
                pulse.BeginAnimation(UIElement.OpacityProperty, null);
                spinner.Visibility = activity == States.Working ? Visibility.Visible : Visibility.Collapsed;
                pulse.Visibility = activity == States.Waiting ? Visibility.Visible : Visibility.Collapsed;
                if (activity == States.Working)
                {
                    if (animate)
                    {
                        var turn = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.2));
                        turn.RepeatBehavior = RepeatBehavior.Forever;
                        Timeline.SetDesiredFrameRate(turn, AnimationFps);
                        spin.BeginAnimation(RotateTransform.AngleProperty, turn);
                    }
                    else spin.Angle = 45;
                }
                if (activity == States.Waiting && animate)
                {
                    var breathe = new DoubleAnimation(0.35, 1, TimeSpan.FromSeconds(0.6));
                    breathe.AutoReverse = true;
                    breathe.RepeatBehavior = RepeatBehavior.Forever;
                    Timeline.SetDesiredFrameRate(breathe, AnimationFps);
                    pulse.BeginAnimation(UIElement.OpacityProperty, breathe);
                }
            }
        }
    }
}
