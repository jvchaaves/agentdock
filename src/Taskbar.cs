using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;

namespace AgentDock
{
    /// <summary>
    /// Gives every clone its own taskbar identity.
    ///
    /// Windows groups taskbar buttons by AppUserModelID. A Store app (Claude, ChatGPT) always runs
    /// under its package's ID, so every clone would stack on the official app's button. We give
    /// each clone its own ID in two places:
    ///   1. its Start-menu / desktop shortcut (System.AppUserModel.ID), so the taskbar can find the
    ///      clone's name and tinted icon and pinning relaunches the clone;
    ///   2. each of the clone's top-level windows (per-window property store), which overrides the
    ///      process/package ID. The launcher stays running as a tiny watcher to tag new windows.
    /// This is the Windows counterpart of the macOS wrapper bundle ID (WRAPPER_ARCHITECTURE.md).
    /// </summary>
    public static class Taskbar
    {
        public static string LastError;

        /// <summary>
        /// "AgentDock.Clone.claude.trabalho.3fa9c1". The suffix is a hash of the icon file:
        /// the taskbar caches an icon per ID, so a new color/logo needs a new ID to show up.
        /// </summary>
        public static string AppId(Profile p)
        {
            var id = "AgentDock.Clone." + p.RecipeId + "." + p.Slug;
            if (id.Length > 110) id = id.Substring(0, 110);
            return id + "." + IconHash(p.IconPath);
        }

        static string IconHash(string path)
        {
            try
            {
                using (var md5 = System.Security.Cryptography.MD5.Create())
                    return BitConverter.ToString(md5.ComputeHash(File.ReadAllBytes(path)), 0, 3).Replace("-", "").ToLowerInvariant();
            }
            catch { return "0"; }
        }

        // ---- per-window properties -------------------------------------------------------

        static readonly Guid AppUserModelFmt = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");
        static PropertyKey Key(uint pid) { return new PropertyKey { fmtid = AppUserModelFmt, pid = pid }; }
        static readonly PropertyKey PKEY_ID = Key(5);
        static readonly PropertyKey PKEY_RelaunchCommand = Key(2);
        static readonly PropertyKey PKEY_RelaunchIcon = Key(3);
        static readonly PropertyKey PKEY_RelaunchName = Key(4);

        public static bool TagWindow(IntPtr hwnd, Profile p, string relaunchCommand)
        {
            IPropertyStore store;
            var iid = typeof(IPropertyStore).GUID;
            if (SHGetPropertyStoreForWindow(hwnd, ref iid, out store) != 0 || store == null) return false;
            try
            {
                // Relaunch properties first: the taskbar reads them when the ID is set.
                SetString(store, PKEY_RelaunchCommand, relaunchCommand);
                SetString(store, PKEY_RelaunchName, p.DisplayName);
                SetString(store, PKEY_RelaunchIcon, p.IconPath + ",0");
                SetString(store, PKEY_ID, AppId(p));
                return true;
            }
            catch (Exception ex) { LastError = ex.GetType().Name + ": " + ex.Message; return false; }
            finally { Marshal.ReleaseComObject(store); }
        }

        static void SetString(IPropertyStore store, PropertyKey key, string value)
        {
            var pv = new PropVariant { vt = 31 /* VT_LPWSTR */, ptr = Marshal.StringToCoTaskMemUni(value) };
            try { store.SetValue(ref key, ref pv); }
            finally { PropVariantClear(ref pv); }
        }

        // ---- shortcut with an AppUserModelID ----------------------------------------------

        public static void WriteShortcut(string lnkPath, string target, string args, string workDir,
            string iconPath, string description, string appId)
        {
            var link = (IShellLinkW)new CShellLink();
            try
            {
                link.SetPath(target);
                link.SetArguments(args);
                link.SetWorkingDirectory(workDir);
                link.SetIconLocation(iconPath, 0);
                link.SetDescription(description);
                if (appId != null)
                {
                    var store = (IPropertyStore)link;
                    var key = PKEY_ID;
                    SetString(store, key, appId);
                    store.Commit();
                }
                ((IPersistFile)link).Save(lnkPath, true);
            }
            finally { Marshal.FinalReleaseComObject(link); }
        }

        // ---- watcher ------------------------------------------------------------------------

        /// <summary>
        /// Runs until the clone's processes are gone, tagging every visible top-level window they
        /// own with the clone's taskbar identity and icon. One watcher per clone (named mutex).
        /// </summary>
        public static void Watch(Profile p, string relaunchCommand)
        {
            bool created;
            using (var mutex = new Mutex(true, @"Local\AgentDock.Watch." + p.Id, out created))
            {
                if (!created) return; // another launcher is already watching this clone

                var bigIcon = LoadIcon(p.IconPath, 64);
                var smallIcon = LoadIcon(p.IconPath, 16);
                var tagged = new HashSet<IntPtr>();
                var marker = p.Folder.TrimEnd('\\').ToLowerInvariant();
                var started = DateTime.UtcNow;
                var title = p.DisplayName;
                int idle = 0;

                while (true)
                {
                    var pids = CloneProcesses(marker);
                    if (pids.Count == 0)
                    {
                        // Give the app time to start; afterwards, no processes = clone closed.
                        if (DateTime.UtcNow - started > TimeSpan.FromSeconds(60) || ++idle > 3 && tagged.Count > 0) break;
                    }
                    else idle = 0;

                    foreach (var hwnd in TopLevelWindows(pids))
                    {
                        if (!tagged.Contains(hwnd))
                        {
                            if (TagWindow(hwnd, p, relaunchCommand)) tagged.Add(hwnd);
                        }
                        if (bigIcon != IntPtr.Zero && SendMessage(hwnd, WM_GETICON, (IntPtr)ICON_BIG, IntPtr.Zero) != bigIcon)
                        {
                            SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_BIG, bigIcon);
                            SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_SMALL, smallIcon);
                        }
                        // Window title = clone name, so Alt+Tab and taskbar previews say "Claude Trabalho".
                        var sb = new StringBuilder(256);
                        GetWindowText(hwnd, sb, sb.Capacity);
                        var current = sb.ToString();
                        if (current.Length > 0 && !current.StartsWith(title, StringComparison.Ordinal))
                            SetWindowText(hwnd, current == p.Recipe.DisplayName ? title : title + " — " + current);
                    }
                    tagged.RemoveWhere(h => !IsWindow(h));
                    Thread.Sleep(pids.Count == 0 ? 500 : 1000);
                }
            }
        }

        /// <summary>Process IDs whose command line points into the clone's folder.</summary>
        /// <summary>
        /// Ids of the clones that have a process running right now, found by their data folder in
        /// the command line — works even when the clone was started without an AgentDock watcher.
        /// One process scan for all clones.
        /// </summary>
        public static HashSet<string> RunningClones(IEnumerable<Profile> clones)
        {
            var found = new HashSet<string>();
            var markers = clones.Select(p => Tuple.Create(p.Id, p.Folder.TrimEnd('\\').ToLowerInvariant())).ToList();
            if (markers.Count == 0) return found;
            try
            {
                using (var q = new ManagementObjectSearcher("SELECT CommandLine FROM Win32_Process WHERE CommandLine IS NOT NULL AND Name <> 'AgentDock.exe'"))
                using (var results = q.Get())
                    foreach (ManagementObject mo in results)
                        using (mo)
                        {
                            var cmd = (mo["CommandLine"] as string ?? "").ToLowerInvariant();
                            foreach (var m in markers)
                                if (cmd.Contains(m.Item2)) found.Add(m.Item1);
                        }
            }
            catch { }
            return found;
        }

        static HashSet<uint> CloneProcesses(string folderLower)
        {
            var set = new HashSet<uint>();
            try
            {
                using (var q = new ManagementObjectSearcher("SELECT ProcessId, CommandLine FROM Win32_Process WHERE CommandLine IS NOT NULL"))
                using (var results = q.Get())
                    foreach (ManagementObject mo in results)
                        using (mo)
                        {
                            var cmd = mo["CommandLine"] as string;
                            if (cmd != null && cmd.ToLowerInvariant().Contains(folderLower))
                                set.Add((uint)mo["ProcessId"]);
                        }
            }
            catch (Exception ex) { LastError = ex.GetType().Name + ": " + ex.Message; }
            return set;
        }

        static List<IntPtr> TopLevelWindows(HashSet<uint> pids)
        {
            var list = new List<IntPtr>();
            EnumWindows(delegate (IntPtr h, IntPtr l)
            {
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                if (pids.Contains(pid) && IsWindowVisible(h) && GetWindow(h, GW_OWNER) == IntPtr.Zero)
                    list.Add(h);
                return true;
            }, IntPtr.Zero);
            return list;
        }

        static IntPtr LoadIcon(string path, int size)
        {
            return File.Exists(path) ? LoadImage(IntPtr.Zero, path, IMAGE_ICON, size, size, LR_LOADFROMFILE) : IntPtr.Zero;
        }

        // ---- interop ------------------------------------------------------------------------

        const uint WM_GETICON = 0x7F, WM_SETICON = 0x80, GW_OWNER = 4, IMAGE_ICON = 1, LR_LOADFROMFILE = 0x10;
        const int ICON_SMALL = 0, ICON_BIG = 1;
        delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant pv);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetWindowText(IntPtr h, string s);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadImage(IntPtr inst, string name, uint type, int cx, int cy, uint load);

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        struct PropertyKey { public Guid fmtid; public uint pid; }

        [StructLayout(LayoutKind.Explicit)]
        struct PropVariant
        {
            [FieldOffset(0)] public ushort vt;
            [FieldOffset(8)] public IntPtr ptr;
            [FieldOffset(8)] long pad8; // keeps the struct 16 bytes on x86 and x64
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            void GetCount(out uint count);
            void GetAt(uint index, out PropertyKey key);
            void GetValue(ref PropertyKey key, out PropVariant pv);
            void SetValue(ref PropertyKey key, ref PropVariant pv);
            void Commit();
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        class CShellLink { }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int cch, IntPtr fd, uint flags);
            void GetIDList(out IntPtr pidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int cch);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int cch);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int cch);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short hotkey);
            void SetHotkey(short hotkey);
            void GetShowCmd(out int cmd);
            void SetShowCmd(int cmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int cch, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
            void Resolve(IntPtr hwnd, uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }
    }
}
