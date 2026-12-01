using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using WinForms = System.Windows.Forms;

namespace AgentDock
{
    /// <summary>
    /// The always-running part: tray icon, global shortcut, single instance, floating picker.
    /// </summary>
    public static class AppHost
    {
        static Application app;
        static Settings settings;
        static WinForms.NotifyIcon tray;
        static HwndSource hotkeyWnd;
        static Picker picker;
        static Onboarding wizard;
        static Manager manager;
        const int HotkeyId = 0xAD01;

        public static void Run(bool background)
        {
            WinForms.Application.EnableVisualStyles();
            Theme.Init();
            app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            settings = Settings.Load();
            try { Links.Register(); } catch { }
            app.Startup += delegate
            {
                ListenForOtherInstances();
                ApplySettings();
                if (!settings.Onboarded) OpenWizard(0);
                else if (!background) ShowPicker(null, null);
            };
            app.Run();
        }

        // ---------- single instance ----------
        public const string ShowEventName = @"Local\AgentDock.ShowPicker";
        static void ListenForOtherInstances()
        {
            var ev = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            var t = new Thread(delegate ()
            {
                while (true) { ev.WaitOne(); app.Dispatcher.BeginInvoke(new Action(delegate { if (settings.Onboarded) ShowPicker(null, null); else OpenWizard(0); })); }
            }) { IsBackground = true };
            t.Start();
        }

        // ---------- settings: tray + hotkey ----------
        public static void ApplySettings()
        {
            if (settings.TrayIcon || !settings.Onboarded) EnsureTray(); else if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
            RegisterHotkey();
        }

        static void EnsureTray()
        {
            if (tray != null) return;
            tray = new WinForms.NotifyIcon { Text = "AgentDock", Visible = true };
            try { tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Shortcuts.LauncherExe); } catch { tray.Icon = System.Drawing.SystemIcons.Application; }
            var menu = new WinForms.ContextMenuStrip();
            menu.Items.Add(T("Open clones", "Abrir clones") + "\t" + settings.Hotkey, null, delegate { ShowPicker(null, null); });
            menu.Items.Add(T("New clone…", "Novo clone…"), null, delegate { OpenWizard(settings.Onboarded ? 1 : 0); });
            menu.Items.Add(T("Manage clones…", "Gerenciar clones…"), null, delegate { OpenManager(); });
            menu.Items.Add(T("Sign-in for clones…", "Login dos clones…"), null, delegate { OpenLinkSetup(RecipeRegistry.Claude, null); });
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add(T("Quit AgentDock", "Sair do AgentDock"), null, delegate { Quit(); });
            tray.ContextMenuStrip = menu;
            tray.MouseClick += delegate (object s, WinForms.MouseEventArgs e) { if (e.Button == WinForms.MouseButtons.Left) ShowPicker(null, null); };
        }

        static string T(string en, string pt) { return (settings.Lang ?? "") == "pt" || (string.IsNullOrEmpty(settings.Lang) && System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pt") ? pt : en; }

        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);

        /// <summary>Called by the manager after it changes settings: new shortcut, language, tray.</summary>
        public static bool ReloadSettings()
        {
            if (app == null) return true; // manager running on its own (--manager)
            settings = Settings.Load();
            if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; } // menu shows the shortcut and language
            ApplySettings();
            return hotkeyOk;
        }
        static bool hotkeyOk = true;

        // Per-clone shortcuts (e.g. Ctrl+Shift+1 opens Claude Work) use ids from CloneHotkeyBase up.
        const int CloneHotkeyBase = 0xAE00;
        static readonly Dictionary<int, string> cloneHotkeys = new Dictionary<int, string>();
        /// <summary>Clone ids whose shortcut couldn't be registered (taken by another app).</summary>
        public static readonly HashSet<string> FailedCloneHotkeys = new HashSet<string>();

        /// <summary>"Ctrl+Shift+Space" -> RegisterHotKey modifiers + virtual key. False if it can't be parsed.</summary>
        public static bool ParseCombo(string combo, out uint mods, out uint vk)
        {
            mods = 0x4000; vk = 0; // MOD_NOREPEAT
            Key key = Key.None;
            foreach (var part in (combo ?? "").Split('+'))
            {
                if (part == "Ctrl") mods |= 2; else if (part == "Alt") mods |= 1; else if (part == "Shift") mods |= 4; else if (part == "Win") mods |= 8;
                else { try { key = (Key)new KeyConverter().ConvertFromString(part); } catch { } }
            }
            if (key == Key.None) return false;
            vk = (uint)KeyInterop.VirtualKeyFromKey(key);
            return true;
        }

        static void RegisterHotkey()
        {
            if (hotkeyWnd == null)
            {
                hotkeyWnd = new HwndSource(new HwndSourceParameters("AgentDockHotkey") { Width = 0, Height = 0, WindowStyle = 0 });
                hotkeyWnd.AddHook(delegate (IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
                {
                    if (msg != 0x0312) return IntPtr.Zero;
                    int id = w.ToInt32();
                    if (id == HotkeyId) { ShowPicker(null, null); handled = true; }
                    else
                    {
                        string cid;
                        if (cloneHotkeys.TryGetValue(id, out cid)) { var p = ProfileStore.Find(cid); if (p != null) LaunchClone(p); handled = true; }
                    }
                    return IntPtr.Zero;
                });
            }
            UnregisterHotKey(hotkeyWnd.Handle, HotkeyId);
            foreach (var id in cloneHotkeys.Keys) UnregisterHotKey(hotkeyWnd.Handle, id);
            cloneHotkeys.Clear(); FailedCloneHotkeys.Clear();
            if (!settings.Onboarded) return;

            uint mods, vk;
            hotkeyOk = ParseCombo(settings.Hotkey, out mods, out vk) && RegisterHotKey(hotkeyWnd.Handle, HotkeyId, mods, vk);
            if (!hotkeyOk && tray != null) tray.ShowBalloonTip(4000, "AgentDock", T("The shortcut " + settings.Hotkey + " is taken by another app. Pick another in Manage clones.", "O atalho " + settings.Hotkey + " já está em uso por outro app. Escolha outro em Gerenciar clones."), WinForms.ToolTipIcon.Warning);

            int next = CloneHotkeyBase;
            foreach (var p in ProfileStore.Load().Profiles)
            {
                if (string.IsNullOrEmpty(p.Hotkey)) continue;
                int id = next++;
                if (ParseCombo(p.Hotkey, out mods, out vk) && RegisterHotKey(hotkeyWnd.Handle, id, mods, vk)) cloneHotkeys[id] = p.Id;
                else FailedCloneHotkeys.Add(p.Id);
            }
        }

        // ---------- windows ----------
        public static void OpenWizard(int step)
        {
            if (wizard != null) { wizard.Activate(); return; }
            wizard = new Onboarding(settings, step);
            wizard.Closed += delegate
            {
                var w = wizard; wizard = null;
                settings = Settings.Load();
                ApplySettings();
                if (w.Created != null)
                {
                    var created = w.Created;
                    var scheme = Links.SchemeFor(created.RecipeId);
                    // First clone of an app that signs in through the browser: turn on login routing once.
                    if (scheme != null && !w.LinkStepShown && !Links.IsActive(scheme)) OpenLinkSetup(created.Recipe, delegate { LaunchClone(created); });
                    else LaunchClone(created);
                }
                else if (!settings.Onboarded && tray != null)
                    tray.ShowBalloonTip(5000, "AgentDock", T("I'll wait here by the clock. Click me when you want your first clone.", "Fico aqui perto do relógio. Clique em mim quando quiser seu primeiro clone."), WinForms.ToolTipIcon.Info);
            };
            wizard.Show(); wizard.Activate();
        }

        static LinkSetup linkSetup;
        public static void OpenLinkSetup(AppRecipe recipe, Action after)
        {
            if (linkSetup != null) { linkSetup.Activate(); return; }
            linkSetup = new LinkSetup(recipe);
            linkSetup.Closed += delegate { linkSetup = null; if (after != null) after(); };
            linkSetup.Show(); linkSetup.Activate();
        }

        /// <summary>The manager reopened itself (e.g. new language): track the new window.</summary>
        public static void AdoptManager(Manager w)
        {
            if (app == null) return;
            manager = w; w.Closed += delegate { if (manager == w) manager = null; };
        }

        public static void OpenManager()
        {
            if (manager != null && manager.IsVisible) { if (manager.WindowState == WindowState.Minimized) manager.WindowState = WindowState.Normal; manager.Activate(); return; }
            var w = new Manager(); manager = w; w.Closed += delegate { if (manager == w) manager = null; }; w.Show();
        }

        public static void ShowPicker(string previewName, string previewTint)
        {
            if (picker == null) picker = new Picker();
            picker.Open(previewName, previewTint);
        }

        public static void LaunchClone(Profile p)
        {
            try { Process.Start(new ProcessStartInfo(Shortcuts.LauncherExe, "--launch " + p.Id) { UseShellExecute = false }); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "AgentDock"); }
        }

        public static void Quit()
        {
            if (hotkeyWnd != null) UnregisterHotKey(hotkeyWnd.Handle, HotkeyId);
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            app.Shutdown();
        }
    }

    /// <summary>The floating clone picker the shortcut opens.</summary>
    public sealed class Picker : Window
    {
        readonly TextBox search = new TextBox();
        readonly StackPanel rows = new StackPanel();
        readonly List<Tuple<Profile, Border>> items = new List<Tuple<Profile, Border>>();
        int sel;
        bool preview;
        DateTime openedAt;
        readonly Dictionary<string, System.Windows.Shapes.Ellipse> dots = new Dictionary<string, System.Windows.Shapes.Ellipse>();

        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

        /// <summary>Windows refuses focus to background apps; borrow the foreground thread's input to take it.</summary>
        void ForceFront()
        {
            var h = new WindowInteropHelper(this).Handle;
            var fg = GetForegroundWindow();
            uint a = GetWindowThreadProcessId(fg, IntPtr.Zero), b = GetCurrentThreadId();
            if (a != b) AttachThreadInput(a, b, true);
            SetForegroundWindow(h); Activate();
            if (a != b) AttachThreadInput(a, b, false);
        }

        string L(string en, string pt) { var s = Settings.Load(); bool pt_ = (s.Lang ?? "") == "pt" || (string.IsNullOrEmpty(s.Lang) && System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pt"); return pt_ ? pt : en; }

        public Picker()
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.Height; Width = 440; FontFamily = Theme.Body; Title = "AgentDock";
            search.BorderThickness = new Thickness(0); search.Background = Brushes.Transparent; search.Foreground = Theme.Ink; search.CaretBrush = Theme.Ink; search.FontSize = 14;
            var glass = Ui.Text("⌕", 16, FontWeights.Bold, Theme.Muted); glass.Margin = new Thickness(0, 0, 8, 0);
            var esc = new Border { Background = Theme.Soft, BorderBrush = Theme.Line, BorderThickness = new Thickness(1, 1, 1, 2), CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 0, 6, 1), Child = new TextBlock { Text = "Esc", FontFamily = Theme.Mono, FontSize = 11, Foreground = Theme.Muted } };
            var sr = new DockPanel(); DockPanel.SetDock(glass, Dock.Left); DockPanel.SetDock(esc, Dock.Right); sr.Children.Add(glass); sr.Children.Add(esc); sr.Children.Add(search);
            var sbox = new Border { Background = Theme.Card, BorderBrush = Theme.Accent, BorderThickness = new Thickness(1, 1, 1, 2), CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 6), Child = sr };
            var foot = new DockPanel { Margin = new Thickness(6, 8, 6, 2) };
            var nw = Ui.Btn(Ui.Text(L("+ New clone", "+ Novo clone"), 12.5, FontWeights.SemiBold, Theme.Accent), delegate { Hide(); AppHost.OpenWizard(1); });
            var mg = Ui.Btn(Ui.Text(L("Manage", "Gerenciar"), 12.5, FontWeights.SemiBold, Theme.Muted), delegate { Hide(); AppHost.OpenManager(); });
            DockPanel.SetDock(mg, Dock.Right); foot.Children.Add(mg); foot.Children.Add(nw);
            var body = new StackPanel(); body.Children.Add(sbox); body.Children.Add(rows);
            body.Children.Add(new Border { BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 6, 0, 0), Child = foot });
            var face = new Border { Background = Theme.Win, BorderBrush = Theme.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(10), Child = body };
            var shadow = new Border { Background = Theme.Win, CornerRadius = new CornerRadius(16), Effect = Theme.Elevation() };
            var root = new Grid { Margin = new Thickness(24, 18, 24, 30) }; root.Children.Add(shadow); root.Children.Add(face);
            Content = root;

            search.TextChanged += delegate { Filter(); };
            PreviewKeyDown += OnKey;
            // Opening from the tray: the taskbar flyout grabs focus back right after the click.
            // Re-take it for a moment instead of vanishing.
            Deactivated += delegate
            {
                if (!IsVisible) return;
                if ((DateTime.Now - openedAt).TotalMilliseconds < 700) { Dispatcher.BeginInvoke(new Action(delegate { ForceFront(); search.Focus(); }), System.Windows.Threading.DispatcherPriority.Input); return; }
                Hide();
            };
        }

        public void Open(string previewName, string previewTint)
        {
            preview = previewName != null;
            items.Clear(); rows.Children.Clear();
            // most used first, then most recent, then name
            var usage = Usage.Load();
            Func<Profile, long> uses = p => { long[] v; return usage.TryGetValue(p.Id, out v) ? v[0] : 0; };
            Func<Profile, long> last = p => { long[] v; return usage.TryGetValue(p.Id, out v) ? v[1] : 0; };
            var list = ProfileStore.Load().Profiles.OrderByDescending(uses).ThenByDescending(last).ThenBy(p => p.DisplayName).ToList();
            dots.Clear();
            if (preview) list.Insert(0, new Profile { Id = "", Name = previewName, RecipeId = "preview", TintHex = previewTint });
            if (list.Count == 0) rows.Children.Add(new Border { Padding = new Thickness(8, 12, 8, 12), Child = Ui.Text(L("No clones yet. Create your first one below.", "Nenhum clone ainda. Crie o primeiro aqui embaixo."), 13, FontWeights.Normal, Theme.Muted) });
            int n = 0;
            foreach (var p in list)
            {
                var pp = p; n++;
                var ico = new Image { Width = 28, Height = 28, Source = p.Id == "" ? null : Ui.FromFile(p.IconPath, 64) };
                FrameworkElement icon = ico;
                if (p.Id == "") icon = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(8), BorderBrush = Theme.B(p.TintHex ?? "#5B8DEF"), BorderThickness = new Thickness(2) };
                // "Claude · Work": app name quiet, clone name strong
                var appName = p.Recipe == null ? "" : p.Recipe.DisplayName;
                var cloneName = p.Id == "" ? p.Name : (p.DisplayName.StartsWith(appName + " ") ? p.DisplayName.Substring(appName.Length + 1) : p.DisplayName);
                var name = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), FontSize = 13.5, FontFamily = Theme.Body };
                if (appName.Length > 0 && p.Id != "") name.Inlines.Add(new System.Windows.Documents.Run(appName + "  ·  ") { Foreground = Theme.Muted });
                name.Inlines.Add(new System.Windows.Documents.Run(cloneName) { Foreground = Theme.Ink, FontWeight = FontWeights.SemiBold });
                var dot = new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = Theme.Ok, Margin = new Thickness(8, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed, ToolTip = L("Open", "Aberto") };
                if (p.Id != "") dots[p.Id] = dot;
                var np = new StackPanel { Orientation = Orientation.Horizontal }; np.Children.Add(name); np.Children.Add(dot);
                if (p.Id == "") np.Children.Add(new Border { Background = Theme.Accent, CornerRadius = new CornerRadius(999), Padding = new Thickness(7, 0, 7, 1), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = Ui.Text(L("new", "novo"), 10.5, FontWeights.SemiBold, Theme.OnAccent) });
                var num = new Border { Background = Theme.Soft, BorderBrush = Theme.Line, BorderThickness = new Thickness(1, 1, 1, 2), CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 0, 7, 1), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = n <= 9 ? n.ToString() : "", FontFamily = Theme.Mono, FontSize = 11, Foreground = Theme.Muted } };
                var dp = new DockPanel(); DockPanel.SetDock(icon, Dock.Left); DockPanel.SetDock(num, Dock.Right); dp.Children.Add(icon); dp.Children.Add(num); dp.Children.Add(np);
                var row = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 7, 8, 7), Child = dp, Background = Brushes.Transparent };
                items.Add(Tuple.Create(pp, row));
                var btn = Ui.Btn(row, delegate { Launch(pp); });
                btn.MouseEnter += delegate { sel = Visible().IndexOf(pp); Mark(); };
                rows.Children.Add(btn);
            }
            search.Text = ""; sel = 0; Mark();
            // which clones are open: one process scan, off the UI thread
            var profiles = list.Where(x => x.Id != "").ToList();
            ThreadPool.QueueUserWorkItem(delegate
            {
                var open = Taskbar.RunningClones(profiles);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    foreach (var kv in dots) if (open.Contains(kv.Key)) { kv.Value.Visibility = Visibility.Visible; kv.Value.Opacity = 0; Ui.AnimEl(kv.Value, OpacityProperty, 1, 220); }
                }));
            });
            // open near the mouse's monitor, slightly above center
            var pos = WinForms.Cursor.Position; var scr = WinForms.Screen.FromPoint(pos).WorkingArea;
            var src = PresentationSource.FromVisual(this); double dpi = src != null ? src.CompositionTarget.TransformToDevice.M11 : 1;
            Left = (scr.Left + scr.Width / 2) / dpi - Width / 2; Top = (scr.Top + scr.Height * 0.28) / dpi;
            openedAt = DateTime.Now;
            Opacity = 0; Show(); ForceFront(); search.Focus();
            var st = new ScaleTransform(.94, .94); ((FrameworkElement)Content).RenderTransform = st; ((FrameworkElement)Content).RenderTransformOrigin = new Point(.5, .3);
            Ui.AnimEl(this, OpacityProperty, 1, 180); Ui.Anim(st, ScaleTransform.ScaleXProperty, 1, 420, Ui.Spring()); Ui.Anim(st, ScaleTransform.ScaleYProperty, 1, 420, Ui.Spring());
        }

        List<Profile> Visible() { return items.Where(t => ((FrameworkElement)t.Item2.Parent).Visibility == Visibility.Visible).Select(t => t.Item1).ToList(); }

        void Filter()
        {
            var q = search.Text.Trim().ToLowerInvariant();
            foreach (var t in items) ((FrameworkElement)t.Item2.Parent).Visibility = (t.Item1.Id == "" ? t.Item1.Name : t.Item1.DisplayName).ToLowerInvariant().Contains(q) ? Visibility.Visible : Visibility.Collapsed;
            sel = 0; Mark();
        }

        void Mark()
        {
            var vis = Visible();
            foreach (var t in items)
            {
                bool on = vis.IndexOf(t.Item1) == sel;
                var c = ((SolidColorBrush)Theme.Accent).Color;
                t.Item2.Background = on ? new SolidColorBrush(Color.FromArgb(42, c.R, c.G, c.B)) : Brushes.Transparent;
            }
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            var vis = Visible();
            if (e.Key == Key.Escape) { Hide(); e.Handled = true; return; }
            if (e.Key == Key.Down && vis.Count > 0) { sel = (sel + 1) % vis.Count; Mark(); e.Handled = true; }
            if (e.Key == Key.Up && vis.Count > 0) { sel = (sel - 1 + vis.Count) % vis.Count; Mark(); e.Handled = true; }
            if (e.Key == Key.Enter && sel < vis.Count) { Launch(vis[sel]); e.Handled = true; }
            if (search.Text.Length == 0 && ((e.Key >= Key.D1 && e.Key <= Key.D9) || (e.Key >= Key.NumPad1 && e.Key <= Key.NumPad9)))
            {
                int i = e.Key >= Key.NumPad1 ? e.Key - Key.NumPad1 : e.Key - Key.D1;
                if (i < vis.Count) Launch(vis[i]); e.Handled = true;
            }
        }

        void Launch(Profile p)
        {
            Hide();
            if (p.Id == "") return; // preview row in the wizard
            AppHost.LaunchClone(p);
        }
    }
}
