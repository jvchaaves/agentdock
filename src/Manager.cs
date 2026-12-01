using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Path = System.IO.Path;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace AgentDock
{
    /// <summary>
    /// "Manage clones": the list of clones on the left, a live editor for the selected one on the
    /// right (name, color, look, badge, shortcuts), plus open / folder / delete and app settings.
    /// </summary>
    public sealed class Manager : Window
    {
        readonly string lang;
        string L(string en, string pt) { return lang == "pt" ? pt : en; }

        readonly StackPanel list = new StackPanel();
        readonly Grid detail = new Grid();
        readonly List<Tuple<Profile, Border, Ellipse, TextBlock>> rows = new List<Tuple<Profile, Border, Ellipse, TextBlock>>();
        readonly DispatcherTimer poll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        TextBlock countText;
        Profile current;

        // editor state for the selected clone
        string eName, eTint, eLook, eImage; bool eMono, eHideBadge, eDesktop; bool dirty;
        Image pvBig; TextBlock pvName, saveLabel, nameErr; Border saveWrap;
        System.Drawing.Bitmap baseCache; string baseKey;

        public Manager()
        {
            var s = Settings.Load();
            lang = !string.IsNullOrEmpty(s.Lang) ? s.Lang : (System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pt" ? "pt" : "en");
            Title = L("AgentDock · Clones", "AgentDock · Clones");
            Width = 1000; Height = 700; MinWidth = 860; MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Theme.Win; FontFamily = Theme.Body;
            try { Icon = BitmapFrame.Create(Assets.Open("spy-icon.png")); } catch { }

            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // ---------- left: clone list ----------
            var left = new DockPanel { Background = Theme.Paper };
            var head = new StackPanel { Margin = new Thickness(22, 22, 22, 10) };
            var hrow = new StackPanel { Orientation = Orientation.Horizontal };
            var spy = new Image { Width = 44, Height = 44, Margin = new Thickness(0, 0, 10, 0) };
            try { spy.Source = Ui.Img("spy-icon.png"); } catch { }
            var ht = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            ht.Children.Add(Ui.Text(L("Your clones", "Seus clones"), 22, FontWeights.SemiBold, Theme.Ink, Theme.Display));
            countText = Ui.Text("", 12.5, FontWeights.Normal, Theme.Muted); ht.Children.Add(countText);
            hrow.Children.Add(spy); hrow.Children.Add(ht);
            head.Children.Add(hrow);
            TextBlock nl;
            var newBtn = Ui.Cta(L("+  New clone", "+  Novo clone"), delegate { AppHost.OpenWizard(1); }, out nl);
            newBtn.Margin = new Thickness(0, 16, 0, 4);
            head.Children.Add(newBtn);
            DockPanel.SetDock(head, Dock.Top); left.Children.Add(head);

            var settings = SettingsPanel(s);
            DockPanel.SetDock(settings, Dock.Bottom); left.Children.Add(settings);

            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list, Padding = new Thickness(14, 4, 14, 8) };
            left.Children.Add(sv);
            var leftEdge = new Border { BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 0, 1, 0), Child = left };
            Grid.SetColumn(leftEdge, 0); root.Children.Add(leftEdge);

            // ---------- right: editor ----------
            var rightBg = new Border { Background = Theme.PaperDots(), Child = detail };
            Grid.SetColumn(rightBg, 1); root.Children.Add(rightBg);
            Content = root;

            poll.Tick += delegate { RefreshRunning(); };
            Loaded += delegate { Reload(null); poll.Start(); };
            Closed += delegate { poll.Stop(); if (baseCache != null) baseCache.Dispose(); };
            Activated += delegate { if (rows.Count != ProfileStore.Load().Profiles.Count) Reload(current == null ? null : current.Id); };
        }

        // ---------------------------------------------------------------- list

        public void Reload(string selectId)
        {
            rows.Clear(); list.Children.Clear();
            var all = ProfileStore.Load().Profiles.OrderBy(p => p.RecipeId).ThenBy(p => p.Name).ToList();
            countText.Text = all.Count == 0 ? L("No clones yet", "Nenhum clone ainda") : all.Count == 1 ? L("1 clone", "1 clone") : all.Count + " clones";
            string lastRecipe = null;
            foreach (var p in all)
            {
                if (p.RecipeId != lastRecipe)
                {
                    lastRecipe = p.RecipeId;
                    var g = Ui.Text((p.Recipe == null ? p.RecipeId : p.Recipe.DisplayName).ToUpperInvariant(), 11, FontWeights.Bold, Theme.Muted);
                    g.Margin = new Thickness(8, list.Children.Count == 0 ? 6 : 14, 0, 6);
                    list.Children.Add(g);
                }
                var pp = p;
                var icon = new Image { Width = 36, Height = 36, Source = Ui.FromFile(p.IconPath, 72) };
                var name = Ui.Text(p.DisplayName, 14, FontWeights.SemiBold, Theme.Ink); name.TextTrimming = TextTrimming.CharacterEllipsis; name.TextWrapping = TextWrapping.NoWrap;
                var dot = new Ellipse { Width = 7, Height = 7, Fill = Theme.Ok, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
                var st = Ui.Text("", 11.5, FontWeights.Normal, Theme.Muted);
                var sr = new StackPanel { Orientation = Orientation.Horizontal }; sr.Children.Add(dot); sr.Children.Add(st);
                var np = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; np.Children.Add(name); np.Children.Add(sr);
                var dp = new DockPanel(); DockPanel.SetDock(icon, Dock.Left); dp.Children.Add(icon); dp.Children.Add(np);
                var card = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 9, 10, 9), Margin = new Thickness(0, 0, 0, 4), BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Background = Brushes.Transparent, Child = dp };
                var btn = Ui.Btn(card, delegate { Select(pp); });
                btn.MouseEnter += delegate { if (current == null || current.Id != pp.Id) card.Background = Theme.Soft; };
                btn.MouseLeave += delegate { if (current == null || current.Id != pp.Id) card.Background = Brushes.Transparent; };
                btn.MouseDoubleClick += delegate { AppHost.LaunchClone(pp); };
                rows.Add(Tuple.Create(pp, card, dot, st));
                list.Children.Add(btn);
            }
            ScanNow(); ApplyRunning();
            var sel = all.FirstOrDefault(p => p.Id == selectId) ?? all.FirstOrDefault();
            if (sel != null) Select(sel); else ShowEmpty();
        }

        // Clones with a running process. A clone can be open without an AgentDock watcher (e.g. after
        // AgentDock was updated), so the process list is the source of truth; the watcher mutex is
        // only a fast hint. The scan runs off the UI thread.
        int slideDir;
        HashSet<string> running = new HashSet<string>();
        bool scanning;

        bool IsRunning(Profile p)
        {
            if (running.Contains(p.Id)) return true;
            try { using (Mutex.OpenExisting(@"Local\AgentDock.Watch." + p.Id)) return true; }
            catch { return false; }
        }

        void ScanNow() { running = Taskbar.RunningClones(rows.Select(r => r.Item1).ToList()); }

        void RefreshRunning()
        {
            if (scanning) return;
            scanning = true;
            var clones = rows.Select(r => r.Item1).ToList();
            ThreadPool.QueueUserWorkItem(delegate
            {
                var set = Taskbar.RunningClones(clones);
                Dispatcher.BeginInvoke(new Action(delegate { running = set; scanning = false; ApplyRunning(); }));
            });
        }

        void ApplyRunning()
        {
            foreach (var r in rows)
            {
                bool on = IsRunning(r.Item1);
                r.Item3.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                r.Item4.Text = on ? L("Open now", "Aberto agora") : L("Closed", "Fechado");
            }
            if (current != null && heroMeta != null)
            {
                bool on = IsRunning(current);
                heroMeta.Text = (current.Recipe == null ? "" : current.Recipe.DisplayName + " · ") + (on ? L("open now", "aberto agora") : L("closed", "fechado")) + CreatedText(current);
                heroOpen.Text = on ? L("Show", "Mostrar") : L("Open", "Abrir");
            }
        }
        TextBlock heroMeta, heroOpen;

        void Select(Profile p)
        {
            if (dirty && current != null && current.Id != p.Id)
            {
                var r = MessageBox.Show(this, L("Save changes to " + current.DisplayName + "?", "Salvar as alterações em " + current.DisplayName + "?"), "AgentDock", MessageBoxButton.YesNoCancel);
                if (r == MessageBoxResult.Cancel) return;
                if (r == MessageBoxResult.Yes && !Save()) return;
            }
            // direction of the move in the list: the editor slides in from that side
            int from = current == null ? -1 : rows.FindIndex(r => r.Item1.Id == current.Id);
            int to = rows.FindIndex(r => r.Item1.Id == p.Id);
            slideDir = from < 0 || from == to ? 0 : (to > from ? 1 : -1);
            current = p;
            foreach (var r in rows)
            {
                bool on = r.Item1.Id == p.Id;
                r.Item2.BorderBrush = on ? Theme.Line : Brushes.Transparent;
                r.Item2.Background = on ? Theme.Soft : Brushes.Transparent;
                if (on && !Ui.Reduced)
                {
                    // the selected row settles in with a small press
                    var sc = new ScaleTransform(.97, .97); r.Item2.RenderTransformOrigin = new Point(.5, .5); r.Item2.RenderTransform = sc;
                    Ui.Anim(sc, ScaleTransform.ScaleXProperty, 1, 320, Ui.Spring()); Ui.Anim(sc, ScaleTransform.ScaleYProperty, 1, 320, Ui.Spring());
                }
            }
            eName = p.Name; eTint = p.TintHex; eLook = p.EffectiveLook; eImage = null; eMono = p.Mono; eHideBadge = p.HideBadge; eDesktop = p.DesktopShortcut;
            dirty = false;
            BuildEditor();
        }

        void ShowEmpty()
        {
            current = null; detail.Children.Clear();
            var c = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Width = 360 };
            var img = new Image { Width = 170, Height = 170 };
            try { img.Source = Ui.Img("spy-wave.png"); } catch { }
            c.Children.Add(img);
            var t = Ui.Text(L("No clones yet", "Nenhum clone ainda"), 24, FontWeights.SemiBold, Theme.Ink, Theme.Display); t.TextAlignment = TextAlignment.Center; c.Children.Add(t);
            var d = Ui.Text(L("Make a second Claude, Cursor or ChatGPT with its own login.", "Crie um segundo Claude, Cursor ou ChatGPT com login próprio."), 14, FontWeights.Normal, Theme.Muted); d.TextAlignment = TextAlignment.Center; d.Margin = new Thickness(0, 6, 0, 18); c.Children.Add(d);
            TextBlock l; var b = Ui.Cta(L("Create the first one", "Criar o primeiro"), delegate { AppHost.OpenWizard(1); }, out l); b.HorizontalAlignment = HorizontalAlignment.Center; c.Children.Add(b);
            detail.Children.Add(c);
        }

        // ---------------------------------------------------------------- editor

        Profile Draft()
        {
            var p = new Profile { Id = current.Id, Name = eName, Slug = current.Slug, RecipeId = current.RecipeId, TintHex = eTint, Look = eLook, Mono = eMono, HideBadge = eHideBadge, LogoPath = current.LogoPath };
            p.Badge = string.IsNullOrWhiteSpace(eName) ? "?" : eName.Trim().Substring(0, 1).ToUpperInvariant();
            return p;
        }

        System.Drawing.Bitmap BaseFor()
        {
            var app = AppDetector.Detect(current.Recipe);
            var img = eImage ?? (File.Exists(current.StoredLogoPath) ? current.StoredLogoPath : null);
            string key = eLook + "|" + (eLook == "agent" ? Assets.FaceNameFor(eTint) : eLook == "image" ? img : (app == null ? "" : app.IconSource));
            if (key == baseKey && baseCache != null) return baseCache;
            if (baseCache != null) baseCache.Dispose();
            baseCache = eLook == "agent" ? Assets.FaceFor(eTint)
                : eLook == "image" && img != null ? IconComposer.LoadImageFile(img)
                : (app == null ? null : IconComposer.ExtractAppIcon(app.IconSource, 256));
            baseKey = key; return baseCache;
        }

        void Changed(bool bump)
        {
            dirty = true;
            if (saveWrap != null) { saveWrap.Opacity = 1; saveWrap.IsHitTestVisible = true; }
            Preview(bump);
        }

        void Preview(bool bump)
        {
            if (pvBig == null || current == null) return;
            var p = Draft();
            using (var bmp = IconComposer.ComposeFor(p, BaseFor(), 256)) pvBig.Source = Ui.FromGdi(bmp);
            pvName.Text = p.DisplayName;
            if (bump && !Ui.Reduced)
            {
                var sc = (ScaleTransform)pvBig.RenderTransform; sc.ScaleX = .9; sc.ScaleY = .9;
                Ui.Anim(sc, ScaleTransform.ScaleXProperty, 1, 450, Ui.Bounce()); Ui.Anim(sc, ScaleTransform.ScaleYProperty, 1, 450, Ui.Bounce());
            }
        }

        static TextBlock Label(string s) { var t = Ui.Text(s, 12, FontWeights.SemiBold, Theme.Muted); t.Margin = new Thickness(0, 14, 0, 6); return t; }

        static Border Card(UIElement child)
        {
            return new Border { Background = Theme.Card, BorderBrush = Theme.Line, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(16), Padding = new Thickness(20, 16, 20, 18), Margin = new Thickness(0, 0, 0, 14), Child = child };
        }

        void BuildEditor()
        {
            detail.Children.Clear();
            var p = current;
            var col = new StackPanel { Margin = new Thickness(30, 24, 30, 30), MaxWidth = 620 };

            // hero: big icon, name, primary actions
            pvBig = new Image { Width = 104, Height = 104, RenderTransformOrigin = new Point(.5, .5), RenderTransform = new ScaleTransform(1, 1), VerticalAlignment = VerticalAlignment.Center };
            pvName = Ui.Text(p.DisplayName, 26, FontWeights.SemiBold, Theme.Ink, Theme.Display);
            var running = IsRunning(p);
            var meta = Ui.Text((p.Recipe == null ? "" : p.Recipe.DisplayName + " · ") + (running ? L("open now", "aberto agora") : L("closed", "fechado")) + CreatedText(p), 12.5, FontWeights.Normal, Theme.Muted);
            var acts = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            TextBlock ol;
            acts.Children.Add(Ui.Cta(running ? L("Show", "Mostrar") : L("Open", "Abrir"), delegate { AppHost.LaunchClone(current); }, out ol));
            heroMeta = meta; heroOpen = ol;
            var folder = Ui.Ghost(L("Data folder", "Pasta de dados"), delegate { try { Directory.CreateDirectory(current.Folder); Process.Start("explorer.exe", "\"" + current.Folder + "\""); } catch { } });
            folder.Margin = new Thickness(10, 0, 0, 0); acts.Children.Add(folder);
            var info = new StackPanel { Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(pvName); info.Children.Add(meta); info.Children.Add(acts);
            var hero = new DockPanel(); DockPanel.SetDock(pvBig, Dock.Left); hero.Children.Add(pvBig); hero.Children.Add(info);
            hero.Margin = new Thickness(0, 0, 0, 18);
            col.Children.Add(hero);

            // ---- appearance card
            var ap = new StackPanel();
            ap.Children.Add(Ui.Text(L("Appearance", "Aparência"), 16, FontWeights.SemiBold, Theme.Ink, Theme.Display));
            ap.Children.Add(Ui.Text(L("How it shows on the taskbar, Start and desktop. Applies the next time it opens.", "Como ele aparece na barra de tarefas, no Iniciar e na Área de Trabalho. Vale na próxima vez que abrir."), 12.5, FontWeights.Normal, Theme.Muted));

            ap.Children.Add(Label(L("Name", "Nome")));
            var prefix = Ui.Text((p.Recipe == null ? "" : p.Recipe.DisplayName) + " ", 14, FontWeights.SemiBold, Theme.Muted); prefix.VerticalAlignment = VerticalAlignment.Center;
            var box = new TextBox { Text = eName, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Theme.Ink, CaretBrush = Theme.Ink, FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 24 };
            var nr = new DockPanel(); DockPanel.SetDock(prefix, Dock.Left); nr.Children.Add(prefix); nr.Children.Add(box);
            var nameBox = new Border { Background = Theme.Win, BorderBrush = Theme.Line, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 8, 12, 8), Child = nr };
            box.GotKeyboardFocus += delegate { nameBox.BorderBrush = Theme.Pen; }; box.LostKeyboardFocus += delegate { nameBox.BorderBrush = Theme.Line; };
            box.TextChanged += delegate { eName = box.Text; nameErr.Text = ""; Changed(false); };
            ap.Children.Add(nameBox);
            nameErr = Ui.Text("", 12, FontWeights.Normal, Theme.B("#d14343")); ap.Children.Add(nameErr);

            ap.Children.Add(Label(L("Color", "Cor")));
            var sw = new WrapPanel();
            var dots = new List<Border>();
            foreach (var hx in Profile.Palette)
            {
                var hex = hx;
                var d = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = Theme.B(hex), Margin = new Thickness(0, 0, 8, 8), BorderBrush = Theme.Pen, BorderThickness = new Thickness(string.Equals(hex, eTint, StringComparison.OrdinalIgnoreCase) ? 3 : 0) };
                dots.Add(d);
                sw.Children.Add(Ui.Btn(d, delegate { eTint = hex; foreach (var x in dots) x.BorderThickness = new Thickness(x == d ? 3 : 0); Changed(true); }));
            }
            var rainbow = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 8, 8), Background = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Theme.C("#ff453a"), 0), new GradientStop(Theme.C("#ff9f0a"), .2), new GradientStop(Theme.C("#34c759"), .4), new GradientStop(Theme.C("#64d2ff"), .6), new GradientStop(Theme.C("#5b8def"), .8), new GradientStop(Theme.C("#bf5af2"), 1) }, 45) };
            rainbow.ToolTip = L("Custom color", "Outra cor");
            sw.Children.Add(Ui.Btn(rainbow, delegate
            {
                using (var dlg = new System.Windows.Forms.ColorDialog { FullOpen = true, Color = IconComposer.ParseHex(eTint) })
                    if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    { eTint = "#" + dlg.Color.R.ToString("X2") + dlg.Color.G.ToString("X2") + dlg.Color.B.ToString("X2"); foreach (var x in dots) x.BorderThickness = new Thickness(0); Changed(true); }
            }));
            ap.Children.Add(sw);

            ap.Children.Add(Label(L("Look", "Visual")));
            var looks = new UniformGrid { Columns = 4 };
            var lookCards = new List<Tuple<string, Border>>();
            var app = AppDetector.Detect(p.Recipe);
            foreach (var k in new[] { "app", "agent", "letter", "image" })
            {
                var key = k;
                var dp = Draft(); dp.Look = key;
                System.Drawing.Bitmap b = key == "agent" ? Assets.FaceFor(eTint) : key == "app" && app != null ? IconComposer.ExtractAppIcon(app.IconSource, 128)
                    : key == "image" && File.Exists(p.StoredLogoPath) ? IconComposer.LoadImageFile(p.StoredLogoPath) : null;
                FrameworkElement glyph;
                if (key == "image" && b == null) glyph = new TextBlock { Text = "⬆", FontSize = 20, Foreground = Theme.Muted, HorizontalAlignment = HorizontalAlignment.Center, Height = 40 };
                else using (var bmp = IconComposer.ComposeFor(dp, b, 64)) glyph = new Image { Width = 40, Height = 40, Source = Ui.FromGdi(bmp) };
                if (b != null) b.Dispose();
                var lt = new StackPanel(); lt.Children.Add(glyph);
                var cap = Ui.Text(key == "app" ? L("App logo", "Logo do app") : key == "agent" ? L("Agent", "Agente") : key == "letter" ? L("Initial", "Inicial") : L("Your image", "Imagem sua"), 11.5, FontWeights.Normal, Theme.Muted);
                cap.TextAlignment = TextAlignment.Center; cap.Margin = new Thickness(0, 4, 0, 0); lt.Children.Add(cap);
                var card = new Border { Background = Theme.Win, BorderBrush = key == eLook ? Theme.Pen : Theme.Line, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(12), Padding = new Thickness(4, 8, 4, 6), Margin = new Thickness(0, 0, 8, 0), Child = lt };
                lookCards.Add(Tuple.Create(key, card));
                looks.Children.Add(Ui.Btn(card, delegate
                {
                    if (key == "image")
                    {
                        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.ico", Title = L("Pick a logo", "Escolha um logo") };
                        if (dlg.ShowDialog(this) != true) return;
                        eImage = dlg.FileName;
                    }
                    eLook = key; foreach (var lc in lookCards) lc.Item2.BorderBrush = lc.Item1 == key ? Theme.Pen : Theme.Line; Changed(true);
                }));
            }
            ap.Children.Add(looks);
            var tg = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
            tg.Children.Add(Ui.Toggle(L("Black & white", "Preto e branco"), null, eMono, delegate (bool on) { eMono = on; Changed(true); }));
            var bt = Ui.Toggle(L("Show the first letter as a badge", "Mostrar a inicial como selo"), null, !eHideBadge, delegate (bool on) { eHideBadge = !on; Changed(true); }); bt.Margin = new Thickness(0, 10, 0, 0); tg.Children.Add(bt);
            var dt = Ui.Toggle(L("Desktop shortcut", "Atalho na Área de Trabalho"), L("Start menu shortcut is always there.", "O atalho no Iniciar sempre existe."), eDesktop, delegate (bool on) { eDesktop = on; Changed(false); }); dt.Margin = new Thickness(0, 10, 0, 0); tg.Children.Add(dt);
            // this clone's own shortcut (saved right away, not with "Save changes")
            var kl = Ui.Text(L("Shortcut to open this clone", "Atalho para abrir este clone"), 12, FontWeights.SemiBold, Theme.Muted); kl.Margin = new Thickness(0, 16, 0, 6);
            tg.Children.Add(kl);
            FrameworkElement cview;
            var cr = MakeRecorder(delegate { return current == null ? null : current.Hotkey; }, SaveCloneHotkey, L("None. e.g. Ctrl+Shift+1", "Nenhum. Ex.: Ctrl+Shift+1"), out cview, true);
            if (current != null && AppHost.FailedCloneHotkeys.Contains(current.Id)) { cr.Hint.Foreground = Theme.Warn; cr.Hint.Text = L("Another app took this shortcut. Pick another.", "Outro app pegou este atalho. Escolha outro."); }
            tg.Children.Add(cview);
            ap.Children.Add(tg);

            // save bar inside the card
            TextBlock sl;
            var save = Ui.Cta(L("Save changes", "Salvar alterações"), delegate { Save(); }, out sl);
            saveLabel = sl;
            var revert = Ui.Ghost(L("Discard", "Descartar"), delegate { dirty = false; Select(current); });
            revert.Margin = new Thickness(10, 0, 0, 0);
            var sbar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 18, 0, 0) };
            sbar.Children.Add(save); sbar.Children.Add(revert);
            saveWrap = new Border { Child = sbar, Opacity = .45, IsHitTestVisible = false };
            ap.Children.Add(saveWrap);
            col.Children.Add(Card(ap));

            // ---- login links card
            var ln = new StackPanel();
            var scheme = Links.SchemeFor(p.RecipeId);
            bool active = Links.IsActive(scheme);
            var lh = new StackPanel { Orientation = Orientation.Horizontal };
            lh.Children.Add(Ui.Text(L("Sign-in", "Login"), 16, FontWeights.SemiBold, Theme.Ink, Theme.Display));
            if (scheme != null)
                lh.Children.Add(new Border { Background = active ? Theme.Ok : Theme.Warn, CornerRadius = new CornerRadius(999), Padding = new Thickness(8, 1, 8, 2), Margin = new Thickness(10, 2, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = Ui.Text(active ? L("on", "ativo") : L("off", "desativado"), 11, FontWeights.SemiBold, Brushes.White) });
            ln.Children.Add(lh);
            ln.Children.Add(Ui.Text(scheme == null
                ? L("This app signs in inside its own window; nothing to set up.", "Esse app faz login na própria janela; não precisa configurar nada.")
                : active
                    ? L("Logins from the browser go back to the " + (p.Recipe == null ? "app" : p.Recipe.DisplayName) + " that asked for them. Nothing leaves your PC.", "Os logins do navegador voltam para o " + (p.Recipe == null ? "app" : p.Recipe.DisplayName) + " que pediu. Nada sai do seu PC.")
                    : L("Turn it on so signing in from the browser opens " + p.DisplayName + " instead of the original.", "Ative para o login do navegador abrir o " + p.DisplayName + " em vez do original."),
                12.5, FontWeights.Normal, Theme.Muted));
            if (scheme != null)
            {
                var lb = Ui.Ghost(active ? L("Test again", "Testar de novo") : L("Turn on sign-in", "Ativar login"), delegate { AppHost.OpenLinkSetup(current.Recipe, delegate { if (current != null) Select(current); }); });
                lb.HorizontalAlignment = HorizontalAlignment.Left; lb.Margin = new Thickness(0, 12, 0, 0);
                ln.Children.Add(lb);
            }
            col.Children.Add(Card(ln));

            // ---- danger zone
            var dz = new StackPanel();
            dz.Children.Add(Ui.Text(L("Delete clone", "Apagar clone"), 16, FontWeights.SemiBold, Theme.Ink, Theme.Display));
            dz.Children.Add(Ui.Text(L("Removes its shortcuts. You can also erase its login, chats and settings.", "Remove os atalhos. Você também pode apagar o login, as conversas e as configurações dele."), 12.5, FontWeights.Normal, Theme.Muted));
            var confirm = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 12, 0, 0) };
            var red = Theme.B("#d14343");
            Func<string, Brush, Action, Button> danger = (text, brush, act) =>
                Ui.Btn(new Border { BorderBrush = brush, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 9, 14, 9), Margin = new Thickness(0, 0, 10, 0), Child = Ui.Text(text, 13.5, FontWeights.SemiBold, brush) }, act);
            var crow = new WrapPanel();
            crow.Children.Add(danger(L("Delete and erase data", "Apagar e limpar dados"), red, delegate { Remove(true); }));
            crow.Children.Add(danger(L("Delete, keep data", "Apagar, manter dados"), Theme.Muted, delegate { Remove(false); }));
            crow.Children.Add(Ui.Btn(Ui.Text(L("Cancel", "Cancelar"), 13.5, FontWeights.SemiBold, Theme.Muted), delegate { confirm.Visibility = Visibility.Collapsed; }));
            confirm.Children.Add(Ui.Text(L("Sure? This can't be undone.", "Certeza? Não dá para desfazer."), 13, FontWeights.SemiBold, red));
            crow.Margin = new Thickness(0, 8, 0, 0); confirm.Children.Add(crow);
            var del = danger(L("Delete…", "Apagar…"), red, delegate { confirm.Visibility = Visibility.Visible; });
            del.HorizontalAlignment = HorizontalAlignment.Left; del.Margin = new Thickness(0, 12, 0, 0);
            dz.Children.Add(del); dz.Children.Add(confirm);
            col.Children.Add(Card(dz));

            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = col };
            detail.Children.Add(sv);
            Preview(false);
            if (!Ui.Reduced)
            {
                // slide in from the direction of the move in the list, fade, and pop the big icon
                var tt = new TranslateTransform(0, slideDir == 0 ? 10 : 28 * slideDir); col.RenderTransform = tt; col.Opacity = 0;
                Ui.AnimEl(col, OpacityProperty, 1, 240); Ui.Anim(tt, TranslateTransform.YProperty, 0, 420, Ui.Spring());
                var ps = (ScaleTransform)pvBig.RenderTransform; ps.ScaleX = .86; ps.ScaleY = .86;
                Ui.Anim(ps, ScaleTransform.ScaleXProperty, 1, 520, Ui.Bounce()); Ui.Anim(ps, ScaleTransform.ScaleYProperty, 1, 520, Ui.Bounce());
            }
        }

        string CreatedText(Profile p)
        {
            DateTime d;
            if (string.IsNullOrEmpty(p.CreatedAt) || !DateTime.TryParse(p.CreatedAt, null, System.Globalization.DateTimeStyles.RoundtripKind, out d)) return "";
            return " · " + L("created ", "criado em ") + d.ToLocalTime().ToString(lang == "pt" ? "dd/MM/yyyy" : "MMM d, yyyy");
        }

        bool Save()
        {
            if (current == null) return true;
            var name = (eName ?? "").Trim();
            if (name.Length == 0) { nameErr.Text = L("Give the clone a name.", "Dê um nome ao clone."); return false; }
            var dup = ProfileStore.Load().Profiles.Any(x => x.Id != current.Id && x.RecipeId == current.RecipeId && x.Slug == Profile.MakeSlug(name));
            if (dup) { nameErr.Text = L("You already have a clone with this name.", "Você já tem um clone com esse nome."); return false; }
            try
            {
                current.Look = eLook; current.Mono = eMono; current.HideBadge = eHideBadge;
                string logo = eImage;
                if (eLook == "image" && logo == null && !File.Exists(current.StoredLogoPath)) current.Look = "app";
                CloneService.Edit(current, name, eTint, logo, eDesktop);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "AgentDock"); return false; }
            dirty = false;
            var id = current.Id;
            if (baseCache != null) { baseCache.Dispose(); baseCache = null; baseKey = null; }
            Reload(id);
            return true;
        }

        void Remove(bool eraseData)
        {
            if (current == null) return;
            ScanNow();
            if (eraseData && IsRunning(current))
            {
                MessageBox.Show(this, L("Close " + current.DisplayName + " first, then delete it.", "Feche o " + current.DisplayName + " antes de apagar."), "AgentDock");
                return;
            }
            try { ProfileStore.Remove(current, eraseData); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "AgentDock"); }
            dirty = false; current = null;
            Reload(null);
        }

        // ---------------------------------------------------------------- settings

        FrameworkElement SettingsPanel(Settings s)
        {
            var sp = new StackPanel { Margin = new Thickness(22, 10, 22, 18) };
            sp.Children.Add(Ui.Text(L("SETTINGS", "AJUSTES"), 11, FontWeights.Bold, Theme.Muted));
            // shortcut: keycaps + "Change" -> press the new combination
            var lbl = Ui.Text(L("Picker shortcut", "Atalho do seletor"), 13, FontWeights.SemiBold, Theme.Ink); lbl.Margin = new Thickness(0, 10, 0, 6);
            sp.Children.Add(lbl);
            FrameworkElement gview;
            globalRec = MakeRecorder(delegate { return Settings.Load().Hotkey ?? "Ctrl+Shift+Space"; }, SaveGlobalHotkey, "", out gview, false);
            sp.Children.Add(gview);
            PreviewKeyDown += OnRecordKey;

            // language: Auto (follows Windows) · EN · PT
            var ll = Ui.Text(L("Language", "Idioma"), 13, FontWeights.SemiBold, Theme.Ink); ll.Margin = new Thickness(0, 4, 0, 6);
            sp.Children.Add(ll);
            var pills = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            var curLang = s.Lang ?? "";
            foreach (var opt in new[] { "", "en", "pt" })
            {
                var o = opt; bool on = curLang == o;
                var t = Ui.Text(o == "" ? L("Auto (Windows)", "Auto (Windows)") : o.ToUpperInvariant(), 12, FontWeights.SemiBold, on ? Theme.OnAccent : Theme.Muted);
                var pb = new Border { Background = on ? Theme.Accent : Brushes.Transparent, BorderBrush = on ? Theme.Accent : Theme.Line, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(999), Padding = new Thickness(10, 3, 10, 4), Margin = new Thickness(0, 0, 6, 0), Child = t };
                pills.Children.Add(Ui.Btn(pb, delegate
                {
                    if ((Settings.Load().Lang ?? "") == o) return;
                    var st = Settings.Load(); st.Lang = o == "" ? null : o; st.Save();
                    AppHost.ReloadSettings();
                    Reopen();
                }));
            }
            sp.Children.Add(pills);
            sp.Children.Add(Ui.Toggle(L("Start with Windows", "Iniciar com o Windows"), null, s.StartWithWindows, delegate (bool on)
            {
                var st = Settings.Load(); st.StartWithWindows = on; st.Save();
                try { st.ApplyStartup(); } catch { }
            }));
            var b = new Border { BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 1, 0, 0), Child = sp };
            return b;
        }

        /// <summary>Rebuilds the window in the new language, keeping the selected clone.</summary>
        void Reopen()
        {
            var keep = current == null ? null : current.Id;
            dirty = false;
            var w = new Manager();
            w.Loaded += delegate { if (keep != null) w.Reload(keep); };
            w.Left = Left; w.Top = Top; w.Width = Width; w.Height = Height; w.WindowState = WindowState; w.WindowStartupLocation = WindowStartupLocation.Manual;
            if (Application.Current != null && Application.Current.MainWindow == this) Application.Current.MainWindow = w;
            AppHost.AdoptManager(w);
            w.Show();
            Close();
        }

        // ---------- shortcut recorder (global picker shortcut and per-clone shortcuts) ----------
        static readonly string[] Reserved = { "Alt+Tab", "Alt+F4", "Ctrl+Alt+Delete", "Win+L", "Win+D", "Win+E", "Win+R", "Win+Tab", "Ctrl+Shift+Escape", "Win+V", "Win+I" };

        /// <summary>A keycap box that records a new combination when its "Change" button is used.</summary>
        sealed class Recorder
        {
            public WrapPanel Keys = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            public Border Box;
            public TextBlock Hint;
            public Func<string> Current;          // combo shown when idle (null/empty = none)
            public Func<string, string> Save;     // saves a combo, returns an error message or null
            public string EmptyText;
        }
        Recorder recording;

        Recorder MakeRecorder(Func<string> current, Func<string, string> save, string emptyText, out FrameworkElement view, bool allowClear)
        {
            var r = new Recorder { Current = current, Save = save, EmptyText = emptyText };
            r.Box = new Border { Background = Theme.Card, BorderBrush = Theme.Line, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 6, 8, 6), Child = r.Keys, MinHeight = 36 };
            var change = Ui.Btn(Ui.Text(L("Change", "Mudar"), 12.5, FontWeights.SemiBold, Theme.Accent), delegate { StartRecording(r); });
            change.VerticalAlignment = VerticalAlignment.Center; change.Margin = new Thickness(10, 0, 0, 0);
            var row = new DockPanel(); DockPanel.SetDock(change, Dock.Right);
            if (allowClear)
            {
                var clear = Ui.Btn(Ui.Text(L("Remove", "Remover"), 12.5, FontWeights.SemiBold, Theme.Muted), delegate
                {
                    var err = r.Save(null);
                    StopRecording(r, err ?? "", err == null ? Theme.Muted : Theme.Warn);
                });
                clear.VerticalAlignment = VerticalAlignment.Center; clear.Margin = new Thickness(10, 0, 0, 0);
                DockPanel.SetDock(clear, Dock.Right); row.Children.Add(clear);
            }
            row.Children.Add(change); row.Children.Add(r.Box);
            r.Hint = Ui.Text("", 11.5, FontWeights.Normal, Theme.Muted); r.Hint.Margin = new Thickness(0, 4, 0, 6);
            var sp = new StackPanel(); sp.Children.Add(row); sp.Children.Add(r.Hint);
            RenderKeys(r);
            view = sp;
            return r;
        }

        void RenderKeys(Recorder r)
        {
            r.Keys.Children.Clear();
            var combo = r.Current();
            if (string.IsNullOrEmpty(combo)) { r.Keys.Children.Add(Ui.Text(r.EmptyText, 12.5, FontWeights.Normal, Theme.Muted)); return; }
            foreach (var part in combo.Split('+'))
                r.Keys.Children.Add(new Border { Background = Theme.Win, BorderBrush = Theme.Line, BorderThickness = new Thickness(1, 1, 1, 2.5), CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(0, 0, 4, 0), Child = new TextBlock { Text = part, FontFamily = Theme.Mono, FontSize = 11.5, Foreground = Theme.Ink } });
        }

        void StartRecording(Recorder r)
        {
            if (recording != null && recording != r) StopRecording(recording, "", Theme.Muted);
            recording = r; r.Box.BorderBrush = Theme.Accent;
            r.Keys.Children.Clear(); r.Keys.Children.Add(Ui.Text(L("Press the new combination…", "Aperte a nova combinação…"), 12.5, FontWeights.SemiBold, Theme.Accent));
            r.Hint.Foreground = Theme.Muted; r.Hint.Text = L("Use Ctrl, Alt, Shift or Win. Esc cancels.", "Use Ctrl, Alt, Shift ou Win. Esc cancela.");
            Focus();
        }

        void StopRecording(Recorder r, string hint, Brush color)
        {
            if (recording == r) recording = null;
            r.Box.BorderBrush = Theme.Line; RenderKeys(r);
            r.Hint.Foreground = color; r.Hint.Text = hint;
        }

        void OnRecordKey(object sender, KeyEventArgs e)
        {
            var r = recording;
            if (r == null) return;
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape) { StopRecording(r, "", Theme.Muted); return; }
            if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftShift || key == Key.RightShift || key == Key.LeftAlt || key == Key.RightAlt || key == Key.LWin || key == Key.RWin) return;
            var mods = new List<string>();
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) mods.Add("Ctrl");
            if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0) mods.Add("Alt");
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) mods.Add("Shift");
            if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) mods.Add("Win");
            if (mods.Count == 0) { r.Hint.Foreground = Theme.Warn; r.Hint.Text = L("Add Ctrl, Alt, Shift or Win.", "Inclua Ctrl, Alt, Shift ou Win."); return; }
            string kn = key >= Key.D0 && key <= Key.D9 ? ((int)(key - Key.D0)).ToString() : key.ToString();
            var combo = string.Join("+", mods) + "+" + kn;
            if (Reserved.Contains(combo)) { r.Hint.Foreground = Theme.Warn; r.Hint.Text = combo + L(" belongs to Windows. Try another.", " é do Windows. Tente outra."); return; }
            // already used by AgentDock itself?
            if (combo == (Settings.Load().Hotkey ?? "") && r != globalRec) { r.Hint.Foreground = Theme.Warn; r.Hint.Text = L("That one opens the picker. Try another.", "Essa abre o seletor. Tente outra."); return; }
            var owner = ProfileStore.Load().Profiles.FirstOrDefault(x => x.Hotkey == combo && (current == null || x.Id != current.Id || r == globalRec));
            if (owner != null) { r.Hint.Foreground = Theme.Warn; r.Hint.Text = combo + L(" already opens " + owner.DisplayName + ".", " já abre o " + owner.DisplayName + "."); return; }

            var err = r.Save(combo);
            StopRecording(r, err ?? L("Saved. Works from anywhere.", "Salvo. Funciona de qualquer lugar."), err == null ? Theme.Ok : Theme.Warn);
        }

        Recorder globalRec;

        string SaveGlobalHotkey(string combo)
        {
            var st = Settings.Load(); var old = st.Hotkey; st.Hotkey = combo; st.Save();
            if (AppHost.ReloadSettings()) return null;
            st.Hotkey = old; st.Save(); AppHost.ReloadSettings();
            return combo + L(" is taken by another app. Kept " + old + ".", " já é de outro app. Mantive " + old + ".");
        }

        string SaveCloneHotkey(string combo)
        {
            if (current == null) return null;
            var old = current.Hotkey;
            current.Hotkey = combo; ProfileStore.Update(current);
            AppHost.ReloadSettings();
            if (combo != null && AppHost.FailedCloneHotkeys.Contains(current.Id))
            {
                current.Hotkey = old; ProfileStore.Update(current); AppHost.ReloadSettings();
                return combo + L(" is taken by another app.", " já é de outro app.");
            }
            return combo == null ? L("Removed.", "Removido.") : null;
        }
    }
}
