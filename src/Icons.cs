using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;

namespace AgentDock
{
    /// <summary>
    /// Builds a clone's tinted icon (the official app icon + a colored ring and a letter badge)
    /// and writes it as a multi-size .ico. Windows counterpart of IconComposer.swift.
    /// </summary>
    public static class IconComposer
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern uint PrivateExtractIcons(string file, int index, int cx, int cy,
            IntPtr[] icons, uint[] ids, uint count, uint flags);

        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr h);

        /// <summary>Largest icon the exe ships, up to 256 px. Null if it can't be read.</summary>
        public static Bitmap ExtractAppIcon(string exe, int size)
        {
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return null;
            var handles = new IntPtr[1];
            var ids = new uint[1];
            try
            {
                if (PrivateExtractIcons(exe, 0, size, size, handles, ids, 1, 0) == 0 || handles[0] == IntPtr.Zero)
                    return null;
                using (var ico = Icon.FromHandle(handles[0]))
                    return ico.ToBitmap();
            }
            catch { return null; }
            finally { if (handles[0] != IntPtr.Zero) DestroyIcon(handles[0]); }
        }

        public static Color ParseHex(string hex)
        {
            try { return ColorTranslator.FromHtml(string.IsNullOrEmpty(hex) ? Profile.Palette[0] : hex); }
            catch { return ColorTranslator.FromHtml(Profile.Palette[0]); }
        }

        public static Bitmap Compose(Bitmap appIcon, string tintHex, string badge, int size)
        {
            var tint = ParseHex(tintHex);
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);

                float ring = Math.Max(2f, size * 0.06f);
                var outer = new RectangleF(ring / 2, ring / 2, size - ring, size - ring);
                using (var path = Rounded(outer, size * 0.22f))
                {
                    using (var bg = new SolidBrush(Color.FromArgb(40, tint))) g.FillPath(bg, path);
                    if (appIcon != null)
                    {
                        float pad = size * 0.14f;
                        g.DrawImage(appIcon, new RectangleF(pad, pad, size - 2 * pad, size - 2 * pad));
                    }
                    using (var pen = new Pen(tint, ring)) g.DrawPath(pen, path);
                }

                if (!string.IsNullOrEmpty(badge) && size >= 24)
                {
                    float d = size * 0.46f;
                    var circle = new RectangleF(size - d - size * 0.02f, size - d - size * 0.02f, d, d);
                    using (var b = new SolidBrush(tint)) g.FillEllipse(b, circle);
                    using (var pen = new Pen(Color.White, Math.Max(1f, size * 0.03f))) g.DrawEllipse(pen, circle);
                    using (var font = new Font("Segoe UI", d * 0.5f, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        g.DrawString(badge.Substring(0, 1), font, Brushes.White, circle, fmt);
                }
            }
            return bmp;
        }

        /// <summary>
        /// The clone icon as the user configured it: base image by look (app logo, mascot face,
        /// initial or custom image), tint ring, optional badge, optional black and white.
        /// </summary>
        public static Bitmap ComposeFor(Profile p, Bitmap baseIcon, int size)
        {
            var look = p.EffectiveLook;
            var badge = (p.HideBadge || look == "letter") ? "" : (p.Badge ?? "");
            Bitmap bmp;
            if (look == "letter")
                using (var tile = LetterTile(p.TintHex, string.IsNullOrEmpty(p.Badge) ? "?" : p.Badge, 256)) bmp = Compose(tile, p.TintHex, badge, size);
            else
                bmp = Compose(baseIcon, p.TintHex, badge, size);
            if (p.Mono) { var g = Grayscale(bmp); bmp.Dispose(); bmp = g; }
            return bmp;
        }

        static Bitmap LetterTile(string tintHex, string letter, int size)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);
                using (var path = Rounded(new RectangleF(0, 0, size, size), size * 0.24f))
                using (var b = new SolidBrush(ParseHex(tintHex))) g.FillPath(b, path);
                using (var font = new Font("Segoe UI", size * 0.5f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(letter.Substring(0, 1).ToUpperInvariant(), font, Brushes.White, new RectangleF(0, size * 0.03f, size, size), fmt);
            }
            return bmp;
        }

        static Bitmap Grayscale(Bitmap src)
        {
            var dst = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
            var cm = new ColorMatrix(new[]
            {
                new[] { .30f, .30f, .30f, 0f, 0f },
                new[] { .59f, .59f, .59f, 0f, 0f },
                new[] { .11f, .11f, .11f, 0f, 0f },
                new[] { 0f, 0f, 0f, 1f, 0f },
                new[] { 0f, 0f, 0f, 0f, 1f }
            });
            using (var ia = new ImageAttributes())
            using (var g = Graphics.FromImage(dst))
            {
                ia.SetColorMatrix(cm);
                g.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            }
            return dst;
        }

        /// <summary>Writes the clone icon at 256/64/48/32/16 px into one .ico (PNG-compressed frames).</summary>
        public static void WriteCloneIcon(Profile p, InstalledApp app)
        {
            Directory.CreateDirectory(Paths.IconsDir);
            using (var baseIcon = LoadBaseImage(p, app))
            {
                var frames = new List<byte[]>();
                var sizes = new[] { 256, 64, 48, 32, 16 };
                foreach (var s in sizes)
                    using (var bmp = ComposeFor(p, baseIcon, s))
                    using (var ms = new MemoryStream())
                    {
                        // 256 px as PNG (keeps the file small); smaller sizes as classic DIBs,
                        // which System.Drawing.Icon (.NET Framework) can read back.
                        if (s >= 256) { bmp.Save(ms, ImageFormat.Png); frames.Add(ms.ToArray()); }
                        else frames.Add(ToDib(bmp));
                    }
                WriteIco(p.IconPath, sizes, frames);
            }
        }

        /// <summary>The clone's custom logo if it has one, otherwise the official app icon.</summary>
        public static Bitmap LoadBaseImage(Profile p, InstalledApp app)
        {
            var look = p.EffectiveLook;
            if (look == "agent") return Assets.FaceFor(p.TintHex);
            if (look == "image" && File.Exists(p.StoredLogoPath))
            {
                var img = LoadImageFile(p.StoredLogoPath);
                if (img != null) return img;
            }
            return app == null ? null : ExtractAppIcon(app.IconSource, 256);
        }

        /// <summary>Loads PNG / JPG / BMP / GIF / ICO into a 32-bit bitmap (without locking the file).</summary>
        public static Bitmap LoadImageFile(string path)
        {
            try
            {
                var bytes = File.ReadAllBytes(path);
                using (var ms = new MemoryStream(bytes))
                {
                    if (path.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
                        using (var ico = new Icon(ms, 256, 256)) return ico.ToBitmap();
                    using (var img = Image.FromStream(ms)) return new Bitmap(img);
                }
            }
            catch { return null; }
        }

        /// <summary>Copies a user-picked image into the icons folder as a square PNG (max 512 px).</summary>
        public static void StoreLogo(Profile p, string sourcePath)
        {
            using (var src = LoadImageFile(sourcePath))
            {
                if (src == null) throw new InvalidOperationException("That file isn't an image Windows can read (use PNG, JPG, BMP, GIF or ICO).");
                int side = Math.Min(512, Math.Max(src.Width, src.Height));
                using (var sq = new Bitmap(side, side, PixelFormat.Format32bppArgb))
                using (var g = Graphics.FromImage(sq))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.Clear(Color.Transparent);
                    float scale = Math.Min((float)side / src.Width, (float)side / src.Height);
                    float w = src.Width * scale, h = src.Height * scale;
                    g.DrawImage(src, (side - w) / 2, (side - h) / 2, w, h);
                    Directory.CreateDirectory(Paths.IconsDir);
                    sq.Save(p.StoredLogoPath, ImageFormat.Png);
                }
            }
            p.LogoPath = sourcePath;
        }

        static void WriteIco(string path, int[] sizes, List<byte[]> pngs)
        {
            using (var fs = File.Create(path))
            using (var w = new BinaryWriter(fs))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)pngs.Count);
                int offset = 6 + 16 * pngs.Count;
                for (int i = 0; i < pngs.Count; i++)
                {
                    w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                    w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                    w.Write((byte)0); w.Write((byte)0);
                    w.Write((short)1); w.Write((short)32);
                    w.Write(pngs[i].Length); w.Write(offset);
                    offset += pngs[i].Length;
                }
                foreach (var png in pngs) w.Write(png);
            }
        }

        /// <summary>32-bit BGRA icon image: BITMAPINFOHEADER + bottom-up pixels + 1-bit AND mask.</summary>
        static byte[] ToDib(Bitmap bmp)
        {
            int w = bmp.Width, h = bmp.Height;
            int maskStride = ((w + 31) / 32) * 4;
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write(40); bw.Write(w); bw.Write(h * 2);
                bw.Write((short)1); bw.Write((short)32);
                bw.Write(0); bw.Write(w * h * 4 + maskStride * h);
                bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);
                for (int y = h - 1; y >= 0; y--)
                    for (int x = 0; x < w; x++)
                    {
                        var c = bmp.GetPixel(x, y);
                        bw.Write(c.B); bw.Write(c.G); bw.Write(c.R); bw.Write(c.A);
                    }
                for (int y = h - 1; y >= 0; y--)
                {
                    var row = new byte[maskStride];
                    for (int x = 0; x < w; x++)
                        if (bmp.GetPixel(x, y).A == 0) row[x / 8] |= (byte)(0x80 >> (x % 8));
                    bw.Write(row);
                }
                return ms.ToArray();
            }
        }

        static GraphicsPath Rounded(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = radius * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    /// <summary>Start Menu / Desktop .lnk files that open a clone through this exe.</summary>
    public static class Shortcuts
    {
        public static string LauncherExe
        {
            get
            {
                // Prefer the installed copy so shortcuts survive deleting the build folder.
                return File.Exists(Paths.InstalledExe)
                    ? Paths.InstalledExe
                    : System.Reflection.Assembly.GetExecutingAssembly().Location;
            }
        }

        public static IEnumerable<string> PathsFor(Profile p)
        {
            var name = Sanitize(p.DisplayName) + ".lnk";
            yield return Path.Combine(Paths.StartMenuDir, name);
            if (p.DesktopShortcut) yield return Path.Combine(Paths.Desktop, name);
        }

        public static void Write(Profile p)
        {
            Directory.CreateDirectory(Paths.StartMenuDir);
            // The Start-menu shortcut carries the clone's AppUserModelID: the taskbar uses it to
            // show the clone as its own app (name + tinted icon) and to relaunch it when pinned.
            foreach (var lnk in PathsFor(p))
                Taskbar.WriteShortcut(lnk, LauncherExe, "--launch " + p.Id, Path.GetDirectoryName(LauncherExe),
                    File.Exists(p.IconPath) ? p.IconPath : LauncherExe,
                    p.DisplayName + " (AgentDock clone)", Taskbar.AppId(p));
        }

        public static string RelaunchCommand(Profile p)
        {
            return "\"" + LauncherExe + "\" --launch " + p.Id;
        }

        public static void Remove(Profile p)
        {
            var name = Sanitize(p.DisplayName) + ".lnk";
            foreach (var lnk in new[] { Path.Combine(Paths.StartMenuDir, name), Path.Combine(Paths.Desktop, name) })
                if (File.Exists(lnk)) File.Delete(lnk);
        }

        static void Set(Type t, object o, string prop, object value)
        {
            t.InvokeMember(prop, System.Reflection.BindingFlags.SetProperty, null, o, new[] { value });
        }

        static string Sanitize(string s)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '-');
            return s;
        }
    }
}
