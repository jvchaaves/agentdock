using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace AgentDock
{
    /// <summary>
    /// Login callbacks (claude://, codex://, cursor://...) normally go to the original app, so a
    /// clone that started a sign-in never gets the answer. AgentDock registers itself as a handler
    /// for those links and forwards each one to the app or clone the user picks.
    /// </summary>
    public static class Links
    {
        public const string ProgId = "AgentDock.Link";
        const string TestHost = "agentdock-setup";
        public const string TestEventName = @"Local\AgentDock.LinkTest";

        /// <summary>scheme -> recipe id</summary>
        public static readonly Dictionary<string, string> Schemes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "claude", "claude" }, { "codex", "chatgpt" },
            { "cursor", "cursor" }, { "vscode", "vscode" }, { "windsurf", "windsurf" }
        };

        [DllImport("shell32.dll")] static extern void SHChangeNotify(int eventId, int flags, IntPtr a, IntPtr b);

        [ComImport, Guid("4e530b0a-e611-4c77-a3ac-9031d022281b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IApplicationAssociationRegistration
        {
            [PreserveSig] int QueryCurrentDefault([MarshalAs(UnmanagedType.LPWStr)] string query, int type, int level, [MarshalAs(UnmanagedType.LPWStr)] out string result);
        }

        static string L(string en, string pt)
        {
            var s = Settings.Load();
            bool pt_ = (s.Lang ?? "") == "pt" || (string.IsNullOrEmpty(s.Lang) && System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pt");
            return pt_ ? pt : en;
        }

        /// <summary>Scheme AgentDock answers for a given app ("claude" for Claude), or null.</summary>
        public static string SchemeFor(string recipeId)
        {
            foreach (var kv in Schemes) if (kv.Value == recipeId) return kv.Key;
            return null;
        }

        /// <summary>True when Windows already sends this scheme's links to AgentDock.</summary>
        public static bool IsActive(string scheme)
        {
            if (scheme == null) return false;
            try
            {
                var t = Type.GetTypeFromCLSID(new Guid("591209c7-767b-42b2-9fba-44ee4615f2c7"));
                var a = (IApplicationAssociationRegistration)Activator.CreateInstance(t);
                string r;
                return a.QueryCurrentDefault(scheme, 1 /* AT_URLPROTOCOL */, 1 /* AL_EFFECTIVE */, out r) == 0 && r != null && r.StartsWith(ProgId);
            }
            catch { return false; }
        }

        /// <summary>
        /// Adds one friendly entry per app to Windows' "How do you want to open this?" list —
        /// e.g. "Claude · pick account" with Claude's own icon — instead of an unknown "AgentDock".
        /// </summary>
        public static void Register()
        {
            var exe = Shortcuts.LauncherExe;
            using (var ra = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications"))
            {
                // clear what older versions wrote
                foreach (var name in ra.GetValueNames())
                    if (name == "AgentDock" || name.StartsWith("AgentDock.")) ra.DeleteValue(name, false);
                using (var cls = Registry.CurrentUser.OpenSubKey(@"Software\Classes", true))
                    foreach (var sub in cls.GetSubKeyNames())
                        if (sub == ProgId || sub.StartsWith(ProgId + ".")) cls.DeleteSubKeyTree(sub, false);
                using (var ad = Registry.CurrentUser.CreateSubKey(@"Software\AgentDock"))
                    foreach (var sub in ad.GetSubKeyNames())
                        ad.DeleteSubKeyTree(sub, false);

                foreach (var r in RecipeRegistry.All)
                {
                    var scheme = SchemeFor(r.Id);
                    if (scheme == null) continue;
                    var app = AppDetector.Detect(r);
                    if (app == null) continue;
                    var prog = ProgId + "." + r.Id;
                    var icon = !string.IsNullOrEmpty(app.IconSource) ? "\"" + app.IconSource + "\",0" : "\"" + exe + "\",0";
                    var title = r.DisplayName + L(" · pick account", " · escolher conta");
                    var desc = L("AgentDock: hands the sign-in to the " + r.DisplayName + " you were using. Nothing leaves your PC.",
                                 "AgentDock: entrega o login para o " + r.DisplayName + " que você estava usando. Nada sai do seu PC.");
                    using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + prog))
                    {
                        k.SetValue("", title);
                        k.SetValue("URL Protocol", "");
                        using (var i = k.CreateSubKey("DefaultIcon")) i.SetValue("", icon);
                        using (var c = k.CreateSubKey(@"shell\open\command")) c.SetValue("", "\"" + exe + "\" --url \"%1\"");
                        using (var a = k.CreateSubKey("Application"))
                        {
                            a.SetValue("ApplicationName", title);
                            a.SetValue("ApplicationDescription", desc);
                            a.SetValue("ApplicationIcon", icon);
                            a.SetValue("ApplicationCompany", "AgentDock");
                        }
                    }
                    var capPath = @"Software\AgentDock\App." + r.Id + @"\Capabilities";
                    using (var cap = Registry.CurrentUser.CreateSubKey(capPath))
                    {
                        cap.SetValue("ApplicationName", title);
                        cap.SetValue("ApplicationDescription", desc);
                        cap.SetValue("ApplicationIcon", icon);
                        using (var u = cap.CreateSubKey("URLAssociations")) u.SetValue(scheme, prog);
                    }
                    ra.SetValue("AgentDock." + r.Id, capPath);
                }
            }
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); // SHCNE_ASSOCCHANGED
        }

        /// <summary>Removes everything Register wrote (used by the uninstaller).</summary>
        public static void Unregister()
        {
            using (var ra = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications", true))
                if (ra != null)
                    foreach (var name in ra.GetValueNames())
                        if (name == "AgentDock" || name.StartsWith("AgentDock.")) ra.DeleteValue(name, false);
            using (var cls = Registry.CurrentUser.OpenSubKey(@"Software\Classes", true))
                foreach (var sub in cls.GetSubKeyNames())
                    if (sub == ProgId || sub.StartsWith(ProgId + ".")) cls.DeleteSubKeyTree(sub, false);
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\AgentDock", false);
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }

        /// <summary>Opens Settings > Default apps (fallback for the activation card).</summary>
        public static void OpenDefaultsPage()
        {
            try { Process.Start("ms-settings:defaultapps?registeredAppUser=AgentDock.claude"); }
            catch { try { Process.Start("ms-settings:defaultapps"); } catch { } }
        }

        /// <summary>Fires a harmless test link so Windows asks, once, which app opens it.</summary>
        public static void SendTestLink(string scheme)
        {
            Process.Start(new ProcessStartInfo(scheme + "://" + TestHost + "/") { UseShellExecute = true });
        }

        static bool IsTest(string url) { return (url ?? "").IndexOf(TestHost, StringComparison.OrdinalIgnoreCase) >= 0; }

        public static string SchemeOf(string url)
        {
            int i = (url ?? "").IndexOf(':');
            return i > 0 ? url.Substring(0, i) : "";
        }

        static string StampFile(string recipeId) { return Path.Combine(Paths.Root, "last-launch-" + recipeId + ".txt"); }

        /// <summary>Remembers which clone was opened last, to preselect it for the next login link.</summary>
        public static void MarkLaunched(Profile p)
        {
            try { Directory.CreateDirectory(Paths.Root); File.WriteAllText(StampFile(p.RecipeId), p.Id + "\n" + DateTime.UtcNow.ToString("o")); } catch { }
        }

        /// <summary>The clone of this app opened in the last 30 minutes, if any.</summary>
        public static Profile RecentClone(string recipeId)
        {
            try
            {
                var lines = File.ReadAllLines(StampFile(recipeId));
                var when = DateTime.Parse(lines[1], null, System.Globalization.DateTimeStyles.RoundtripKind);
                if ((DateTime.UtcNow - when).TotalMinutes > 30) return null;
                return ProfileStore.Find(lines[0]);
            }
            catch { return null; }
        }

        // ---------- who asked for this sign-in? ----------

        static readonly System.Text.RegularExpressions.Regex AuthLine = new System.Text.RegularExpressions.Regex(
            @"^(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d).*(Using system browser for: /login|login/app-google-auth|Opening external .*login)",
            System.Text.RegularExpressions.RegexOptions.Multiline);

        /// <summary>main.log files of a clone (the Store app may keep them in its own virtualized copy).</summary>
        static IEnumerable<string> LogsOf(Profile p)
        {
            yield return Path.Combine(p.UserDataDir, @"logs\main.log");
            string[] pkgs;
            try { pkgs = Directory.GetDirectories(Path.Combine(Paths.RealLocalAppData, "Packages")); } catch { yield break; }
            foreach (var pkg in pkgs)
                yield return Path.Combine(pkg, @"LocalCache\Local\AgentDock\Clones\" + Path.GetFileName(p.Folder) + @"\user-data\logs\main.log");
        }

        /// <summary>When this clone last opened the browser to sign in (local time), or null.</summary>
        static DateTime? LastAuthStart(Profile p)
        {
            DateTime? best = null;
            foreach (var f in LogsOf(p))
            {
                try
                {
                    if (!File.Exists(f)) continue;
                    using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        long n = Math.Min(fs.Length, 256 * 1024);
                        fs.Seek(-n, SeekOrigin.End);
                        var buf = new byte[n]; fs.Read(buf, 0, (int)n);
                        var ms = AuthLine.Matches(System.Text.Encoding.UTF8.GetString(buf));
                        if (ms.Count == 0) continue;
                        DateTime t;
                        if (DateTime.TryParseExact(ms[ms.Count - 1].Groups[1].Value, "yyyy-MM-dd HH:mm:ss", null, System.Globalization.DateTimeStyles.AssumeLocal, out t))
                            if (best == null || t > best) best = t;
                    }
                }
                catch { }
            }
            return best;
        }

        static string ConsumedFile(Profile p) { return Path.Combine(Paths.Root, "auth-used-" + p.Id + ".txt"); }

        /// <summary>
        /// The clone that opened the browser for a sign-in in the last 10 minutes (and whose request
        /// wasn't answered yet). Lets AgentDock deliver the login without asking anything.
        /// </summary>
        static Profile WhoAskedToSignIn(List<Profile> clones)
        {
            Profile who = null; DateTime whenBest = DateTime.MinValue;
            foreach (var p in clones)
            {
                var t = LastAuthStart(p);
                if (t == null || (DateTime.Now - t.Value).TotalMinutes > 10) continue;
                try
                {
                    DateTime used;
                    if (File.Exists(ConsumedFile(p)) && DateTime.TryParse(File.ReadAllText(ConsumedFile(p)).Trim(), out used) && used >= t.Value) continue;
                }
                catch { }
                if (t.Value > whenBest) { whenBest = t.Value; who = p; }
            }
            if (who != null) try { File.WriteAllText(ConsumedFile(who), whenBest.ToString("yyyy-MM-dd HH:mm:ss")); } catch { }
            return who;
        }

        /// <summary>Command-line arguments that hand a link to a running (or new) instance.</summary>
        public static string UrlArgs(AppRecipe r, string url)
        {
            var q = "\"" + url.Replace("\"", "%22") + "\"";
            if (r.Kind == InstallKind.Win32) return "--open-url -- " + q;
            if (r.SetsCodexHome) return "--single-argument " + q;
            return "-- " + q;
        }

        /// <summary>Sends the link to a clone, or to the original app when p is null.</summary>
        public static void Forward(AppRecipe r, Profile p, string url)
        {
            if (p != null) { Launcher.Launch(p, UrlArgs(r, url)); return; }
            var app = AppDetector.Detect(r);
            if (app == null) throw new InvalidOperationException(r.DisplayName + " is not installed.");
            var psi = new ProcessStartInfo(app.LaunchPath, UrlArgs(r, url)) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(app.LaunchPath) };
            psi.EnvironmentVariables.Remove("ELECTRON_RUN_AS_NODE");
            Process.Start(psi);
        }

        /// <summary>Older builds registered one entry per clone; keep those links working.</summary>
        public static int HandleTo(string id, string url)
        {
            var p = ProfileStore.Find(id);
            if (p == null || IsTest(url)) return Handle(url);
            Forward(p.Recipe, p, url);
            Taskbar.Watch(p, Shortcuts.RelaunchCommand(p));
            return 0;
        }

        /// <summary>Entry point for "AgentDock.exe --url &lt;link&gt;".</summary>
        public static int Handle(string url)
        {
            if (IsTest(url))
            {
                // The activation card is waiting for this: tell it Windows picked us.
                try { using (var ev = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.ManualReset, TestEventName)) ev.Set(); } catch { }
                return 0;
            }
            string rid;
            var recipe = Schemes.TryGetValue(SchemeOf(url), out rid) ? RecipeRegistry.Find(rid) : null;
            if (recipe == null) return 1;
            var clones = ProfileStore.Load().Profiles.Where(x => x.RecipeId == recipe.Id).OrderBy(x => x.Name).ToList();
            if (clones.Count == 0) { Forward(recipe, null, url); return 0; }

            // 1) a clone just opened the browser to sign in: hand the answer straight to it
            var asked = WhoAskedToSignIn(clones);
            if (asked != null)
            {
                Forward(recipe, asked, url);
                // Say what just happened, so the redirect is never invisible.
                try
                {
                    Toast.ShowAndWait(L("Login delivered to ", "Login entregue ao ") + asked.DisplayName,
                                      L("You can switch back to the app. Nothing left your PC.", "Pode voltar para o app. Nada saiu do seu PC."),
                                      Ui.FromFile(asked.IconPath, 64));
                }
                catch { }
                Taskbar.Watch(asked, Shortcuts.RelaunchCommand(asked));
                return 0;
            }

            // 2) otherwise ask (original app or which clone)
            Theme.Init();
            var app = new Application { ShutdownMode = ShutdownMode.OnLastWindowClose };
            var w = new LinkChooser(recipe, clones, RecentClone(recipe.Id));
            app.Run(w);
            if (w.Chosen == null) return 0;
            var target = w.Chosen.Id == "" ? null : w.Chosen;
            Forward(recipe, target, url);
            // A clone that was closed starts fresh here: give it its taskbar identity like a normal launch.
            if (target != null) Taskbar.Watch(target, Shortcuts.RelaunchCommand(target));
            return 0;
        }
    }

    /// <summary>"Sign in with which agent?" — small window listing the original app and its clones.</summary>
    public sealed class LinkChooser : Window
    {
        public Profile Chosen;
        readonly List<Tuple<Profile, Border>> items = new List<Tuple<Profile, Border>>();
        int sel;

        static string L(string en, string pt)
        {
            var s = Settings.Load();
            bool pt_ = (s.Lang ?? "") == "pt" || (string.IsNullOrEmpty(s.Lang) && System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pt");
            return pt_ ? pt : en;
        }

        public LinkChooser(AppRecipe recipe, List<Profile> clones, Profile recent)
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true;
            ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.Height; Width = 420; FontFamily = Theme.Body;
            Title = "AgentDock"; WindowStartupLocation = WindowStartupLocation.CenterScreen;

            var body = new StackPanel();
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 2, 4, 2) };
            var spy = new Image { Width = 38, Height = 38, Margin = new Thickness(0, 0, 10, 0) };
            try { spy.Source = Ui.Img("spy-icon.png"); } catch { }
            var ht = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            ht.Children.Add(Ui.Text(L("Sign in with which agent?", "Entrar com qual agente?"), 17, FontWeights.SemiBold, Theme.Ink, Theme.Display));
            ht.Children.Add(Ui.Text(L("A " + recipe.DisplayName + " login link arrived.", "Chegou um link de login do " + recipe.DisplayName + "."), 12.5, FontWeights.Normal, Theme.Muted));
            head.Children.Add(spy); head.Children.Add(ht);
            body.Children.Add(head);

            var rows = new StackPanel { Margin = new Thickness(0, 10, 0, 4) };
            var list = new List<Profile> { new Profile { Id = "", Name = recipe.DisplayName, RecipeId = recipe.Id } };
            list.AddRange(clones);
            var app = AppDetector.Detect(recipe);
            var appIcon = app == null ? null : IconComposer.ExtractAppIcon(app.IconSource, 64);
            int n = 0;
            foreach (var p in list)
            {
                var pp = p; n++;
                ImageSource src = null;
                try { src = p.Id == "" ? (appIcon == null ? null : Ui.FromGdi(appIcon)) : Ui.FromFile(p.IconPath, 64); } catch { }
                var icon = new Image { Width = 30, Height = 30, Source = src };
                var name = Ui.Text(p.Id == "" ? recipe.DisplayName : p.DisplayName, 14, FontWeights.SemiBold, Theme.Ink);
                bool isRecent = recent != null && p.Id == recent.Id;
                var sub = Ui.Text(p.Id == "" ? L("original", "original") : (isRecent ? L("opened just now", "aberto há pouco") : L("clone", "clone")), 11.5, FontWeights.Normal, Theme.Muted);
                var np = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; np.Children.Add(name); np.Children.Add(sub);
                var num = new Border { Background = Theme.Soft, BorderBrush = Theme.Line, BorderThickness = new Thickness(1, 1, 1, 2), CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 0, 7, 1), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = n <= 9 ? n.ToString() : "", FontFamily = Theme.Mono, FontSize = 11, Foreground = Theme.Muted } };
                var dp = new DockPanel(); DockPanel.SetDock(icon, Dock.Left); DockPanel.SetDock(num, Dock.Right); dp.Children.Add(icon); dp.Children.Add(num); dp.Children.Add(np);
                var row = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 7, 8, 7), Child = dp, Background = Brushes.Transparent };
                items.Add(Tuple.Create(pp, row));
                var btn = Ui.Btn(row, delegate { Pick(pp); });
                btn.MouseEnter += delegate { sel = items.FindIndex(t => t.Item1 == pp); Mark(); };
                rows.Children.Add(btn);
                if (isRecent) sel = items.Count - 1;
            }
            body.Children.Add(rows);
            var hint = Ui.Text(L("Enter to confirm  ·  Esc to cancel", "Enter confirma  ·  Esc cancela"), 11.5, FontWeights.Normal, Theme.Muted, Theme.Mono);
            hint.Margin = new Thickness(6, 0, 6, 0);
            body.Children.Add(new Border { BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 4, 0, 0), Padding = new Thickness(0, 8, 0, 0), Child = hint });

            var face = new Border { Background = Theme.Win, BorderBrush = Theme.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(12), Child = body };
            var shadow = new Border { Background = Theme.Win, CornerRadius = new CornerRadius(16), Effect = Theme.Elevation() };
            var root = new Grid { Margin = new Thickness(24, 18, 24, 30) }; root.Children.Add(shadow); root.Children.Add(face);
            Content = root;

            Mark();
            PreviewKeyDown += OnKey;
            MouseLeftButtonDown += delegate { try { DragMove(); } catch { } };
            Loaded += delegate
            {
                Activate(); Focus();
                var st = new ScaleTransform(.94, .94); root.RenderTransform = st; root.RenderTransformOrigin = new Point(.5, .3);
                Opacity = 0; Ui.AnimEl(this, OpacityProperty, 1, 180);
                Ui.Anim(st, ScaleTransform.ScaleXProperty, 1, 420, Ui.Spring()); Ui.Anim(st, ScaleTransform.ScaleYProperty, 1, 420, Ui.Spring());
            };
        }

        void Mark()
        {
            var c = ((SolidColorBrush)Theme.Accent).Color;
            for (int i = 0; i < items.Count; i++)
                items[i].Item2.Background = i == sel ? new SolidColorBrush(Color.FromArgb(42, c.R, c.G, c.B)) : Brushes.Transparent;
        }

        void Pick(Profile p) { Chosen = p; Close(); }

        void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { Close(); e.Handled = true; return; }
            if (e.Key == Key.Down) { sel = (sel + 1) % items.Count; Mark(); e.Handled = true; }
            if (e.Key == Key.Up) { sel = (sel - 1 + items.Count) % items.Count; Mark(); e.Handled = true; }
            if (e.Key == Key.Enter) { Pick(items[sel].Item1); e.Handled = true; }
            if ((e.Key >= Key.D1 && e.Key <= Key.D9) || (e.Key >= Key.NumPad1 && e.Key <= Key.NumPad9))
            {
                int i = e.Key >= Key.NumPad1 ? e.Key - Key.NumPad1 : e.Key - Key.D1;
                if (i < items.Count) Pick(items[i].Item1);
                e.Handled = true;
            }
        }
    }
}
