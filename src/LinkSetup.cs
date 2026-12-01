using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace AgentDock
{
    /// <summary>
    /// "Turn on sign-in": a one-time permission-style card. It sends a harmless test link, the user
    /// picks "Claude · pick account" + "Always" in Windows' own dialog, and the card turns green
    /// when AgentDock receives the link. After that, logins reach the right clone with no prompt.
    /// </summary>
    public sealed class LinkSetup : Window
    {
        public LinkSetup(AppRecipe recipe)
        {
            Title = "AgentDock"; Width = 560; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen; Background = Theme.Win; FontFamily = Theme.Body; Topmost = true;
            try { Icon = System.Windows.Media.Imaging.BitmapFrame.Create(Assets.Open("spy-icon.png")); } catch { }
            var panel = new LinkSetupPanel(recipe, false);
            panel.Finished += delegate { Close(); };
            Content = panel;
        }
    }

    /// <summary>The card itself; also shown inside the onboarding right after the clone is created.</summary>
    public sealed class LinkSetupPanel : ContentControl
    {
        /// <summary>Raised on "Done" or "Not now"; true when sign-in is on.</summary>
        public event Action<bool> Finished;
        void Finish() { if (wait != null) wait.Stop(); if (Finished != null) Finished(done); }
        readonly AppRecipe recipe;
        readonly string scheme, lang;
        string L(string en, string pt) { return lang == "pt" ? pt : en; }

        readonly Canvas fx = new Canvas { IsHitTestVisible = false };
        Border stepsBox, okBox;
        TextBlock status, ctaLabel;
        Button cta;
        Image hero;
        DispatcherTimer wait;
        bool done;

        public LinkSetupPanel(AppRecipe recipe, bool compact)
        {
            this.recipe = recipe;
            scheme = Links.SchemeFor(recipe.Id) ?? "claude";
            var s = Settings.Load();
            lang = !string.IsNullOrEmpty(s.Lang) ? s.Lang : (System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pt" ? "pt" : "en");
            FontFamily = Theme.Body;
            var col = new StackPanel { Margin = compact ? new Thickness(0) : new Thickness(34, 28, 34, 28) };

            // header: agent + title
            hero = new Image { Width = 118, Height = 118, HorizontalAlignment = HorizontalAlignment.Center, RenderTransformOrigin = new Point(.5, 1), RenderTransform = new ScaleTransform(1, 1) };
            try { hero.Source = Ui.Img("spy-think.png"); } catch { }
            if (!compact) col.Children.Add(hero); // in the onboarding the agent is already on the left
            var title = Ui.Text(L("One last step: turn on sign-in", "Último passo: ativar o login"), compact ? 28 : 24, FontWeights.SemiBold, Theme.Ink, Theme.Display);
            title.TextAlignment = compact ? TextAlignment.Left : TextAlignment.Center; title.Margin = new Thickness(0, 6, 0, 6); col.Children.Add(title);
            var sub = Ui.Text(L("When you sign in on the browser, Windows needs to know which " + recipe.DisplayName + " gets the login back. We teach it once, right now.",
                                "Quando você entra pelo navegador, o Windows precisa saber para qual " + recipe.DisplayName + " devolver o login. A gente ensina isso uma vez, agora."),
                              14, FontWeights.Normal, Theme.Muted);
            sub.TextAlignment = compact ? TextAlignment.Left : TextAlignment.Center; sub.Margin = compact ? new Thickness(0, 0, 0, 16) : new Thickness(10, 0, 10, 18); col.Children.Add(sub);

            // the three steps, with a mock of the Windows dialog row to look for
            var steps = new StackPanel();
            steps.Children.Add(Step("1", L("Click \"Turn on\" below.", "Clique em \"Ativar\" aqui embaixo."), null));
            steps.Children.Add(Step("2", L("Windows asks how to open the link. Pick:", "O Windows vai perguntar como abrir o link. Escolha:"), DialogMock()));
            steps.Children.Add(Step("3", L("Tick \"Always\" and confirm. Done — we'll see it here.", "Marque \"Sempre\" e confirme. Pronto — a gente vê aqui."), null));
            stepsBox = new Border { Background = Theme.Card, BorderBrush = Theme.Line, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(16), Padding = new Thickness(18, 14, 18, 8), Child = steps };
            col.Children.Add(stepsBox);

            // success state (hidden)
            var ok = new StackPanel { Orientation = Orientation.Horizontal };
            var check = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = Theme.Ok, Margin = new Thickness(0, 0, 12, 0), Child = new TextBlock { Text = "✓", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            var okt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            okt.Children.Add(Ui.Text(L("Sign-in is on", "Login ativado"), 16, FontWeights.SemiBold, Theme.Ink, Theme.Display));
            okt.Children.Add(Ui.Text(L("Each login now goes back to the " + recipe.DisplayName + " that asked for it.", "Cada login agora volta para o " + recipe.DisplayName + " que pediu."), 13, FontWeights.Normal, Theme.Muted));
            ok.Children.Add(check); ok.Children.Add(okt);
            okBox = new Border { Background = Theme.Card, BorderBrush = Theme.Ok, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(16), Padding = new Thickness(18, 14, 18, 14), Child = ok, Visibility = Visibility.Collapsed };
            col.Children.Add(okBox);

            // trust note
            var lockRow = new DockPanel { Margin = new Thickness(4, 16, 4, 0) };
            var lk = Ui.Text("🔒", 14, FontWeights.Normal, Theme.Muted); lk.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(lk, Dock.Left); lockRow.Children.Add(lk);
            lockRow.Children.Add(Ui.Text(L("Everything stays on your PC. AgentDock doesn't read or send your chats, passwords or tokens — it only passes the sign-in link to the right " + recipe.DisplayName + ".",
                                           "Tudo fica no seu PC. O AgentDock não lê nem envia suas conversas, senhas ou tokens — ele só repassa o link de login para o " + recipe.DisplayName + " certo."),
                                         12.5, FontWeights.Normal, Theme.Muted));
            col.Children.Add(lockRow);

            status = Ui.Text("", 13, FontWeights.SemiBold, Theme.Muted); status.TextAlignment = TextAlignment.Center; status.Margin = new Thickness(0, 14, 0, 0);
            col.Children.Add(status);

            // actions
            var acts = new Grid { Margin = new Thickness(0, 16, 0, 0) };
            acts.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            acts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var later = Ui.Btn(Ui.Text(L("Not now", "Agora não"), 13.5, FontWeights.SemiBold, Theme.Muted), delegate { Finish(); });
            later.VerticalAlignment = VerticalAlignment.Center; later.Margin = new Thickness(4, 0, 18, 0);
            cta = Ui.Cta(L("Turn on", "Ativar"), delegate { OnCta(); }, out ctaLabel);
            Grid.SetColumn(later, 0); Grid.SetColumn(cta, 1);
            acts.Children.Add(later); acts.Children.Add(cta);
            col.Children.Add(acts);

            var root = new Grid(); root.Children.Add(col); root.Children.Add(fx);
            Content = root;

            Loaded += delegate { if (Links.IsActive(scheme)) Success(false); };
            Unloaded += delegate { if (wait != null) wait.Stop(); };
        }

        FrameworkElement Step(string n, string text, FrameworkElement extra)
        {
            var num = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), BorderBrush = Theme.Pen, BorderThickness = new Thickness(2), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 12, 0), Child = new TextBlock { Text = n, FontWeight = FontWeights.Bold, FontSize = 13, Foreground = Theme.Ink, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            var body = new StackPanel(); var t = Ui.Text(text, 14, FontWeights.SemiBold, Theme.Ink); t.Margin = new Thickness(0, 3, 0, 0); body.Children.Add(t);
            if (extra != null) body.Children.Add(extra);
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) }; DockPanel.SetDock(num, Dock.Left); row.Children.Add(num); row.Children.Add(body);
            return row;
        }

        /// <summary>A small replica of the row the user should click in Windows' dialog.</summary>
        FrameworkElement DialogMock()
        {
            var app = AppDetector.Detect(recipe);
            var ic = new Image { Width = 26, Height = 26, Margin = new Thickness(0, 0, 10, 0) };
            try { if (app != null) ic.Source = Ui.FromGdi(IconComposer.ExtractAppIcon(app.IconSource, 64)); } catch { }
            var name = Ui.Text(recipe.DisplayName + L(" · pick account", " · escolher conta"), 13.5, FontWeights.SemiBold, Theme.Ink); name.VerticalAlignment = VerticalAlignment.Center;
            var tag = new Border { Background = Theme.Accent, CornerRadius = new CornerRadius(999), Padding = new Thickness(8, 1, 8, 2), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = Ui.Text(L("this one", "este"), 11, FontWeights.SemiBold, Theme.OnAccent) };
            var r = new StackPanel { Orientation = Orientation.Horizontal }; r.Children.Add(ic); r.Children.Add(name); r.Children.Add(tag);
            var row = new Border { Background = Theme.Soft, BorderBrush = Theme.Accent, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 8, 0, 4), Child = r };
            var hint = Ui.Text(L("Not \"" + recipe.DisplayName + "\" alone — that one always opens the original.", "Não o \"" + recipe.DisplayName + "\" sozinho — esse sempre abre o original."), 12, FontWeights.Normal, Theme.Muted);
            var sp = new StackPanel(); sp.Children.Add(row); sp.Children.Add(hint);
            return sp;
        }

        void OnCta()
        {
            if (done) { Finish(); return; }
            EventWaitHandle ev;
            try { ev = new EventWaitHandle(false, EventResetMode.ManualReset, Links.TestEventName); ev.Reset(); }
            catch { ev = null; }
            try { Links.SendTestLink(scheme); }
            catch (Exception ex) { status.Text = ex.Message; return; }
            status.Foreground = Theme.Muted;
            status.Text = L("Waiting for your pick in the Windows window…", "Esperando você escolher na janela do Windows…");
            ctaLabel.Text = L("Try again", "Tentar de novo");
            Wobble();
            var started = DateTime.Now;
            if (wait != null) wait.Stop();
            wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            wait.Tick += delegate
            {
                bool got = false;
                try { got = ev != null && ev.WaitOne(0); } catch { }
                if (got || Links.IsActive(scheme)) { wait.Stop(); Success(true); return; }
                var secs = (DateTime.Now - started).TotalSeconds;
                if (secs > 25)
                {
                    wait.Stop();
                    status.Foreground = Theme.Warn;
                    status.Text = L("Didn't get it. If it opened " + recipe.DisplayName + " directly, click \"Try again\" and pick \"" + recipe.DisplayName + " · pick account\". No window at all? Use Windows settings.",
                                    "Não chegou. Se abriu o " + recipe.DisplayName + " direto, clique em \"Tentar de novo\" e escolha \"" + recipe.DisplayName + " · escolher conta\". Não apareceu janela? Use as configurações do Windows.");
                    ShowSettingsLink();
                }
            };
            wait.Start();
        }

        bool settingsShown;
        void ShowSettingsLink()
        {
            if (settingsShown) return; settingsShown = true;
            var b = Ui.Btn(Ui.Text(L("Open Windows settings", "Abrir configurações do Windows"), 13, FontWeights.SemiBold, Theme.Accent), delegate { Links.OpenDefaultsPage(); });
            b.HorizontalAlignment = HorizontalAlignment.Center; b.Margin = new Thickness(0, 6, 0, 0);
            var parent = (StackPanel)status.Parent; parent.Children.Insert(parent.Children.IndexOf(status) + 1, b);
        }

        void Wobble()
        {
            if (Ui.Reduced) return;
            var rt = new RotateTransform(0); hero.RenderTransform = rt;
            var a = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(700) };
            foreach (var kv in new[] { 0.0, -6, 5, -3, 2, 0 }) a.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(kv));
            rt.BeginAnimation(RotateTransform.AngleProperty, a);
        }

        void Success(bool celebrate)
        {
            done = true;
            try { hero.Source = Ui.Img("spy-celebrate.png"); } catch { }
            stepsBox.Visibility = Visibility.Collapsed; okBox.Visibility = Visibility.Visible;
            status.Text = ""; ctaLabel.Text = L("Done", "Concluir");
            if (celebrate && !Ui.Reduced)
            {
                var sc = new ScaleTransform(.85, .85); okBox.RenderTransformOrigin = new Point(.5, .5); okBox.RenderTransform = sc;
                Ui.Anim(sc, ScaleTransform.ScaleXProperty, 1, 520, Ui.Bounce()); Ui.Anim(sc, ScaleTransform.ScaleYProperty, 1, 520, Ui.Bounce());
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    var p = okBox.TranslatePoint(new Point(30, 20), fx);
                    Fx.Burst(fx, p, 26, 120);
                }), DispatcherPriority.Loaded);
            }
            var win = Window.GetWindow(this); if (win != null) win.Activate();
        }
    }
}
