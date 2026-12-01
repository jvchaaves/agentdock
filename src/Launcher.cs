using System;
using System.Diagnostics;
using System.IO;

namespace AgentDock
{
    /// <summary>
    /// Starts the official app with a clone's private data folders.
    /// Windows counterpart of ProfileLauncher.swift + CloneLaunchEnvironment.swift.
    /// </summary>
    public static class Launcher
    {
        public static void LaunchPrimary(InstalledApp app)
        {
            var psi = new ProcessStartInfo(app.LaunchPath) { UseShellExecute = false };
            psi.EnvironmentVariables.Remove("ELECTRON_RUN_AS_NODE");
            Process.Start(psi);
        }

        public static Process Launch(Profile p) { return Launch(p, null); }

        /// <param name="extraArgs">e.g. a login link to hand to the clone's running instance.</param>
        public static Process Launch(Profile p, string extraArgs)
        {
            var recipe = p.Recipe;
            if (recipe == null) throw new InvalidOperationException("Unknown app \"" + p.RecipeId + "\".");
            var app = AppDetector.Detect(recipe);
            if (app == null)
                throw new InvalidOperationException(recipe.DisplayName + " is not installed. Get it at " + recipe.DownloadUrl);

            Directory.CreateDirectory(p.UserDataDir);
            var args = "--user-data-dir=" + Quote(p.UserDataDir);
            if (recipe.PassesExtensionsDir)
            {
                Directory.CreateDirectory(p.ExtensionsDir);
                args += " --extensions-dir=" + Quote(p.ExtensionsDir);
            }
            if (!string.IsNullOrEmpty(extraArgs)) args += " " + extraArgs;
            else { Links.MarkLaunched(p); Usage.Record(p.Id); }

            var psi = new ProcessStartInfo(app.LaunchPath, args)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(app.LaunchPath)
            };
            var env = psi.EnvironmentVariables;
            env.Remove("ELECTRON_RUN_AS_NODE");

            if (recipe.RedirectsLocalAppData)
            {
                // The app derives its data folder from %LOCALAPPDATA%; give it a private one.
                Directory.CreateDirectory(p.LocalAppDataDir);
                env["LOCALAPPDATA"] = p.LocalAppDataDir;
            }
            if (recipe.SetsClaudeUserDataDir) env["CLAUDE_USER_DATA_DIR"] = p.UserDataDir;
            if (recipe.SetsCodexHome)
            {
                Directory.CreateDirectory(p.CodexHomeDir);
                env["CODEX_HOME"] = p.CodexHomeDir;
                env["CODEX_ELECTRON_USER_DATA_PATH"] = p.UserDataDir;
            }
            return Process.Start(psi);
        }

        static string Quote(string s) { return "\"" + s.TrimEnd('\\') + "\""; }
    }
}
