using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Capsule
{
    // What a scanned QR code holds, and what Capsule offers for it. A link is never opened by itself: the card shows
    // where it goes, and only an http or https link gets Open.
    public sealed class QrContent
    {
        public string Text = "";
        public string Kind = "Text";      // "Link", "Wi-Fi", "Text"
        public string Heading = "";       // the site, the network, or the start of the text
        public string Url = "";           // a link Open may open: http or https only
        public string Password = "";      // a Wi-Fi code's password

        public static QrContent From(string text)
        {
            var c = new QrContent { Text = text ?? "" };
            string t = c.Text.Trim();
            Uri uri;
            if (Uri.TryCreate(t, UriKind.Absolute, out uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            {
                c.Kind = "Link";
                c.Url = uri.AbsoluteUri;
                c.Heading = uri.Host;
            }
            else if (t.StartsWith("WIFI:", StringComparison.OrdinalIgnoreCase))
            {
                c.Kind = "Wi-Fi";
                Dictionary<string, string> f = WifiFields(t.Substring(5));
                string ssid, pass;
                c.Heading = f.TryGetValue("S", out ssid) ? ssid : "Wi-Fi network";
                c.Password = f.TryGetValue("P", out pass) ? pass : "";
            }
            else c.Heading = t.Length > 60 ? t.Substring(0, 59) + "…" : t;
            return c;
        }

        // "S:Home;T:WPA;P:secret;;" with \ escaping ; , : and \ itself.
        static Dictionary<string, string> WifiFields(string s)
        {
            var fields = new Dictionary<string, string>();
            var part = new System.Text.StringBuilder();
            var parts = new List<string>();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length) { part.Append(s[++i]); continue; }
                if (s[i] == ';') { parts.Add(part.ToString()); part.Clear(); continue; }
                part.Append(s[i]);
            }
            if (part.Length > 0) parts.Add(part.ToString());
            foreach (string p in parts)
            {
                int colon = p.IndexOf(':');
                if (colon > 0) fields[p.Substring(0, colon).ToUpperInvariant()] = p.Substring(colon + 1);
            }
            return fields;
        }
    }

    // The card that shows what was scanned: each code with Open (links), Copy password (Wi-Fi) and Copy.
    public sealed class QrResultWindow : Window
    {
        public event Action<string> OpenRequested;   // an http or https link
        public event Action<string> CopyRequested;

        public QrResultWindow(IList<QrContent> codes)
        {
            CaptureControls.Window(this, "QR code", 420, 200);
            CaptureControls.Forward(this, false);
            ResizeMode = ResizeMode.NoResize;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            SizeToContent = SizeToContent.Height;
            Theme theme = Theme.Current;
            var panel = new StackPanel();
            var header = new DockPanel { Margin = new Thickness(4, 0, 0, 8), Background = Brushes.Transparent };
            Button close = CaptureControls.IconButton(CaptureChooser.CloseGlyph, "Close", Close);
            DockPanel.SetDock(close, Dock.Right);
            header.Children.Add(close);
            TextBlock title = CaptureControls.Text(codes.Count == 1 ? "QR code" : codes.Count + " QR codes", 16);
            title.FontWeight = FontWeights.SemiBold;
            title.Margin = new Thickness(0);
            title.VerticalAlignment = VerticalAlignment.Center;
            header.Children.Add(title);
            header.MouseLeftButtonDown += delegate { try { DragMove(); } catch (InvalidOperationException) { } };
            panel.Children.Add(header);
            foreach (QrContent c in codes) panel.Children.Add(Row(c));
            Content = new Border
            {
                Child = panel,
                Padding = new Thickness(14),
                Margin = new Thickness(16),
                CornerRadius = new CornerRadius(18),
                Background = theme.Brush(Color.FromArgb(0xFA, theme.Surface.R, theme.Surface.G, theme.Surface.B)),
                BorderBrush = theme.Brush(theme.TileRim),
                BorderThickness = new Thickness(1),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.45, Color = Colors.Black },
            };
            PreviewKeyDown += delegate(object sender, System.Windows.Input.KeyEventArgs e) { if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; Close(); } };
        }

        UIElement Row(QrContent c)
        {
            Theme theme = Theme.Current;
            var box = new StackPanel { Margin = new Thickness(4, 2, 4, 10) };
            TextBlock kind = CaptureControls.Text(c.Kind, 11.5);
            kind.Foreground = theme.Brush(theme.Secondary);
            kind.Margin = new Thickness(0, 0, 0, 2);
            box.Children.Add(kind);
            TextBlock heading = CaptureControls.Text(c.Heading, 15);
            heading.FontWeight = FontWeights.SemiBold;
            heading.Margin = new Thickness(0);
            box.Children.Add(heading);
            if (c.Kind != "Wi-Fi" && c.Text.Trim() != c.Heading)
            {
                // The whole text, so a link's full address is seen before it is opened.
                TextBlock full = CaptureControls.Text(c.Text.Length > 300 ? c.Text.Substring(0, 299) + "…" : c.Text, 12);
                full.Foreground = theme.Brush(theme.Secondary);
                full.Margin = new Thickness(0, 2, 0, 0);
                full.TextWrapping = TextWrapping.Wrap;
                box.Children.Add(full);
            }
            var buttons = new WrapPanel { Margin = new Thickness(-4, 6, 0, 0) };
            if (c.Url != "") buttons.Children.Add(CaptureControls.Button("_Open", delegate { if (OpenRequested != null) OpenRequested(c.Url); Close(); }));
            if (c.Password != "") buttons.Children.Add(CaptureControls.Button("Copy _password", delegate { if (CopyRequested != null) CopyRequested(c.Password); Close(); }));
            string label = c.Kind == "Link" ? "Copy _link" : c.Kind == "Wi-Fi" ? "Copy _name" : "_Copy";
            string copy = c.Kind == "Link" ? c.Url : c.Kind == "Wi-Fi" ? c.Heading : c.Text;
            buttons.Children.Add(CaptureControls.Button(label, delegate { if (CopyRequested != null) CopyRequested(copy); Close(); }));
            box.Children.Add(buttons);
            return box;
        }
    }
}
