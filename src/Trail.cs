using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using WPath = System.Windows.Shapes.Path;

namespace AgentDock
{
    /// <summary>
    /// The onboarding "footprints" trail: a dotted path, 4 stops, the walking agent and the little
    /// feet it leaves behind. Stops grow on hover; finished stops are clickable (go back).
    /// </summary>
    public sealed class TrailView : Viewbox
    {
        const string D = "M44 70 C134 30 206 98 278 66 S408 32 480 62 S612 98 712 62";
        static readonly Point[] Nodes = { new Point(44, 70), new Point(278, 66), new Point(480, 62), new Point(712, 62) };

        readonly Canvas canvas = new Canvas { Width = 756, Height = 118 };
        readonly PathGeometry geo;
        readonly double[] stopFr = new double[4];
        readonly List<Tuple<double, FrameworkElement>> prints = new List<Tuple<double, FrameworkElement>>();
        readonly Ellipse[] stops = new Ellipse[4];
        readonly TextBlock[] labels = new TextBlock[4];
        readonly Image walker = new Image { Width = 48, Height = 72 };
        readonly ScaleTransform walkerFlip = new ScaleTransform(1, 1, 24, 0);
        double pos; int current; int token;
        public event Action<int> StopClicked;

        public TrailView()
        {
            Stretch = Stretch.Uniform; StretchDirection = StretchDirection.Both;
            Child = canvas;
            geo = PathGeometry.CreateFromGeometry(Geometry.Parse(D));
            canvas.Children.Add(new WPath { Data = geo, Stroke = Theme.Trail, StrokeThickness = 2.5, StrokeDashArray = new DoubleCollection { 0.4, 3.2 }, StrokeDashCap = PenLineCap.Round });

            for (int i = 0; i < 4; i++) stopFr[i] = Nearest(Nodes[i]);

            for (int i = 1; i < 28; i++)
            {
                double fr = i / 28.0;
                bool nearStop = false; foreach (var s in stopFr) if (Math.Abs(s - fr) < 0.028) nearStop = true;
                if (nearStop) continue;
                Point p, t; geo.GetPointAtFractionLength(fr, out p, out t);
                var g = new Canvas { Width = 0, Height = 0, Opacity = 0 };
                g.Children.Add(Foot(-4, -3)); g.Children.Add(Foot(5, 3));
                var tg = new TransformGroup(); var sc = new ScaleTransform(0.3, 0.3);
                tg.Children.Add(sc); tg.Children.Add(new RotateTransform(Math.Atan2(t.Y, t.X) * 180 / Math.PI)); tg.Children.Add(new TranslateTransform(p.X, p.Y));
                g.RenderTransform = tg; g.Tag = sc;
                canvas.Children.Add(g);
                prints.Add(Tuple.Create(fr, (FrameworkElement)g));
            }

            for (int i = 0; i < 4; i++)
            {
                Point p, t; geo.GetPointAtFractionLength(stopFr[i], out p, out t);
                var e = new Ellipse { Width = 38, Height = 15, Stroke = Theme.Trail, StrokeThickness = 2, Fill = Theme.Win, RenderTransformOrigin = new Point(.5, .5), RenderTransform = new ScaleTransform(1, 1) };
                Canvas.SetLeft(e, p.X - 19); Canvas.SetTop(e, p.Y - 3.5);
                var l = Ui.Text("", 15, FontWeights.Bold, Theme.Muted, Theme.Hand); l.TextWrapping = TextWrapping.NoWrap;
                l.RenderTransformOrigin = new Point(.5, 0); l.RenderTransform = new ScaleTransform(1, 1);
                Canvas.SetTop(l, p.Y + 16);
                var hit = new Border { Width = 110, Height = 62, Background = Brushes.Transparent, Cursor = Cursors.Hand };
                Canvas.SetLeft(hit, p.X - 55); Canvas.SetTop(hit, p.Y - 16);
                int idx = i; var se = e; var sl = l;
                hit.MouseEnter += delegate { Grow(se, sl, true); };
                hit.MouseLeave += delegate { Grow(se, sl, false); };
                hit.MouseLeftButtonUp += delegate { if (idx < current && StopClicked != null) StopClicked(idx); };
                stops[i] = e; labels[i] = l;
                canvas.Children.Add(e); canvas.Children.Add(l); canvas.Children.Add(hit);
            }

            walker.Source = Ui.Img("spy-walk.png");
            walker.RenderTransform = walkerFlip; walker.IsHitTestVisible = false;
            canvas.Children.Add(walker);
            Place(stopFr[0]);
        }

        static Ellipse Foot(double x, double y)
        {
            var e = new Ellipse { Width = 8.8, Height = 5.8, Fill = Theme.Accent, Opacity = .75 };
            Canvas.SetLeft(e, x - 4.4); Canvas.SetTop(e, y - 2.9); return e;
        }

        double Nearest(Point n)
        {
            double best = 0, bd = double.MaxValue;
            for (int i = 0; i <= 1000; i++)
            {
                Point p, t; geo.GetPointAtFractionLength(i / 1000.0, out p, out t);
                double d = (p - n).LengthSquared; if (d < bd) { bd = d; best = i / 1000.0; }
            }
            return best;
        }

        void Grow(Ellipse e, TextBlock l, bool on)
        {
            var es = (ScaleTransform)e.RenderTransform; var ls = (ScaleTransform)l.RenderTransform;
            double s = on ? 1.35 : 1, ts = on ? 1.18 : 1;
            Ui.Anim(es, ScaleTransform.ScaleXProperty, s, 260, Ui.Spring()); Ui.Anim(es, ScaleTransform.ScaleYProperty, s, 260, Ui.Spring());
            Ui.Anim(ls, ScaleTransform.ScaleXProperty, ts, 260, Ui.Spring()); Ui.Anim(ls, ScaleTransform.ScaleYProperty, ts, 260, Ui.Spring());
            e.StrokeThickness = on ? 3 : 2;
        }

        public void SetLabels(string[] names)
        {
            for (int i = 0; i < 4; i++)
            {
                labels[i].Text = names[i];
                labels[i].Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Point p, t; geo.GetPointAtFractionLength(stopFr[i], out p, out t);
                Canvas.SetLeft(labels[i], p.X - labels[i].DesiredSize.Width / 2);
            }
        }

        void Paint(bool finished)
        {
            for (int i = 0; i < 4; i++)
            {
                bool done = i < current || (finished && i == 3);
                stops[i].Stroke = finished && i == 3 ? Theme.Ok : (i <= current ? Theme.Accent : Theme.Trail);
                stops[i].Fill = i <= current ? new SolidColorBrush(Color.FromArgb(40, ((SolidColorBrush)Theme.Accent).Color.R, ((SolidColorBrush)Theme.Accent).Color.G, ((SolidColorBrush)Theme.Accent).Color.B)) : Theme.Win;
                labels[i].Foreground = i == current && !finished ? Theme.Ink : (done ? Theme.Accent : Theme.Muted);
            }
        }

        void Place(double fr)
        {
            pos = fr;
            Point p, t; geo.GetPointAtFractionLength(fr, out p, out t);
            Canvas.SetLeft(walker, p.X - 24); Canvas.SetTop(walker, p.Y - 76);
            foreach (var pr in prints)
            {
                bool on = pr.Item1 < fr - 0.012;
                if (on && pr.Item2.Opacity == 0)
                {
                    pr.Item2.Opacity = 1;
                    var sc = (ScaleTransform)pr.Item2.Tag;
                    Ui.Anim(sc, ScaleTransform.ScaleXProperty, 1, 280, Ui.Spring()); Ui.Anim(sc, ScaleTransform.ScaleYProperty, 1, 280, Ui.Spring());
                }
                else if (!on && pr.Item2.Opacity > 0) { pr.Item2.Opacity = 0; ((ScaleTransform)pr.Item2.Tag).ScaleX = .3; ((ScaleTransform)pr.Item2.Tag).ScaleY = .3; }
            }
        }

        /// <summary>Walk to stop n (or jump when animate is false). Cancels any walk in progress.</summary>
        public void GoTo(int n, bool animate, bool finished = false, Action done = null)
        {
            current = n; Paint(finished);
            double from = pos, to = stopFr[n];
            int my = ++token;
            if (!animate || Ui.Reduced) { Place(to); if (done != null) done(); return; }
            walkerFlip.ScaleX = to < from ? -1 : 1;
            var sw = Stopwatch.StartNew(); double dur = 1100;
            EventHandler tick = null;
            tick = delegate
            {
                if (my != token) { CompositionTarget.Rendering -= tick; return; }
                double k = Math.Min(1, sw.ElapsedMilliseconds / dur);
                double e = k < .5 ? 2 * k * k : 1 - Math.Pow(-2 * k + 2, 2) / 2;
                Place(from + (to - from) * e);
                Canvas.SetTop(walker, Canvas.GetTop(walker) - Math.Abs(Math.Sin(k * Math.PI * 6)) * 5 * (1 - k));
                if (k >= 1) { CompositionTarget.Rendering -= tick; walkerFlip.ScaleX = 1; if (done != null) done(); }
            };
            CompositionTarget.Rendering += tick;
        }
    }
}
