using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using WPath = System.Windows.Shapes.Path;

namespace Capsule
{
    // What the share card says: the last 26 weeks, or from the first day on record when that is later, up to today.
    // Every figure covers those same dates. No project names, limits or sessions. No WPF.
    public sealed class ShareCardModel
    {
        public const string Link = "github.com/vorgtrom/capsule-notch";
        public const int BarsUnder = 7 * 8;    // days; with fewer the heatmap would be mostly empty, so each day is a bar

        public DateTime Start, End;
        public string Dates = "", Favourite = "", Tools = "";
        public long Fresh, Cached;
        public int Days, Active, Longest;
        public string ApiValue = "";     // "≈ $12.34 API value since Oct 17"; "" with no price breakdown for these dates
        public bool MissingPrices;
        public List<HeatCell> Daily = new List<HeatCell>();   // Start to End
        public HeatModel Heat;

        public long Total { get { return Fresh + Cached; } }
        public bool Bars { get { return Days < BarsUnder; } }

        // Null when those weeks have no activity.
        public static ShareCardModel Build(UsageStore store, UsageDetailStore detail, DateTime today, CultureInfo culture)
        {
            today = today.Date;
            UsageModel usage = UsageModel.Build(store, detail, UsagePeriod.Heat, 0, today, culture, true, false);
            List<HeatCell> counted = usage.Heat.Columns.SelectMany(week => week).Where(c => !c.Future).ToList();
            HeatCell first = counted.FirstOrDefault(c => c.Tokens > 0);
            if (first == null) return null;
            // Days off at the start still count when there is older history; before the first day on record they don't.
            string windowStart = Key(counted[0].Day);
            bool older = store.Days.Any(d => string.CompareOrdinal(d.Key, windowStart) < 0 && d.Value.Values.Any(v => v[0] > 0));
            var m = new ShareCardModel
            {
                Start = older ? counted[0].Day : first.Day, End = today, Heat = usage.Heat,
                ApiValue = usage.ApiValue, MissingPrices = usage.MissingPrices,
                Favourite = usage.Heat.Stats.First(s => s.Label == "Favourite model").Value,
            };
            m.Daily = counted.Where(c => c.Day >= m.Start).ToList();
            m.Days = m.Daily.Count;
            bool claude = false, codex = false;
            int run = 0;
            foreach (HeatCell c in m.Daily)
            {
                Dictionary<string, long[]> models;
                if (store.Days.TryGetValue(Key(c.Day), out models))
                    foreach (var p in models)
                    {
                        m.Fresh += p.Value[0];
                        m.Cached += p.Value[1];
                        if (p.Value[0] + p.Value[1] <= 0) continue;
                        if (UsageModel.IsClaude(p.Key)) claude = true; else codex = true;
                    }
                run = c.Tokens > 0 ? run + 1 : 0;
                if (c.Tokens > 0) m.Active++;
                m.Longest = Math.Max(m.Longest, run);
            }
            m.Tools = claude && codex ? "Claude Code and Codex" : claude ? "Claude Code" : "Codex";
            m.Dates = m.Start.ToString(m.Start.Year == today.Year ? "MMM d" : "MMM d, yyyy", culture) + " – " + today.ToString("MMM d, yyyy", culture);
            return m;
        }

        static string Key(DateTime day) { return day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }

        // The picture can't be clicked, so the caption carries the link.
        public string Caption
        {
            get
            {
                return Format.TokensFine(Total) + " tokens with " + Tools + ", " + Dates + ". " + Count(Active, "active day") + ", longest streak "
                    + Count(Longest, "day") + ".\nMade with Capsule, free for Windows: https://" + Link;
            }
        }

        public static string Count(int n, string noun) { return n + " " + noun + (n == 1 ? "" : "s"); }
    }

    // Draws the card: 1200 × 675, the width X shows whole. Everything is painted, since live blur can't be exported.
    public static class ShareCard
    {
        public const int Width = 1200, Height = 675;
        const double Left = 60, Dock = 962;   // the capsule on the right edge starts at Dock

        static readonly string[] DarkRamp = { "#2A2A2E", "#5A3319", "#9C5520", "#E58A38", "#FFC678" };
        static readonly string[] LightRamp = { "#E4E4EA", "#FBDCB8", "#F7B46C", "#EA862C", "#B9540C" };

        // The card's pixels at twice its size.
        public static CaptureFrame Render(ShareCardModel m, bool light, bool showValue, CultureInfo culture)
        {
            FrameworkElement card = Draw(m, light, showValue, culture);
            card.Measure(new Size(Width, Height));
            card.Arrange(new Rect(0, 0, Width, Height));
            card.UpdateLayout();
            var target = new RenderTargetBitmap(Width * 2, Height * 2, 192, 192, PixelFormats.Pbgra32);
            target.Render(card);
            var pixels = new byte[target.PixelWidth * target.PixelHeight * 4];
            target.CopyPixels(pixels, target.PixelWidth * 4, 0);
            for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;   // the background covers it all; edges come out as 254 from rounding
            return new CaptureFrame(target.PixelWidth, target.PixelHeight, pixels);
        }

        public static FrameworkElement Draw(ShareCardModel m, bool light, bool showValue, CultureInfo culture)
        {
            Brush text = Solid(light ? "#1C1C1E" : "#FFFFFF"), soft = Solid(light ? "#5F5F67" : "#A6A6AE");
            string[] ramp = light ? LightRamp : DarkRamp;
            var card = new Canvas { Width = Width, Height = Height, ClipToBounds = true };

            // The background: a plain fade, and amber light gathered behind the capsule, above the heatmap.
            Fill(card, new LinearGradientBrush(Hex(light ? "#FFFFFF" : "#1D1D21"), Hex(light ? "#F1F1F6" : "#111113"), 90));
            Fill(card, Glow(1000, 170, 900, 420, light ? "#47FFBE6E" : "#33FF781E"));
            Fill(card, Glow(Dock, 190, 330, 270, light ? "#9EFFA53C" : "#9EFF9628", light ? "#3DFFB45A" : "#38FF8219"));

            TextBlock title = Text("My AI coding", 25, text, true);
            Place(card, title, Left, 38);
            title.Measure(new Size(Width, Height));
            Place(card, Text(m.Dates, 25, soft, false), Left + title.DesiredSize.Width + 22, 38);

            // The number and its unit share a baseline.
            var number = new TextBlock { FontFamily = Face, LineHeight = 168, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
            number.Inlines.Add(new Run(Format.TokensFine(m.Total)) { FontSize = 168, FontWeight = FontWeights.Bold, Foreground = text });
            number.Inlines.Add(new Run(" tokens") { FontSize = 46, Foreground = soft });
            Place(card, number, Left - 6, 92);
            if (m.Cached > 0) Place(card, Text(Format.TokensFine(m.Fresh) + " new · the rest read from cache", 26, soft, false), Left, showValue ? 250 : 260);
            if (showValue && m.ApiValue != "")
                Place(card, Text(m.ApiValue + " · estimate, not a bill" + (m.MissingPrices ? " · some models have no price" : ""), 20, soft, false), Left, 288);

            if (m.Bars) DrawBars(card, m, ramp, soft, light, culture);
            else DrawHeat(card, m.Heat, ramp, soft);
            DrawCapsule(card, m, light, text, soft);

            card.Children.Add(Shape(new RectangleGeometry(new Rect(Left, 621, 9, 28), 4.5, 4.5), Solid("#FF9F0A")));
            TextBlock name = Text("Capsule", 26, text, true);
            Place(card, name, Left + 23, 617);
            name.Measure(new Size(Width, Height));
            Place(card, Text("Free for Windows", 22, soft, false), Left + 23 + name.DesiredSize.Width + 14, 621);
            TextBlock link = Text(ShareCardModel.Link, 22, text, false);
            Canvas.SetRight(link, Left);
            Canvas.SetTop(link, 621);
            card.Children.Add(link);
            return card;
        }

        static void DrawHeat(Canvas card, HeatModel heat, string[] ramp, Brush soft)
        {
            const double stepX = 33.6, stepY = 33, top = 350;
            var levels = ramp.Select(c => new GeometryGroup()).ToArray();
            for (int col = 0; col < heat.Columns.Count; col++)
                for (int row = 0; row < heat.Columns[col].Count; row++)
                {
                    HeatCell c = heat.Columns[col][row];
                    if (!c.Future) levels[c.Level].Children.Add(new RectangleGeometry(new Rect(Left + col * stepX, top + row * stepY, 28, 28), 7, 7));
                }
            for (int i = 0; i < ramp.Length; i++) card.Children.Add(Shape(levels[i], Solid(ramp[i])));
            foreach (var month in heat.Months) Place(card, Text(month.Value, 17, soft, false), Left + month.Key * stepX, 322);
        }

        static void DrawBars(Canvas card, ShareCardModel m, string[] ramp, Brush soft, bool light, CultureInfo culture)
        {
            const double bottom = 556, tallest = 200;
            double step = Math.Min(70, 850.0 / m.Days), width = step * 0.82;
            long most = Math.Max(1, m.Daily.Max(c => c.Tokens));
            var busy = new GeometryGroup();
            var idle = new GeometryGroup();
            int every = Math.Max(1, (int)Math.Round(m.Days / 5.0));
            for (int i = 0; i < m.Days; i++)
            {
                long tokens = m.Daily[i].Tokens;
                double h = tokens > 0 ? 14 + (tallest - 14) * tokens / most : 6, r = Math.Min(8, Math.Min(h / 2, width / 2));
                (tokens > 0 ? busy : idle).Children.Add(new RectangleGeometry(new Rect(Left + i * step, bottom - h, width, h), r, r));
                if (i % every == 0) Place(card, Text(m.Daily[i].Day.ToString("MMM d", culture), 17, soft, false), Left + i * step, bottom + 8);
            }
            var fade = new LinearGradientBrush(Hex(light ? "#F29A3E" : "#FFBD6B"), Hex(light ? "#D06A18" : "#B8602A"), 90)
            {
                MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, bottom - tallest), EndPoint = new Point(0, bottom),
            };
            card.Children.Add(Shape(busy, fade));
            card.Children.Add(Shape(idle, Solid(ramp[0])));
        }

        // The figures sit in a capsule docked on the right edge, as the app's own is, with its amber rim.
        static void DrawCapsule(Canvas card, ShareCardModel m, bool light, Brush text, Brush soft)
        {
            var edge = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            edge.GradientStops.Add(new GradientStop(Hex(light ? "#1A000000" : "#80FFFFFF"), 0));
            edge.GradientStops.Add(new GradientStop(Hex(light ? "#14000000" : "#24FFFFFF"), 0.4));
            WPath dock = Shape(Geometry.Parse("M1201,34 C1201,58 1191,64 1171,64 L1006,64 Q962,64 962,108 L962,526 Q962,570 1006,570 L1171,570 C1191,570 1201,576 1201,600 Z"),
                new LinearGradientBrush(Hex(light ? "#FBFBFD" : "#17171A"), Hex(light ? "#FFFFFF" : "#0C0C0E"), 90));
            dock.Stroke = edge;
            dock.StrokeThickness = 1.6;
            dock.Effect = new DropShadowEffect { Color = Colors.Black, Direction = 270, ShadowDepth = 10, BlurRadius = 44, Opacity = light ? 0.16 : 0.55 };
            card.Children.Add(dock);
            var rim = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            rim.GradientStops.Add(new GradientStop(Hex("#00FF9F0A"), 0));
            rim.GradientStops.Add(new GradientStop(Hex("#FFB54A"), 0.5));
            rim.GradientStops.Add(new GradientStop(Hex("#00FF9F0A"), 1));
            card.Children.Add(Shape(new RectangleGeometry(new Rect(Dock - 1, 104, 3, 200), 1.5, 1.5), rim));

            const double x = Dock + 121, y = 158, r = 48;
            double share = (double)m.Active / m.Days;
            card.Children.Add(Ring(new EllipseGeometry(new Point(x, y), r, r), Solid(light ? "#1A000000" : "#26FFFFFF")));
            Geometry arc = new EllipseGeometry(new Point(x, y), r, r);
            if (share < 1)
            {
                double a = 2 * Math.PI * share;
                arc = new PathGeometry(new[] { new PathFigure(new Point(x, y - r),
                    new PathSegment[] { new ArcSegment(new Point(x + r * Math.Sin(a), y - r * Math.Cos(a)), new Size(r, r), 0, share > 0.5, SweepDirection.Clockwise, true) }, false) });
            }
            card.Children.Add(Ring(arc, Solid("#FF9F0A")));
            Centre(card, Math.Max(1, (int)Math.Floor(100 * share)) + "%", 30, text, true, 137);
            Centre(card, ShareCardModel.Count(m.Active, "active day"), 20, soft, false, 220);
            Centre(card, ShareCardModel.Count(m.Longest, "day"), 40, text, true, 302);
            Centre(card, "longest streak", 20, soft, false, 352);
            Centre(card, m.Favourite, 34, text, true, 446);
            Centre(card, "favourite model", 20, soft, false, 492);
        }

        static WPath Ring(Geometry g, Brush stroke)
        {
            WPath p = Shape(g, null);
            p.Stroke = stroke;
            p.StrokeThickness = 11;
            p.StrokeStartLineCap = p.StrokeEndLineCap = PenLineCap.Round;
            return p;
        }

        // Centred in the capsule; a long model name shrinks to fit.
        static void Centre(Canvas card, string text, double size, Brush brush, bool strong, double top)
        {
            Place(card, new Viewbox { Width = 206, Height = size * 1.4, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly,
                Child = Text(text, size, brush, strong) }, Dock + 18, top);
        }

        static readonly FontFamily Face = new FontFamily("Segoe UI Variable Display, Segoe UI");

        static TextBlock Text(string text, double size, Brush brush, bool strong)
        {
            return new TextBlock { Text = text, FontFamily = Face, FontSize = size, Foreground = brush, FontWeight = strong ? FontWeights.Bold : FontWeights.Normal };
        }

        static void Place(Canvas card, UIElement element, double x, double y)
        {
            Canvas.SetLeft(element, x);
            Canvas.SetTop(element, y);
            card.Children.Add(element);
        }

        static WPath Shape(Geometry g, Brush fill) { return new WPath { Data = g, Fill = fill }; }

        static void Fill(Canvas card, Brush brush) { card.Children.Add(Shape(new RectangleGeometry(new Rect(0, 0, Width, Height)), brush)); }

        static Brush Glow(double x, double y, double radiusX, double radiusY, string centre, string middle = null)
        {
            Color c = Hex(centre);
            var b = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, Center = new Point(x, y), GradientOrigin = new Point(x, y), RadiusX = radiusX, RadiusY = radiusY };
            b.GradientStops.Add(new GradientStop(c, 0));
            if (middle != null) { c = Hex(middle); b.GradientStops.Add(new GradientStop(c, 0.48)); }
            b.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
            return b;
        }

        static Color Hex(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
        static Brush Solid(string hex) { return new SolidColorBrush(Hex(hex)); }
    }
}
