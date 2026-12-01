using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace AgentDock
{
    /// <summary>
    /// First-run wizard (and "+ New clone"): Hello → Pick an app → Make it yours → Shortcut.
    /// Built in code (no XAML compiler needed) from the approved HTML prototypes.
    /// </summary>
    public sealed class Onboarding : Window
    {
        readonly Settings settings;
        readonly bool firstRun;
        int step;
        string lang;
        bool langChosen;
        public bool Finished { get; private set; }
        public Profile Created { get; private set; }
        /// <summary>The sign-in card was already shown inside the onboarding.</summary>
        public bool LinkStepShown { get; private set; }

        // choices
        IList<InstalledApp> apps = new List<InstalledApp>();
        InstalledApp picked;
        string cloneName = "";
        string tint = Profile.Palette[0];
        bool mono, hideBadge, desktop = true;
        string look = "app";
        string imagePath;
        string hotkey;
        bool startWin, tray;

        // chrome
        readonly Grid artHost = new Grid();
        readonly Canvas fx = new Canvas { IsHitTestVisible = false, ClipToBounds = false };
        TextBlock bubbleText;
        readonly Border bubble;
        readonly ContentControl copyHost = new ContentControl();
        readonly TrailView trail = new TrailView();
        readonly StackPanel langPill = new StackPanel { Orientation = Orientation.Horizontal };

        string L(string en, string pt) { return lang == "pt" ? pt : en; }
        string[] Steps() { return lang == "pt" ? new[] { "Olá", "Escolher app", "Personalizar", "Atalho" } : new[] { "Hello", "Pick an app", "Make it yours", "Shortcut" }; }

        public Onboarding(Settings s, int startStep)
        {
            settings = s; firstRun = !s.Onboarded; step = startStep;
            lang = !string.IsNullOrEmpty(s.Lang) ? s.Lang : (System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pt" ? "pt" : "en");
            hotkey = s.Hotkey; startWin = s.StartWithWindows; tray = s.TrayIcon;
            Title = "AgentDock"; Width = 920; Height = 720; MinWidth = 820; MinHeight = 640;
            WindowStartupLocation = WindowStartupLocation.CenterScreen; Background = Theme.Win; FontFamily = Theme.Body;
            try { Icon = Ui.Img("spy-icon.png"); } catch { }
            UseLayoutRounding = true;

            var stage = new Grid { Background = Theme.PaperDots(), ClipToBounds = true };
            stage.Children.Add(artHost);
            bubble = Ui.Bubble(out bubbleText);
            stage.Children.Add(bubble);
            stage.Children.Add(fx);

            var right = new DockPanel { Margin = new Thickness(30, 18, 30, 18) };
            var pillWrap = new Border { Background = Theme.Soft, BorderBrush = Theme.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(999), Padding = new Thickness(3), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 0, 6), Child = langPill };
            DockPanel.SetDock(pillWrap, Dock.Top); right.Children.Add(pillWrap);
            right.Children.Add(copyHost);

            var main = new Grid();
            main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.95, GridUnitType.Star) });
            main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.05, GridUnitType.Star) });
            main.Children.Add(stage); Grid.SetColumn(right, 1); main.Children.Add(right);

            var trailBox = new Border { BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(40, 2, 40, 2), Height = 92, Child = trail };
            var root = new DockPanel();
            DockPanel.SetDock(trailBox, Dock.Bottom); root.Children.Add(trailBox); root.Children.Add(main);
            Content = root;

            trail.StopClicked += delegate (int i) { Go(i); };
            PreviewKeyDown += OnKey;
            BuildLang();
            apps = AppDetector.DetectAll();
            picked = apps.FirstOrDefault();
            Loaded += delegate { trail.GoTo(step, false); Render(false); };
        }

        // ---------- language pill ----------
        void BuildLang()
        {
            langPill.Children.Clear();
            foreach (var code in new[] { "en", "pt" })
            {
                var c = code;
                var t = Ui.Text(c.ToUpperInvariant(), 11, FontWeights.SemiBold, lang == c ? Theme.Ink : Theme.Muted);
                var b = new Border { Padding = new Thickness(9, 3, 9, 3), CornerRadius = new CornerRadius(999), Background = lang == c ? Theme.Card : Brushes.Transparent, Child = t };
                langPill.Children.Add(Ui.Btn(b, delegate { lang = c; langChosen = true; settings.Lang = c; BuildLang(); Render(false); }));
            }
        }

        void Say(string text) { Ui.Swap(bubble, delegate { bubbleText.Text = text; }); }

        void Go(int n)
        {
            if (n == step || n < 0 || n > 3) return;
            step = n; trail.GoTo(n, true); Render(true);
        }

        void Render(bool animate)
        {
            trail.SetLabels(Steps());
            Action build = delegate
            {
                artHost.Children.Clear(); fx.Children.Clear();
                copyHost.Content = step == 0 ? Hello() : step == 1 ? Pick() : step == 2 ? StyleStep() : Shortcut();
            };
            if (animate) { Ui.Swap(artHost, build); Ui.Swap(copyHost, delegate { }); }
            else build();
        }

        // ---------- shared copy bits ----------
        StackPanel Column(string title, string lead)
        {
            var sp = new StackPanel();
            var h = Ui.Text(title, 30, FontWeights.SemiBold, Theme.Ink, Theme.Display); h.Margin = new Thickness(0, 0, 0, 8);
            sp.Children.Add(h);
            var l = Ui.Text(lead, 14.5, FontWeights.Normal, Theme.Muted); l.Margin = new Thickness(0, 0, 0, 16);
            sp.Children.Add(l);
            return sp;
        }

        FrameworkElement Actions(string next, Action onNext, bool back, out TextBlock nextLabel)
        {
            var g = new Grid { Margin = new Thickness(0, 18, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            if (back) { var b = Ui.Ghost(L("Back", "Voltar"), delegate { Go(step - 1); }); b.Margin = new Thickness(0, 0, 10, 0); g.Children.Add(b); }
            var c = Ui.Cta(next + "  →", onNext, out nextLabel); Grid.SetColumn(c, 1); g.Children.Add(c);
            return g;
        }

        // ---------- agent art ----------
        sealed class Agent
        {
            public Grid Root; public Image Img; public ScaleTransform Squash; public RotateTransform Tilt; public TranslateTransform Lift; public Ellipse Shadow;
        }

        Agent MakeAgent(string img, double width, int idleKind, double idleDelay)
        {
            var a = new Agent { Img = new Image { Source = Ui.Img(img), Width = width, Stretch = Stretch.Uniform } };
            a.Squash = new ScaleTransform(1, 1); a.Tilt = new RotateTransform(0); a.Lift = new TranslateTransform();
            var idleRot = new RotateTransform(0); var idleT = new TranslateTransform();
            var tg = new TransformGroup(); tg.Children.Add(a.Squash); tg.Children.Add(idleRot); tg.Children.Add(a.Tilt); tg.Children.Add(idleT); tg.Children.Add(a.Lift);
            a.Img.RenderTransform = tg; a.Img.RenderTransformOrigin = new Point(.5, 1);
            a.Shadow = new Ellipse { Width = width * .62, Height = 10, Fill = new SolidColorBrush(Color.FromArgb(26, 0, 0, 0)), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, -4), RenderTransform = new ScaleTransform(1, 1), RenderTransformOrigin = new Point(.5, .5) };
            a.Root = new Grid { VerticalAlignment = VerticalAlignment.Bottom, Cursor = Cursors.Hand };
            a.Root.Children.Add(a.Shadow); a.Root.Children.Add(a.Img);
            if (!Ui.Reduced)
            {
                var begin = TimeSpan.FromMilliseconds(idleDelay);
                if (idleKind == 0) idleT.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -4, TimeSpan.FromMilliseconds(1700)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = begin, EasingFunction = new SineEase() });
                if (idleKind == 1) idleRot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(-2, 2.5, TimeSpan.FromMilliseconds(2200)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = begin, EasingFunction = new SineEase() });
                if (idleKind == 2) idleT.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 3, TimeSpan.FromMilliseconds(1900)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = begin, EasingFunction = new SineEase() });
            }
            return a;
        }

        static void Lift(Agent a, double x, double y, double angle, int ms = 520)
        {
            Ui.Anim(a.Lift, TranslateTransform.XProperty, x, ms, Ui.Spring());
            Ui.Anim(a.Lift, TranslateTransform.YProperty, y, ms, Ui.Spring());
            Ui.Anim(a.Tilt, RotateTransform.AngleProperty, angle, ms, Ui.Spring());
            var ss = (ScaleTransform)a.Shadow.RenderTransform; double k = 1 + y / 60.0;
            Ui.Anim(ss, ScaleTransform.ScaleXProperty, k, ms, Ui.Spring());
        }

        static void SquashHop(Agent a)
        {
            if (Ui.Reduced) return;
            var kf = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(560) };
            kf.KeyFrames.Add(new EasingDoubleKeyFrame(.9, KeyTime.FromPercent(.25)));
            kf.KeyFrames.Add(new EasingDoubleKeyFrame(1.08, KeyTime.FromPercent(.55)));
            kf.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(1), new ElasticEase { Oscillations = 1 }));
            var kx = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(560) };
            kx.KeyFrames.Add(new EasingDoubleKeyFrame(1.08, KeyTime.FromPercent(.25)));
            kx.KeyFrames.Add(new EasingDoubleKeyFrame(.95, KeyTime.FromPercent(.55)));
            kx.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(1)));
            a.Squash.BeginAnimation(ScaleTransform.ScaleYProperty, kf); a.Squash.BeginAnimation(ScaleTransform.ScaleXProperty, kx);
        }

        static void Wobble(Agent a, double amp, int ms)
        {
            if (Ui.Reduced) return;
            var kf = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(ms) };
            kf.KeyFrames.Add(new EasingDoubleKeyFrame(-amp, KeyTime.FromPercent(.2)));
            kf.KeyFrames.Add(new EasingDoubleKeyFrame(amp, KeyTime.FromPercent(.45)));
            kf.KeyFrames.Add(new EasingDoubleKeyFrame(-amp * .6, KeyTime.FromPercent(.7)));
            kf.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(1)));
            a.Tilt.BeginAnimation(RotateTransform.AngleProperty, kf);
        }

        Point Center(FrameworkElement el, double fx_, double fy)
        {
            try { return el.TranslatePoint(new Point(el.ActualWidth * fx_, el.ActualHeight * fy), fx); } catch { return new Point(0, 0); }
        }

        // ---------- step 1: hello ----------
        object Hello()
        {
            bubbleText.Text = L("Ready when you are.", "Pronto quando você estiver.");
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 60, 0, 0) };
            var purple = MakeAgent("face-purple.png", 132, 1, 0);
            var blue = MakeAgent("face-blue.png", 168, 0, 200);
            var green = MakeAgent("face-green.png", 132, 2, 500);
            blue.Root.Margin = new Thickness(-18, 0, -18, 0); Panel.SetZIndex(blue.Root, 2);
            purple.Root.Margin = new Thickness(0, 0, 0, 8); green.Root.Margin = new Thickness(0, 0, 0, 8);
            var crew = new[] { purple, blue, green };
            var lines = new[] { L("Purple. I take the side gigs.", "Roxo. Eu cuido dos freelas."), L("Lead agent. Let's set you up.", "Agente principal. Vamos lá?"), L("Green. Strictly off the record.", "Verde. Tudo em off.") };
            for (int i = 0; i < 3; i++)
            {
                var a = crew[i]; int me = i;
                row.Children.Add(a.Root);
                // staggered pop-in
                a.Img.Opacity = 0; var pop = new ScaleTransform(.7, .7);
                Ui.AnimEl(a.Img, UIElement.OpacityProperty, 1, 300);
                Ui.Anim(a.Squash, ScaleTransform.ScaleXProperty, 1, 600, Ui.Spring());
                a.Squash.ScaleX = .7; a.Squash.ScaleY = .7;
                var sq = a.Squash; var delay = me * 120;
                var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(delay + 1) };
                t.Tick += delegate { t.Stop(); Ui.Anim(sq, ScaleTransform.ScaleXProperty, 1, 600, Ui.Spring()); Ui.Anim(sq, ScaleTransform.ScaleYProperty, 1, 600, Ui.Spring()); };
                t.Start();

                a.Root.MouseEnter += delegate
                {
                    for (int j = 0; j < 3; j++) if (j != me) Lift(crew[j], 0, -3, j < me ? 4 : -4);
                    Say(lines[me]);
                    var top = Center(crew[me].Img, .5, .15);
                    // hand-drawn attention marks (\ | /), like the strokes in the mascot art
                    if (me == 0) { Lift(crew[0], 8, -12, -9); Fx.Marks(fx, Center(crew[0].Img, .3, .35), 62, 3, -160, -110, Theme.Pen); }
                    if (me == 1) { Lift(crew[1], 0, -18, 0); SquashHop(crew[1]); Fx.Glyphs(fx, Center(crew[1].Img, .5, 0), "!", 1, Theme.Accent, 2, 50); Fx.Marks(fx, Center(crew[1].Img, .5, .38), 92, 5, -160, -20, Theme.Pen); }
                    if (me == 2) { Lift(crew[2], -8, -12, 7); Fx.Glint(fx, Center(crew[2].Img, .52, .5), 70); Fx.Marks(fx, Center(crew[2].Img, .7, .35), 62, 3, -70, -20, Theme.Pen); }
                };
                a.Root.MouseLeave += delegate { foreach (var c in crew) Lift(c, 0, 0, 0); Say(L("Ready when you are.", "Pronto quando você estiver.")); };
                a.Root.MouseLeftButtonUp += delegate { SquashHop(crew[me]); Fx.Burst(fx, Center(crew[me].Img, .5, .3), 14, 90); };
            }
            artHost.Children.Add(row);

            var col = Column(L("Welcome to AgentDock", "Bem-vindo ao AgentDock"),
                L("Keep several accounts of your AI apps signed in at once. Each one becomes its own app on your PC.",
                  "Deixe várias contas dos seus apps de IA conectadas ao mesmo tempo. Cada uma vira um app próprio no seu PC."));
            var pts = new[] {
                L("One Claude install, many accounts: work, personal, a client.", "Um Claude instalado, várias contas: trabalho, pessoal, um cliente."),
                L("Give every clone its own name, color and look.", "Dê a cada clone seu próprio nome, cor e visual."),
                L("Jump between them from anywhere with one shortcut.", "Troque entre eles de qualquer lugar com um atalho.") };
            for (int i = 0; i < 3; i++)
            {
                var num = new Border { Width = 24, Height = 24, Background = Theme.Soft, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 10, 0), Child = new TextBlock { Text = (i + 1).ToString(), FontFamily = Theme.Body, FontWeight = FontWeights.SemiBold, FontSize = 12.5, Foreground = Theme.Ink, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                var r = new DockPanel { Margin = new Thickness(0, 0, 0, 10) }; DockPanel.SetDock(num, Dock.Left); r.Children.Add(num); r.Children.Add(Ui.Text(pts[i], 14, FontWeights.Normal, Theme.Ink));
                col.Children.Add(r);
            }
            TextBlock lbl;
            col.Children.Add(Actions(L("Create your first clone", "Criar meu primeiro clone"), delegate { Go(1); }, false, out lbl));
            var assure = Ui.Text(L("Takes about a minute. You can change everything later.", "Leva cerca de um minuto. Dá para mudar tudo depois."), 12, FontWeights.Normal, Theme.Muted);
            assure.TextAlignment = TextAlignment.Center; assure.Margin = new Thickness(0, 10, 0, 0); col.Children.Add(assure);
            return col;
        }

        // ---------- big single-pose agent with its own hover ----------
        void PoseArt(string img, double width, Action<Agent> hover)
        {
            var a = MakeAgent(img, width, 0, 0);
            a.Root.HorizontalAlignment = HorizontalAlignment.Center; a.Root.Margin = new Thickness(0, 70, 0, 18);
            a.Root.MouseEnter += delegate { hover(a); };
            a.Root.MouseLeave += delegate { Lift(a, 0, 0, 0); };
            a.Root.MouseLeftButtonUp += delegate { SquashHop(a); };
            artHost.Children.Add(a.Root);
        }

        // ---------- step 2: pick an app ----------
        object Pick()
        {
            bubbleText.Text = L("Let's see what you've got.", "Vamos ver o que você tem.");
            PoseArt("spy-think.png", 250, delegate (Agent a)
            {
                Wobble(a, 4, 900); Lift(a, 0, -6, 0);
                Fx.Glyphs(fx, Center(a.Img, .72, .12), "?", 3, Theme.Accent, 30, 70);
                Say(L("Hmm… which one?", "Hmm… qual será?"));
            });
            var col = Column(L("Which app should we clone?", "Qual app vamos clonar?"),
                L("We looked for supported apps on this PC. Pick one to start. You can clone the others later.",
                  "Procuramos apps compatíveis neste PC. Escolha um para começar. Dá para clonar os outros depois."));
            var list = new StackPanel();
            if (apps.Count == 0) list.Children.Add(Ui.Text(L("No supported app found. Install Claude, ChatGPT or Cursor and scan again.", "Nenhum app compatível. Instale Claude, ChatGPT ou Cursor e procure de novo."), 13, FontWeights.Normal, Theme.Warn));
            var counts = ProfileStore.Load().Profiles.GroupBy(p => p.RecipeId).ToDictionary(g => g.Key, g => g.Count());
            var rows = new List<Tuple<InstalledApp, Border, Border>>();
            foreach (var app in apps)
            {
                var a = app;
                var icon = new Image { Width = 34, Height = 34, Source = Ui.FromGdi(IconComposer.ExtractAppIcon(a.IconSource, 64)) };
                var iconBox = new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(11), Background = Theme.B("#f5f3ef"), Child = icon, Margin = new Thickness(0, 0, 12, 0) };
                var name = Ui.Text(a.Recipe.DisplayName, 15, FontWeights.SemiBold, Theme.Ink, Theme.Display);
                var kind = Ui.Text((a.Recipe.Kind == InstallKind.Msix ? "Microsoft Store" : L("Installed for you", "Instalado para você")) + (string.IsNullOrEmpty(a.Version) ? "" : " · v" + a.Version) + (a.Recipe.Experimental ? " · beta" : ""), 12, FontWeights.Normal, Theme.Muted);
                var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; mid.Children.Add(name); mid.Children.Add(kind);
                var tags = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                int n; if (counts.TryGetValue(a.Recipe.Id, out n)) tags.Children.Add(MakeTag(n + " clone" + (n == 1 ? "" : "s"), Theme.Accent));
                tags.Children.Add(MakeTag(L("Found", "Encontrado"), Theme.Ok));
                var dp = new DockPanel(); DockPanel.SetDock(iconBox, Dock.Left); DockPanel.SetDock(tags, Dock.Right); dp.Children.Add(iconBox); dp.Children.Add(tags); dp.Children.Add(mid);
                var card = new Border { Background = Theme.Card, BorderBrush = Theme.Line, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 10, 12, 10), Child = dp };
                var shadow = new Border { Background = Theme.Card, CornerRadius = new CornerRadius(14), Effect = Theme.Elevation(22, 0.14), Opacity = 0 };
                var g = new Grid { Margin = new Thickness(0, 0, 0, 8) }; g.Children.Add(shadow); g.Children.Add(card);
                rows.Add(Tuple.Create(a, card, shadow));
                var btn = Ui.Btn(g, delegate
                {
                    picked = a;
                    foreach (var r in rows) { bool on = r.Item1 == a; r.Item2.BorderBrush = on ? Theme.Pen : Theme.Line; r.Item3.Opacity = on ? 1 : 0; }
                    Say(a.Recipe.Id == "claude" ? L("Claude? Solid choice.", "Claude? Boa escolha.") : a.Recipe.Id == "chatgpt" ? L("ChatGPT. Still in beta, but works.", "ChatGPT. Ainda em beta, mas funciona.") : L("Two workspaces, zero logouts.", "Dois espaços, zero logouts."));
                    var sc = new ScaleTransform(1, 1); card.RenderTransform = sc; card.RenderTransformOrigin = new Point(.5, .5);
                    sc.ScaleX = .97; sc.ScaleY = .97; Ui.Anim(sc, ScaleTransform.ScaleXProperty, 1, 420, Ui.Bounce()); Ui.Anim(sc, ScaleTransform.ScaleYProperty, 1, 420, Ui.Bounce());
                });
                list.Children.Add(btn);
                if (a == picked) { card.BorderBrush = Theme.Pen; shadow.Opacity = 1; }
            }
            col.Children.Add(list);

            // more agents (expander)
            var more = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(6, 4, 6, 8) };
            // name, maker, logo resource, status (ok = AgentDock can clone it once installed), download page
            var data = new[] {
                new[] { "VS Code", "Microsoft · GitHub Copilot", "logo-vscode.png", "ok", "https://code.visualstudio.com/download" },
                new[] { "Devin Desktop", "Cognition · ex-Windsurf", "logo-devin.png", "ok", "https://windsurf.com/download" },
                new[] { "Kiro", "AWS", "logo-kiro.png", "soon", "https://kiro.dev" },
                new[] { "Antigravity", "Google", "logo-antigravity.png", "soon", "https://antigravity.google" },
                new[] { "Trae", "ByteDance", "logo-trae.png", "soon", "https://www.trae.ai" },
                new[] { "Perplexity", "Perplexity", "logo-perplexity.png", "soon", "https://www.perplexity.ai" },
                new[] { "Gemini", "Google", "logo-gemini.png", "soon", "https://gemini.google.com" } };
            var wrap = new WrapPanel();
            foreach (var d in data)
            {
                var dd = d; bool ok = d[3] == "ok";
                var logo = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(8), Background = Theme.B("#f5f3ef"), Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(3), Child = new Image { Source = Ui.Img(d[2]), Stretch = Stretch.Uniform } };
                var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                tx.Children.Add(Ui.Text(d[0], 12.5, FontWeights.SemiBold, Theme.Ink));
                tx.Children.Add(Ui.Text(ok ? L("Works · Get it ↗", "Compatível · Baixar ↗") : L("Coming soon", "Em breve"), 11, FontWeights.SemiBold, ok ? Theme.Ok : Theme.Muted));
                var it = new StackPanel { Orientation = Orientation.Horizontal }; it.Children.Add(logo); it.Children.Add(tx);
                var tile = new Border { Width = 176, Padding = new Thickness(6), Margin = new Thickness(0, 0, 6, 6), CornerRadius = new CornerRadius(10), BorderBrush = Theme.Line, BorderThickness = new Thickness(1), Background = Theme.Card, Child = it, RenderTransform = new TranslateTransform() };
                var btn = Ui.Btn(tile, delegate
                {
                    if (dd[3] == "ok")
                    {
                        try { Process.Start(new ProcessStartInfo(dd[4]) { UseShellExecute = true }); } catch { }
                        Say(L("Install " + dd[0] + ", then hit Scan again.", "Instala o " + dd[0] + " e clica em Procurar de novo."));
                    }
                    else { Shake(tile); Say(L(dd[0] + " is coming soon.", dd[0] + " vem em breve. Aguenta aí.")); }
                });
                btn.ToolTip = d[1];
                btn.MouseEnter += delegate { tile.BorderBrush = Theme.Pen; Ui.Anim((TranslateTransform)tile.RenderTransform, TranslateTransform.YProperty, -2, 200, Ui.Spring()); };
                btn.MouseLeave += delegate { tile.BorderBrush = Theme.Line; Ui.Anim((TranslateTransform)tile.RenderTransform, TranslateTransform.YProperty, 0, 200, Ui.Spring()); };
                wrap.Children.Add(btn);
            }
            more.Children.Add(wrap);
            var chevron = Ui.Text("⌄", 14, FontWeights.Bold, Theme.Ink);
            var head = new DockPanel { Margin = new Thickness(10, 8, 10, 8) }; DockPanel.SetDock(chevron, Dock.Right); head.Children.Add(chevron);
            head.Children.Add(Ui.Text(L("More agents you can clone (7)", "Mais agentes que dá para clonar (7)"), 13, FontWeights.SemiBold, Theme.Ink));
            var box = new StackPanel(); box.Children.Add(Ui.Btn(head, delegate { more.Visibility = more.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible; chevron.Text = more.Visibility == Visibility.Visible ? "⌃" : "⌄"; })); box.Children.Add(more);
            col.Children.Add(new Border { BorderBrush = Theme.Line, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(14), Child = box });

            var rescan = Ui.Btn(Ui.Text(L("Scan again", "Procurar de novo"), 12, FontWeights.SemiBold, Theme.Accent), delegate { apps = AppDetector.DetectAll(); if (picked == null) picked = apps.FirstOrDefault(); Say(L("Scanning… done.", "Procurei de novo. Pronto.")); copyHost.Content = Pick(); });
            rescan.HorizontalAlignment = HorizontalAlignment.Left; rescan.Margin = new Thickness(2, 10, 0, 0); col.Children.Add(rescan);

            TextBlock lbl;
            col.Children.Add(Actions(picked == null ? L("Continue", "Continuar") : L("Continue with ", "Continuar com ") + picked.Recipe.DisplayName, delegate { if (picked != null) Go(2); }, true, out lbl));
            return Scroll(col);
        }

        static Border MakeTag(string text, Brush color)
        {
            var c = ((SolidColorBrush)color).Color;
            return new Border { Background = new SolidColorBrush(Color.FromArgb(36, c.R, c.G, c.B)), CornerRadius = new CornerRadius(999), Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(6, 0, 0, 0), Child = Ui.Text(text, 10.5, FontWeights.SemiBold, color) };
        }

        static ScrollViewer Scroll(UIElement el) { return new ScrollViewer { Content = el, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }; }

        // ---------- step 3: make it yours ----------
        Image pvBig, pvTask, pvStart; TextBlock pvName, pvStartName, pvTip, nameErr;
        System.Drawing.Bitmap baseCache; string baseKey;

        Profile Draft()
        {
            var p = new Profile { Name = cloneName, RecipeId = picked == null ? "claude" : picked.Recipe.Id, TintHex = tint, Look = look, Mono = mono, HideBadge = hideBadge, Slug = "draft" };
            p.Badge = string.IsNullOrWhiteSpace(cloneName) ? "?" : cloneName.Trim().Substring(0, 1).ToUpperInvariant();
            return p;
        }

        System.Drawing.Bitmap BaseFor(Profile p)
        {
            string key = look + "|" + (look == "agent" ? Assets.FaceNameFor(tint) : look == "image" ? imagePath : (picked == null ? "" : picked.IconSource));
            if (key == baseKey && baseCache != null) return baseCache;
            if (baseCache != null) baseCache.Dispose();
            baseCache = look == "agent" ? Assets.FaceFor(tint) : look == "image" && imagePath != null ? IconComposer.LoadImageFile(imagePath) : (picked == null ? null : IconComposer.ExtractAppIcon(picked.IconSource, 256));
            baseKey = key; return baseCache;
        }

        void Preview(bool bump)
        {
            if (pvBig == null) return;
            var p = Draft();
            using (var bmp = IconComposer.ComposeFor(p, BaseFor(p), 256))
            {
                var src = Ui.FromGdi(bmp); pvBig.Source = src; pvTask.Source = src; pvStart.Source = src;
            }
            var full = DisplayFor(p);
            pvName.Text = full; pvStartName.Text = full; pvTip.Text = full;
            if (bump && !Ui.Reduced)
            {
                var sc = (ScaleTransform)pvBig.RenderTransform; sc.ScaleX = .9; sc.ScaleY = .9;
                Ui.Anim(sc, ScaleTransform.ScaleXProperty, 1, 450, Ui.Bounce()); Ui.Anim(sc, ScaleTransform.ScaleYProperty, 1, 450, Ui.Bounce());
            }
        }

        static string DisplayFor(Profile p)
        {
            var app = p.Recipe == null ? "App" : p.Recipe.DisplayName; var n = (p.Name ?? "").Trim();
            return n.Length == 0 ? app : (n.StartsWith(app, StringComparison.OrdinalIgnoreCase) ? n : app + " " + n);
        }

        object StyleStep()
        {
            if (string.IsNullOrEmpty(cloneName)) cloneName = L("Work", "Trabalho");
            bubbleText.Text = L("Let's dress it up.", "Bora deixar ele estiloso.");
            // preview panel on the stage
            var pv = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 74, 0, 0), Width = 300 };
            var lab = Ui.Text(L("Live preview", "Prévia ao vivo"), 12, FontWeights.Medium, Theme.Muted); pv.Children.Add(lab);
            pvBig = new Image { Width = 140, Height = 140, Margin = new Thickness(0, 4, 0, 6), RenderTransformOrigin = new Point(.5, .5), RenderTransform = new ScaleTransform(1, 1) };
            pv.Children.Add(pvBig);
            pvName = Ui.Text("", 19, FontWeights.SemiBold, Theme.Ink, Theme.Display); pvName.TextAlignment = TextAlignment.Center; pv.Children.Add(pvName);
            // taskbar mock
            var tb = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            var winLogo = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(7), Background = Theme.B("#2b6be0"), Margin = new Thickness(0, 0, 10, 0) };
            var appIco = new Image { Width = 26, Height = 26, Margin = new Thickness(0, 0, 10, 0), Source = picked == null ? null : Ui.FromGdi(IconComposer.ExtractAppIcon(picked.IconSource, 64)) };
            pvTask = new Image { Width = 28, Height = 28 };
            var active = new StackPanel(); active.Children.Add(pvTask); active.Children.Add(new Border { Width = 14, Height = 3, CornerRadius = new CornerRadius(2), Background = Theme.B("#9ab8ff"), Margin = new Thickness(0, 3, 0, 0) });
            tb.Children.Add(winLogo); tb.Children.Add(appIco); tb.Children.Add(active);
            pvTip = Ui.Text("", 11, FontWeights.Normal, Theme.Ink);
            var tip = new Border { Background = Theme.Card, BorderBrush = Theme.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 2, 8, 3), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 30, 4), Child = pvTip };
            pv.Children.Add(tip);
            pv.Children.Add(new Border { Background = Theme.Task, CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 8, 10, 8), Child = tb });
            pvStart = new Image { Width = 30, Height = 30, Margin = new Thickness(0, 0, 10, 0) };
            pvStartName = Ui.Text("", 13, FontWeights.SemiBold, Theme.Ink);
            var st = new StackPanel(); st.Children.Add(pvStartName); st.Children.Add(Ui.Text(L("Start menu · AgentDock", "Menu Iniciar · AgentDock"), 11, FontWeights.Normal, Theme.Muted));
            var srow = new StackPanel { Orientation = Orientation.Horizontal }; srow.Children.Add(pvStart); srow.Children.Add(st);
            pv.Children.Add(new Border { Background = Theme.Card, BorderBrush = Theme.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 10, 0, 0), Child = srow });
            artHost.Children.Add(pv);
            // small waving agent
            var wave = MakeAgent("spy-wave.png", 104, 0, 0);
            wave.Root.HorizontalAlignment = HorizontalAlignment.Left; wave.Root.VerticalAlignment = VerticalAlignment.Bottom; wave.Root.Margin = new Thickness(18, 0, 0, 12);
            wave.Root.MouseEnter += delegate { Wobble(wave, 7, 800); Lift(wave, 0, -8, 0); Fx.Glyphs(fx, Center(wave.Img, .25, .2), L("hi!", "oi!"), 1, Theme.Ink, 6, 40); Say(L("Looking sharp.", "Tá ficando chique.")); };
            wave.Root.MouseLeave += delegate { Lift(wave, 0, 0, 0); };
            artHost.Children.Add(wave.Root);
            bubble.Margin = new Thickness(0, 20, 0, 0);

            var col = Column(L("Make the clone yours", "Deixe o clone com a sua cara"), L("This is how it shows up on your PC. You can change all of it later.", "É assim que ele aparece no seu PC. Dá para mudar tudo depois."));
            col.Children.Add(Label(L("Name", "Nome")));
            var prefix = Ui.Text((picked == null ? "Claude" : picked.Recipe.DisplayName) + " ", 14, FontWeights.SemiBold, Theme.Muted); prefix.VerticalAlignment = VerticalAlignment.Center;
            var box = new TextBox { Text = cloneName, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Theme.Ink, CaretBrush = Theme.Ink, FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 24 };
            var nr = new DockPanel(); DockPanel.SetDock(prefix, Dock.Left); nr.Children.Add(prefix); nr.Children.Add(box);
            var nameBox = new Border { Background = Theme.Card, BorderBrush = Theme.Line, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 8, 12, 8), Child = nr };
            box.GotKeyboardFocus += delegate { nameBox.BorderBrush = Theme.Pen; }; box.LostKeyboardFocus += delegate { nameBox.BorderBrush = Theme.Line; };
            col.Children.Add(nameBox);
            nameErr = Ui.Text("", 12, FontWeights.Normal, Theme.B("#d14343")); col.Children.Add(nameErr);
            var sayTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            sayTimer.Tick += delegate { sayTimer.Stop(); if (cloneName.Trim().Length > 0) Say("\"" + DisplayFor(Draft()) + "\". " + L("Classy.", "Chique.")); };
            box.TextChanged += delegate { cloneName = box.Text; nameErr.Text = ""; Preview(false); sayTimer.Stop(); sayTimer.Start(); };
            var chips = new WrapPanel { Margin = new Thickness(0, 6, 0, 10) };
            foreach (var c in lang == "pt" ? new[] { "Trabalho", "Pessoal", "Projeto", "Cliente", "Estudo" } : new[] { "Work", "Personal", "Side project", "Client", "Study" })
            {
                var cc = c;
                chips.Children.Add(Ui.Btn(new Border { BorderBrush = Theme.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(999), Padding = new Thickness(10, 2, 10, 3), Margin = new Thickness(0, 0, 6, 6), Child = Ui.Text(cc, 12, FontWeights.Normal, Theme.Muted) }, delegate { box.Text = cc; Preview(true); }));
            }
            col.Children.Add(chips);

            col.Children.Add(Label(L("Color", "Cor")));
            var sw = new WrapPanel { Margin = new Thickness(0, 2, 0, 10) };
            var dots = new List<Border>();
            var names = lang == "pt" ? new[] { "Azul", "Verde", "Laranja", "Vermelho", "Roxo", "Ciano", "Rosa", "Marrom" } : new[] { "Blue", "Green", "Orange", "Red", "Purple", "Cyan", "Pink", "Brown" };
            for (int i = 0; i < Profile.Palette.Length; i++)
            {
                var hex = Profile.Palette[i]; var nm = names[Math.Min(i, names.Length - 1)];
                var d = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = Theme.B(hex), Margin = new Thickness(0, 0, 8, 8), BorderBrush = Theme.Win, BorderThickness = new Thickness(hex == tint ? 3 : 0) };
                dots.Add(d);
                sw.Children.Add(Ui.Btn(d, delegate { tint = hex; foreach (var x in dots) x.BorderThickness = new Thickness(x == d ? 3 : 0); Preview(true); Say(nm + ". " + L("Good look.", "Caiu bem.")); }));
            }
            var rainbow = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 14, 8), Background = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Theme.C("#ff453a"), 0), new GradientStop(Theme.C("#ff9f0a"), .2), new GradientStop(Theme.C("#34c759"), .4), new GradientStop(Theme.C("#64d2ff"), .6), new GradientStop(Theme.C("#5b8def"), .8), new GradientStop(Theme.C("#bf5af2"), 1) }, 45) };
            sw.Children.Add(Ui.Btn(rainbow, delegate
            {
                using (var dlg = new System.Windows.Forms.ColorDialog { FullOpen = true, Color = IconComposer.ParseHex(tint) })
                    if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    { tint = "#" + dlg.Color.R.ToString("X2") + dlg.Color.G.ToString("X2") + dlg.Color.B.ToString("X2"); foreach (var x in dots) x.BorderThickness = new Thickness(0); Preview(true); Say(L("Custom color. Nice.", "Cor própria. Boa.")); }
            }));
            sw.Children.Add(Ui.Toggle(L("Black & white", "Preto e branco"), null, mono, delegate (bool on) { mono = on; Preview(true); if (on) Say(L("Black & white. Very noir.", "Preto e branco. Bem noir.")); }));
            col.Children.Add(sw);

            col.Children.Add(Label(L("Look", "Visual")));
            var looks = new UniformGrid { Columns = 4, Margin = new Thickness(0, 2, 0, 12) };
            var lookCards = new List<Tuple<string, Border>>();
            foreach (var k in new[] { "app", "agent", "letter", "image" })
            {
                var key = k;
                var p = Draft(); p.Look = key;
                System.Drawing.Bitmap b = key == "agent" ? Assets.FaceFor(tint) : key == "app" && picked != null ? IconComposer.ExtractAppIcon(picked.IconSource, 128) : null;
                BitmapSource src;
                using (var bmp = key == "image" ? null : IconComposer.ComposeFor(p, b, 64)) src = Ui.FromGdi(bmp);
                if (b != null) b.Dispose();
                var ic = new Image { Width = 40, Height = 40, Source = src };
                FrameworkElement glyph = key == "image" ? (FrameworkElement)new TextBlock { Text = "⬆", FontSize = 20, Foreground = Theme.Muted, HorizontalAlignment = HorizontalAlignment.Center, Height = 40 } : ic;
                var lt = new StackPanel(); lt.Children.Add(glyph);
                var cap = Ui.Text(key == "app" ? L("App logo", "Logo do app") : key == "agent" ? L("Agent", "Agente") : key == "letter" ? L("Initial", "Inicial") : L("Your image", "Imagem sua"), 11.5, FontWeights.Normal, Theme.Muted); cap.TextAlignment = TextAlignment.Center; cap.Margin = new Thickness(0, 4, 0, 0); lt.Children.Add(cap);
                var card = new Border { Background = Theme.Card, BorderBrush = key == look ? Theme.Pen : Theme.Line, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(12), Padding = new Thickness(4, 8, 4, 6), Margin = new Thickness(0, 0, 8, 0), Child = lt };
                lookCards.Add(Tuple.Create(key, card));
                looks.Children.Add(Ui.Btn(card, delegate
                {
                    if (key == "image")
                    {
                        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.ico", Title = L("Pick a logo", "Escolha um logo") };
                        if (dlg.ShowDialog(this) != true) return;
                        imagePath = dlg.FileName; Say(L("Ooh, custom.", "Opa, personalizado."));
                    }
                    else Say(key == "agent" ? L("Hey, that's me!", "Ei, esse sou eu!") : key == "letter" ? L("Minimal. I like it.", "Minimalista. Gostei.") : L("Classic.", "Clássico."));
                    look = key; foreach (var lc in lookCards) lc.Item2.BorderBrush = lc.Item1 == key ? Theme.Pen : Theme.Line; Preview(true);
                }));
            }
            col.Children.Add(looks);
            col.Children.Add(Ui.Toggle(L("Also add a desktop shortcut", "Criar atalho na Área de Trabalho"), null, desktop, delegate (bool on) { desktop = on; }));
            var bt = Ui.Toggle(L("Show the first letter as a badge", "Mostrar a inicial como selo"), null, !hideBadge, delegate (bool on) { hideBadge = !on; Preview(true); }); bt.Margin = new Thickness(0, 8, 0, 0); col.Children.Add(bt);
            TextBlock lbl;
            col.Children.Add(Actions(L("Continue", "Continuar"), delegate
            {
                if (cloneName.Trim().Length == 0) { nameErr.Text = L("Give the clone a name.", "Dê um nome ao clone."); box.Focus(); return; }
                var slug = Profile.MakeSlug(cloneName);
                if (ProfileStore.Load().Profiles.Any(x => x.RecipeId == (picked == null ? "" : picked.Recipe.Id) && x.Slug == slug)) { nameErr.Text = L("You already have a clone with this name.", "Você já tem um clone com esse nome."); return; }
                Go(3);
            }, true, out lbl));
            Dispatcher.BeginInvoke(new Action(delegate { Preview(false); }), System.Windows.Threading.DispatcherPriority.Loaded);
            return Scroll(col);
        }

        static TextBlock Label(string s) { var t = Ui.Text(s, 12, FontWeights.SemiBold, Theme.Muted); t.Margin = new Thickness(0, 4, 0, 6); return t; }

        // ---------- step 4: shortcut ----------
        bool recording; Border hkBox; WrapPanel hkKeys; TextBlock hkHint; TextBlock finishLabel;
        static readonly string[] Reserved = { "Alt+Tab", "Alt+F4", "Ctrl+Alt+Delete", "Win+L", "Win+D", "Win+E", "Win+R", "Win+Tab", "Ctrl+Shift+Escape", "Win+V", "Win+I" };

        object Shortcut()
        {
            bubbleText.Text = L("One shortcut. All your agents.", "Um atalho. Todos os agentes.");
            PoseArt("spy-celebrate.png", 240, delegate (Agent a)
            {
                SquashHop(a); Lift(a, 0, -14, 0);
                Fx.Burst(fx, Center(a.Img, .3, .25), 18, 110);
                Say(L("That's the spirit!", "É isso aí!"));
            });
            var col = Column(L("One shortcut to switch", "Um atalho para trocar"),
                L("AgentDock waits quietly by the clock. Press the shortcut from anywhere to open your clones.",
                  "O AgentDock fica quietinho perto do relógio. Aperte o atalho de qualquer lugar para abrir seus clones."));
            hkKeys = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            hkBox = new Border { MinHeight = 56, Background = Theme.Card, BorderBrush = Theme.Line, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 8, 12, 8), Child = hkKeys };
            RenderKeys();
            var rec = Ui.Btn(hkBox, delegate { recording = true; hkBox.BorderBrush = Theme.Accent; hkKeys.Children.Clear(); hkKeys.Children.Add(Ui.Text(L("Press your combination…", "Aperte a combinação…"), 13, FontWeights.SemiBold, Theme.Accent)); Hint(L("Use at least one of Ctrl, Alt, Shift or Win. Esc cancels.", "Use Ctrl, Alt, Shift ou Win. Esc cancela."), Theme.Muted); Say(L("Go on, I'm listening.", "Manda, tô ouvindo.")); });
            var tryFace = new Border { BorderBrush = Theme.Pen, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(12), Background = Theme.Card, Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(10, 0, 0, 0), Child = Ui.Text("▶  " + L("Try it now", "Testar agora"), 13.5, FontWeights.SemiBold, Theme.Ink) };
            var tryBtn = Ui.Btn(tryFace, delegate { AppHost.ShowPicker(DisplayFor(Draft()), tint); });
            var rr = new DockPanel(); DockPanel.SetDock(tryBtn, Dock.Right); rr.Children.Add(tryBtn); rr.Children.Add(rec);
            col.Children.Add(rr);
            hkHint = Ui.Text(L("Click the field and press the keys you want.", "Clique no campo e aperte as teclas que quiser."), 12.5, FontWeights.Normal, Theme.Muted); hkHint.Margin = new Thickness(0, 8, 0, 14);
            col.Children.Add(hkHint);
            col.Children.Add(new Border { BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 0, 0, 12) });
            col.Children.Add(Ui.Toggle(L("Start with Windows", "Iniciar com o Windows"), L("Stays in the tray with no window. Uses very little memory.", "Fica na bandeja, sem janela. Usa pouquíssima memória."), startWin, delegate (bool on) { startWin = on; }));
            var t2 = Ui.Toggle(L("Show an icon by the clock", "Ícone perto do relógio"), L("Click it to open the same list.", "Clique nele para abrir a mesma lista."), tray, delegate (bool on) { tray = on; }); t2.Margin = new Thickness(0, 10, 0, 0); col.Children.Add(t2);
            col.Children.Add(Actions(L("Create and open", "Criar e abrir"), Finish, true, out finishLabel));
            return Scroll(col);
        }

        void RenderKeys()
        {
            hkKeys.Children.Clear();
            var parts = hotkey.Split('+');
            for (int i = 0; i < parts.Length; i++)
            {
                if (i > 0) hkKeys.Children.Add(new TextBlock { Text = "+", Margin = new Thickness(6, 4, 6, 0), Foreground = Theme.Muted, FontWeight = FontWeights.SemiBold });
                var k = parts[i] == "Space" ? L("Space", "Espaço") : parts[i];
                var kb = new Border { Background = Theme.Soft, BorderBrush = Theme.Line, BorderThickness = new Thickness(1, 1, 1, 3), CornerRadius = new CornerRadius(7), Padding = new Thickness(10, 3, 10, 4), Child = new TextBlock { Text = k, FontFamily = Theme.Mono, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Theme.Ink } };
                if (!Ui.Reduced) { var tt = new TranslateTransform(0, -6); kb.RenderTransform = tt; kb.Opacity = 0; Ui.AnimEl(kb, UIElement.OpacityProperty, 1, 200 + i * 60); Ui.Anim(tt, TranslateTransform.YProperty, 0, 350 + i * 60, Ui.Spring()); }
                hkKeys.Children.Add(kb);
            }
        }

        void Hint(string text, Brush color) { if (hkHint != null) { hkHint.Text = text; hkHint.Foreground = color; } }

        void Shake(FrameworkElement el)
        {
            if (Ui.Reduced) return;
            var tt = new TranslateTransform(); el.RenderTransform = tt;
            var kf = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(400) };
            foreach (var v in new[] { -5.0, 5, -4, 4, -2, 0 }) kf.KeyFrames.Add(new LinearDoubleKeyFrame(v));
            tt.BeginAnimation(TranslateTransform.XProperty, kf);
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            if (!recording) return;
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape) { recording = false; hkBox.BorderBrush = Theme.Line; RenderKeys(); Hint("", Theme.Muted); return; }
            if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftShift || key == Key.RightShift || key == Key.LeftAlt || key == Key.RightAlt || key == Key.LWin || key == Key.RWin) return;
            var mods = new List<string>();
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) mods.Add("Ctrl");
            if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0) mods.Add("Alt");
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) mods.Add("Shift");
            if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) mods.Add("Win");
            if (mods.Count == 0) { Shake(hkBox); Hint(L("Add Ctrl, Alt, Shift or Win to the combination.", "Inclua Ctrl, Alt, Shift ou Win na combinação."), Theme.Warn); Say(L("Hmm, that one's too plain.", "Hmm, essa é simples demais.")); return; }
            string kn = key >= Key.D0 && key <= Key.D9 ? ((int)(key - Key.D0)).ToString() : key.ToString();
            var combo = string.Join("+", mods) + "+" + kn;
            if (Reserved.Contains(combo)) { Shake(hkBox); Hint(combo + L(" is used by Windows. Pick another one.", " já é do Windows. Escolha outro."), Theme.Warn); Say(L("Taken, sorry.", "Essa já tem dono.")); return; }
            hotkey = combo; recording = false; hkBox.BorderBrush = Theme.Line; RenderKeys();
            Hint(mods.Contains("Win") ? L("Combinations with Win may already be taken. If it doesn't work, pick another.", "Combinações com Win podem já estar em uso. Se não funcionar, escolha outra.") : L("Saved. It works as soon as you finish.", "Salvo. Funciona assim que você concluir."), mods.Contains("Win") ? Theme.Warn : Theme.Ok);
            Say(L("Nice combo.", "Bela combinação."));
        }

        void Finish()
        {
            if (Finished || picked == null) return;
            try
            {
                var p = CloneService.Create(picked.Recipe, cloneName.Trim(), tint, desktop, look == "image" ? imagePath : null, look, mono, hideBadge);
                Created = p;
                settings.Hotkey = hotkey; settings.StartWithWindows = startWin; settings.TrayIcon = tray; settings.Onboarded = true; if (langChosen) settings.Lang = lang;
                settings.Save(); settings.ApplyStartup();
                Finished = true;
                finishLabel.Text = L("Opening ", "Abrindo ") + p.DisplayName + "…";
                trail.GoTo(3, true, true, delegate
                {
                    Say(L("Mission complete!", "Missão cumprida!"));
                    var a = artHost.Children.OfType<Grid>().FirstOrDefault();
                    Fx.Burst(fx, new Point(fx.ActualWidth / 2, 140), 40, 220);
                    var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
                    var scheme = Links.SchemeFor(p.RecipeId);
                    if (scheme != null && !Links.IsActive(scheme))
                    {
                        // Same window, one more panel: turn on sign-in so this clone's login comes back to it.
                        t.Tick += delegate
                        {
                            t.Stop(); LinkStepShown = true;
                            Say(L("One more thing: sign-in.", "Só mais uma coisa: o login."));
                            var panel = new LinkSetupPanel(p.Recipe, true);
                            panel.Finished += delegate { Close(); };
                            Ui.Swap(copyHost, delegate { copyHost.Content = Scroll(panel); });
                        };
                    }
                    else t.Tick += delegate { t.Stop(); Close(); };
                    t.Start();
                });
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "AgentDock", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
    }
}
