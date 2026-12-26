using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Capsule
{
    public static class ThemeTests
    {
        public static void Run()
        {
            try
            {
                FollowsWindowsSettings();
                GlassIsSeeThroughAndSolidIsNot();
                ResolvesTokensAndAccents();
                ViewsDrawInTheCurrentTheme();
                EveryLookFollowsWindows();
                EveryLookIsAsReadable();
                TheChoiceIsKept();
                TheGalleryPicksOne();
            }
            finally
            {
                Theme.Use(Theme.For(false, false));   // the default other tests expect
            }
        }

        static void FollowsWindowsSettings()
        {
            Theme dark = Theme.FromSettings(0, 1, true);
            TestRunner.Check(!dark.Light && dark.Glass, "dark mode with transparency: dark glass");
            Theme light = Theme.FromSettings(1, 1, true);
            TestRunner.Check(light.Light && light.Glass, "light mode: light glass");
            TestRunner.Check(!Theme.FromSettings(0, 0, true).Glass, "transparency effects off: solid");
            TestRunner.Check(!Theme.FromSettings(1, 1, false).Glass, "no live blur on this PC: solid");
            Theme defaults = Theme.FromSettings(null, null, true);
            TestRunner.Check(defaults.Light && defaults.Glass, "missing settings mean Windows' defaults: light, transparency on");
        }

        static void GlassIsSeeThroughAndSolidIsNot()
        {
            TestRunner.Check(Theme.For(false, true).Surface.A < 0xC0, "dark glass is a tint");
            TestRunner.Check(Theme.For(true, true).Surface.A < 0xC0, "light glass is a tint");
            TestRunner.Check(Theme.For(false, false).Surface.A >= 0xF0, "dark solid glass is opaque");
            TestRunner.Check(Theme.For(true, false).Surface.A >= 0xF0, "light solid glass is opaque");
            TestRunner.Eq(Colors.White, Theme.For(false, true).Text, "white text in dark mode");
            TestRunner.Check(Theme.For(true, true).Text.R < 0x40, "dark text in light mode");
            LinearGradientBrush rim = Theme.For(false, true).RimBrush();
            TestRunner.Check(rim.GradientStops[0].Color.A > rim.GradientStops[1].Color.A, "the rim is brightest along the top");
        }

        static void ResolvesTokensAndAccents()
        {
            Theme light = Theme.For(true, false);
            TestRunner.Eq(light.Text, light.Brush(Palette.Text).Color, "the text token");
            TestRunner.Eq(light.Secondary, light.Brush(Palette.Secondary).Color, "the secondary token");
            TestRunner.Eq(light.Track, light.Brush(Palette.Track).Color, "the track token");
            TestRunner.Eq(light.Amber, light.Brush(Palette.Amber).Color, "the amber token");
            Color darkAmber = Theme.For(false, true).Amber;
            TestRunner.Check(light.Amber.R < darkAmber.R && light.Amber.G < darkAmber.G && light.Amber.B <= darkAmber.B, "amber is deeper in light mode, where it is read as text: red and green are lower, blue is no higher");
            TestRunner.Eq((Color)ColorConverter.ConvertFromString(Palette.Green), light.Brush(Palette.Green).Color, "accents are plain colours");
            TestRunner.Check(light.Brush(Palette.Text).IsFrozen, "brushes are frozen");
            TestRunner.Check(ReferenceEquals(light.Brush(Palette.Amber), light.Brush(Palette.Amber)), "and made once");
        }

        static void ViewsDrawInTheCurrentTheme()
        {
            Theme light = Theme.For(true, false);
            Theme.Use(light);
            var view = new NotchView { Animate = false };
            view.Update(new List<CellModel> { new CellModel { Provider = "claude", Text = "42%" } }, false);
            TextBlock text = null;
            foreach (UIElement e in view.CellParts) if (e is TextBlock) text = (TextBlock)e;
            TestRunner.Check(text != null && ((SolidColorBrush)text.Foreground).Color == light.Text, "the capsule's text is dark in light mode");
            Theme.Use(Theme.For(false, false));
            view.Restyle();
            view.Update(new List<CellModel> { new CellModel { Provider = "claude", Text = "42%" } }, false);
            foreach (UIElement e in view.CellParts) if (e is TextBlock) text = (TextBlock)e;
            TestRunner.Check(((SolidColorBrush)text.Foreground).Color == Colors.White, "and white again after restyling in dark mode");
        }

        static void EveryLookFollowsWindows()
        {
            var names = new HashSet<string>();
            foreach (Theme.Look look in Theme.Looks)
            {
                TestRunner.Check(names.Add(look.Key) && names.Add(look.Name) && look.Name != "", "a key and a name of its own: " + look.Key);
                Theme dark = Theme.FromSettings(0, 1, true, look.Key), light = Theme.FromSettings(1, 0, true, look.Key);
                TestRunner.Check(dark.Key == look.Key && !dark.Light && dark.Glass, look.Name + " is dark glass when Windows is");
                TestRunner.Check(light.Key == look.Key && light.Light && !light.Glass, look.Name + " is light and solid when Windows is");
                TestRunner.Check(Luminance(dark.Text) > 0.8 && Luminance(light.Text) < 0.05, look.Name + ": light text on dark, dark text on light");
            }
            foreach (bool light in new[] { false, true })
                foreach (bool glass in new[] { false, true })
                {
                    Theme plain = Theme.For(light, glass), named = Theme.For(light, glass, "default"), unknown = Theme.For(light, glass, "no-such-theme");
                    TestRunner.Check(plain.Surface == named.Surface && plain.Text == named.Text && unknown.Surface == plain.Surface && unknown.Key == "default", "no choice, the default and an unknown key look the same");
                }
            TestRunner.Eq(Color.FromArgb(0xFA, 0x1C, 0x1C, 0x1E), Theme.For(false, false).Surface, "and the default is still Capsule's own grey");
        }

        // Text, the quieter text, amber as words, and the bars' green, yellow and red: each as clear as in the default, or clearer.
        static void EveryLookIsAsReadable()
        {
            foreach (Theme.Look look in Theme.Looks)
                foreach (bool light in new[] { false, true })
                {
                    string where = look.Name + (light ? ", light: " : ", dark: ");
                    Theme t = Theme.For(light, false, look.Key), d = Theme.For(light, false);
                    Color page = Opaque(t.Surface), page0 = Opaque(d.Surface);
                    // At the top, under the glow, and at the foot, where a look that shades is another colour.
                    foreach (Color at in new[] { page, Over(t.Glow, page), Opaque(t.Low) })
                    {
                        Color on = Over(t.Tile, at);
                        TestRunner.Check(Contrast(t.Text, at) >= 7 && Contrast(t.Text, on) >= 7, where + "text");
                        TestRunner.Check(Contrast(t.Secondary, at) >= System.Math.Min(4.5, Contrast(d.Secondary, Over(d.Glow, page0))) && Contrast(t.Secondary, on) >= System.Math.Min(4.5, Contrast(d.Secondary, Over(d.Tile, Over(d.Glow, page0)))), where + "the quieter text");
                        TestRunner.Check(Contrast(t.Amber, at) >= 4.5 && Contrast(t.Amber, on) >= 4.5, where + "amber, read as text");
                    }
                    foreach (string accent in new[] { Palette.Green, Palette.Yellow, Palette.Red })
                    {
                        Color c = t.Brush(accent).Color;
                        TestRunner.Eq(d.Brush(accent).Color, c, where + "the accents keep their colour " + accent);
                        TestRunner.Check(Contrast(c, t.Track) >= Contrast(c, d.Track) - 0.1, where + "a bar on its track " + accent);
                    }
                    // Behind glass is whatever is on the screen: at the worst for this side, a white or a black window.
                    Theme g = Theme.For(light, true, look.Key), g0 = Theme.For(light, true);
                    Color behind = light ? Colors.Black : Colors.White;
                    foreach (Color at in new[] { g.Surface, g.Low })
                    {
                        TestRunner.Check(Contrast(g.Text, Over(at, behind)) >= Contrast(g0.Text, Over(g0.Surface, behind)), where + "text on glass, over the worst window");
                        TestRunner.Check(Contrast(g.Amber, Over(at, behind)) >= Contrast(g0.Amber, Over(g0.Surface, behind)), where + "amber on glass, over the worst window");
                    }
                }
        }

        static void TheChoiceIsKept()
        {
            string file = System.IO.Path.Combine(TestRunner.NewTempDir(), "config.json");
            var c = new Config();
            TestRunner.Eq("default", c.Look, "a new config has the default theme");
            c.Look = "plum";
            c.Save(file);
            TestRunner.Eq("plum", Config.Load(file).Look, "the theme survives a restart");
            foreach (string text in new[] { "{}", "{\"theme\":\"no-such-theme\"}", "{\"theme\":7}" })
            {
                System.IO.File.WriteAllText(file, text);
                TestRunner.Eq("default", Config.Load(file).Look, "the default for " + text);
            }
            try
            {
                int changes = 0;
                System.Action count = delegate { changes++; };
                Theme.Changed += count;
                Theme.Choose("default");
                Theme.Refresh(false);
                changes = 0;
                Theme.Choose("forest");
                Theme.Refresh(false);
                TestRunner.Check(changes == 1 && Theme.Current.Key == "forest", "picking a theme redraws once, in it");
                Theme.Refresh(false);
                TestRunner.Eq(1, changes, "and not again while nothing changes");
                Theme.Changed -= count;
            }
            finally
            {
                Theme.Choose("default");
                Theme.Use(Theme.For(false, false));
            }
        }

        static void TheGalleryPicksOne()
        {
            Theme.Use(Theme.For(false, false, "sand"));
            var view = new PanelView();
            view.ShowSettings(false, "", HotkeyText.Default);
            view.Relayout();
            var swatches = new List<Border>();
            Swatches(view, swatches);
            TestRunner.Eq(Theme.Looks.Length, swatches.Count, "Settings shows every theme");
            string chosen = null;
            view.LookChosen += key => chosen = key;
            foreach (Border b in swatches)
            {
                string name = System.Windows.Automation.AutomationProperties.GetName(b);
                TestRunner.Eq((string)b.Tag == "sand", name.EndsWith(", on"), "only the one in use says so: " + name);
                chosen = null;
                Click(b);
                TestRunner.Eq((string)b.Tag == "sand" ? null : (string)b.Tag, chosen, "a click picks it, unless it's in use already");
            }
            Theme.Use(Theme.For(true, false, "midnight"));
            view.Restyle();
            swatches.Clear();
            Swatches(view, swatches);
            TestRunner.Check(swatches.Count == Theme.Looks.Length && System.Windows.Automation.AutomationProperties.GetName(swatches[1]) == "Midnight theme, on", "after a change the gallery is redrawn, once");
        }

        static void Click(UIElement e)
        {
            e.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
        }

        static void Swatches(DependencyObject root, List<Border> found)
        {
            var b = root as Border;
            if (b != null && b.Focusable && System.Windows.Automation.AutomationProperties.GetName(b).Contains(" theme")) found.Add(b);
            foreach (object child in LogicalTreeHelper.GetChildren(root))
                if (child is DependencyObject) Swatches((DependencyObject)child, found);
        }

        static Color Opaque(Color c) { return Color.FromRgb(c.R, c.G, c.B); }

        static Color Over(Color top, Color under)
        {
            double a = top.A / 255.0;
            return Color.FromRgb((byte)(top.R * a + under.R * (1 - a)), (byte)(top.G * a + under.G * (1 - a)), (byte)(top.B * a + under.B * (1 - a)));
        }

        // WCAG 2's relative luminance and contrast ratio; a see-through colour counts as drawn on the ground.
        static double Luminance(Color c) { return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B); }

        static double Channel(byte b)
        {
            double v = b / 255.0;
            return v <= 0.03928 ? v / 12.92 : System.Math.Pow((v + 0.055) / 1.055, 2.4);
        }

        static double Contrast(Color ink, Color ground)
        {
            double a = Luminance(Over(ink, ground)), b = Luminance(ground);
            return (System.Math.Max(a, b) + 0.05) / (System.Math.Min(a, b) + 0.05);
        }
    }
}
