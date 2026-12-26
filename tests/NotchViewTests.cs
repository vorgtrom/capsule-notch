using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Capsule
{
    public static class NotchViewTests
    {
        // The slim capsule: a line along the screen edge, the rings faded, the same window size; and its setting saves.
        // Along the top: the rings side by side, the capsule as wide as they need and flush with the top.
        static void TopEdge()
        {
            var view = new NotchView { Animate = false };
            view.Update(new List<CellModel> { new CellModel { Provider = "claude" }, new CellModel { Provider = "codex" }, new CellModel { Provider = "calendar" } }, false, true);
            TestRunner.Check(view.Top && view.ViewSize.Height == NotchView.TopHeight && view.ViewSize.Width == 3 * NotchView.TopCellWidth + 2 * NotchView.Pad + 2 * NotchView.Shoulder, "three rings side by side");
            TestRunner.Check(view.CellCenter(1).X > view.CellCenter(0).X && view.CellCenter(1).Y == view.CellCenter(0).Y, "in a row");
            TestRunner.Eq(2, view.CellAt(new Point(view.CellCenter(2).X, 30)), "the pointer finds the third");
            Rect shape = view.Shape.Bounds;
            TestRunner.Check(Math.Abs(shape.Top) < 0.5 && Math.Abs(shape.Height - NotchView.TopHeight) < 0.5 && Math.Abs(shape.Width - view.ViewSize.Width) < 0.5, "its glass hangs from the top edge, across its width");
            view.SetSlim(true);
            TestRunner.Check(view.Shape.Bounds.Height <= NotchView.SlimWidth + 0.5 && Math.Abs(view.Shape.Bounds.Top) < 0.5, "slim, it's a line under the top edge");
        }

        // The hover card's neck meets the capsule: no rim across it, for either edge, and whole again without a card.
        static void RimOpensForTheCard()
        {
            var pen = new Pen(Brushes.Black, 1);
            foreach (bool left in new[] { false, true })
            {
                var view = new NotchView { Animate = false };
                view.Update(new List<CellModel> { new CellModel { Provider = "claude" }, new CellModel { Provider = "codex" } }, left);
                foreach (int ring in new[] { 0, 1 })
                {
                    double y = view.CellCenter(ring).Y;
                    var inner = new Point(left ? NotchView.PillWidth : 0, y);
                    TestRunner.Check(view.Rim.StrokeContains(pen, inner), "the rim runs past ring " + ring);
                    view.SetJoin(y);
                    TestRunner.Check(!view.Rim.StrokeContains(pen, inner), "and opens where its card meets it");
                    TestRunner.Check(view.Rim.StrokeContains(pen, new Point(inner.X, view.CellCenter(1 - ring).Y)), "only there");
                    view.SetJoin(double.NaN);
                }
            }
        }

        // Hidden rings don't spin or pulse, and do again as soon as they show, also when the work began while they were hidden.
        static void SlimStopsTheSpin()
        {
            var view = new NotchView();
            Func<string, List<CellModel>> cells = activity => new List<CellModel> { new CellModel { Provider = "claude", Activity = activity } };
            Func<bool> moving = () => view.CellParts.Cast<UIElement>().Any(e => e.HasAnimatedProperties || (e.RenderTransform != null && e.RenderTransform.HasAnimatedProperties));
            foreach (string activity in new[] { States.Working, States.Waiting })
            {
                view.Openness = 1;
                view.Update(cells(activity), false);
                TestRunner.Check(moving(), activity + ": the ring moves");
                view.Openness = 0.7;
                TestRunner.Check(moving(), activity + ": also while it fades");
                view.Openness = 0;
                TestRunner.Check(!moving(), activity + ": slim, nothing moves");
                view.Openness = 0.7;
                TestRunner.Check(moving(), activity + ": opening again, it moves");
                view.Update(cells(""), false);
                view.Openness = 0;
                view.Update(cells(activity), false);
                TestRunner.Check(!moving(), activity + ": begun while slim, nothing moves");
                view.Openness = 1;
                TestRunner.Check(moving(), activity + ": and it moves once open");
            }
        }

        static void SlimCapsule()
        {
            foreach (bool left in new[] { false, true })
            {
                var view = new NotchView { Animate = false };
                view.Update(new List<CellModel> { new CellModel { Provider = "claude" }, new CellModel { Provider = "codex" } }, left);
                Size full = view.ViewSize;
                TestRunner.Check(view.SetSlim(true) && !view.SetSlim(true), "slim once, and again changes nothing");
                Rect line = view.Shape.Bounds;
                TestRunner.Near(NotchView.SlimWidth, line.Width, "the slim capsule is a thin line");
                TestRunner.Near(left ? 0 : NotchView.PillWidth - NotchView.SlimWidth, line.X, "on the screen edge's side (" + (left ? "left" : "right") + ")");
                TestRunner.Near(NotchView.SlimLength, line.Height, "and a short one");
                TestRunner.Near(full.Height / 2, line.Y + line.Height / 2, "in the middle of the capsule's place");
                view.Measure(full);
                view.Arrange(new Rect(full));
                view.UpdateLayout();
                TestRunner.Check(VisualTreeHelper.HitTest(view, new Point(left ? 2 : NotchView.PillWidth - 2, NotchView.Shoulder + 3)) != null, "the pointer finds it all along that place, not just on the line");
                TestRunner.Check(VisualTreeHelper.HitTest(view, new Point(NotchView.PillWidth / 2, full.Height / 2)) == null, "but not beside it");
                view.Openness = 0.5;
                Rect half = view.Shape.Bounds;
                TestRunner.Check(half.Width > NotchView.SlimWidth && half.Width < NotchView.PillWidth && half.Height > line.Height && half.Height < full.Height, "halfway it is between the two");
                TestRunner.Near(left ? 0 : NotchView.PillWidth, left ? half.Left : half.Right, "and still on the screen edge");
                view.Openness = 0;
                TestRunner.Check(view.ViewSize == full, "the window keeps its size, so the pointer finds the full capsule there");
                var layer = (UIElement)VisualTreeHelper.GetParent(view.CellParts[0]);
                TestRunner.Near(0, layer.Opacity, "its rings are hidden");
                view.SetSlim(false);
                TestRunner.Near(NotchView.PillWidth, view.Shape.Bounds.Width, "full again");
                TestRunner.Near(1, layer.Opacity, "with its rings");
            }
            string file = System.IO.Path.Combine(TestRunner.NewTempDir(), "config.json");
            System.IO.File.WriteAllText(file, "{}");
            TestRunner.Check(!Config.Load(file).SlimCapsule, "the slim capsule is off unless turned on");
            var c = new Config { SlimCapsule = true };
            TestRunner.Check(c.Save(file) && Config.Load(file).SlimCapsule, "the slim capsule setting saves");
        }

        public static void Run()
        {
            LogosParse();
            SlimCapsule();
            SlimStopsTheSpin();
            RimOpensForTheCard();
            TopEdge();
            SizesFollowTheCellCount();
            FindsTheCellUnderAPoint();
            PillIsMirroredForTheLeftEdge();
            ArcsCoverTheRightFraction();
            CellsDescribeReadings();
            RingPartsShareOneCircle();
        }

        static void LogosParse()
        {
            TestRunner.Check(Logos.Claude.Bounds.Width > 20 && Logos.Claude.Bounds.Width <= 24.01, "the Claude mark fills its 24-unit box");
            TestRunner.Check(Logos.OpenAI.Bounds.Height > 20, "the OpenAI mark parses");
            TestRunner.Check(Logos.Higgsfield.IsFrozen && Logos.Higgsfield.Bounds.Width == 20 && Logos.Higgsfield.Bounds.Height > 18, "the official Higgsfield mark parses and is frozen");
            TestRunner.Check(Logos.For("codex") == Logos.OpenAI && Logos.For("claude") == Logos.Claude && Logos.For("higgsfield") == Logos.Higgsfield, "marks by provider");
        }

        static void SizesFollowTheCellCount()
        {
            TestRunner.Near(2 * 76 + 2 * 10 + 2 * 18, NotchView.HeightFor(2), "two cells");
            TestRunner.Near(76 + 20 + 36, NotchView.HeightFor(1), "one cell");
        }

        static void FindsTheCellUnderAPoint()
        {
            var view = new NotchView();
            view.Update(new List<CellModel> { new CellModel { Provider = "claude" }, new CellModel { Provider = "codex" } }, false);
            TestRunner.Eq(-1, view.CellAt(new Point(28, 5)), "a shoulder is not a cell");
            TestRunner.Eq(0, view.CellAt(new Point(28, 18 + 10 + 30)), "first cell");
            TestRunner.Eq(1, view.CellAt(new Point(28, 18 + 10 + 76 + 30)), "second cell");
            TestRunner.Eq(-1, view.CellAt(new Point(28, 18 + 10 + 2 * 76 + 5)), "below the cells");
            TestRunner.Near(NotchView.HeightFor(2), view.ViewSize.Height, "view size");
        }

        static void PillIsMirroredForTheLeftEdge()
        {
            Geometry right = NotchView.PillGeometry(2, false);
            Geometry left = NotchView.PillGeometry(2, true);
            TestRunner.Near(0, right.Bounds.Left, "the right-edge pill starts at 0");
            TestRunner.Near(56, right.Bounds.Right, "and reaches the screen edge");
            TestRunner.Near(NotchView.HeightFor(2), right.Bounds.Height, "full height, shoulders included");
            // Both pills have the same bounds, so check the side the top shoulder is on: it meets the screen edge.
            TestRunner.Check(right.FillContains(new Point(55.5, 8)) && !right.FillContains(new Point(0.5, 8)), "the right-edge pill's shoulder is on the right");
            TestRunner.Check(left.FillContains(new Point(0.5, 8)) && !left.FillContains(new Point(55.5, 8)), "the left-edge pill's shoulder is on the left");
        }

        static void ArcsCoverTheRightFraction()
        {
            var center = new Point(28, 48);
            Rect half = NotchView.ArcGeometry(center, 18, 0.5).Bounds;
            TestRunner.Near(28, half.Left, "a half arc covers the right side only");
            TestRunner.Near(46, half.Right, "and reaches the circle's right edge");
            TestRunner.Check(NotchView.ArcGeometry(center, 18, 1.0) is EllipseGeometry, "a full circle at 100%");
        }

        static void CellsDescribeReadings()
        {
            long now = 1790690940000;
            var r = new Reading { Provider = "claude", Status = "ok", HeadlineId = "five_hour", DataAtMs = now };
            r.Windows.Add(new LimitWindow { Id = "five_hour", Used = 73 });
            CellModel c = NotchView.CellFor(r, States.Working, now);
            TestRunner.Eq("73%", c.Text, "text");
            TestRunner.Eq(Palette.Red, c.ArcColor, "colour");
            TestRunner.Check(c.ShowArc, "arc shown");
            TestRunner.Eq(States.Working, c.Activity, "activity kept for Claude");
            Reading codex = r.Clone();
            codex.Provider = "codex";
            TestRunner.Eq(States.Working, NotchView.CellFor(codex, States.Working, now).Activity, "Codex's ring spins while Codex works");
            TestRunner.Eq(States.Waiting, NotchView.CellFor(codex, States.Waiting, now).Activity, "and pulses while Capsule holds a Codex request");
            CellModel signIn = NotchView.CellFor(new Reading { Provider = "claude", Status = "signin" }, null, now);
            TestRunner.Check(signIn.SignIn && signIn.Text == "Sign in" && !signIn.ShowArc, "sign in");
            r.Windows[0].Used = 21;
            TestRunner.Eq(Palette.Green, NotchView.CellFor(r, null, now).ArcColor, "green under 50%");
            r.Windows[0].Used = 55;
            TestRunner.Eq(Palette.Yellow, NotchView.CellFor(r, null, now).ArcColor, "yellow from 50%");
            Reading stale = r.Clone();
            stale.LastCheckFailed = true;
            stale.DataAtMs = now - 11 * 60 * 1000;
            TestRunner.Check(NotchView.CellFor(stale, null, now).Dimmed, "kept numbers dim after 10 minutes");
            stale.FromLogs = true;
            TestRunner.Check(NotchView.CellFor(stale, null, now).Dimmed, "old numbers from logs are dimmed");
            CellModel error = NotchView.CellFor(new Reading { Provider = "claude", Status = "error" }, null, now);
            TestRunner.Check(error.Text == "–" && !error.ShowArc, "no numbers: a dash and no arc");
        }

        static void RingPartsShareOneCircle()
        {
            var view = new NotchView { Animate = false };
            view.Update(new List<CellModel> { new CellModel { Provider = "claude", ShowArc = true, Used = 50, ArcColor = Palette.Green, Activity = States.Waiting } }, false);
            int arcAt = -1, pulseAt = -1, ellipses = 0;
            for (int i = 0; i < view.CellParts.Count; i++)
            {
                var shape = view.CellParts[i] as System.Windows.Shapes.Shape;
                if (shape == null || shape.StrokeThickness != NotchView.RingStroke) continue;
                if (shape is System.Windows.Shapes.Ellipse)
                {
                    ellipses++;
                    // An Ellipse strokes inside its bounds, so it must span the ring's full size to match the arc.
                    TestRunner.Near(NotchView.Ring, shape.Width, "the track and pulse span the whole ring");
                    if (((SolidColorBrush)shape.Stroke).Color == NotchView.Brush(Palette.Amber).Color) pulseAt = i;
                }
                else arcAt = i;
            }
            TestRunner.Eq(2, ellipses, "a track and a pulse");
            TestRunner.Check(arcAt >= 0 && pulseAt > arcAt, "the waiting pulse is drawn over the arc");
        }
    }
}
