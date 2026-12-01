using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace AgentDock
{
    /// <summary>How an app is installed on Windows.</summary>
    public enum InstallKind
    {
        /// <summary>Regular Win32 install (Squirrel / Inno / NSIS), e.g. Cursor, VS Code.</summary>
        Win32,
        /// <summary>Microsoft Store / MSIX package, started through its app execution alias.</summary>
        Msix
    }

    /// <summary>
    /// Everything AgentDock needs to know about one supported app.
    /// Windows counterpart of AppRecipe.swift.
    /// </summary>
    public sealed class AppRecipe
    {
        public string Id;
        public string DisplayName;
        public InstallKind Kind;

        /// <summary>Win32: candidate executable paths (env vars expanded).</summary>
        public string[] ExecutableCandidates = new string[0];

        /// <summary>MSIX: package name prefix (e.g. "Claude_") and alias exe (e.g. "claude-desktop.exe").</summary>
        public string PackagePrefix;
        public string ExecutionAlias;
        public string PackageExecutable; // relative to the package root, used for the icon

        public bool PassesExtensionsDir;
        /// <summary>Private %LOCALAPPDATA% for the clone. Avoid: child apps (the browser) inherit it.</summary>
        public bool RedirectsLocalAppData;
        /// <summary>Claude: CLAUDE_USER_DATA_DIR = the clone's user data, so --user-data-dir is kept.</summary>
        public bool SetsClaudeUserDataDir;
        public bool SetsCodexHome;
        public bool Experimental;
        public string Notes;
        public string DownloadUrl;

        public override string ToString() { return DisplayName; }
    }

    /// <summary>Result of looking for a recipe's app on this machine.</summary>
    public sealed class InstalledApp
    {
        public AppRecipe Recipe;
        /// <summary>What to start: the exe (Win32) or the app execution alias (MSIX).</summary>
        public string LaunchPath;
        /// <summary>A real exe to pull the icon from.</summary>
        public string IconSource;
        public string Version;

        public override string ToString() { return Recipe.DisplayName; }
    }

    public static class RecipeRegistry
    {
        public static readonly AppRecipe Claude = new AppRecipe
        {
            Id = "claude",
            DisplayName = "Claude",
            Kind = InstallKind.Msix,
            PackagePrefix = "Claude_",
            ExecutionAlias = "claude-desktop.exe",
            PackageExecutable = @"app\Claude.exe",
            // Claude points its data folder at %LOCALAPPDATA%\Claude-Data unless CLAUDE_USER_DATA_DIR
            // is set; then it keeps --user-data-dir. That isolates the clone without changing
            // %LOCALAPPDATA%, which every app the clone opens (e.g. the browser for sign-in) inherits:
            // with a private %LOCALAPPDATA% the browser started on a blank profile inside the clone.
            SetsClaudeUserDataDir = true,
            Notes = "Own login, chats and settings per clone.",
            DownloadUrl = "https://claude.ai/download"
        };

        public static readonly AppRecipe ChatGpt = new AppRecipe
        {
            Id = "chatgpt",
            DisplayName = "ChatGPT",
            Kind = InstallKind.Msix,
            PackagePrefix = "OpenAI.Codex_",
            ExecutionAlias = "chatgpt-desktop.exe",
            PackageExecutable = @"app\ChatGPT.exe",
            // Codex keeps its session in CODEX_HOME (~/.codex), outside the Electron profile.
            // CODEX_HOME + its own user data folder are enough; %LOCALAPPDATA% stays the real one
            // so the browser it opens uses your normal profile.
            SetsCodexHome = true,
            Notes = "Private CODEX_HOME + user data per clone.",
            DownloadUrl = "https://chatgpt.com/desktop"
        };

        public static readonly AppRecipe Cursor = new AppRecipe
        {
            Id = "cursor",
            DisplayName = "Cursor",
            Kind = InstallKind.Win32,
            ExecutableCandidates = new[]
            {
                @"%LOCALAPPDATA%\Programs\cursor\Cursor.exe",
                @"%ProgramFiles%\Cursor\Cursor.exe"
            },
            PassesExtensionsDir = true,
            Notes = "Own login, settings and extensions per clone.",
            DownloadUrl = "https://cursor.com"
        };

        public static readonly AppRecipe VSCode = new AppRecipe
        {
            Id = "vscode",
            DisplayName = "VS Code",
            Kind = InstallKind.Win32,
            ExecutableCandidates = new[]
            {
                @"%LOCALAPPDATA%\Programs\Microsoft VS Code\Code.exe",
                @"%ProgramFiles%\Microsoft VS Code\Code.exe"
            },
            PassesExtensionsDir = true,
            Notes = "Own login, settings and extensions per clone.",
            DownloadUrl = "https://code.visualstudio.com"
        };

        public static readonly AppRecipe Windsurf = new AppRecipe
        {
            Id = "windsurf",
            DisplayName = "Windsurf",
            Kind = InstallKind.Win32,
            ExecutableCandidates = new[]
            {
                @"%LOCALAPPDATA%\Programs\Windsurf\Windsurf.exe",
                @"%ProgramFiles%\Windsurf\Windsurf.exe"
            },
            PassesExtensionsDir = true,
            Notes = "Own login, settings and extensions per clone.",
            DownloadUrl = "https://windsurf.com"
        };

        public static IList<AppRecipe> All
        {
            get { return new[] { Claude, ChatGpt, Cursor, VSCode, Windsurf }; }
        }

        public static AppRecipe Find(string id)
        {
            return All.FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase));
        }
    }

    public static class AppDetector
    {
        public static IList<InstalledApp> DetectAll()
        {
            var list = new List<InstalledApp>();
            foreach (var r in RecipeRegistry.All)
            {
                var app = Detect(r);
                if (app != null) list.Add(app);
            }
            return list;
        }

        public static InstalledApp Detect(AppRecipe recipe)
        {
            if (recipe.Kind == InstallKind.Win32)
            {
                foreach (var c in recipe.ExecutableCandidates)
                {
                    var p = Environment.ExpandEnvironmentVariables(c);
                    if (File.Exists(p))
                        return new InstalledApp { Recipe = recipe, LaunchPath = p, IconSource = p, Version = FileVersion(p) };
                }
                return null;
            }

            var alias = Path.Combine(Paths.RealLocalAppData, @"Microsoft\WindowsApps", recipe.ExecutionAlias);
            if (!File.Exists(alias)) return null;

            string version;
            var root = FindPackageRoot(recipe.PackagePrefix, out version);
            string icon = null;
            if (root != null)
            {
                var exe = Path.Combine(root, recipe.PackageExecutable);
                if (File.Exists(exe)) icon = exe;
            }
            return new InstalledApp { Recipe = recipe, LaunchPath = alias, IconSource = icon, Version = version };
        }

        /// <summary>
        /// Finds an MSIX package's install folder from the per-user AppModel repository in the
        /// registry (C:\Program Files\WindowsApps cannot be listed without admin rights).
        /// </summary>
        static string FindPackageRoot(string prefix, out string version)
        {
            version = null;
            const string key = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
            try
            {
                using (var pk = Registry.CurrentUser.OpenSubKey(key))
                {
                    if (pk == null) return null;
                    string best = null; Version bestV = null;
                    foreach (var name in pk.GetSubKeyNames())
                    {
                        if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                        using (var sub = pk.OpenSubKey(name))
                        {
                            var root = sub == null ? null : sub.GetValue("PackageRootFolder") as string;
                            if (root == null || !Directory.Exists(root)) continue;
                            var parts = name.Split('_');
                            Version v;
                            if (parts.Length < 2 || !Version.TryParse(parts[1], out v)) v = new Version(0, 0);
                            if (bestV == null || v > bestV) { bestV = v; best = root; }
                        }
                    }
                    if (bestV != null) version = bestV.ToString();
                    return best;
                }
            }
            catch { return null; }
        }

        static string FileVersion(string path)
        {
            try { return System.Diagnostics.FileVersionInfo.GetVersionInfo(path).ProductVersion; }
            catch { return null; }
        }
    }
}
