using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Capsule
{
    // A captured picture kept above every window: drag to move it, scroll to resize it, Ctrl+C copies it, Esc or its x
    // closes it. It lives only in memory and is gone when closed or when Capsule quits.
    public sealed class PinnedImageWindow : Window
    {
        public const int MinSide = 60;       // the shorter side, in pixels, that scrolling stops at
        public const double MaxFill = 0.8;   // how much of the screen a new pin may cover

        readonly BitmapSource bitmap;
        readonly RECT first;
        readonly Button close;

        // The picture is copied out of the frame, so the caller may release it.
        public PinnedImageWindow(CaptureFrame frame, RECT place)
        {
            bitmap = CapturePreviewWindow.Bitmap(frame);
            first = place;
            Title = "Pinned capture";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            Theme theme = Theme.Current;
            Background = theme.Brush(theme.Surface);
            var image = new Image { Source = bitmap, Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            close = CaptureControls.IconButton(CaptureChooser.CloseGlyph, "Close", Close);
            close.Background = theme.Brush(theme.Surface);
            close.HorizontalAlignment = HorizontalAlignment.Right;
            close.VerticalAlignment = VerticalAlignment.Top;
            close.Margin = new Thickness(4);
            close.Visibility = Visibility.Hidden;
            var root = new Grid { ToolTip = "Drag to move, scroll to resize, Ctrl+C to copy, Esc to close" };
            root.Children.Add(image);
            root.Children.Add(new Border { BorderBrush = theme.Brush(theme.TileRim), BorderThickness = new Thickness(1), IsHitTestVisible = false });
            root.Children.Add(close);
            Content = root;
            SourceInitialized += delegate { Place(first); Place(first); };   // twice: reaching a monitor with another scale resizes it once
            MouseEnter += delegate { close.Visibility = Visibility.Visible; };
            MouseLeave += delegate { close.Visibility = Visibility.Hidden; };
            MouseLeftButtonDown += delegate { try { Activate(); DragMove(); } catch (InvalidOperationException) { } };
            MouseWheel += delegate(object sender, MouseWheelEventArgs e)
            {
                e.Handled = true;
                RECT now;
                if (Native.GetWindowRect(new WindowInteropHelper(this).Handle, out now)) Place(Scaled(now, bitmap.PixelWidth, bitmap.PixelHeight, e.Delta > 0 ? 1.1 : 1 / 1.1));
            };
            KeyDown += delegate(object sender, KeyEventArgs e) { if (HandleKey(e.Key, Keyboard.Modifiers)) e.Handled = true; };
        }

        internal bool HandleKey(Key key, ModifierKeys modifiers)
        {
            if (key == Key.Escape) Close();
            else if (key == Key.C && modifiers == ModifierKeys.Control)
            {
                try { Clipboard.SetImage(bitmap); }
                catch (System.Runtime.InteropServices.ExternalException) { }   // another app has the clipboard open: press it again
            }
            else return false;
            return true;
        }

        void Place(RECT r) { Native.MovePair(new WindowInteropHelper(this).Handle, IntPtr.Zero, r.Left, r.Top, r.Width, r.Height); }

        // Where a new pin goes, in pixels: over the area it was taken from at its own size, or made to fit the screen and
        // centred on that area. Always wholly on the screen.
        public static RECT FirstPlace(int width, int height, RECT area, RECT work)
        {
            double scale = Math.Min(1, Math.Min(work.Width * MaxFill / width, work.Height * MaxFill / height));
            int w = Math.Max(1, (int)Math.Round(width * scale)), h = Math.Max(1, (int)Math.Round(height * scale));
            int x = area.Left + (area.Width - w) / 2, y = area.Top + (area.Height - h) / 2;
            x = Math.Max(work.Left, Math.Min(work.Right - w, x));
            y = Math.Max(work.Top, Math.Min(work.Bottom - h, y));
            return new RECT { Left = x, Top = y, Right = x + w, Bottom = y + h };
        }

        // The pin made larger or smaller about its centre, in the picture's own proportions: from MinSide on its shorter
        // side up to 4 times the picture. One that starts smaller than MinSide can still grow.
        public static RECT Scaled(RECT now, int width, int height, double by)
        {
            double scale = (double)now.Width / width;
            double least = Math.Min(scale, (double)MinSide / Math.Min(width, height)), most = Math.Max(scale, 4);
            double next = Math.Max(least, Math.Min(most, scale * by));
            int w = Math.Max(1, (int)Math.Round(width * next)), h = Math.Max(1, (int)Math.Round(height * next));
            int x = now.Left + (now.Width - w) / 2, y = now.Top + (now.Height - h) / 2;
            return new RECT { Left = x, Top = y, Right = x + w, Bottom = y + h };
        }
    }
}
