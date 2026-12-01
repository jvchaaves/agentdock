using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace AgentDock
{
    public static class Paths
    {
        /// <summary>The user's real %LOCALAPPDATA%, even inside a clone that overrides the variable.</summary>
        public static string RealLocalAppData
        {
            get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); }
        }

        public static string Root { get { return Path.Combine(RealLocalAppData, "AgentDock"); } }
        public static string Catalog { get { return Path.Combine(Root, "profiles.json"); } }
        public static string ClonesDir { get { return Path.Combine(Root, "Clones"); } }
        public static string InstalledExe { get { return Path.Combine(Root, @"app\AgentDock.exe"); } }

        /// <summary>
        /// Clone icons and logos live outside AppData on purpose: Store (MSIX) apps see AppData
        /// through file-system virtualization, so the taskbar can't load an icon from there for
        /// their windows and falls back to a blank page.
        /// </summary>
        public static string IconsDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), @".agentdock\icons"); }
        }

        public static string StartMenuDir
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "AgentDock");
            }
        }

        public static string Desktop
        {
            get { return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); }
        }
    }

    public sealed class Profile
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Slug { get; set; }
        public string RecipeId { get; set; }
        public string TintHex { get; set; }
        public string Badge { get; set; }
        public bool DesktopShortcut { get; set; }
        public string CreatedAt { get; set; } // ISO 8601 UTC
        /// <summary>"app" (official app icon), "agent" (mascot face), "letter" (initial) or "image" (LogoPath).</summary>
        public string Look { get; set; }
        /// <summary>Black and white icon.</summary>
        public bool Mono { get; set; }
        /// <summary>Hide the letter badge in the corner of the icon.</summary>
        public bool HideBadge { get; set; }
        /// <summary>Optional shortcut that opens this clone directly, e.g. "Ctrl+Shift+1".</summary>
        public string Hotkey { get; set; }

        [ScriptIgnore]
        public string EffectiveLook
        {
            get
            {
                if (!string.IsNullOrEmpty(Look)) return Look;
                return string.IsNullOrEmpty(LogoPath) ? "app" : "image";
            }
        }

        [ScriptIgnore]
        public AppRecipe Recipe { get { return RecipeRegistry.Find(RecipeId); } }

        /// <summary>"Claude Work" — the app name is only prefixed if the user didn't type it.</summary>
        [ScriptIgnore]
        public string DisplayName
        {
            get
            {
                var r = Recipe;
                var app = r == null ? "App" : r.DisplayName;
                var n = (Name ?? "").Trim();
                return n.StartsWith(app, StringComparison.OrdinalIgnoreCase) ? n : app + " " + n;
            }
        }

        [ScriptIgnore] public string Folder { get { return Path.Combine(Paths.ClonesDir, RecipeId + "-" + Slug); } }
        [ScriptIgnore] public string UserDataDir { get { return Path.Combine(Folder, "user-data"); } }
        [ScriptIgnore] public string ExtensionsDir { get { return Path.Combine(Folder, "extensions"); } }
        [ScriptIgnore] public string LocalAppDataDir { get { return Path.Combine(Folder, "localappdata"); } }
        [ScriptIgnore] public string CodexHomeDir { get { return Path.Combine(Folder, "codex-home"); } }
        [ScriptIgnore] public string IconPath { get { return Path.Combine(Paths.IconsDir, RecipeId + "-" + Slug + ".ico"); } }
        [ScriptIgnore] public string StoredLogoPath { get { return Path.Combine(Paths.IconsDir, RecipeId + "-" + Slug + "-logo.png"); } }

        /// <summary>Optional custom logo (copied to StoredLogoPath). Null = use the app's own icon.</summary>
        public string LogoPath { get; set; }

        public static string MakeSlug(string name)
        {
            var sb = new StringBuilder();
            foreach (var ch in (name ?? "").ToLowerInvariant())
                sb.Append(char.IsLetterOrDigit(ch) ? ch : '-');
            var parts = sb.ToString().Split(new[] { '-' }, StringSplitOptions.RemoveEmptyEntries);
            return parts.Length == 0 ? "clone" : string.Join("-", parts);
        }

        public static readonly string[] Palette =
        {
            "#5B8DEF", "#34C759", "#FF9F0A", "#FF453A", "#BF5AF2", "#64D2FF", "#FF375F", "#AC8E68"
        };
    }

    public sealed class Catalog
    {
        public List<Profile> Profiles { get; set; }
        public Catalog() { Profiles = new List<Profile>(); }
    }

    /// <summary>profiles.json under %LOCALAPPDATA%\AgentDock. Windows counterpart of ProfileStore.swift.</summary>
    public static class ProfileStore
    {
        static JavaScriptSerializer Json() { return new JavaScriptSerializer(); }

        public static Catalog Load()
        {
            try
            {
                if (!File.Exists(Paths.Catalog)) return new Catalog();
                var c = Json().Deserialize<Catalog>(File.ReadAllText(Paths.Catalog, Encoding.UTF8));
                if (c == null) c = new Catalog();
                if (c.Profiles == null) c.Profiles = new List<Profile>();
                return c;
            }
            catch { return new Catalog(); }
        }

        public static void Save(Catalog c)
        {
            Directory.CreateDirectory(Paths.Root);
            var tmp = Paths.Catalog + ".tmp";
            File.WriteAllText(tmp, Pretty(Json().Serialize(c)), new UTF8Encoding(false));
            if (File.Exists(Paths.Catalog)) File.Replace(tmp, Paths.Catalog, null);
            else File.Move(tmp, Paths.Catalog);
        }

        public static Profile Find(string idOrSlug)
        {
            return Load().Profiles.FirstOrDefault(p =>
                string.Equals(p.Id, idOrSlug, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.RecipeId + "-" + p.Slug, idOrSlug, StringComparison.OrdinalIgnoreCase));
        }

        public static Profile Create(AppRecipe recipe, string name, string tintHex, bool desktopShortcut)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Give the clone a name.");
            var cat = Load();
            var slug = Profile.MakeSlug(name);
            if (cat.Profiles.Any(p => p.RecipeId == recipe.Id && p.Slug == slug))
                throw new InvalidOperationException("A " + recipe.DisplayName + " clone named \"" + name.Trim() + "\" already exists.");

            var p2 = new Profile
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = name.Trim(),
                Slug = slug,
                RecipeId = recipe.Id,
                TintHex = tintHex ?? Profile.Palette[0],
                Badge = name.Trim().Substring(0, 1).ToUpperInvariant(),
                DesktopShortcut = desktopShortcut,
                CreatedAt = DateTime.UtcNow.ToString("o")
            };
            Directory.CreateDirectory(p2.UserDataDir);
            cat.Profiles.Add(p2);
            Save(cat);
            return p2;
        }

        public static void Update(Profile p)
        {
            var cat = Load();
            var i = cat.Profiles.FindIndex(x => x.Id == p.Id);
            if (i < 0) throw new InvalidOperationException("This clone no longer exists.");
            cat.Profiles[i] = p;
            Save(cat);
        }

        public static void Remove(Profile p, bool deleteData)
        {
            var cat = Load();
            cat.Profiles.RemoveAll(x => x.Id == p.Id);
            Save(cat);
            Shortcuts.Remove(p);
            if (deleteData)
            {
                if (Directory.Exists(p.Folder)) Directory.Delete(p.Folder, true);
                // Store (MSIX) apps may have written into their own virtualized copy of the folder.
                try
                {
                    var pkgs = Path.Combine(Paths.RealLocalAppData, "Packages");
                    foreach (var pkg in Directory.GetDirectories(pkgs))
                    {
                        var v = Path.Combine(pkg, @"LocalCache\Local\AgentDock\Clones\" + Path.GetFileName(p.Folder));
                        if (Directory.Exists(v)) Directory.Delete(v, true);
                    }
                }
                catch { }
                foreach (var f in new[] { p.IconPath, p.StoredLogoPath })
                    if (File.Exists(f)) File.Delete(f);
            }
            try { Links.Register(); } catch { }
        }

        /// <summary>Minimal JSON indenter so profiles.json stays human-readable.</summary>
        static string Pretty(string json)
        {
            var sb = new StringBuilder();
            int indent = 0; bool inStr = false;
            for (int i = 0; i < json.Length; i++)
            {
                char ch = json[i];
                if (ch == '"' && (i == 0 || json[i - 1] != '\\')) inStr = !inStr;
                if (inStr) { sb.Append(ch); continue; }
                switch (ch)
                {
                    case '{': case '[':
                        sb.Append(ch).Append('\n').Append(new string(' ', ++indent * 2)); break;
                    case '}': case ']':
                        sb.Append('\n').Append(new string(' ', --indent * 2)).Append(ch); break;
                    case ',':
                        sb.Append(ch).Append('\n').Append(new string(' ', indent * 2)); break;
                    case ':':
                        sb.Append(": "); break;
                    default:
                        sb.Append(ch); break;
                }
            }
            return sb.ToString();
        }
    }
}

namespace AgentDock
{
    /// <summary>How often / how recently each clone was opened (orders the picker). usage.txt: "id count ticks".</summary>
    public static class Usage
    {
        static string FilePath { get { return System.IO.Path.Combine(Paths.Root, "usage.txt"); } }

        public static System.Collections.Generic.Dictionary<string, long[]> Load()
        {
            var d = new System.Collections.Generic.Dictionary<string, long[]>();
            try
            {
                foreach (var line in System.IO.File.ReadAllLines(FilePath))
                {
                    var p = line.Split(' ');
                    long c, t;
                    if (p.Length == 3 && long.TryParse(p[1], out c) && long.TryParse(p[2], out t)) d[p[0]] = new[] { c, t };
                }
            }
            catch { }
            return d;
        }

        public static void Record(string id)
        {
            try
            {
                var d = Load();
                long[] v; if (!d.TryGetValue(id, out v)) v = new long[2];
                v[0]++; v[1] = System.DateTime.UtcNow.Ticks; d[id] = v;
                System.IO.Directory.CreateDirectory(Paths.Root);
                var lines = new System.Collections.Generic.List<string>();
                foreach (var kv in d) lines.Add(kv.Key + " " + kv.Value[0] + " " + kv.Value[1]);
                System.IO.File.WriteAllLines(FilePath, lines);
            }
            catch { }
        }
    }
}
