using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Reflection;

// Shown by Windows (file properties, "Open with" dialogs, SmartScreen).
[assembly: AssemblyTitle("AgentDock")]
[assembly: AssemblyProduct("AgentDock")]
[assembly: AssemblyDescription("Run several signed-in copies of your AI apps")]
[assembly: AssemblyCompany("AgentDock contributors")]
[assembly: AssemblyCopyright("MIT License. Based on lots_of_agents by Carl Lippert.")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]

namespace AgentDock
{
    /// <summary>
    /// AgentDock.exe                      opens the manager window
    /// AgentDock.exe --launch &lt;id&gt;        starts a clone (what the shortcuts run)
    /// AgentDock.exe --list               prints clones and detected apps
    /// AgentDock.exe --create &lt;app&gt; &lt;name&gt; [--color #RRGGBB] [--desktop]
    /// AgentDock.exe --remove &lt;id&gt; [--delete-data]
    /// AgentDock.exe --refresh            rebuilds every clone's icon and shortcuts
    /// AgentDock.exe --edit &lt;id&gt; [--name X] [--color #RRGGBB] [--logo file|none]
    /// </summary>
    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);

        [STAThread]
        static int Main(string[] args)
        {
            bool background = args.Length > 0 && args[0] == "--background";
            // Self-install (winget, or a double-click on the downloaded exe) and uninstall.
            if (args.Length > 0 && (args[0] == "--install" || args[0] == "--uninstall"))
            {
                try
                {
                    return args[0] == "--install"
                        ? Setup.Install(args.Contains("--silent"))
                        : Setup.Uninstall(args.Contains("--silent"), args.Contains("--delete-clones"));
                }
                catch (Exception ex)
                {
                    if (!args.Contains("--silent")) MessageBox.Show(ex.Message, "AgentDock", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return 1;
                }
            }
            if (args.Length == 0 && !Setup.IsInstalledCopy)
            {
                try { Setup.InstallFromDownload(); }
                catch (Exception ex) { MessageBox.Show(ex.Message, "AgentDock", MessageBoxButtons.OK, MessageBoxIcon.Warning); return 1; }
                return 0;
            }
            if (args.Length > 0 && args[0] == "--onboarding")
            {
                // Preview the onboarding on its own (start at step N with "--onboarding N").
                Theme.Init();
                int step = 0; if (args.Length > 1) int.TryParse(args[1], out step);
                new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnMainWindowClose }.Run(new Onboarding(Settings.Load(), step));
                return 0;
            }
            if (args.Length > 0 && args[0] == "--toast-preview")
            {
                Toast.ShowAndWait("Login entregue ao Claude Work", "Pode voltar para o app. Nada saiu do seu PC.", null, 6000);
                return 0;
            }
            if (args.Length > 0 && args[0] == "--link-setup")
            {
                Theme.Init();
                var r = RecipeRegistry.Find(args.Length > 1 ? args[1] : "claude") ?? RecipeRegistry.Claude;
                new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnMainWindowClose }.Run(new LinkSetup(r));
                return 0;
            }
            if (args.Length > 0 && args[0] == "--manager")
            {
                Application.EnableVisualStyles();
                Theme.Init();
                new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnMainWindowClose }.Run(new Manager());
                return 0;
            }
            if (args.Length > 1 && args[0] == "--url")
            {
                // A login link (claude://...) Windows handed to us: ask which clone gets it.
                try { return Links.Handle(args[1]); }
                catch (Exception ex) { MessageBox.Show(ex.Message, "AgentDock", MessageBoxButtons.OK, MessageBoxIcon.Warning); return 1; }
            }
            if (args.Length > 2 && args[0] == "--url-to")
            {
                try { return Links.HandleTo(args[1], args[2]); }
                catch (Exception ex) { MessageBox.Show(ex.Message, "AgentDock", MessageBoxButtons.OK, MessageBoxIcon.Warning); return 1; }
            }
            if (args.Length > 0 && args[0].StartsWith("--") && !background)
            {
                AttachConsole(-1); // print into the calling terminal; this is a GUI-subsystem exe
                try { return RunCli(args); }
                catch (Exception ex)
                {
                    if (args[0] == "--launch")
                        MessageBox.Show(ex.Message, "AgentDock", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    else
                        Console.Error.WriteLine("error: " + ex.Message);
                    return 1;
                }
            }

            // One running AgentDock per user: a second start just asks the first one to show the picker.
            bool first;
            using (var mutex = new System.Threading.Mutex(true, @"Local\AgentDock.App", out first))
            {
                if (!first)
                {
                    if (!background)
                        try { System.Threading.EventWaitHandle.OpenExisting(AppHost.ShowEventName).Set(); } catch { }
                    return 0;
                }
                AppHost.Run(background);
            }
            return 0;
        }

        static int RunCli(string[] a)
        {
            switch (a[0])
            {
                case "--launch":
                {
                    var p = ProfileStore.Find(Arg(a, 1, "clone id"));
                    if (p == null) throw new InvalidOperationException("This clone no longer exists. Open AgentDock to manage clones.");
                    Launcher.Launch(p);
                    // Stay alive (no window) to give the clone's windows their own taskbar identity.
                    Taskbar.Watch(p, Shortcuts.RelaunchCommand(p));
                    return 0;
                }
                case "--list":
                {
                    Console.WriteLine();
                    Console.WriteLine("Installed apps:");
                    foreach (var app in AppDetector.DetectAll())
                        Console.WriteLine("  {0,-10} {1}  {2}", app.Recipe.Id, app.Version ?? "", app.LaunchPath);
                    Console.WriteLine("Clones:");
                    foreach (var p in ProfileStore.Load().Profiles)
                        Console.WriteLine("  {0}  {1,-24} {2}", p.Id, p.DisplayName, p.Folder);
                    return 0;
                }
                case "--create":
                {
                    var recipe = RecipeRegistry.Find(Arg(a, 1, "app id"));
                    if (recipe == null) throw new ArgumentException("Unknown app. Use one of: " + string.Join(", ", RecipeRegistry.All.Select(r => r.Id)));
                    var name = Arg(a, 2, "clone name");
                    int ci = Array.IndexOf(a, "--color");
                    var color = ci > 0 && ci + 1 < a.Length ? a[ci + 1] : Profile.Palette[ProfileStore.Load().Profiles.Count % Profile.Palette.Length];
                    var p = CloneService.Create(recipe, name, color, a.Contains("--desktop"), Opt(a, "--logo"));
                    Console.WriteLine("Created {0} ({1})", p.DisplayName, p.Id);
                    return 0;
                }
                case "--edit":
                {
                    // --edit <id> [--name X] [--color #hex] [--logo file|none] [--desktop|--no-desktop]
                    var p = ProfileStore.Find(Arg(a, 1, "clone id"));
                    if (p == null) throw new ArgumentException("No such clone.");
                    bool? desk = a.Contains("--desktop") ? true : a.Contains("--no-desktop") ? false : (bool?)null;
                    CloneService.Edit(p, Opt(a, "--name"), Opt(a, "--color"), Opt(a, "--logo"), desk);
                    Console.WriteLine("Updated " + p.DisplayName);
                    return 0;
                }
                case "--refresh":
                {
                    // Rebuild icons + shortcuts for every clone (e.g. after moving the exe).
                    foreach (var p in ProfileStore.Load().Profiles) { CloneService.Refresh(p); Console.WriteLine("Refreshed " + p.DisplayName); }
                    Links.Register();
                    return 0;
                }
                case "--register-links":
                {
                    Links.Register();
                    Console.WriteLine("AgentDock registered for: " + string.Join(", ", Links.Schemes.Keys.Select(s => s + "://")));
                    if (a.Contains("--open-settings")) Links.OpenDefaultsPage();
                    return 0;
                }
                case "--remove":
                {
                    var p = ProfileStore.Find(Arg(a, 1, "clone id"));
                    if (p == null) throw new ArgumentException("No such clone.");
                    ProfileStore.Remove(p, a.Contains("--delete-data"));
                    Console.WriteLine("Removed " + p.DisplayName);
                    return 0;
                }
                default:
                    throw new ArgumentException("Unknown option " + a[0]);
            }
        }

        static string Opt(string[] a, string flag)
        {
            int i = Array.IndexOf(a, flag);
            return i > 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        static string Arg(string[] a, int i, string what)
        {
            if (a.Length <= i || a[i].StartsWith("--")) throw new ArgumentException("Missing " + what + ".");
            return a[i];
        }
    }

    public static class CloneService
    {
        public static Profile Create(AppRecipe recipe, string name, string tint, bool desktop, string logo)
        {
            return Create(recipe, name, tint, desktop, logo, string.IsNullOrEmpty(logo) ? "app" : "image", false, false);
        }

        public static Profile Create(AppRecipe recipe, string name, string tint, bool desktop, string logo, string look, bool mono, bool hideBadge)
        {
            var app = AppDetector.Detect(recipe);
            if (app == null) throw new InvalidOperationException(recipe.DisplayName + " is not installed.");
            var p = ProfileStore.Create(recipe, name, tint, desktop);
            p.Look = look; p.Mono = mono; p.HideBadge = hideBadge;
            if (!string.IsNullOrEmpty(logo)) IconComposer.StoreLogo(p, logo);
            ProfileStore.Update(p);
            IconComposer.WriteCloneIcon(p, app);
            Shortcuts.Write(p);
            try { Links.Register(); } catch { }
            return p;
        }

        /// <summary>
        /// Changes name / color / logo / desktop shortcut. The data folder (and so the login) stays
        /// the same: only the display name changes, not the slug. Takes effect the next time the
        /// clone is opened.
        /// </summary>
        public static void Edit(Profile p, string name, string tint, string logo, bool? desktop)
        {
            Shortcuts.Remove(p); // old name's shortcuts
            if (!string.IsNullOrWhiteSpace(name))
            {
                p.Name = name.Trim();
                p.Badge = p.Name.Substring(0, 1).ToUpperInvariant();
            }
            if (!string.IsNullOrEmpty(tint)) p.TintHex = tint;
            if (desktop.HasValue) p.DesktopShortcut = desktop.Value;
            if (logo != null)
            {
                if (logo.Equals("none", StringComparison.OrdinalIgnoreCase) || logo.Length == 0)
                {
                    p.LogoPath = null;
                    if (System.IO.File.Exists(p.StoredLogoPath)) System.IO.File.Delete(p.StoredLogoPath);
                }
                else IconComposer.StoreLogo(p, logo);
            }
            ProfileStore.Update(p);
            Refresh(p);
        }

        public static void Refresh(Profile p)
        {
            IconComposer.WriteCloneIcon(p, AppDetector.Detect(p.Recipe));
            Shortcuts.Write(p);
            try { Links.Register(); } catch { }
        }
    }
}
