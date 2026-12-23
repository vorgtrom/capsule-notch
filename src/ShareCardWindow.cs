using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Capsule
{
    // The share card before it goes anywhere: the exact picture, two choices, and Copy or Save. Nothing is uploaded.
    public sealed class ShareCardWindow : Window
    {
        readonly ShareCardModel model;
        readonly CultureInfo culture;
        readonly Func<CaptureFrame, bool> copy, save;
        readonly Action<string> copyText;
        readonly Image image = new Image { Stretch = Stretch.Uniform };
        readonly TextBlock status = CaptureControls.Text("");
        CaptureFrame frame;

        public CheckBox ValueBox { get; private set; }
        public CheckBox LightBox { get; private set; }
        public Button CopyButton { get; private set; }
        public Button SaveButton { get; private set; }
        public Button CaptionButton { get; private set; }
        public string StatusText { get { return status.Text; } }

        public ShareCardWindow(ShareCardModel model, CultureInfo culture, Func<CaptureFrame, bool> copy = null, Func<CaptureFrame, bool> save = null, Action<string> copyText = null)
        {
            this.model = model;
            this.culture = culture;
            this.copy = copy ?? (f => { Clipboard.SetImage(CapturePreviewWindow.Bitmap(f)); return true; });
            this.save = save ?? SaveDefault;
            this.copyText = copyText ?? CaptureCoordinator.SetText;
            CaptureControls.Window(this, "Share your usage", 760, 580);
            CaptureControls.Forward(this, false);
            Color s = Theme.Current.Surface;
            Background = Theme.Current.Brush(Color.FromRgb(s.R, s.G, s.B));   // an ordinary window: no blur behind a see-through colour
            MinWidth = 560;
            MinHeight = 440;

            var root = new DockPanel { Margin = new Thickness(16) };
            var bottom = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            var choices = new WrapPanel();
            LightBox = Box("_Light card", Theme.Current.Light);
            ValueBox = Box("Show _API value", false);
            if (model.ApiValue == "")
            {
                ValueBox.IsEnabled = false;
                ValueBox.ToolTip = "There's nothing to price for these dates.";
                ToolTipService.SetShowOnDisabled(ValueBox, true);
            }
            choices.Children.Add(LightBox);
            choices.Children.Add(ValueBox);
            bottom.Children.Add(choices);
            var buttons = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            buttons.Children.Add(CopyButton = CaptureControls.Button("_Copy image", delegate { Try(() => CopyFrame(), "Copied the picture.", "The picture wasn't copied."); }));
            buttons.Children.Add(SaveButton = CaptureControls.Button("_Save PNG", delegate { Try(() => this.save(frame), "Saved.", ""); }));
            buttons.Children.Add(CaptionButton = CaptureControls.Button("Copy ca_ption", delegate { Try(() => { this.copyText(model.Caption); return true; }, "Copied the caption, with the link.", ""); }));
            CaptionButton.ToolTip = model.Caption;
            bottom.Children.Add(buttons);
            status.Foreground = Theme.Current.Brush(Theme.Current.Secondary);
            status.Text = "Made on this PC. Nothing is uploaded.";
            System.Windows.Automation.AutomationProperties.SetLiveSetting(status, System.Windows.Automation.AutomationLiveSetting.Polite);
            bottom.Children.Add(status);
            DockPanel.SetDock(bottom, System.Windows.Controls.Dock.Bottom);
            root.Children.Add(bottom);
            root.Children.Add(image);
            Content = root;
            Refresh();
            PreviewKeyDown += delegate(object sender, KeyEventArgs e) { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
        }

        bool CopyFrame() { return copy(frame); }

        CheckBox Box(string label, bool on)
        {
            var box = new CheckBox { Content = label, IsChecked = on, Foreground = Theme.Current.Brush(Theme.Current.Text), FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 4, 18, 4) };
            box.Click += delegate { Refresh(); };
            return box;
        }

        internal void Refresh()
        {
            frame = ShareCard.Render(model, LightBox.IsChecked == true, ValueBox.IsChecked == true, culture);
            image.Source = CapturePreviewWindow.Bitmap(frame);
            System.Windows.Automation.AutomationProperties.SetName(image, model.Caption);
        }

        void Try(Func<bool> action, string done, string notDone)
        {
            try { status.Text = action() ? done : notDone; }
            catch (ExternalException) { status.Text = "The clipboard is busy. Try again."; }
            catch (IOException) { status.Text = "The picture couldn't be saved. Choose another location."; }
            catch (UnauthorizedAccessException) { status.Text = "The picture couldn't be saved there. Choose another folder."; }
        }

        bool SaveDefault(CaptureFrame f)
        {
            var dialog = new SaveFileDialog { Title = "Save share card", Filter = "PNG image (*.png)|*.png", DefaultExt = ".png", AddExtension = true,
                OverwritePrompt = true, FileName = "Capsule usage " + model.End.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".png" };
            return dialog.ShowDialog(this) == true && CapturePreviewWindow.SavePng(f, dialog.FileName);
        }
    }
}
