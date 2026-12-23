using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Vec2 = System.Numerics.Vector2;

namespace Capsule
{
    // The full panel (spec §2), beside the capsule on the screen side. Unlike the capsule it takes keyboard focus, so
    // the Ideas box can be typed in. It grows out of the capsule and shrinks back into it; Esc or clicking elsewhere closes it.
    public sealed class PanelWindow : Window
    {
        public const int OpenMs = 200, CloseMs = 150;
        const double StartScale = 0.2;   // its size where it grows from and shrinks into
        const int DragGapMs = 150;

        readonly PanelView view;
        readonly ScaleTransform zoom = new ScaleTransform();
        readonly TranslateTransform shift = new TranslateTransform();
        readonly DispatcherTimer hideLater;
        readonly DispatcherTimer fileDragLeave;
        GlassLayer glass;   // the live blur below the panel; null when the theme is solid
        IntPtr hwnd;
        RECT capsule, body;
        bool leftEdge, top;
        MonitorInfo monitor;
        bool closing;
        bool fileDragIn, openedForFileDrag;

        public PanelWindow() : this(new SystemVolume()) { }

        internal PanelWindow(ISystemVolume systemVolume)
        {
            view = new PanelView(systemVolume);
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            Title = "Capsule";
            view.HorizontalAlignment = HorizontalAlignment.Left;
            view.VerticalAlignment = VerticalAlignment.Top;
            view.RenderTransform = CardMotion.ContentTransform(zoom, shift);
            view.Resized += delegate
            {
                if (!IsOpen) return;
                Place();
            };
            // Content that sizes itself after the switch (a clipboard picture, the artwork) fits the window at once,
            // instead of at the next refresh.
            view.SizeChanged += delegate { if (IsOpen) Place(); };
            Content = view;
            AllowDrop = true;
            PreviewDragEnter += OnFileDragOver;
            PreviewDragOver += OnFileDragOver;
            PreviewDragLeave += delegate { FileDragLeft(); };
            PreviewDrop += OnFileDrop;
            fileDragLeave = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(DragGapMs) };
            fileDragLeave.Tick += delegate
            {
                POINT cursor;
                if (Native.GetCursorPos(out cursor) && InFileDragGap(cursor, capsule, body, leftEdge, top) &&
                    (Native.KeyPressed(0x01) || Native.KeyPressed(0x02)) && !Native.KeyPressed(0x1B)) return;
                FinishFileDrag(false);
            };
            SourceInitialized += delegate
            {
                hwnd = new WindowInteropHelper(this).Handle;
                Native.AddExStyle(hwnd, Native.WS_EX_TOOLWINDOW);   // out of Alt-Tab and the taskbar, yet it can take focus
            };
            PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (fileDragIn && e.Key == Key.Escape)
                {
                    FinishFileDrag(false);
                    e.Handled = true;
                    return;
                }
                if (fileDragIn || view.ShelfTile.Dragging) return;
                // The month's keys first: Esc there cancels its form before it closes the panel.
                if (view.ShowingMonth && view.Month.HandleKey(e.Key, Keyboard.FocusedElement as DependencyObject))
                {
                    e.Handled = true;
                    return;
                }
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                if (view.ShowingUsage) view.ShowBoard();   // Esc on the Usage page goes back to the tiles
                else Dismiss();
            };
            Deactivated += delegate
            {
                if (!fileDragIn && !view.ShelfTile.Dragging && !view.KeepOpenOnDeactivate) Dismiss();
            };
            view.ShelfTile.DragCompleted += delegate
            {
                if (!IsActive && !view.KeepOpenOnDeactivate) Dismiss();
            };
            // Alt+F4, or any other close request, only dismisses: a WPF window that has been closed can never be shown again.
            // WPF ignores Cancel when Windows is shutting down or the session is ending, so the app still exits then; but a
            // panel.Close() of our own on the way out would be cancelled here without a word.
            Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e) { e.Cancel = true; Dismiss(); };
            IsVisibleChanged += delegate
            {
                if (!IsVisible) FinishFileDrag(false);
                if (glass == null) return;
                if (!IsVisible)
                {
                    glass.Hide();
                    return;
                }
                glass.Show();
                Native.KeepPairOnTop(hwnd, glass.Handle);
            };
            hideLater = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(CloseMs) };
            hideLater.Tick += delegate
            {
                hideLater.Stop();
                if (!closing) return;   // opened again meanwhile: a tick that was already queued when Open stopped the timer mustn't hide it
                Hide();
                closing = false;
                view.ShowBoard();   // the settings, and a secret typed into them but not saved, don't wait hidden for the next open
                view.SelectTab(PanelView.HomeTab);   // the month isn't kept read for a hidden Calendar tab
            };
        }

        public PanelView View { get { return view; } }
        public IntPtr Handle { get { return hwnd; } }
        public bool IsOpen { get { return IsVisible && !closing; } }
        public bool OpenedByShortcut { get; private set; }   // the last open came from the global shortcut
        IntPtr GlassHandle { get { return glass != null ? glass.Handle : IntPtr.Zero; } }
        // Where the panel grows from and shrinks to, in window pixels: the middle of the capsule's inner edge, or the
        // panel's nearest point to it when it opened higher or lower. Outside the window, its edge would be cut off.
        Point AnchorPx
        {
            get
            {
                int margin = (int)Math.Round(PanelView.ShadowMargin * monitor.Scale);
                return Within(CardMotion.AnchorPx(Layout.Inflate(body, margin), capsule, leftEdge, top), margin, body.Width, body.Height, top);
            }
        }

        // The anchor kept beside a width x height panel that sits `margin` inside its window.
        internal static Point Within(Point anchor, int margin, int width, int height, bool top)
        {
            if (top) anchor.X = Math.Max(margin, Math.Min(margin + width, anchor.X));
            else anchor.Y = Math.Max(margin, Math.Min(margin + height, anchor.Y));
            return anchor;
        }

        // Live blur below the panel on or off. False when it was asked for but couldn't be made.
        public bool SetGlass(bool on)
        {
            if (on && glass == null)
            {
                glass = GlassLayer.Create();
                if (glass == null) return false;
                if (IsVisible)
                {
                    Place();
                    if (glass.Broken)   // its shape failed: no blur here, and the caller falls back to solid glass
                    {
                        glass.Dispose();
                        glass = null;
                        return false;
                    }
                    PoseGlass();
                    glass.Show();
                }
            }
            if (!on && glass != null)
            {
                glass.Dispose();
                glass = null;
            }
            return true;
        }

        // Opens beside the capsule (its window rect in physical pixels), or brings an open panel to the front.
        public void Open(PanelModel model, RECT capsuleRect, bool left, MonitorInfo on, bool byShortcut, bool forFileDrag = false, bool onTop = false)
        {
            if (on == null) return;
            bool wasClosing = closing;
            if (closing)
            {
                hideLater.Stop();
                closing = false;
            }
            capsule = capsuleRect;
            leftEdge = left;
            top = onTop;
            monitor = on;
            OpenedByShortcut = byShortcut;
            bool appearing = !IsVisible;
            new WindowInteropHelper(this).EnsureHandle();
            if (appearing || wasClosing || byShortcut) view.ShowBoard();   // it always opens on the tiles: also when turned round mid-close, and by the shortcut with the settings showing
            view.Update(model);
            view.ShelfTile.Refresh();
            if (appearing || wasClosing) view.SelectStartTab();
            if (!byShortcut && !forFileDrag) view.ScrollBoardToTop();
            Place();
            if (appearing)
            {
                PoseAt(0, StartScale, new Vector());   // small and transparent at the capsule, to grow from there
                view.FadePages(0, 0, false);
                ShowActivated = !forFileDrag;
                try { Show(); }
                finally { ShowActivated = true; }
                Place();   // as with the card: showing on a monitor with other scaling can resize the window
                Animate(true);
            }
            else if (wasClosing)
            {
                if (view.Music.IsVisible)
                {
                    view.Music.RefreshVolume();
                    Place();
                }
                Animate(true);   // opened again during the close: turn round from wherever it has got to
            }
            if (forFileDrag) view.RevealShelf();
            else Activate();
            if (byShortcut) view.FocusIdeas();
        }

        internal bool BeginFileDragAtNotch()
        {
            if (view.ShelfTile.Dragging) return false;
            fileDragLeave.Stop();
            if (fileDragIn) return false;
            fileDragIn = true;
            openedForFileDrag = !IsOpen;
            return openedForFileDrag;
        }

        internal void FileDragLeft()
        {
            view.ShelfTile.SetDropTarget(false);
            if (fileDragIn) fileDragLeave.Start();
        }

        // Explorer crosses an actual gap between the two windows.
        internal static bool InFileDragGap(POINT cursor, RECT capsule, RECT panel, bool left, bool top = false)
        {
            if (top)
                return cursor.Y >= capsule.Bottom && cursor.Y < panel.Top &&
                    cursor.X >= Math.Max(capsule.Left, panel.Left) && cursor.X < Math.Min(capsule.Right, panel.Right);
            int near = left ? capsule.Right : panel.Right, far = left ? panel.Left : capsule.Left;
            return cursor.X >= near && cursor.X < far &&
                cursor.Y >= Math.Max(capsule.Top, panel.Top) && cursor.Y < Math.Min(capsule.Bottom, panel.Bottom);
        }

        void OnFileDragOver(object sender, DragEventArgs e)
        {
            bool files = ShelfView.HasFiles(e.Data);
            bool canCopy = files && !view.ShelfTile.Dragging && (e.AllowedEffects & DragDropEffects.Copy) != 0;
            bool onShelf = canCopy && view.ShelfTile.IsTarget(e.OriginalSource as DependencyObject);
            view.ShelfTile.SetDropTarget(onShelf);
            if (!files) return;
            e.Handled = true;
            e.Effects = onShelf ? DragDropEffects.Copy : DragDropEffects.None;
            if (!canCopy) return;
            fileDragIn = true;
            fileDragLeave.Stop();
        }

        void OnFileDrop(object sender, DragEventArgs e)
        {
            view.ShelfTile.SetDropTarget(false);
            if (!ShelfView.HasFiles(e.Data)) return;
            e.Handled = true;
            e.Effects = DragDropEffects.None;
            if (view.ShelfTile.Dragging) return;
            bool onShelf = (e.AllowedEffects & DragDropEffects.Copy) != 0 &&
                view.ShelfTile.IsTarget(e.OriginalSource as DependencyObject);
            if (onShelf && view.ShelfTile.Receive(e.Data)) e.Effects = DragDropEffects.Copy;
            FinishFileDrag(onShelf);
        }

        void FinishFileDrag(bool droppedOnShelf)
        {
            view.ShelfTile.SetDropTarget(false);
            fileDragLeave.Stop();
            if (!fileDragIn) return;
            bool autoOpened = openedForFileDrag;
            fileDragIn = openedForFileDrag = false;
            if (autoOpened && !droppedOnShelf) Dismiss();
            if (autoOpened && droppedOnShelf)
                Dispatcher.BeginInvoke(new Action(delegate { if (IsOpen && !fileDragIn && !view.ShelfTile.Dragging) Activate(); }));
        }

        // New content while open: the panel resizes to fit.
        public void Refresh(PanelModel model)
        {
            if (!IsOpen) return;
            view.Update(model);
            Place();
        }

        public void RefreshMusic(MusicSnapshot model)
        {
            if (!IsOpen) return;
            view.UpdateMusic(model);
            if (view.Music.IsVisible) view.Music.RefreshVolume();
            Place();
        }

        // The theme changed: recolour, and redraw if open.
        public void Restyle(PanelModel model)
        {
            view.Restyle();
            if (IsOpen) Refresh(model);
        }

        public void Dismiss()
        {
            if (!IsVisible || closing) return;
            closing = true;
            Animate(false);
            hideLater.Start();
        }

        // Sizes the window to the view and puts it beside the capsule, the glass right below it.
        void Place()
        {
            if (monitor == null || hwnd == IntPtr.Zero) return;
            double scale = monitor.Scale;
            view.ConstrainHeight(monitor.Work.Height / scale);
            view.Relayout();
            int width = (int)Math.Ceiling((view.DesiredSize.Width - 2 * PanelView.ShadowMargin) * scale);
            int height = (int)Math.Ceiling((view.DesiredSize.Height - 2 * PanelView.ShadowMargin) * scale);
            int oldTop = body.Top;
            bool keepTop = IsVisible && body.Bottom > body.Top;
            body = top ? Layout.Below(capsule, monitor.Work, width, height, (int)Math.Round(8 * scale))
                : Layout.PanelRect(capsule, leftEdge, monitor.Work, width, height, (int)Math.Round(8 * scale));
            // Already open: the header stays where it is when the content changes (another tab, a longer list), so the
            // tab icons don't move from under the pointer. It moves up only as far as a taller page needs to fit.
            if (keepTop) body = Layout.KeepTop(body, oldTop, monitor.Work);
            RECT r = Layout.Inflate(body, (int)Math.Round(PanelView.ShadowMargin * scale));
            Native.MovePair(hwnd, GlassHandle, r.Left, r.Top, r.Width, r.Height);
            if (glass != null)
            {
                // The outline is the panel's own; in the window it sits inside the room for the shadow.
                Geometry shape = view.Outline.CloneCurrentValue();
                shape.Transform = new TranslateTransform(PanelView.ShadowMargin, PanelView.ShadowMargin);
                glass.SetShape(shape, scale, r.Width, r.Height);
            }
            // Resized while it grows (a file dragged in shows the shelf alone): it carries on from its new place at once.
            // Gliding there from the old one would take it past its window's edge, which cuts it off.
            if (IsOpen && zoom.ScaleX < 1 && Moved(CardMotion.ToView(AnchorPx, scale, PanelView.ShadowMargin)))
            {
                PoseAt(view.Opacity, zoom.ScaleX, new Vector());
                Animate(true);
            }
        }

        // Content and blur in a pose at once, scaled about the capsule's inner edge (as HoverCard.PoseAt).
        void PoseAt(double opacity, double size, Vector offset)
        {
            CardMotion.Pose(view, zoom, shift, opacity, size, CardMotion.ToView(AnchorPx, monitor.Scale, PanelView.ShadowMargin), offset);
            PoseGlass();
        }

        // The blur where the content is now.
        void PoseGlass()
        {
            if (glass == null || monitor == null) return;
            double scale = monitor.Scale;
            glass.Pose((float)view.Opacity, (float)zoom.ScaleX, new Vec2((float)((zoom.CenterX + PanelView.ShadowMargin) * scale), (float)((zoom.CenterY + PanelView.ShadowMargin) * scale)),
                new Vec2((float)(shift.X * scale), (float)(shift.Y * scale)));
        }

        bool Moved(Point centre) { return Math.Abs(zoom.CenterX - centre.X) > 0.01 || Math.Abs(zoom.CenterY - centre.Y) > 0.01; }

        // Grows out of the capsule, or shrinks back into it. It only says where to end up, so a second click halfway
        // turns it round from where it is. At once while Windows' Animation effects are off.
        void Animate(bool appear)
        {
            if (monitor == null) return;   // never opened: nothing to move
            Point centre = CardMotion.ToView(AnchorPx, monitor.Scale, PanelView.ShadowMargin);
            if (Moved(centre))
                PoseAt(view.Opacity, zoom.ScaleX, CardMotion.Reanchor(new Point(zoom.CenterX, zoom.CenterY), centre, zoom.ScaleX, new Vector(shift.X, shift.Y)));
            int ms = CardMotion.Duration(appear ? OpenMs : CloseMs, SystemParameters.ClientAreaAnimation);
            double size = appear ? 1 : StartScale;
            if (ms <= 0) PoseAt(appear ? 1 : 0, size, new Vector());
            else
            {
                CardMotion.MoveContent(view, zoom, shift, appear ? 1 : 0, size, ms);
                if (glass != null)
                {
                    glass.Animate(appear, 0f, ms);
                    glass.AnimateScale((float)size, ms);
                }
            }
            view.FadePages(appear ? 1 : 0, ms, appear);
        }
    }
}
