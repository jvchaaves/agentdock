using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AgentDock
{
    /// <summary>
    /// AgentDock.exe installs and uninstalls itself (no admin rights, current user only):
    ///   AgentDock.exe                         (double-clicked from Downloads) installs, then opens it
    ///   AgentDock.exe --install [--silent]    what winget runs
    ///   AgentDock.exe --uninstall [--silent] [--delete-clones]
    /// It also registers in Settings > Apps > Installed apps, which is how winget sees the version
    /// and uninstalls it. Same steps as scripts/install.ps1 and scripts/uninstall.ps1.
    /// </summary>
    public static class Setup
    {
        const string ArpKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\AgentDock";
        public const string Publisher = "jvchaaves";

        static string Self { get { return System.Reflection.Assembly.GetExecutingAssembly().Location; } }
        static Version SelfVersion { get { return new Version(FileVersionInfo.GetVersionInfo(Self).FileVersion); } }
        static string Short(Version v) { return v.Major + "." + v.Minor + "." + Math.Max(0, v.Build); }

        public static bool IsInstalledCopy
        {
            get { return string.Equals(Path.GetFullPath(Self), Path.GetFullPath(Paths.InstalledExe), StringComparison.OrdinalIgnoreCase); }
        }

        /// <summary>Started from somewhere else (e.g. Downloads) without arguments: install or update, then open.</summary>
        public static void InstallFromDownload()
        {
            if (File.Exists(Paths.InstalledExe))
            {
                Version installed = null;
                try { installed = new Version(FileVersionInfo.GetVersionInfo(Paths.InstalledExe).FileVersion); } catch { }
                if (installed != null && installed >= SelfVersion)
                {
                    // Same or newer version already installed: just open that one.
                    Process.Start(new ProcessStartInfo(Paths.InstalledExe) { UseShellExecute = false });
                    return;
                }
            }
            Install(false);
        }

        public static int Install(bool silent)
        {
            var dst = Paths.InstalledExe;
            var dir = Path.GetDirectoryName(dst);
            Directory.CreateDirectory(dir);

            if (!IsInstalledCopy)
            {
                // The tray app of an older version holds the exe: stop it (clone watchers can keep running).
                foreach (var pid in AgentDockProcesses(true)) TryKill(pid);
                // Windows lets us rename a running exe, not overwrite it.
                foreach (var old in Directory.GetFiles(dir, "AgentDock.old-*.exe")) { try { File.Delete(old); } catch { } }
                if (File.Exists(dst))
                {
                    try { File.Delete(dst); }
                    catch { File.Move(dst, Path.Combine(dir, "AgentDock.old-" + DateTime.Now.Ticks + ".exe")); }
                }
                File.Copy(Self, dst);
            }

            // Clone icons/shortcuts, the sign-in link handler, the Start menu entry.
            foreach (var p in ProfileStore.Load().Profiles) { try { CloneService.Refresh(p); } catch { } }
            try { Links.Register(); } catch { }
            Directory.CreateDirectory(Paths.StartMenuDir);
            Taskbar.WriteShortcut(Path.Combine(Paths.StartMenuDir, "AgentDock.lnk"), dst, "", dir, dst,
                "Run several signed-in copies of your AI apps", null);
            var settings = Settings.Load();
            if (settings.Onboarded) { try { settings.ApplyStartup(); } catch { } } // keep "start with Windows" pointing here

            // Settings > Apps > Installed apps (and what winget reads).
            var v = SelfVersion;
            using (var k = Registry.CurrentUser.CreateSubKey(ArpKey))
            {
                k.SetValue("DisplayName", "AgentDock");
                k.SetValue("DisplayVersion", Short(v));
                k.SetValue("Publisher", Publisher);
                k.SetValue("DisplayIcon", "\"" + dst + "\",0");
                k.SetValue("InstallLocation", dir);
                k.SetValue("UninstallString", "\"" + dst + "\" --uninstall");
                k.SetValue("QuietUninstallString", "\"" + dst + "\" --uninstall --silent");
                k.SetValue("URLInfoAbout", "https://github.com/jvchaaves/agentdock");
                k.SetValue("HelpLink", "https://github.com/jvchaaves/agentdock/issues");
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                k.SetValue("EstimatedSize", (int)(new FileInfo(dst).Length / 1024), RegistryValueKind.DWord);
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }

            if (!silent) Process.Start(new ProcessStartInfo(dst) { UseShellExecute = false });
            return 0;
        }

        public static int Uninstall(bool silent, bool deleteClones)
        {
            var pt = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pt";
            if (!silent)
            {
                var answer = MessageBox.Show(
                    pt ? "Remover o AgentDock?\n\nOs logins e conversas dos seus clones ficam guardados; Claude, ChatGPT e Cursor continuam instalados."
                       : "Remove AgentDock?\n\nYour clones' logins and chats are kept; Claude, ChatGPT and Cursor stay installed.",
                    "AgentDock", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes) return 1;
            }

            foreach (var pid in AgentDockProcesses(false)) TryKill(pid);

            foreach (var p in ProfileStore.Load().Profiles) { try { Shortcuts.Remove(p); } catch { } }
            try { if (Directory.Exists(Paths.StartMenuDir)) Directory.Delete(Paths.StartMenuDir, true); } catch { }
            try { Links.Unregister(); } catch { }
            using (var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                if (run != null && run.GetValue("AgentDock") != null) run.DeleteValue("AgentDock");
            Registry.CurrentUser.DeleteSubKeyTree(ArpKey, false);

            if (deleteClones)
            {
                TryDeleteDir(Paths.ClonesDir);
                try
                {
                    foreach (var pkg in Directory.GetDirectories(Path.Combine(Paths.RealLocalAppData, "Packages")))
                        TryDeleteDir(Path.Combine(pkg, @"LocalCache\Local\AgentDock"));
                }
                catch { }
                TryDeleteDir(Paths.IconsDir);
            }

            // The app folder holds this very exe when run from there: delete it once we've exited.
            var appDir = Path.GetDirectoryName(Paths.InstalledExe);
            var target = deleteClones ? Paths.Root : appDir;
            if (IsInstalledCopy)
                Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + target + "\"")
                { UseShellExecute = false, CreateNoWindow = true });
            else TryDeleteDir(target);

            if (!silent)
                MessageBox.Show(pt ? "AgentDock foi removido." : "AgentDock was removed.", "AgentDock", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }

        /// <summary>Other AgentDock.exe processes; with trayOnly, leaves clone watchers (--launch/--url) alone.</summary>
        static int[] AgentDockProcesses(bool trayOnly)
        {
            var me = Process.GetCurrentProcess().Id;
            try
            {
                using (var q = new ManagementObjectSearcher("SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name = 'AgentDock.exe'"))
                using (var r = q.Get())
                    return r.Cast<ManagementObject>()
                        .Select(o => new { Id = Convert.ToInt32(o["ProcessId"]), Cmd = (o["CommandLine"] as string) ?? "" })
                        .Where(x => x.Id != me && (!trayOnly || (x.Cmd.IndexOf("--launch", StringComparison.OrdinalIgnoreCase) < 0 && x.Cmd.IndexOf("--url", StringComparison.OrdinalIgnoreCase) < 0)))
                        .Select(x => x.Id).ToArray();
            }
            catch { return new int[0]; }
        }

        static void TryKill(int pid) { try { Process.GetProcessById(pid).Kill(); } catch { } }
        static void TryDeleteDir(string d) { try { if (Directory.Exists(d)) Directory.Delete(d, true); } catch { } }
    }
}
