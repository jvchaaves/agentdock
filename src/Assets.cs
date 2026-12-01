using System;
using System.IO;
using System.Reflection;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace AgentDock
{
    /// <summary>Mascot images compiled into the exe (/resource:…,AgentDock.name.png).</summary>
    public static class Assets
    {
        public static Stream Open(string name)
        {
            var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("AgentDock." + name);
            if (s == null) throw new FileNotFoundException("Missing embedded asset " + name);
            return s;
        }

        public static System.Drawing.Bitmap Gdi(string name)
        {
            using (var s = Open(name)) using (var b = new System.Drawing.Bitmap(s)) return new System.Drawing.Bitmap(b);
        }

        /// <summary>The mascot face whose color is closest to the clone's tint.</summary>
        public static string FaceNameFor(string hex)
        {
            var c = IconComposer.ParseHex(hex);
            var hue = c.GetHue(); var sat = c.GetSaturation();
            if (sat < 0.15f) return "face-blue.png";
            if (hue >= 70 && hue < 170) return "face-green.png";
            if (hue >= 250 || hue < 20) return "face-purple.png";
            return "face-blue.png";
        }

        public static System.Drawing.Bitmap FaceFor(string hex) { return Gdi(FaceNameFor(hex)); }
    }

    /// <summary>settings.json next to profiles.json.</summary>
    public sealed class Settings
    {
        public string Hotkey { get; set; }
        public bool StartWithWindows { get; set; }
        public bool TrayIcon { get; set; }
        public bool Onboarded { get; set; }
        public string Lang { get; set; }

        static string FilePath { get { return Path.Combine(Paths.Root, "settings.json"); } }

        public static Settings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var s = new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(FilePath));
                    if (s != null) { if (string.IsNullOrEmpty(s.Hotkey)) s.Hotkey = "Ctrl+Shift+Space"; return s; }
                }
            }
            catch { }
            return new Settings { Hotkey = "Ctrl+Shift+Space", StartWithWindows = true, TrayIcon = true };
        }

        public void Save()
        {
            Directory.CreateDirectory(Paths.Root);
            File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(this));
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        /// <summary>Adds or removes the per-user "start with Windows" entry (no admin needed).</summary>
        public void ApplyStartup()
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (StartWithWindows) k.SetValue("AgentDock", "\"" + Shortcuts.LauncherExe + "\" --background");
                else if (k.GetValue("AgentDock") != null) k.DeleteValue("AgentDock");
            }
        }
    }
}
