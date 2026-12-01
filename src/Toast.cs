using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace AgentDock
{
    /// <summary>
    /// A small, quiet notice in the corner of the screen ("Login delivered to Claude Work ✓").
    /// Doesn't take focus, slides in, fades out by itself. Click to dismiss.
    /// </summary>
    public sealed class Toast : Window
    {
        Toast(string title, string sub, ImageSource icon, int ms)
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight; FontFamily = Theme.Body; Title = "AgentDock";

            var img = new Image { Width = 32, Height = 32, Source = icon, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            var check = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = Theme.Ok, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = "✓", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            var t1 = Ui.Text(title, 14, FontWeights.Medium, Theme.Ink); t1.TextWrapping = TextWrapping.NoWrap;
            var head = new StackPanel { Orientation = Orientation.Horizontal }; head.Children.Add(check); head.Children.Add(t1);
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; texts.Children.Add(head);
            if (!string.IsNullOrEmpty(sub)) { var t2 = Ui.Text(sub, 12, FontWeights.Normal, Theme.Muted); t2.MaxWidth = 300; t2.Margin = new Thickness(26, 2, 0, 0); texts.Children.Add(t2); }
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            if (icon != null) row.Children.Add(img);
            row.Children.Add(texts);
            var card = new Border { Background = Theme.Card, BorderBrush = Theme.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 12, 18, 12), Child = row, Effect = Theme.Elevation(24, 0.16) };
            var root = new Grid { Margin = new Thickness(20, 14, 20, 26) }; root.Children.Add(card);
            Content = root;
            MouseLeftButtonUp += delegate { Close(); };

            var tt = new TranslateTransform(0, 14); root.RenderTransform = tt; Opacity = 0;
            Loaded += delegate
            {
                // bottom-right of the screen the mouse is on, above the taskbar
                var wa = WinForms.Screen.FromPoint(WinForms.Cursor.Position).WorkingArea;
                var src = PresentationSource.FromVisual(this); double dpi = src != null ? src.CompositionTarget.TransformToDevice.M11 : 1;
                Left = wa.Right / dpi - ActualWidth - 8; Top = wa.Bottom / dpi - ActualHeight - 8;
                Ui.AnimEl(this, OpacityProperty, 1, 200); Ui.Anim(tt, TranslateTransform.YProperty, 0, 380, Ui.Spring());
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
                timer.Tick += delegate { timer.Stop(); Ui.AnimEl(this, OpacityProperty, 0, 260, null, delegate { Close(); }); };
                timer.Start();
            };
        }

        /// <summary>Shows a toast and blocks until it's gone (for short-lived processes like "--url").</summary>
        public static void ShowAndWait(string title, string sub, ImageSource icon, int ms = 3200)
        {
            Theme.Init();
            var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnLastWindowClose };
            app.Run(new Toast(title, sub, icon, ms));
        }

        /// <summary>Shows a toast from inside the running AgentDock app.</summary>
        public static void Show(string title, string sub, ImageSource icon, int ms = 3200)
        {
            new Toast(title, sub, icon, ms).Show();
        }
    }
}
