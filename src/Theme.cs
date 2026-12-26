using System;
using System.Collections.Generic;
using System.Windows.Media;
using Microsoft.Win32;

namespace Capsule
{
    // Light or dark, live glass or solid (spec §5): the colours every window is drawn with. Follows Windows' app
    // mode (AppsUseLightTheme) and Transparency effects (EnableTransparency), and changes live when they do. The look
    // picked in Settings gives the colours; each one has a dark and a light side, so all of them follow Windows.
    public sealed class Theme
    {
        const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

        // One look of the gallery, as solid "#RRGGBB" colours for each side. The default has none: its colours are in For.
        public sealed class Look
        {
            public string Key = "", Name = "";
            public Side Dark, Light;
        }

        public sealed class Side
        {
            public string Surface, Text, Secondary, Track, Raised;
            public string Low;        // the surface's colour at the foot, when it shades from one to another
            public string Tile, Rim;  // "#AARRGGBB", null: the default's
            public string Amber;      // null: the default's
            public bool Edges;        // clear outlines, and next to no see-through: for high contrast
        }

        // In the order Settings shows them. A look colours the surfaces and the text only. Green, yellow, red and amber keep
        // their meaning in all of them, and ThemeTests holds every look to the default's contrast or better.
        public static readonly Look[] Looks =
        {
            new Look { Key = "default", Name = "Capsule" },
            new Look { Key = "midnight", Name = "Midnight",
                Dark = new Side { Surface = "#14224A", Low = "#0A1022", Text = "#F2F6FF", Secondary = "#A9BBDD", Track = "#253969", Raised = "#47597C", Tile = "#1C8FB4FF", Rim = "#2E8FB4FF" },
                Light = new Side { Surface = "#F1F6FF", Low = "#D5E3FD", Text = "#10203C", Secondary = "#4A5C7D", Track = "#DCE7FC", Raised = "#FFFFFF", Tile = "#FFFFFFFF", Rim = "#2E3A66B0", Amber = "#A34700" } },
            new Look { Key = "forest", Name = "Forest",
                Dark = new Side { Surface = "#0A2A1D", Low = "#081610", Text = "#F0FAF4", Secondary = "#A6C4B4", Track = "#12402E", Raised = "#466354", Tile = "#1C7FE0B0", Rim = "#2E7FE0B0" },
                Light = new Side { Surface = "#F0FAF3", Low = "#C5E8D0", Text = "#12291D", Secondary = "#456051", Track = "#D6EDDD", Raised = "#FFFFFF", Tile = "#FFFFFFFF", Rim = "#2E2E7A50", Amber = "#A34700" } },
            new Look { Key = "plum", Name = "Plum",
                Dark = new Side { Surface = "#331747", Low = "#170A22", Text = "#FAF3FF", Secondary = "#CDB6DD", Track = "#4C2B6D", Raised = "#644C78", Tile = "#1CD49CFF", Rim = "#2ED49CFF" },
                Light = new Side { Surface = "#FAF4FE", Low = "#ECDAF9", Text = "#2C1A3A", Secondary = "#645073", Track = "#EEDFF8", Raised = "#FFFFFF", Tile = "#FFFFFFFF", Rim = "#2E7A3FA0", Amber = "#A34700" } },
            new Look { Key = "sand", Name = "Sand",
                Dark = new Side { Surface = "#33200F", Low = "#1A1009", Text = "#FFF7EF", Secondary = "#D4BCA7", Track = "#50351A", Raised = "#6E5948", Tile = "#1CFFC48A", Rim = "#2EFFC48A" },
                Light = new Side { Surface = "#FFF9F0", Low = "#F6DDB9", Text = "#33241A", Secondary = "#6A5344", Track = "#F6E5CC", Raised = "#FFFFFF", Tile = "#FFFFFFFF", Rim = "#2E9A6428", Amber = "#A34700" } },
            new Look { Key = "contrast", Name = "High contrast",
                Dark = new Side { Surface = "#000000", Text = "#FFFFFF", Secondary = "#D6D6D6", Track = "#333333", Raised = "#6A6A6A", Edges = true },
                Light = new Side { Surface = "#FFFFFF", Text = "#000000", Secondary = "#3A3A3A", Track = "#E6E6E6", Raised = "#FFFFFF", Amber = "#8A3C00", Edges = true } },
        };

        // The look picked in Settings, by its key. Refresh draws with it.
        public static string Choice { get; private set; }

        // A key from config.json, or the default for one this version doesn't know.
        public static string NormalizeLook(string key) { return Array.Exists(Looks, l => l.Key == key) ? key : "default"; }

        public string Key { get; private set; }
        public bool Light { get; private set; }
        public bool Glass { get; private set; }           // live blur behind the windows; false = solid glass

        public Color Surface { get; private set; }        // the capsule, card and panel: a tint over the blur, or solid
        public Color Low { get; private set; }            // the surface's colour at the foot: the same, or what a look shades into
        public Color RimTop { get; private set; }         // the bright 1-px edge along the top...
        public Color RimBottom { get; private set; }      // ...fading further down
        public Color Glow { get; private set; }           // the soft light just inside the top edge
        public Color Shadow { get; private set; }
        public Color Tile { get; private set; }           // the panel's tiles and input boxes
        public Color TileRim { get; private set; }
        public Color Text { get; private set; }
        public Color Secondary { get; private set; }
        public Color Track { get; private set; }          // ring tracks, bars and badges
        public Color Amber { get; private set; }          // waiting on you
        public Color Raised { get; private set; }         // the picked half of a switch, on Track

        readonly Dictionary<string, SolidColorBrush> brushes = new Dictionary<string, SolidColorBrush>();

        public static Theme Current { get; private set; }
        public static event Action Changed;

        static Theme() { Choice = "default"; Current = For(false, false); }

        Theme() { }

        public static Theme For(bool light, bool glass, string look = "default")
        {
            var t = new Theme { Light = light, Glass = glass, Key = NormalizeLook(look) };
            if (!light)
            {
                t.Surface = Hex(glass ? "#66141416" : "#FA1C1C1E");
                t.RimTop = Hex(glass ? "#B3FFFFFF" : "#66FFFFFF");
                t.RimBottom = Hex(glass ? "#1FFFFFFF" : "#14FFFFFF");
                t.Glow = Hex(glass ? "#26FFFFFF" : "#14FFFFFF");
                t.Shadow = Hex("#66000000");
                t.Tile = Hex(glass ? "#14FFFFFF" : "#0FFFFFFF");
                t.TileRim = Hex(glass ? "#1AFFFFFF" : "#14FFFFFF");
                t.Text = Hex("#FFFFFFFF");
                t.Secondary = Hex(glass ? "#B3EBEBF5" : "#FF8E8E93");
                t.Track = Hex(glass ? "#40FFFFFF" : "#FF3A3A3C");
                t.Amber = Hex("#FFFF9F0A");
                t.Raised = Hex("#FF5A5A5E");
            }
            else
            {
                t.Surface = Hex(glass ? "#A6F5F5F7" : "#FAF2F2F7");
                t.RimTop = Hex(glass ? "#F2FFFFFF" : "#FFFFFFFF");
                t.RimBottom = Hex(glass ? "#4DFFFFFF" : "#1A000000");
                t.Glow = Hex(glass ? "#59FFFFFF" : "#66FFFFFF");
                t.Shadow = Hex("#40000000");
                t.Tile = Hex(glass ? "#66FFFFFF" : "#FFFFFFFF");
                t.TileRim = Hex(glass ? "#99FFFFFF" : "#14000000");
                t.Text = Hex("#FF1C1C1E");
                t.Secondary = Hex(glass ? "#993C3C43" : "#FF6C6C70");
                t.Track = Hex(glass ? "#24000000" : "#FFE5E5EA");
                t.Amber = Hex("#FFB25000");
                t.Raised = Hex("#FFFFFFFF");
            }
            Look chosen = Array.Find(Looks, l => l.Key == t.Key);
            Side side = light ? chosen.Light : chosen.Dark;
            t.Low = t.Surface;
            if (side != null) t.Wear(side);
            return t;
        }

        // A look's colours over the default's. As glass its tint is stronger than the default's, or the colour would be lost
        // in the wallpaper's.
        void Wear(Side side)
        {
            Surface = Alpha(Hex(side.Surface), (byte)(!Glass ? 0xFA : side.Edges ? 0xF2 : Light ? 0xC8 : 0xA6));
            Low = side.Low == null ? Surface : Alpha(Hex(side.Low), Surface.A);
            if (side.Tile != null) Tile = Hex(side.Tile);
            if (side.Rim != null)
            {
                TileRim = Hex(side.Rim);
                if (!Light) Glow = Alpha(TileRim, Glow.A);   // the light at the top in the look's own colour
            }
            Text = Hex(side.Text);
            Secondary = Hex(side.Secondary);
            Track = Hex(side.Track);
            Raised = Hex(side.Raised);
            if (side.Amber != null) Amber = Hex(side.Amber);
            if (side.Edges) TileRim = Alpha(Text, 0x80);
            if (side.Edges) RimTop = RimBottom = Alpha(Text, 0xB3);
        }

        static Color Alpha(Color c, byte a) { return Color.FromArgb(a, c.R, c.G, c.B); }

        // The theme Windows' settings ask for. Missing values mean Windows' defaults: light mode, transparency on.
        public static Theme FromSettings(int? appsUseLightTheme, int? enableTransparency, bool blurAvailable, string look = "default")
        {
            return For((appsUseLightTheme ?? 1) != 0, (enableTransparency ?? 1) != 0 && blurAvailable, look);
        }

        // The look from Settings or config.json. Refresh applies it.
        public static void Choose(string look) { Choice = NormalizeLook(look); }

        // Re-reads Windows' settings and raises Changed when the theme differs. blurAvailable: whether live blur
        // works on this PC at all.
        public static void Refresh(bool blurAvailable)
        {
            Theme next = FromSettings(ReadDword("AppsUseLightTheme"), ReadDword("EnableTransparency"), blurAvailable, Choice);
            if (next.Light == Current.Light && next.Glass == Current.Glass && next.Key == Current.Key) return;
            Current = next;
            if (Changed != null) Changed();
        }

        // For previews and tests: draw with this theme from now on.
        public static void Use(Theme theme) { Current = theme; }

        static int? ReadDword(string name)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(PersonalizeKey))
                    return key == null ? null : key.GetValue(name) as int?;
            }
            catch (Exception) { return null; }
        }

        static Color Hex(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }

        // A brush for a theme token (Palette.Text, Secondary, Track, Amber) or an accent such as "#30D158".
        public SolidColorBrush Brush(string color)
        {
            SolidColorBrush brush;
            if (brushes.TryGetValue(color, out brush)) return brush;
            if (color == Palette.Text) brush = Brush(Text);
            else if (color == Palette.Secondary) brush = Brush(Secondary);
            else if (color == Palette.Track) brush = Brush(Track);
            else if (color == Palette.Amber) brush = Brush(Amber);
            else
            {
                brush = new SolidColorBrush(Hex(color));
                brush.Freeze();
            }
            brushes[color] = brush;
            return brush;
        }

        public SolidColorBrush Brush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        // The surface: one colour, or a look's two from the top down.
        public Brush SurfaceBrush()
        {
            if (Low == Surface) return Brush(Surface);
            var brush = new LinearGradientBrush(Surface, Low, 90);
            brush.Freeze();
            return brush;
        }

        // The edge highlight: bright along the top, fading to RimBottom by a third of the way down.
        public LinearGradientBrush RimBrush()
        {
            var brush = new LinearGradientBrush(RimTop, RimBottom, 90);
            brush.GradientStops[1].Offset = 0.35;
            brush.Freeze();
            return brush;
        }

        // The inner glow: Glow at the top, gone by a third of the way down.
        public LinearGradientBrush GlowBrush()
        {
            var brush = new LinearGradientBrush(Glow, Color.FromArgb(0, Glow.R, Glow.G, Glow.B), 90);
            brush.GradientStops[1].Offset = 0.35;
            brush.Freeze();
            return brush;
        }
    }
}
