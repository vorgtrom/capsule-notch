using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Capsule
{
    // What the welcome shows of this PC: which of the two apps it has, and what is already connected or on.
    internal sealed class WelcomeState
    {
        public bool ClaudeHere, ClaudeConnected, CodexHere, CodexConnected, Autostart;
    }

    // Shown once, on the first run, and again from the menu: how the capsule is used, and the few things worth setting up,
    // each a button. Nothing changes until one is clicked.
    internal sealed class WelcomeWindow : Window
    {
        public Func<string, WelcomeState> Connect;          // "claude" or "codex": connects it and says how things stand
        public Func<bool, WelcomeState> SetAutostart;
        public event Action SettingsRequested;

        readonly StackPanel setup = new StackPanel();

        public WelcomeWindow(WelcomeState state, string shortcut)
        {
            CaptureControls.Window(this, "Welcome to Capsule", 500, 200);
            CaptureControls.Forward(this, false);
            ResizeMode = ResizeMode.NoResize;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            SizeToContent = SizeToContent.Height;
            Theme theme = Theme.Current;
            var panel = new StackPanel();
            var header = new DockPanel { Margin = new Thickness(4, 0, 0, 6), Background = Brushes.Transparent };
            Button close = CaptureControls.IconButton(CaptureChooser.CloseGlyph, "Close", Close);
            DockPanel.SetDock(close, Dock.Right);
            header.Children.Add(close);
            TextBlock title = CaptureControls.Text("Welcome to Capsule", 18);
            title.FontWeight = FontWeights.SemiBold;
            title.Margin = new Thickness(0);
            header.Children.Add(title);
            header.MouseLeftButtonDown += delegate { try { DragMove(); } catch (InvalidOperationException) { } };
            panel.Children.Add(header);
            TextBlock intro = CaptureControls.Text("It's the small glass capsule on the edge of your screen. Each ring in it is something it keeps an eye on.", 13);
            intro.Margin = new Thickness(4, 0, 4, 0);
            panel.Children.Add(intro);
            panel.Children.Add(Heading("Using it"));
            var tips = new StackPanel();
            tips.Children.Add(Tip("Hover", "a ring to see its details"));
            tips.Children.Add(Tip("Click", "the capsule to open the panel"));
            tips.Children.Add(Tip("Drag", "it to the left, right or top edge"));
            tips.Children.Add(Tip("Right-click", "it for the menu"));
            if (shortcut != "") tips.Children.Add(Tip(shortcut, "to open the panel from anywhere"));
            panel.Children.Add(Tile(tips));
            panel.Children.Add(Heading("Set it up"));
            panel.Children.Add(Tile(setup));
            Button done = CaptureControls.Button("_Done", Close);
            done.HorizontalAlignment = HorizontalAlignment.Right;
            done.MinWidth = 84;
            done.Margin = new Thickness(4, 10, 4, 0);
            panel.Children.Add(done);
            Fill(state);
            Content = new Border
            {
                Child = panel,
                Padding = new Thickness(18, 14, 14, 14),
                Margin = new Thickness(16),
                CornerRadius = new CornerRadius(18),
                Background = theme.Brush(Color.FromArgb(0xFA, theme.Surface.R, theme.Surface.G, theme.Surface.B)),
                BorderBrush = theme.Brush(theme.TileRim),
                BorderThickness = new Thickness(1),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.45, Color = Colors.Black },
            };
            PreviewKeyDown += delegate(object sender, KeyEventArgs e) { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
        }

        void Fill(WelcomeState s)
        {
            setup.Children.Clear();
            if (s.ClaudeHere)
                setup.Children.Add(Row("Claude Code", "See what your sessions are doing and answer them from the capsule. Adds Capsule's hooks to Claude Code's settings.",
                    s.ClaudeConnected ? null : "Connect", delegate { if (Connect != null) Fill(Connect("claude")); }));
            if (s.CodexHere)
                setup.Children.Add(Row("Codex", "Approve commands from the capsule. Codex asks you to trust Capsule's hooks once.",
                    s.CodexConnected ? null : "Connect", delegate { if (Connect != null) Fill(Connect("codex")); }));
            setup.Children.Add(Row("Calendar, weather and the rest", "Google Calendar, Weather, Notion ideas and which rings show are in Settings.",
                "Open settings", delegate { if (SettingsRequested != null) SettingsRequested(); }));
            setup.Children.Add(Row("Start with Windows", s.Autostart ? "Capsule starts when you sign in." : "Capsule starts only when you open it.",
                s.Autostart ? "Turn off" : "Turn on", delegate { if (SetAutostart != null) Fill(SetAutostart(!s.Autostart)); }));
        }

        // One thing to set up: its name, what it does, and its button, or "Connected" when there is nothing to click.
        static UIElement Row(string name, string about, string action, Action click)
        {
            Theme theme = Theme.Current;
            var row = new DockPanel { Margin = new Thickness(4, 4, 0, 6) };
            FrameworkElement right;
            if (action != null)
            {
                right = CaptureControls.Button(action, click);
                System.Windows.Automation.AutomationProperties.SetName(right, name + ": " + action);
            }
            else
            {
                TextBlock state = CaptureControls.Text("Connected", 12.5);
                state.Foreground = theme.Brush(theme.Secondary);
                right = state;
            }
            right.VerticalAlignment = VerticalAlignment.Center;
            right.Margin = new Thickness(12, 0, 4, 0);
            DockPanel.SetDock(right, Dock.Right);
            row.Children.Add(right);
            var words = new StackPanel();
            TextBlock heading = CaptureControls.Text(name, 13.5);
            heading.FontWeight = FontWeights.SemiBold;
            heading.Margin = new Thickness(0);
            words.Children.Add(heading);
            TextBlock text = CaptureControls.Text(about, 12);
            text.Foreground = theme.Brush(theme.Secondary);
            text.Margin = new Thickness(0, 1, 0, 0);
            words.Children.Add(text);
            row.Children.Add(words);
            return row;
        }

        // Rows on one tile, like the panel's.
        static Border Tile(UIElement rows)
        {
            Theme theme = Theme.Current;
            return new Border
            {
                Child = rows,
                Background = theme.Brush(theme.Tile),
                BorderBrush = theme.Brush(theme.TileRim),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 4, 4, 0),
            };
        }

        static UIElement Heading(string text)
        {
            TextBlock t = CaptureControls.Text(text, 12);
            t.Foreground = Theme.Current.Brush(Theme.Current.Secondary);
            t.FontWeight = FontWeights.SemiBold;
            t.Margin = new Thickness(4, 12, 4, 2);
            return t;
        }

        static UIElement Tip(string what, string does)
        {
            var row = new DockPanel { Margin = new Thickness(4, 2, 4, 2) };
            TextBlock key = CaptureControls.Text(what, 13);
            key.FontWeight = FontWeights.SemiBold;
            key.Width = 96;
            key.Margin = new Thickness(0);
            row.Children.Add(key);
            TextBlock text = CaptureControls.Text(does, 13);
            text.Margin = new Thickness(0);
            row.Children.Add(text);
            return row;
        }
    }
}
