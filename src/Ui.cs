using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace AgentDock
{
    /// <summary>Palette and type from the approved prototypes, light/dark from the Windows app theme.</summary>
    public static class Theme
    {
        public static bool Dark;
        public static SolidColorBrush Win, Paper, Line, Ink, Muted, Soft, Card, Accent, OnAccent, Trail, Pen, Ok, Warn, Dot, Task;
        public static readonly FontFamily Display = new FontFamily("Inter, Segoe UI Variable Display, Segoe UI");
        public static readonly FontFamily Body = new FontFamily("Inter, Segoe UI Variable Text, Segoe UI");
        public static readonly FontFamily Hand = new FontFamily("Inter, Segoe UI Variable Display, Segoe UI"); // was Ink Free; clean look
        public static readonly FontFamily Mono = new FontFamily("Cascadia Mono, Consolas");

        public static SolidColorBrush B(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex); b.Freeze(); return b; }
        public static Color C(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }

        public static void Init()
        {
            Dark = false;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    var v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    Dark = v is int && (int)v == 0;
                }
            }
            catch { }
            // AGENTDOCK_THEME=light|dark forces a theme (screenshots, testing).
            var force = Environment.GetEnvironmentVariable("AGENTDOCK_THEME");
            if (force == "light") Dark = false; else if (force == "dark") Dark = true;
            // Clean, neutral palette: soft grays, thin hairlines, one accent. "Pen" (selection
            // outlines) is a quiet gray instead of ink black.
            if (Dark)
            {
                Win = B("#17171a"); Paper = B("#1b1b1e"); Line = B("#2c2c31"); Ink = B("#ececee"); Muted = B("#9b9ba1"); Soft = B("#232327");
                Card = B("#1f1f23"); Accent = B("#6f9bff"); OnAccent = B("#0b1020"); Trail = B("#3a3a40"); Pen = B("#4a4a52"); Ok = B("#3fbf7f");
                Warn = B("#e0a84a"); Dot = B("#1f1f23"); Task = B("#0b0b0d");
            }
            else
            {
                Win = B("#ffffff"); Paper = B("#fafafa"); Line = B("#ececec"); Ink = B("#1d1d1f"); Muted = B("#6e6e73"); Soft = B("#f5f5f7");
                Card = B("#ffffff"); Accent = B("#3a6ff0"); OnAccent = B("#ffffff"); Trail = B("#d6d6da"); Pen = B("#c9c9ce"); Ok = B("#1f9d55");
                Warn = B("#b7791f"); Dot = B("#f2f2f4"); Task = B("#17181c");
            }
            if (!scalingSet)
            {
                // WPF scales bitmaps with a cheap filter by default; the mascot art looked soft.
                RenderOptions.BitmapScalingModeProperty.OverrideMetadata(typeof(Image), new FrameworkPropertyMetadata(BitmapScalingMode.HighQuality));
                // Slim, rounded scrollbar instead of the classic (white, even in dark mode) one.
                var thumb = Dark ? "#55FFFFFF" : "#40000000";
                var style = (Style)XamlReader.Parse(
                    "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ScrollBar'>" +
                    "<Setter Property='Width' Value='10'/><Setter Property='MinWidth' Value='10'/>" +
                    "<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>" +
                    "<Track Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>" +
                    "<Border CornerRadius='3' Background='" + thumb + "' Margin='3,2,3,2'/>" +
                    "</ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track>" +
                    "</ControlTemplate></Setter.Value></Setter></Style>");
                FrameworkElement.StyleProperty.OverrideMetadata(typeof(System.Windows.Controls.Primitives.ScrollBar), new FrameworkPropertyMetadata(style));
                scalingSet = true;
            }
        }
        static bool scalingSet;

        /// <summary>Soft elevation used for floating windows and cards (replaces the hard pen shadow).</summary>
        public static System.Windows.Media.Effects.DropShadowEffect Elevation(double blur = 28, double opacity = 0.18)
        {
            return new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = blur, ShadowDepth = 6, Direction = 270, Opacity = Dark ? opacity * 2 : opacity, Color = Colors.Black };
        }

        /// <summary>Dotted "paper" background used behind the agent.</summary>
        public static Brush PaperDots()
        {
            var g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(Paper, null, new RectangleGeometry(new Rect(0, 0, 18, 18))));
            g.Children.Add(new GeometryDrawing(Dot, null, new EllipseGeometry(new Point(9, 9), 1.2, 1.2)));
            var b = new DrawingBrush(g) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 18, 18), ViewportUnits = BrushMappingMode.Absolute };
            b.Freeze();
            return b;
        }
    }

    public static class Ui
    {
        static ControlTemplate plain;
        /// <summary>A Button that draws only its content (keyboard + accessibility of a real button).</summary>
        public static Button Btn(UIElement content, Action click)
        {
            if (plain == null)
                plain = (ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><ContentPresenter/></ControlTemplate>");
            var b = new Button { Template = plain, Content = content, Cursor = Cursors.Hand, Focusable = true, Background = Brushes.Transparent };
            b.Click += delegate { click(); };
            return b;
        }

        public static TextBlock Text(string s, double size, FontWeight w, Brush fg, FontFamily f = null)
        {
            return new TextBlock { Text = s, FontSize = size, FontWeight = w, Foreground = fg, FontFamily = f ?? Theme.Body, TextWrapping = TextWrapping.Wrap };
        }

        public static BitmapImage Img(string name)
        {
            var b = new BitmapImage();
            b.BeginInit(); b.StreamSource = Assets.Open(name); b.CacheOption = BitmapCacheOption.OnLoad; b.EndInit(); b.Freeze();
            return b;
        }

        public static BitmapSource FromGdi(System.Drawing.Bitmap bmp)
        {
            if (bmp == null) return null;
            using (var ms = new MemoryStream())
            {
                bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png); ms.Position = 0;
                var b = new BitmapImage(); b.BeginInit(); b.StreamSource = ms; b.CacheOption = BitmapCacheOption.OnLoad; b.EndInit(); b.Freeze();
                return b;
            }
        }

        public static BitmapSource FromFile(string path, int decode)
        {
            try
            {
                var b = new BitmapImage(); b.BeginInit(); b.UriSource = new Uri(path); b.CacheOption = BitmapCacheOption.OnLoad;
                b.CreateOptions = BitmapCreateOptions.IgnoreImageCache; if (decode > 0) b.DecodePixelWidth = decode; b.EndInit(); b.Freeze();
                return b;
            }
            catch { return null; }
        }

        /// <summary>Primary button: flat accent fill, soft rounded, gentle lift on hover and press-in.</summary>
        public static Button Cta(string text, Action click, out TextBlock label)
        {
            label = Text(text, 14.5, FontWeights.Medium, Theme.OnAccent); label.TextAlignment = TextAlignment.Center;
            var face = new Border { Background = Theme.Accent, CornerRadius = new CornerRadius(12), Padding = new Thickness(18, 11, 18, 11), Child = label };
            var st = new ScaleTransform(1, 1); face.RenderTransformOrigin = new Point(.5, .5); face.RenderTransform = st;
            var b = Btn(face, click);
            b.MouseEnter += delegate { AnimEl(face, UIElement.OpacityProperty, 0.9, 120); };
            b.MouseLeave += delegate { AnimEl(face, UIElement.OpacityProperty, 1, 160); Anim(st, ScaleTransform.ScaleXProperty, 1, 160); Anim(st, ScaleTransform.ScaleYProperty, 1, 160); };
            b.PreviewMouseLeftButtonDown += delegate { Anim(st, ScaleTransform.ScaleXProperty, 0.97, 70); Anim(st, ScaleTransform.ScaleYProperty, 0.97, 70); };
            b.PreviewMouseLeftButtonUp += delegate { Anim(st, ScaleTransform.ScaleXProperty, 1, 220, Spring()); Anim(st, ScaleTransform.ScaleYProperty, 1, 220, Spring()); };
            return b;
        }

        /// <summary>Secondary button: quiet gray fill, no outline.</summary>
        public static Button Ghost(string text, Action click)
        {
            var t = Text(text, 14, FontWeights.Medium, Theme.Ink);
            var face = new Border { Background = Theme.Soft, CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 11, 16, 11), Child = t };
            var b = Btn(face, click);
            b.MouseEnter += delegate { face.Background = Theme.Line; };
            b.MouseLeave += delegate { face.Background = Theme.Soft; };
            return b;
        }

        public static IEasingFunction Spring() { return new BackEase { Amplitude = 0.6, EasingMode = EasingMode.EaseOut }; }
        public static IEasingFunction Bounce() { return new ElasticEase { Oscillations = 2, Springiness = 5, EasingMode = EasingMode.EaseOut }; }
        public static IEasingFunction Out() { return new CubicEase { EasingMode = EasingMode.EaseOut }; }

        public static AnimationClock Anim(Animatable target, DependencyProperty dp, double to, int ms, IEasingFunction ease = null, Action done = null)
        {
            var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(Reduced ? 1 : ms)) { EasingFunction = ease ?? Out() };
            if (done != null) a.Completed += delegate { done(); };
            target.BeginAnimation(dp, a);
            return null;
        }

        public static void AnimEl(UIElement target, DependencyProperty dp, double to, int ms, IEasingFunction ease = null, Action done = null)
        {
            var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(Reduced ? 1 : ms)) { EasingFunction = ease ?? Out() };
            if (done != null) a.Completed += delegate { done(); };
            target.BeginAnimation(dp, a);
        }

        /// <summary>Respect "Show animations in Windows" off.</summary>
        public static bool Reduced { get { return !SystemParameters.ClientAreaAnimation; } }

        /// <summary>Blur + fade out, swap, blur + fade in (the transitions.dev "text swap" recipe).</summary>
        public static void Swap(FrameworkElement el, Action change)
        {
            var blur = el.Effect as BlurEffect;
            if (blur == null) { blur = new BlurEffect { Radius = 0 }; el.Effect = blur; }
            AnimEl(el, UIElement.OpacityProperty, 0, 150, null, delegate
            {
                change();
                AnimEl(el, UIElement.OpacityProperty, 1, 220);
                Anim(blur, BlurEffect.RadiusProperty, 0, 220);
            });
            Anim(blur, BlurEffect.RadiusProperty, 7, 150);
        }

        /// <summary>Hand-drawn speech bubble (Ink Free), rotated slightly.</summary>
        public static Border Bubble(out TextBlock text)
        {
            text = Text("", 15, FontWeights.Medium, Theme.Ink); text.TextWrapping = TextWrapping.NoWrap;
            return new Border
            {
                Background = Theme.Soft, CornerRadius = new CornerRadius(16, 16, 16, 4),
                Padding = new Thickness(14, 8, 14, 9), Child = text, RenderTransform = new RotateTransform(0), HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 20, 0, 0)
            };
        }

        /// <summary>On/off switch row.</summary>
        public static Button Toggle(string title, string sub, bool on, Action<bool> changed)
        {
            var track = new Border { Width = 36, Height = 20, CornerRadius = new CornerRadius(10), Background = on ? Theme.Accent : Theme.Line, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 10, 0) };
            var knob = new Ellipse { Width = 16, Height = 16, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2) };
            var kt = new TranslateTransform(on ? 16 : 0, 0); knob.RenderTransform = kt; track.Child = knob;
            var texts = new StackPanel();
            texts.Children.Add(Text(title, 13.5, FontWeights.SemiBold, Theme.Ink));
            if (!string.IsNullOrEmpty(sub)) texts.Children.Add(Text(sub, 12, FontWeights.Normal, Theme.Muted));
            var row = new DockPanel(); DockPanel.SetDock(track, Dock.Left); row.Children.Add(track); row.Children.Add(texts);
            var state = new bool[] { on };
            Button b = null;
            b = Btn(row, delegate
            {
                state[0] = !state[0];
                track.Background = state[0] ? Theme.Accent : Theme.Line;
                Anim(kt, TranslateTransform.XProperty, state[0] ? 16 : 0, 260, Spring());
                changed(state[0]);
            });
            return b;
        }
    }

    /// <summary>Little celebration particles (stars, ?, !, confetti) drawn on an overlay canvas.</summary>
    public static class Fx
    {
        static readonly Random rnd = new Random();
        public static readonly Color[] Confetti = { Theme.C("#5B8DEF"), Theme.C("#34C759"), Theme.C("#FF9F0A"), Theme.C("#BF5AF2"), Theme.C("#FF375F"), Theme.C("#64D2FF") };

        public static void Glyphs(Canvas layer, Point at, string glyph, int count, Brush brush, double spread, double rise)
        {
            if (Ui.Reduced) return;
            for (int i = 0; i < count; i++)
            {
                var t = Ui.Text(glyph, 18 + rnd.Next(10), FontWeights.Bold, brush, Theme.Hand);
                var tt = new TranslateTransform(); var st = new ScaleTransform(0.3, 0.3); var rt = new RotateTransform(rnd.Next(-25, 25));
                var tg = new TransformGroup(); tg.Children.Add(st); tg.Children.Add(rt); tg.Children.Add(tt);
                t.RenderTransform = tg; t.RenderTransformOrigin = new Point(.5, .5);
                Canvas.SetLeft(t, at.X + rnd.Next((int)-spread, (int)spread)); Canvas.SetTop(t, at.Y);
                layer.Children.Add(t);
                int delay = i * 90;
                var dur = TimeSpan.FromMilliseconds(900);
                var up = new DoubleAnimation(-rise - rnd.Next(30), dur) { BeginTime = TimeSpan.FromMilliseconds(delay), EasingFunction = Ui.Out() };
                var grow = new DoubleAnimation(1, TimeSpan.FromMilliseconds(380)) { BeginTime = TimeSpan.FromMilliseconds(delay), EasingFunction = Ui.Spring() };
                var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(400)) { BeginTime = TimeSpan.FromMilliseconds(delay + 600) };
                var self = t;
                fade.Completed += delegate { layer.Children.Remove(self); };
                tt.BeginAnimation(TranslateTransform.YProperty, up);
                st.BeginAnimation(ScaleTransform.ScaleXProperty, grow); st.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
                t.BeginAnimation(UIElement.OpacityProperty, fade);
            }
        }

        public static void Burst(Canvas layer, Point at, int count, double radius)
        {
            if (Ui.Reduced) return;
            for (int i = 0; i < count; i++)
            {
                var r = new Rectangle { Width = 6 + rnd.Next(4), Height = 9 + rnd.Next(5), RadiusX = 1.5, RadiusY = 1.5, Fill = new SolidColorBrush(Confetti[i % Confetti.Length]) };
                var tt = new TranslateTransform(); var rt = new RotateTransform(rnd.Next(360));
                var tg = new TransformGroup(); tg.Children.Add(rt); tg.Children.Add(tt); r.RenderTransform = tg;
                Canvas.SetLeft(r, at.X); Canvas.SetTop(r, at.Y); layer.Children.Add(r);
                double ang = rnd.NextDouble() * Math.PI * 2, dist = radius * (0.5 + rnd.NextDouble() * 0.7);
                var dur = TimeSpan.FromMilliseconds(900 + rnd.Next(500));
                tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(Math.Cos(ang) * dist, dur) { EasingFunction = Ui.Out() });
                tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(Math.Sin(ang) * dist * 0.6 + 120, dur) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } });
                rt.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(rt.Angle + 540, dur));
                var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(400)) { BeginTime = dur - TimeSpan.FromMilliseconds(400) };
                var self = r; fade.Completed += delegate { layer.Children.Remove(self); };
                r.BeginAnimation(UIElement.OpacityProperty, fade);
            }
        }

        /// <summary>
        /// Hand-drawn "attention marks": short ink strokes radiating from a point, like the
        /// \ | / marks in the mascot art. fromDeg/toDeg pick the arc (0 = right, -90 = up).
        /// </summary>
        public static void Marks(Canvas layer, Point at, double radius, int count, double fromDeg, double toDeg, Brush brush)
        {
            if (Ui.Reduced) return;
            for (int i = 0; i < count; i++)
            {
                double a = (fromDeg + (toDeg - fromDeg) * (count == 1 ? .5 : i / (double)(count - 1))) * Math.PI / 180;
                double len = 12 + rnd.Next(6);
                var ln = new Line { X1 = 0, Y1 = 0, X2 = Math.Cos(a) * len, Y2 = Math.Sin(a) * len, Stroke = brush, StrokeThickness = 3.2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Opacity = 0 };
                var tt = new TranslateTransform(Math.Cos(a) * radius * .7, Math.Sin(a) * radius * .7);
                ln.RenderTransform = tt;
                Canvas.SetLeft(ln, at.X); Canvas.SetTop(ln, at.Y); layer.Children.Add(ln);
                var begin = TimeSpan.FromMilliseconds(i * 45);
                var d = TimeSpan.FromMilliseconds(320);
                tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(Math.Cos(a) * radius, d) { BeginTime = begin, EasingFunction = Ui.Spring() });
                tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(Math.Sin(a) * radius, d) { BeginTime = begin, EasingFunction = Ui.Spring() });
                var op = new DoubleAnimationUsingKeyFrames { BeginTime = begin, Duration = TimeSpan.FromMilliseconds(900) };
                op.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(.15)));
                op.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(.6)));
                op.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
                var self = ln; op.Completed += delegate { layer.Children.Remove(self); };
                ln.BeginAnimation(UIElement.OpacityProperty, op);
            }
        }

        /// <summary>A single diagonal light stroke sliding across (glint on the sunglasses).</summary>
        public static void Glint(Canvas layer, Point at, double width)
        {
            if (Ui.Reduced) return;
            var ln = new Line { X1 = 0, Y1 = 10, X2 = 8, Y2 = -10, Stroke = Brushes.White, StrokeThickness = 4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Opacity = 0 };
            var tt = new TranslateTransform(-width / 2, 0); ln.RenderTransform = tt;
            Canvas.SetLeft(ln, at.X); Canvas.SetTop(ln, at.Y); layer.Children.Add(ln);
            var d = TimeSpan.FromMilliseconds(520);
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(width / 2, d) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
            var op = new DoubleAnimationUsingKeyFrames { Duration = d };
            op.KeyFrames.Add(new LinearDoubleKeyFrame(.9, KeyTime.FromPercent(.3)));
            op.KeyFrames.Add(new LinearDoubleKeyFrame(.9, KeyTime.FromPercent(.6)));
            op.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
            op.Completed += delegate { layer.Children.Remove(ln); };
            ln.BeginAnimation(UIElement.OpacityProperty, op);
        }

        /// <summary>Expanding ring (the "ping" around the hovered agent).</summary>
        public static void Ring(Canvas layer, Point at, double size, Brush brush)
        {
            if (Ui.Reduced) return;
            var e = new Ellipse { Width = size, Height = size, Stroke = brush, StrokeThickness = 3, RenderTransformOrigin = new Point(.5, .5) };
            var st = new ScaleTransform(0.4, 0.4); e.RenderTransform = st;
            Canvas.SetLeft(e, at.X - size / 2); Canvas.SetTop(e, at.Y - size / 2); layer.Children.Add(e);
            var d = TimeSpan.FromMilliseconds(650);
            st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.4, d) { EasingFunction = Ui.Out() });
            st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.4, d) { EasingFunction = Ui.Out() });
            var fade = new DoubleAnimation(1, 0, d); fade.Completed += delegate { layer.Children.Remove(e); };
            e.BeginAnimation(UIElement.OpacityProperty, fade);
        }
    }
}
