using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Capsule
{
    public sealed class CaptureCoordinator : IDisposable
    {
        readonly Action<bool> visibility;
        readonly Func<uint, uint, bool> register;
        readonly Action releaseShortcut;
        readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
        readonly GlobalHotkey shortcut;
        CancellationTokenSource active;
        CaptureChooser chooser;
        CaptureProgressWindow progress;
        CapturePreviewWindow preview;
        string registeredText;
        bool disposed, suppressed;
        internal bool TextOnly;
        internal bool PinOnly;   // this capture is Pin: it stays on the screen, with no preview
        internal Action<CaptureFrame, RECT?> Pin;   // the picture and the area it came from (null: the whole page, or a crop)
        internal bool QrOnly;   // this capture is Scan QR: the screen under the pointer, read for QR codes
        internal Func<CaptureFrame, List<QrReader.Code>> ReadQr = QrReader.Read;
        internal Action<IList<QrContent>> ShowQr;   // the result card; the Controller opens links and copies   // this capture is Copy text: its text goes to the clipboard, with no preview
        internal Func<CancellationToken, Task<CaptureRequest>> SelectRequest;
        internal Func<CaptureRequest, CancellationToken, Task<CaptureResult>> Capture;
        internal Func<CaptureResult, CapturePreviewWindow> CreatePreview;
        internal Func<CaptureFrame, string> KeepOnShelf;
        internal Action<Window> ShowWindow;
        internal Action<string> ShowError;
        internal Func<CaptureFrame, Task<string>> ReadText = ScreenText.ReadAsync;
        internal Action<string> SetClipboardText = SetText;
        internal Action<int> TextCopied;   // the number of lines copied by Copy text
        internal Func<Action, IDisposable> WatchEscape;   // calls its action when Esc is pressed, until disposed
        internal Action WaitForComposition = delegate
        {
            if (DwmFlush() != 0) throw new InvalidOperationException("The desktop composition did not finish.");
        };
        public bool Busy { get; private set; }
        internal bool ShortcutRegistered { get; private set; }

        [DllImport("dwmapi.dll")] static extern int DwmFlush();

        public CaptureCoordinator(Action<bool> captureVisibilityChanged) : this(captureVisibilityChanged, null, null) { }

        internal CaptureCoordinator(Action<bool> visibility, Func<uint, uint, bool> register, Action release)
        {
            if (visibility == null) throw new ArgumentNullException("visibility");
            this.visibility = visibility;
            if (register == null)
            {
                shortcut = new GlobalHotkey();
                shortcut.Pressed += Open;
                this.register = shortcut.Register;
                releaseShortcut = shortcut.Dispose;
            }
            else { this.register = register; releaseShortcut = release; }
            SelectRequest = SelectAsync;
            Capture = CaptureAsync;
            CreatePreview = r => new CapturePreviewWindow(r, keep: KeepOnShelf, pin: Pin == null ? (Action<CaptureFrame>)null : frame => Pin(frame, null));
            ShowWindow = w => w.Show();
            ShowError = text => MessageBox.Show(text, "Capture", MessageBoxButton.OK, MessageBoxImage.Information);
            WatchEscape = pressed =>
            {
                var escape = new GlobalHotkey();
                escape.Pressed += pressed;
                if (escape.Register(0, 0x1B)) return escape;
                escape.Dispose();   // another app has Esc: the session still sees it held down
                return null;
            };
        }

        // Esc cancels a scrolling capture. The session only sees Esc while it's held down, which misses a quick tap, so
        // for the capture's length Esc is a shortcut of Capsule's (and the page doesn't get it).
        IDisposable CancelOnEscape()
        {
            return WatchEscape(delegate { if (active != null) active.Cancel(); });
        }

        public bool RegisterShortcut(string text)
        {
            uint modifiers, key;
            if (disposed || !HotkeyText.TryParse(text, out modifiers, out key)) return false;
            if (register(modifiers, key)) { ShortcutRegistered = true; registeredText = HotkeyText.Format(modifiers, key); return true; }
            ShortcutRegistered = HotkeyText.TryParse(registeredText, out modifiers, out key) && register(modifiers, key);
            return false;
        }

        public async void Open()
        {
            if (disposed || Busy) return;
            Busy = true;
            var source = new CancellationTokenSource();
            active = source;
            CaptureResult result = null;
            try
            {
                TextOnly = false;
                QrOnly = false;
                PinOnly = false;
                suppressed = true;
                visibility(true);
                CaptureRequest request = await SelectRequest(source.Token);
                source.Token.ThrowIfCancellationRequested();
                using (request != null && request.Mode == CaptureMode.Scrolling ? CancelOnEscape() : null)
                    result = await Capture(request, source.Token);
                source.Token.ThrowIfCancellationRequested();
                RestoreVisibility();
                if (TextOnly) { await CopyText(result.Image); return; }
                if (PinOnly) { if (Pin != null) Pin(result.Image, request.Area); return; }
                if (QrOnly)
                {
                    CaptureFrame image = result.Image;
                    List<QrReader.Code> codes = await Task.Run(() => ReadQr(image));   // a big screen takes a moment
                    source.Token.ThrowIfCancellationRequested();
                    if (codes.Count == 0 && request != null && request.WholeScreen)
                    {
                        // Nothing on the whole screen: drag over the code instead.
                        result.Image.Dispose();
                        result = null;
                        suppressed = true;
                        visibility(true);
                        CaptureRequest area = await CaptureSelection.Open(CaptureMode.Screenshot, source.Token);
                        source.Token.ThrowIfCancellationRequested();
                        result = await Capture(area, source.Token);
                        source.Token.ThrowIfCancellationRequested();
                        RestoreVisibility();
                        CaptureFrame part = result.Image;
                        codes = await Task.Run(() => ReadQr(part));
                        source.Token.ThrowIfCancellationRequested();
                    }
                    if (codes.Count == 0) { ShowError("No QR code found there. Try dragging over just the code."); return; }
                    var contents = new List<QrContent>();
                    foreach (QrReader.Code c in codes) contents.Add(QrContent.From(c.Text));
                    if (ShowQr != null) ShowQr(contents);
                    return;
                }
                preview = CreatePreview(result);
                var closed = new TaskCompletionSource<bool>();
                preview.Closed += delegate { closed.TrySetResult(true); };
                preview.RetakeRequested += delegate { dispatcher.BeginInvoke(new Action(Open)); };
                ShowWindow(preview);
                await closed.Task;
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                // Never expose page content, native details, or private paths in an error; the log gets the kind only.
                Log.Info("capture: failed (" + e.GetType().Name + (e.TargetSite != null ? " in " + e.TargetSite.Name : "") + ")");
                RestoreVisibility();
                if (!disposed) ShowError("Capture could not finish. Try another area or use Screenshot.");
            }
            finally
            {
                if (preview != null) { preview.Close(); preview = null; }
                if (progress != null) { progress.Close(); progress = null; }
                if (chooser != null) { chooser.Close(); chooser = null; }
                if (result != null && result.Image != null) result.Image.Dispose();
                RestoreVisibility();
                if (active == source) { active = null; Busy = false; }
                source.Dispose();
            }
        }

        async Task<CaptureRequest> SelectAsync(CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            var choice = new TaskCompletionSource<CaptureMode>();
            chooser = new CaptureChooser();
            chooser.Chosen += mode => choice.TrySetResult(mode);
            chooser.Cancelled += delegate { choice.TrySetCanceled(); };
            using (cancel.Register(delegate { dispatcher.BeginInvoke(new Action(delegate { if (chooser != null) chooser.Close(); })); }))
            {
                ShowWindow(chooser);
                CaptureMode mode = await choice.Task;
                TextOnly = chooser != null && chooser.TextOnly;
                QrOnly = chooser != null && chooser.QrOnly;
                PinOnly = chooser != null && chooser.PinOnly;
                chooser = null;
                cancel.ThrowIfCancellationRequested();
                if (QrOnly)
                {
                    // The whole screen the pointer is on, with no dragging; Open falls back to a drag if nothing is found.
                    POINT cursor;
                    Native.GetCursorPos(out cursor);
                    MonitorInfo monitor = Native.MonitorAt(cursor);
                    if (monitor != null) return new CaptureRequest { Mode = CaptureMode.Screenshot, Area = monitor.Bounds, WholeScreen = true };
                }
                return await CaptureSelection.Open(mode, cancel);
            }
        }

        // Copy text: the area's text onto the clipboard, with no preview. The text itself is never logged or shown in an error.
        async Task CopyText(CaptureFrame image)
        {
            string text = await ReadText(image);
            if (disposed) return;
            if (text == null) ShowError(NoOcrLanguage);
            else if (text.Trim() == "") ShowError("No text found in that area.");
            else
            {
                SetClipboardText(text);
                if (TextCopied != null) TextCopied(text.Split((char)10).Length);
            }
        }

        // WPF's SetText throws when another app (or Capsule's own clipboard history, which reads every copy) has the
        // clipboard open at that moment; Windows Forms' version waits and tries again, up to a second.
        internal static void SetText(string text) { System.Windows.Forms.Clipboard.SetDataObject(text, true, 10, 100); }

        internal const string NoOcrLanguage = "Windows has no text recognition for your languages yet. In Settings > Time & language > " +
            "Language & region, open a language's options and add its Optical character recognition.";

        async Task<CaptureResult> CaptureAsync(CaptureRequest request, CancellationToken cancel)
        {
            var desktop = new CaptureDesktop();
            var session = new CaptureSession(desktop);
            if (request.Mode == CaptureMode.Scrolling)
            {
                progress = new CaptureProgressWindow();
                foreach (MonitorInfo monitor in Native.Monitors())
                    if (request.Area.Left >= monitor.Bounds.Left && request.Area.Top >= monitor.Bounds.Top &&
                        request.Area.Right <= monitor.Bounds.Right && request.Area.Bottom <= monitor.Bounds.Bottom)
                    { progress.Place(request.Area, monitor); break; }
                progress.StopRequested += session.Stop;
                progress.CancelRequested += delegate { if (active != null) active.Cancel(); };
                session.Progress += progress.Update;
                ShowWindow(progress);
            }
            CaptureProgressWindow display = progress;
            EventHandler closed = delegate { if (active != null) active.Cancel(); };
            if (display != null) display.Closed += closed;
            ConfigureReads(desktop, display, cancel, () => desktop.TargetValid(request) && !desktop.EscapePressed);
            try { return await Task.Run(() => session.RunAsync(request, cancel)); }
            finally
            {
                if (display != null)
                {
                    display.Closed -= closed;
                    session.Progress -= display.Update;
                    if (progress == display) progress = null;
                    display.Close();
                }
            }
        }

        internal void ConfigureReads(CaptureDesktop desktop, CaptureProgressWindow display, CancellationToken cancel, Func<bool> valid)
        {
            bool closed = false, ready = false;
            if (display != null) display.Closed += delegate { closed = true; };
            desktop.BeforeRead = delegate
            {
                ready = false;
                if (disposed) throw new OperationCanceledException();
                cancel.ThrowIfCancellationRequested();
                if (display != null && display.OverlapsSelection)
                {
                    dispatcher.Invoke(new Action(delegate { if (!closed) display.Hide(); }));
                    WaitForComposition();
                }
                cancel.ThrowIfCancellationRequested();
                if (disposed || closed || !valid()) throw new OperationCanceledException();
                ready = true;
            };
            desktop.AfterRead = delegate
            {
                if (display == null || !display.OverlapsSelection) return;
                dispatcher.Invoke(new Action(delegate
                {
                    if (ready && !disposed && !closed && !cancel.IsCancellationRequested) ShowWindow(display);
                }));
            };
        }

        void RestoreVisibility()
        {
            if (!suppressed) return;
            suppressed = false;
            visibility(false);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (active != null) active.Cancel();
            if (chooser != null) chooser.Close();
            if (progress != null) { progress.Close(); progress = null; }
            if (preview != null) preview.Close();
            RestoreVisibility();
            if (releaseShortcut != null) releaseShortcut();
            Busy = false;
        }
    }
}
