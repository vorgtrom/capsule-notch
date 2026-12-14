using System;

namespace Capsule
{
    // Pixel arithmetic for placing the notch and the card. Pure, so it is tested without windows.
    public static class Layout
    {
        // The notch sits flush with the work area's left or right side, centred at fraction y of its height,
        // and never runs off the top or bottom.
        public static RECT NotchRect(RECT work, bool leftEdge, double y, int width, int height)
        {
            var r = new RECT();
            r.Left = leftEdge ? work.Left : work.Right - width;
            r.Right = r.Left + width;
            int centre = work.Top + (int)Math.Round(Math.Max(0, Math.Min(1, y)) * work.Height);
            r.Top = Math.Max(work.Top, Math.Min(work.Bottom - height, centre - height / 2));
            r.Bottom = r.Top + height;
            return r;
        }

        // Along the top: the notch flush with the work area's top, centred at fraction x of its width, kept on screen.
        public static RECT NotchRectTop(RECT work, double x, int width, int height)
        {
            var r = new RECT();
            int centre = work.Left + (int)Math.Round(Math.Max(0, Math.Min(1, x)) * work.Width);
            r.Left = Math.Max(work.Left, Math.Min(work.Right - width, centre - width / 2));
            r.Right = r.Left + width;
            r.Top = work.Top;
            r.Bottom = r.Top + height;
            return r;
        }

        // After a drag: the edge the notch's centre is nearest, "left", "right" or "top".
        public static string SnapEdge(RECT window, RECT work)
        {
            double cx = (window.Left + window.Right) / 2.0, cy = (window.Top + window.Bottom) / 2.0;
            double left = cx - work.Left, right = work.Right - cx, top = cy - work.Top;
            if (top < left && top < right) return "top";
            return left < right ? "left" : "right";
        }

        // After a drag to the top: the notch's centre as a fraction of the work area's width.
        public static double SnapX(RECT window, RECT work)
        {
            if (work.Width <= 0) return 0.5;
            double x = ((window.Left + window.Right) / 2.0 - work.Left) / work.Width;
            return Math.Max(0, Math.Min(1, x));
        }

        // Below a notch on the top edge: centred under the given span (a ring, or the capsule), kept on screen.
        public static RECT Below(RECT over, RECT work, int width, int height, int gap)
        {
            var r = new RECT();
            int centre = (over.Left + over.Right) / 2;
            r.Left = Math.Max(work.Left, Math.Min(work.Right - width, centre - width / 2));
            r.Right = r.Left + width;
            r.Top = Math.Min(work.Bottom - height, over.Bottom + gap);
            r.Bottom = r.Top + height;
            return r;
        }

        // After a drag: whether the notch's centre is nearer the left side.
        public static bool SnapLeft(RECT window, RECT work)
        {
            return (window.Left + window.Right) / 2 < (work.Left + work.Right) / 2;
        }

        // After a drag: the notch's centre as a fraction of the work area's height.
        public static double SnapY(RECT window, RECT work)
        {
            if (work.Height <= 0) return 0.5;
            double y = ((window.Top + window.Bottom) / 2.0 - work.Top) / work.Height;
            return Math.Max(0, Math.Min(1, y));
        }

        // The panel beside the capsule, on the screen side, vertically centred on it and kept fully on screen.
        public static RECT PanelRect(RECT capsule, bool leftEdge, RECT work, int width, int height, int gap)
        {
            var r = new RECT();
            int left = leftEdge ? capsule.Right + gap : capsule.Left - gap - width;
            r.Left = Math.Max(work.Left, Math.Min(work.Right - width, left));
            r.Right = r.Left + width;
            int middle = (capsule.Top + capsule.Bottom) / 2;
            r.Top = Math.Max(work.Top, Math.Min(work.Bottom - height, middle - height / 2));
            r.Bottom = r.Top + height;
            return r;
        }

        // The panel rect r moved to start at top, as far as it fits in the work area.
        public static RECT KeepTop(RECT r, int top, RECT work)
        {
            int height = r.Bottom - r.Top;
            var moved = r;
            moved.Top = Math.Max(work.Top, Math.Min(work.Bottom - height, top));
            moved.Bottom = moved.Top + height;
            return moved;
        }

        // r grown by n pixels on every side: a window with room around its content for a shadow.
        public static RECT Inflate(RECT r, int n)
        {
            var grown = new RECT();
            grown.Left = r.Left - n;
            grown.Top = r.Top - n;
            grown.Right = r.Right + n;
            grown.Bottom = r.Bottom + n;
            return grown;
        }

        // The card beside a cell, on the screen side, vertically centred on it and kept on screen.
        // pointerY: where the card's pointer should sit, in pixels from the card's top.
        public static RECT CardRect(RECT cell, bool leftEdge, RECT work, int width, int height, int gap, out int pointerY)
        {
            var r = new RECT();
            r.Left = leftEdge ? cell.Right + gap : cell.Left - gap - width;
            r.Right = r.Left + width;
            int middle = (cell.Top + cell.Bottom) / 2;
            r.Top = Math.Max(work.Top, Math.Min(work.Bottom - height, middle - height / 2));
            r.Bottom = r.Top + height;
            pointerY = middle - r.Top;
            return r;
        }
    }
}
