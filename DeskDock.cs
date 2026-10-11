using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DeskDock
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool shot = args.Length >= 2 && args[0] == "--shot";
            bool created;
            Mutex single = new Mutex(true, "Local\\DeskDock_single_instance", out created);
            if (!created && !shot) return;
            try
            {
                Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Settings.Load();
                DockForm dock = new DockForm();
                if (shot) dock.ShotDir = args[1];
                Application.Run(dock);
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(Path.Combine(Native.DataDir, "error.log"), ex.ToString()); }
                catch { }
            }
            GC.KeepAlive(single);
        }
    }

    // 文件分类
    internal static class Kind
    {
        public const int All = 0;
        public const int New = 1;
        public const int App = 2;
        public const int Folder = 3;
        public const int Doc = 4;
        public const int Image = 5;
        public const int Other = 6;

        public static readonly string[] Names = { "全部", "最近新增", "程序", "文件夹", "文档", "图片", "其他" };

        public static readonly Color[] Dots = {
            Color.FromArgb(200, 208, 220), Color.FromArgb(255, 159, 10), Color.FromArgb(10, 132, 255),
            Color.FromArgb(255, 204, 0), Color.FromArgb(48, 209, 88), Color.FromArgb(191, 90, 242), Color.FromArgb(142, 150, 164)
        };
    }

    internal sealed class AppEntry
    {
        public string Name;
        public string Path;
        public bool IsFolder;
        public int Kind;
        public DateTime Created;

        public bool IsNew
        {
            get { return Created > DateTime.Now.AddDays(-3) && Created <= DateTime.Now.AddMinutes(5); }
        }
    }

    internal static class Settings
    {
        public static bool StartMenu;
        public static bool AutoHideDock = true;

        private static string FilePath { get { return System.IO.Path.Combine(Native.DataDir, "settings.txt"); } }

        public static void Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                string[] lines = File.ReadAllLines(FilePath);
                for (int i = 0; i < lines.Length; i++)
                {
                    string[] kv = lines[i].Split('=');
                    if (kv.Length == 2 && kv[0].Trim() == "startmenu") StartMenu = kv[1].Trim() == "1";
                    if (kv.Length == 2 && kv[0].Trim() == "autohide") AutoHideDock = kv[1].Trim() == "1";
                }
            }
            catch { }
        }

        public static void Save()
        {
            try { File.WriteAllLines(FilePath, new string[] { "startmenu=" + (StartMenu ? "1" : "0"), "autohide=" + (AutoHideDock ? "1" : "0") }); }
            catch { }
        }
    }

    internal static class Gfx
    {
        public static GraphicsPath Round(float x, float y, float w, float h, float r)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Min(r * 2f, Math.Min(w, h));
            if (d <= 0.5f)
            {
                p.AddRectangle(new RectangleF(x, y, w, h));
                return p;
            }
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Fill(Graphics g, Color c, RectangleF r, float rad)
        {
            using (GraphicsPath p = Round(r.X, r.Y, r.Width, r.Height, rad))
            using (SolidBrush b = new SolidBrush(c))
                g.FillPath(b, p);
        }

        public static void Stroke(Graphics g, Color c, RectangleF r, float rad, float width)
        {
            using (GraphicsPath p = Round(r.X, r.Y, r.Width, r.Height, rad))
            using (Pen pen = new Pen(c, width))
                g.DrawPath(pen, p);
        }

        public static void DrawAlpha(Graphics g, Image img, RectangleF r, float alpha)
        {
            ColorMatrix m = new ColorMatrix();
            m.Matrix33 = alpha;
            using (ImageAttributes ia = new ImageAttributes())
            {
                ia.SetColorMatrix(m);
                g.DrawImage(img, Rectangle.Round(r), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
            }
        }

        // 缩小再放大，得到毛玻璃式的模糊背景
        public static Bitmap Blur(Bitmap src, out Color average)
        {
            int w = Math.Max(2, src.Width / 14);
            int h = Math.Max(2, src.Height / 14);
            Bitmap small = new Bitmap(w, h);
            using (Graphics g = Graphics.FromImage(small))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
                }
            }
            long r = 0, gr = 0, b = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    Color c = small.GetPixel(x, y);
                    r += c.R; gr += c.G; b += c.B;
                }
            long n = (long)w * h;
            average = Color.FromArgb((int)(r / n), (int)(gr / n), (int)(b / n));
            Bitmap mid = new Bitmap(Math.Max(2, src.Width / 4), Math.Max(2, src.Height / 4));
            using (Graphics g = Graphics.FromImage(mid))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(small, new Rectangle(0, 0, mid.Width, mid.Height), 0, 0, w, h, GraphicsUnit.Pixel, ia);
                }
            }
            small.Dispose();
            Bitmap result = new Bitmap(src.Width, src.Height);
            using (Graphics g = Graphics.FromImage(result))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(mid, new Rectangle(0, 0, result.Width, result.Height), 0, 0, mid.Width, mid.Height, GraphicsUnit.Pixel, ia);
                }
            }
            mid.Dispose();
            return result;
        }
    }

    internal static class Native
    {
        public const int SW_HIDE = 0;
        public const int SW_SHOW = 5;
        public const uint SHGFI_ICON = 0x100;
        public const uint SHGFI_LARGEICON = 0x0;
        public const uint SHGFI_SYSICONINDEX = 0x4000;

        public static readonly string DataDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskDock");

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct SIZE { public int cx; public int cy; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public int biSize;
            public int biWidth;
            public int biHeight;
            public short biPlanes;
            public short biBitCount;
            public int biCompression;
            public int biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public int biClrUsed;
            public int biClrImportant;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string wnd);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForSystem();

        [DllImport("user32.dll")]
        public static extern IntPtr WindowFromPoint(POINT p);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("shell32.dll")]
        public static extern IntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr h);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);

        [DllImport("user32.dll")]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")]
        private static extern void CopyMemory(IntPtr dest, IntPtr src, IntPtr count);

        [StructLayout(LayoutKind.Sequential)]
        public struct APPBARDATA
        {
            public int cbSize;
            public IntPtr hWnd;
            public uint uCallbackMessage;
            public uint uEdge;
            public int left;
            public int top;
            public int right;
            public int bottom;
            public IntPtr lParam;
        }

        public static float Scale()
        {
            try { return Math.Max(1f, GetDpiForSystem() / 96f); }
            catch { return 1f; }
        }

        public static IntPtr DesktopListView()
        {
            IntPtr progman = FindWindow("Progman", null);
            IntPtr def = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (def == IntPtr.Zero)
            {
                IntPtr after = IntPtr.Zero;
                while (true)
                {
                    after = FindWindowEx(IntPtr.Zero, after, "WorkerW", null);
                    if (after == IntPtr.Zero) break;
                    def = FindWindowEx(after, IntPtr.Zero, "SHELLDLL_DefView", null);
                    if (def != IntPtr.Zero) break;
                }
            }
            if (def == IntPtr.Zero) return IntPtr.Zero;
            return FindWindowEx(def, IntPtr.Zero, "SysListView32", "FolderView");
        }

        public static void SetDesktopIconsVisible(bool visible)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", true))
                {
                    if (key != null) key.SetValue("HideIcons", visible ? 0 : 1, RegistryValueKind.DWord);
                }
            }
            catch { }
            IntPtr lv = DesktopListView();
            if (lv != IntPtr.Zero) ShowWindow(lv, visible ? SW_SHOW : SW_HIDE);
        }

        public static void SetTaskbarAutoHide(bool hide)
        {
            try
            {
                APPBARDATA abd = new APPBARDATA();
                abd.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
                abd.lParam = (IntPtr)(hide ? 3 : 2);
                SHAppBarMessage(0x0000000A, ref abd);
            }
            catch { }
        }

        public static void Round(Form form)
        {
            int pref = 2;
            DwmSetWindowAttribute(form.Handle, 33, ref pref, 4);
        }

        // 把 PArgb 位图交给分层窗口，实现逐像素透明
        public static void SetLayeredBitmap(IntPtr hwnd, Bitmap bmp, Point pos)
        {
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBmp = IntPtr.Zero;
            IntPtr old = IntPtr.Zero;
            try
            {
                BITMAPINFOHEADER bi = new BITMAPINFOHEADER();
                bi.biSize = Marshal.SizeOf(typeof(BITMAPINFOHEADER));
                bi.biWidth = bmp.Width;
                bi.biHeight = -bmp.Height;
                bi.biPlanes = 1;
                bi.biBitCount = 32;
                IntPtr bits;
                hBmp = CreateDIBSection(memDc, ref bi, 0, out bits, IntPtr.Zero, 0);
                if (hBmp == IntPtr.Zero) return;
                BitmapData bd = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                try { CopyMemory(bits, bd.Scan0, (IntPtr)((long)bmp.Width * bmp.Height * 4)); }
                finally { bmp.UnlockBits(bd); }
                old = SelectObject(memDc, hBmp);
                SIZE size = new SIZE();
                size.cx = bmp.Width;
                size.cy = bmp.Height;
                POINT src = new POINT();
                POINT dst = new POINT();
                dst.X = pos.X;
                dst.Y = pos.Y;
                BLENDFUNCTION bf = new BLENDFUNCTION();
                bf.BlendOp = 0;
                bf.SourceConstantAlpha = 255;
                bf.AlphaFormat = 1;
                UpdateLayeredWindow(hwnd, screenDc, ref dst, ref size, memDc, ref src, 0, ref bf, 2);
            }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(memDc, old);
                if (hBmp != IntPtr.Zero) DeleteObject(hBmp);
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        // ---- 正在运行的窗口 ----
        public delegate bool EnumProc(IntPtr h, IntPtr l);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc cb, IntPtr l);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr h, int idx);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")] private static extern IntPtr GetClassLongPtr(IntPtr h, int idx);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder sb, ref int size);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int val, int size);

        private static readonly uint SelfPid = (uint)Process.GetCurrentProcess().Id;
        private static readonly string[] SkipClasses = { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow" };

        public static List<RunWin> EnumRunning()
        {
            List<RunWin> list = new List<RunWin>();
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                try
                {
                    if (!IsWindowVisible(h)) return true;
                    int ex = GetWindowLong(h, -20);
                    bool tool = (ex & 0x80) != 0;
                    bool app = (ex & 0x40000) != 0;
                    if (tool && !app) return true;
                    if (!app && GetWindow(h, 4) != IntPtr.Zero) return true;
                    int cloaked;
                    if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                    int len = GetWindowTextLength(h);
                    if (len <= 0) return true;
                    uint pid;
                    GetWindowThreadProcessId(h, out pid);
                    if (pid == SelfPid) return true;
                    StringBuilder cls = new StringBuilder(128);
                    GetClassName(h, cls, cls.Capacity);
                    string cn = cls.ToString();
                    for (int i = 0; i < SkipClasses.Length; i++)
                        if (cn == SkipClasses[i]) return true;
                    StringBuilder title = new StringBuilder(len + 1);
                    GetWindowText(h, title, title.Capacity);
                    RECT rc;
                    GetWindowRect(h, out rc);
                    RunWin w = new RunWin();
                    w.H = h;
                    w.Title = title.ToString();
                    w.Pid = pid;
                    w.Exe = ExeOf(pid);
                    w.Min = IsIconic(h);
                    w.Rect = Rectangle.FromLTRB(rc.Left, rc.Top, rc.Right, rc.Bottom);
                    list.Add(w);
                }
                catch { }
                return true;
            }, IntPtr.Zero);
            return list;
        }

        public static string ExeOf(uint pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                StringBuilder sb = new StringBuilder(1024);
                int size = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
            }
            finally
            {
                CloseHandle(h);
            }
        }

        public static void Activate(IntPtr h)
        {
            if (IsIconic(h)) ShowWindow(h, 9);
            uint pid;
            uint target = GetWindowThreadProcessId(h, out pid);
            uint me = GetCurrentThreadId();
            bool attached = false;
            if (target != me) attached = AttachThreadInput(me, target, true);
            SetForegroundWindow(h);
            if (attached) AttachThreadInput(me, target, false);
        }

        public static void Minimize(IntPtr h) { ShowWindow(h, 6); }

        public static void CloseWindow(IntPtr h) { PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); }

        public static bool TrayRect(out Rectangle r)
        {
            r = Rectangle.Empty;
            IntPtr tw = FindWindow("Shell_TrayWnd", null);
            if (tw == IntPtr.Zero) return false;
            RECT rc;
            if (!GetWindowRect(tw, out rc)) return false;
            r = Rectangle.FromLTRB(rc.Left, rc.Top, rc.Right, rc.Bottom);
            return true;
        }

        // 取不到 exe 图标时（UWP 等），直接用窗口自己的图标
        public static Bitmap WindowIcon(IntPtr h, int size)
        {
            try
            {
                IntPtr result;
                IntPtr ic = IntPtr.Zero;
                if (SendMessageTimeout(h, 0x7F, (IntPtr)1, IntPtr.Zero, 2, 120, out result) != IntPtr.Zero) ic = result;
                if (ic == IntPtr.Zero) ic = GetClassLongPtr(h, -14);
                if (ic == IntPtr.Zero && SendMessageTimeout(h, 0x7F, (IntPtr)2, IntPtr.Zero, 2, 120, out result) != IntPtr.Zero) ic = result;
                if (ic == IntPtr.Zero) return null;
                using (Icon icon = Icon.FromHandle(ic))
                using (Bitmap raw = icon.ToBitmap())
                {
                    Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(raw, new Rectangle(0, 0, size, size));
                    }
                    return bmp;
                }
            }
            catch
            {
                return null;
            }
        }

        // ---- 图标 ----
        private static readonly Dictionary<string, Bitmap> IconCache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);

        public static Bitmap CachedIcon(string path, int size)
        {
            string key = size + "|" + path;
            Bitmap bmp;
            if (IconCache.TryGetValue(key, out bmp)) return bmp;
            try { bmp = LoadIcon(path, size); }
            catch { bmp = null; }
            IconCache[key] = bmp;
            return bmp;
        }

        public static Bitmap LoadIcon(string path, int size)
        {
            IntPtr hIcon = ExtractPlainIcon(path, size);
            if (hIcon == IntPtr.Zero) return null;
            try
            {
                using (Icon icon = Icon.FromHandle(hIcon))
                using (Bitmap raw = icon.ToBitmap())
                {
                    Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.SmoothingMode = SmoothingMode.HighQuality;
                        g.Clear(Color.Transparent);
                        g.DrawImage(raw, new Rectangle(0, 0, size, size));
                    }
                    return bmp;
                }
            }
            finally
            {
                DestroyIcon(hIcon);
            }
        }

        private static IntPtr ExtractPlainIcon(string path, int size)
        {
            string iconFile = path;
            int iconIndex = 0;
            if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                string target;
                if (!TryReadShortcut(path, out iconFile, out iconIndex, out target)) iconFile = path;
                if (string.IsNullOrEmpty(iconFile)) { iconFile = target; iconIndex = 0; }
                if (string.IsNullOrEmpty(iconFile)) iconFile = path;
                iconFile = Environment.ExpandEnvironmentVariables(iconFile);
            }
            if (!string.IsNullOrEmpty(iconFile) && !iconFile.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && File.Exists(iconFile))
            {
                string ext = System.IO.Path.GetExtension(iconFile).ToLowerInvariant();
                if (ext == ".exe" || ext == ".dll" || ext == ".ico" || ext == ".icl")
                {
                    IntPtr large;
                    IntPtr small;
                    uint packed = (uint)(size & 0xFFFF) | ((uint)(size & 0xFFFF) << 16);
                    int hr = SHDefExtractIcon(iconFile, iconIndex, 0, out large, out small, packed);
                    if (small != IntPtr.Zero && small != large) DestroyIcon(small);
                    if (hr == 0 && large != IntPtr.Zero) return large;
                    if (large != IntPtr.Zero) DestroyIcon(large);
                }
            }
            string query = iconFile;
            if (string.IsNullOrEmpty(query) || !File.Exists(query) && !Directory.Exists(query)) query = path;
            IntPtr jumbo = JumboIcon(query);
            if (jumbo != IntPtr.Zero) return jumbo;
            SHFILEINFO info = new SHFILEINFO();
            IntPtr result = SHGetFileInfo(query, 0, ref info, (uint)Marshal.SizeOf(info), SHGFI_ICON | SHGFI_LARGEICON);
            if (result == IntPtr.Zero) return IntPtr.Zero;
            return info.hIcon;
        }

        // 系统图标列表里的 256 像素大图标，文件夹、文档用它才清晰
        private static IntPtr JumboIcon(string path)
        {
            try
            {
                SHFILEINFO info = new SHFILEINFO();
                IntPtr r = SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf(info), SHGFI_SYSICONINDEX);
                if (r == IntPtr.Zero) return IntPtr.Zero;
                Guid iid = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");
                IImageList list;
                if (SHGetImageList(4, ref iid, out list) != 0 || list == null) return IntPtr.Zero;
                IntPtr h = IntPtr.Zero;
                list.GetIcon(info.iIcon, 1, ref h);
                return h;
            }
            catch
            {
                return IntPtr.Zero;
            }
        }

        public static string ShortcutTarget(string path)
        {
            string icon;
            int index;
            string target;
            if (!TryReadShortcut(path, out icon, out index, out target)) return null;
            return target;
        }

        private static bool TryReadShortcut(string path, out string iconFile, out int iconIndex, out string target)
        {
            iconFile = null;
            iconIndex = 0;
            target = null;
            object link = null;
            try
            {
                link = new ShellLink();
                ((IPersistFile)link).Load(path, 0);
                StringBuilder iconPath = new StringBuilder(520);
                int index;
                ((IShellLinkW)link).GetIconLocation(iconPath, iconPath.Capacity, out index);
                StringBuilder file = new StringBuilder(520);
                ((IShellLinkW)link).GetPath(file, file.Capacity, IntPtr.Zero, 0);
                iconFile = iconPath.ToString();
                iconIndex = index;
                target = file.ToString();
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (link != null) Marshal.ReleaseComObject(link);
            }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHDefExtractIcon(string pszIconFile, int iIndex, uint uFlags, out IntPtr phiconLarge, out IntPtr phiconSmall, uint nIconSize);

        [DllImport("shell32.dll", EntryPoint = "SHGetImageList")]
        private static extern int SHGetImageList(int iImageList, ref Guid riid, out IImageList ppv);

        [ComImport, Guid("46EB5926-582E-4017-9FDF-E8998DAA0950"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IImageList
        {
            [PreserveSig] int Add(IntPtr hbmImage, IntPtr hbmMask, ref int pi);
            [PreserveSig] int ReplaceIcon(int i, IntPtr hicon, ref int pi);
            [PreserveSig] int SetOverlayImage(int iImage, int iOverlay);
            [PreserveSig] int Replace(int i, IntPtr hbmImage, IntPtr hbmMask);
            [PreserveSig] int AddMasked(IntPtr hbmImage, int crMask, ref int pi);
            [PreserveSig] int Draw(IntPtr pimldp);
            [PreserveSig] int Remove(int i);
            [PreserveSig] int GetIcon(int i, int flags, ref IntPtr picon);
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
            void Resolve(IntPtr hwnd, uint fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0000010b-0000-0000-C000-000000000046")]
        private interface IPersistFile
        {
            void GetClassID(out Guid pClassID);
            [PreserveSig] int IsDirty();
            void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
            void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, bool fRemember);
            void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
            void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
        }
    }

    // ===================== 底部程序坞 =====================

    internal sealed class RunWin
    {
        public IntPtr H;
        public string Title;
        public uint Pid;
        public string Exe;
        public bool Min;
        public Rectangle Rect;
    }

    internal sealed class RunApp
    {
        public string Key;
        public string Exe;
        public string Label;
        public List<RunWin> Wins = new List<RunWin>();
        public bool Active;
        public bool AllMin;
    }

    internal sealed class DockItem
    {
        public string Label;
        public RunApp App;
        public bool IsExtra;
        public AppEntry Entry;
        public Bitmap Icon;
        public bool IsGrid;
        public float X;
        public float Scale = 1f;
        public float TX;
        public float TScale = 1f;
        public float BaseC;
        public long BounceAt = -1;
    }

    internal sealed class DockForm : Form
    {
        public string ShotDir;

        private readonly string _pinFile;
        private readonly List<AppEntry> _pins = new List<AppEntry>();
        private readonly List<DockItem> _items = new List<DockItem>();
        private readonly List<FileSystemWatcher> _watchers = new List<FileSystemWatcher>();
        private readonly System.Windows.Forms.Timer _tick = new System.Windows.Forms.Timer();
        private readonly System.Windows.Forms.Timer _reload = new System.Windows.Forms.Timer();
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly Font _labelFont;
        private LaunchpadForm _launch;
        private Bitmap _frame;

        private float _s;
        private int _w, _h, _baseSz, _in, _gap, _div, _pillH, _iconPx, _bottomGap;
        private const float MaxScale = 1.75f;

        private bool _hover;
        private float _mx;
        private int _hoverIdx = -1;
        private int _downIdx = -1;
        private bool _dragging;
        private bool _dragRemove;
        private Point _down;
        private float _dragX, _dragY;
        private bool _menuOpen;
        private bool _dirty = true;
        private bool _iconsHidden = true;
        private bool _taskbarHidden = true;

        private readonly System.Windows.Forms.Timer _runTimer = new System.Windows.Forms.Timer();
        private readonly Dictionary<string, string> _labelCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _pinExe = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _runOrder = new List<string>();
        private List<RunWin> _wins = new List<RunWin>();
        private List<RunApp> _pinApps = new List<RunApp>();
        private List<RunApp> _extras = new List<RunApp>();
        private string _runSig = "";
        private IntPtr _lastFg = IntPtr.Zero;
        private int _baseTop, _lift;
        private float _slide;
        private long _hideSince;
        private bool _hiddenDrawn;

        private int R(float v) { return (int)Math.Round(v * _s); }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x80; // WS_EX_LAYERED | WS_EX_TOOLWINDOW
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        public DockForm()
        {
            _s = Native.Scale();
            _baseSz = R(46);
            _in = R(11);
            _gap = R(8);
            _div = R(16);
            _pillH = _baseSz + _in * 2;
            _bottomGap = R(14);
            _iconPx = (int)(_baseSz * MaxScale * 1.1f);
            _labelFont = new Font("Microsoft YaHei UI", 13f * _s, FontStyle.Regular, GraphicsUnit.Pixel);
            _pinFile = Path.Combine(Native.DataDir, "pins.txt");
            Directory.CreateDirectory(Native.DataDir);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            AllowDrop = true;
            LoadPins();
            Build();
            _tick.Interval = 15;
            _tick.Tick += delegate { Tick(); };
            _reload.Interval = 700;
            _reload.Tick += delegate { _reload.Stop(); ReloadAll(); };
            _runTimer.Interval = 700;
            _runTimer.Tick += delegate { RefreshRunning(false); };
            RebuildWatchers();
            SystemEvents.DisplaySettingsChanged += delegate { PlaceDockSoon(); };
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Native.SetDesktopIconsVisible(false);
            Native.SetTaskbarAutoHide(true);
            PlaceDock();
            PlaceDockSoon();
            RefreshRunning(true);
            _runTimer.Start();
            _tick.Start();
            if (ShotDir != null) StartShot();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _tick.Stop();
            _runTimer.Stop();
            Native.SetDesktopIconsVisible(true);
            Native.SetTaskbarAutoHide(false);
            base.OnFormClosed(e);
        }

        private void PlaceDockSoon()
        {
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 400;
            int count = 0;
            t.Tick += delegate
            {
                PlaceDock();
                count++;
                if (count >= 3) { t.Stop(); t.Dispose(); }
            };
            t.Start();
        }

        // ---------- 数据 ----------

        private void LoadPins()
        {
            _pins.Clear();
            if (File.Exists(_pinFile))
            {
                string[] lines = File.ReadAllLines(_pinFile);
                for (int i = 0; i < lines.Length; i++)
                {
                    string path = lines[i].Trim();
                    if (path.Length == 0 || !File.Exists(path) && !Directory.Exists(path)) continue;
                    _pins.Add(Catalog.MakeEntry(path));
                }
                return;
            }
            List<AppEntry> all = Catalog.Scan();
            string[] preferred = new string[] {
                "Cursor.lnk", "Google Chrome.lnk", "Microsoft Edge.lnk", "微信.lnk", "QQ.lnk",
                "Steam.lnk", "Visual Studio Code.lnk", "WPS Office.lnk", "ChatGPT.lnk", "Claude（断网保护）.lnk"
            };
            for (int i = 0; i < preferred.Length; i++)
            {
                for (int j = 0; j < all.Count; j++)
                {
                    if (string.Equals(Path.GetFileName(all[j].Path), preferred[i], StringComparison.OrdinalIgnoreCase))
                    {
                        _pins.Add(all[j]);
                        break;
                    }
                }
            }
            SavePins();
        }

        private void SavePins()
        {
            List<string> lines = new List<string>();
            for (int i = 0; i < _pins.Count; i++) lines.Add(_pins[i].Path);
            File.WriteAllLines(_pinFile, lines.ToArray());
        }

        private void Build()
        {
            _items.Clear();
            DockItem grid = new DockItem();
            grid.IsGrid = true;
            grid.Label = "全部软件";
            _items.Add(grid);
            for (int i = 0; i < _pins.Count; i++)
            {
                DockItem it = new DockItem();
                it.Entry = _pins[i];
                it.Label = _pins[i].Name;
                it.App = i < _pinApps.Count ? _pinApps[i] : null;
                it.Icon = Native.CachedIcon(_pins[i].Path, _iconPx);
                _items.Add(it);
            }
            for (int i = 0; i < _extras.Count; i++)
            {
                RunApp a = _extras[i];
                DockItem it = new DockItem();
                it.IsExtra = true;
                it.App = a;
                it.Label = a.Label;
                it.Icon = a.Exe != null ? Native.CachedIcon(a.Exe, _iconPx) : Native.WindowIcon(a.Wins[0].H, _iconPx);
                _items.Add(it);
            }
        }

        private void ForceRebuild()
        {
            RefreshRunning(true);
        }

        private string Describe(string exe)
        {
            string s;
            if (_labelCache.TryGetValue(exe, out s)) return s;
            try { s = FileVersionInfo.GetVersionInfo(exe).FileDescription; }
            catch { s = null; }
            if (string.IsNullOrEmpty(s)) s = Path.GetFileNameWithoutExtension(exe);
            _labelCache[exe] = s;
            return s;
        }

        private string PinExe(AppEntry e)
        {
            string exe;
            if (_pinExe.TryGetValue(e.Path, out exe)) return exe;
            exe = null;
            if (e.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) exe = e.Path;
            else if (e.Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) exe = Native.ShortcutTarget(e.Path);
            _pinExe[e.Path] = exe;
            return exe;
        }

        private RunApp MatchPin(AppEntry e, List<RunApp> apps, HashSet<RunApp> used)
        {
            string exe = PinExe(e);
            if (!string.IsNullOrEmpty(exe))
            {
                for (int i = 0; i < apps.Count; i++)
                    if (!used.Contains(apps[i]) && apps[i].Exe != null && string.Equals(apps[i].Exe, exe, StringComparison.OrdinalIgnoreCase)) return apps[i];
            }
            for (int i = 0; i < apps.Count; i++)
            {
                if (used.Contains(apps[i]) || apps[i].Exe == null) continue;
                if (string.Equals(Path.GetFileNameWithoutExtension(apps[i].Exe), e.Name, StringComparison.OrdinalIgnoreCase)) return apps[i];
            }
            return null;
        }

        // 枚举当前窗口，按程序归组，与已固定的图标对上号
        private void RefreshRunning(bool force)
        {
            if (!force && (_dragging || _menuOpen)) return;
            List<RunWin> wins;
            try { wins = Native.EnumRunning(); }
            catch { return; }
            _wins = wins;

            IntPtr fg = Native.GetForegroundWindow();
            bool ours = fg == Handle || (_launch != null && !_launch.IsDisposed && fg == _launch.Handle);
            if (!ours) _lastFg = fg;

            Dictionary<string, RunApp> map = new Dictionary<string, RunApp>();
            List<string> seen = new List<string>();
            for (int i = 0; i < wins.Count; i++)
            {
                RunWin w = wins[i];
                string exeName = w.Exe == null ? "" : Path.GetFileName(w.Exe);
                bool hosted = w.Exe == null || exeName.Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase);
                string key = hosted ? "h:" + w.H.ToInt64() : w.Exe.ToLowerInvariant();
                RunApp a;
                if (!map.TryGetValue(key, out a))
                {
                    a = new RunApp();
                    a.Key = key;
                    a.Exe = hosted ? null : w.Exe;
                    a.Label = hosted ? w.Title : Describe(w.Exe);
                    a.AllMin = true;
                    map[key] = a;
                    seen.Add(key);
                }
                a.Wins.Add(w);
                if (!w.Min) a.AllMin = false;
                if (w.H == _lastFg) a.Active = true;
            }

            // 保持稳定的先后顺序，不因窗口切换而乱跳
            List<string> order = new List<string>();
            for (int i = 0; i < _runOrder.Count; i++)
                if (map.ContainsKey(_runOrder[i])) order.Add(_runOrder[i]);
            for (int i = 0; i < seen.Count; i++)
                if (!order.Contains(seen[i])) order.Add(seen[i]);
            _runOrder.Clear();
            _runOrder.AddRange(order);
            List<RunApp> apps = new List<RunApp>();
            for (int i = 0; i < order.Count; i++) apps.Add(map[order[i]]);

            HashSet<RunApp> used = new HashSet<RunApp>();
            List<RunApp> pinApps = new List<RunApp>();
            for (int i = 0; i < _pins.Count; i++)
            {
                RunApp m = MatchPin(_pins[i], apps, used);
                if (m != null) used.Add(m);
                pinApps.Add(m);
            }
            List<RunApp> extras = new List<RunApp>();
            for (int i = 0; i < apps.Count; i++)
                if (!used.Contains(apps[i])) extras.Add(apps[i]);

            StringBuilder sig = new StringBuilder();
            for (int i = 0; i < _pins.Count; i++) sig.Append(_pins[i].Path).Append('=').Append(pinApps[i] == null ? "-" : pinApps[i].Key).Append('|');
            sig.Append('#');
            for (int i = 0; i < extras.Count; i++) sig.Append(extras[i].Key).Append('|');
            string signature = sig.ToString();

            _pinApps = pinApps;
            _extras = extras;
            if (force || signature != _runSig)
            {
                _runSig = signature;
                Build();
                PlaceDock();
                return;
            }
            for (int i = 0; i < _pins.Count && 1 + i < _items.Count; i++) _items[1 + i].App = pinApps[i];
            for (int i = 0; i < extras.Count && 1 + _pins.Count + i < _items.Count; i++) _items[1 + _pins.Count + i].App = extras[i];
            _dirty = true;
        }

        private void ActivateApp(RunApp app)
        {
            if (app == null || app.Wins.Count == 0) return;
            int cur = -1;
            for (int i = 0; i < app.Wins.Count; i++)
                if (app.Wins[i].H == _lastFg) cur = i;
            if (app.Wins.Count == 1)
            {
                RunWin w = app.Wins[0];
                if (cur == 0 && !w.Min) { Native.Minimize(w.H); return; }
                Native.Activate(w.H);
                _lastFg = w.H;
                return;
            }
            RunWin next = app.Wins[cur >= 0 ? (cur + 1) % app.Wins.Count : 0];
            Native.Activate(next.H);
            _lastFg = next.H;
        }

        public bool IsPinned(string path)
        {
            for (int i = 0; i < _pins.Count; i++)
                if (string.Equals(_pins[i].Path, path, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public void Pin(AppEntry entry)
        {
            if (IsPinned(entry.Path)) return;
            _pins.Add(entry);
            SavePins();
            ForceRebuild();
        }

        public void Unpin(string path)
        {
            for (int i = 0; i < _pins.Count; i++)
            {
                if (string.Equals(_pins[i].Path, path, StringComparison.OrdinalIgnoreCase))
                {
                    _pins.RemoveAt(i);
                    break;
                }
            }
            SavePins();
            ForceRebuild();
        }

        private void ReloadAll()
        {
            LoadPins();
            _pinExe.Clear();
            ForceRebuild();
            if (_launch != null && !_launch.IsDisposed) _launch.Reload(Catalog.Scan());
        }

        // ---------- 目录监视：新装的程序、新建的文件自动出现 ----------

        private void RebuildWatchers()
        {
            for (int i = 0; i < _watchers.Count; i++)
            {
                _watchers[i].EnableRaisingEvents = false;
                _watchers[i].Dispose();
            }
            _watchers.Clear();
            WatchOne(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), false);
            WatchOne(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), false);
            WatchOne(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), false);
            if (Settings.StartMenu)
            {
                WatchOne(Catalog.StartMenuDir(true), true);
                WatchOne(Catalog.StartMenuDir(false), true);
            }
        }

        private void WatchOne(string path, bool deep)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return;
            try
            {
                FileSystemWatcher watcher = new FileSystemWatcher(path);
                watcher.IncludeSubdirectories = deep;
                watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName;
                FileSystemEventHandler onChange = delegate
                {
                    try
                    {
                        BeginInvoke((MethodInvoker)delegate { _reload.Stop(); _reload.Start(); });
                    }
                    catch { }
                };
                watcher.Created += onChange;
                watcher.Deleted += onChange;
                watcher.Renamed += delegate(object sender, RenamedEventArgs e) { onChange(sender, e); };
                watcher.EnableRaisingEvents = true;
                _watchers.Add(watcher);
            }
            catch { }
        }

        // ---------- 布局 ----------

        private bool DivAfter(int i)
        {
            int n = _items.Count;
            int p = _pins.Count;
            if (n <= 1) return false;
            if (i == 0) return true;
            return p > 0 && i == p && n > p + 1;
        }

        private int Dividers()
        {
            int n = _items.Count;
            int p = _pins.Count;
            if (n <= 1) return 0;
            return 1 + (p > 0 && n > p + 1 ? 1 : 0);
        }

        private int BaseTotal()
        {
            int n = _items.Count;
            return n * _baseSz + (n - 1) * _gap + Dividers() * _div;
        }

        private void PlaceDock()
        {
            Rectangle screen = Screen.PrimaryScreen.Bounds;
            _w = Math.Min(screen.Width - R(16), BaseTotal() + _in * 2 + R(360));
            _h = R(176);
            int left = screen.Left + (screen.Width - _w) / 2;
            _baseTop = screen.Bottom - _h - R(2);
            SetBounds(left, _baseTop - _lift, _w, _h);
            ComputeTargets();
            for (int i = 0; i < _items.Count; i++)
            {
                _items[i].X = _items[i].TX;
                _items[i].Scale = _items[i].TScale;
            }
            _dirty = true;
            Draw();
        }

        public Rectangle DropZone()
        {
            RectangleF p = PillRect();
            return new Rectangle(Left + (int)p.Left - R(30), Top + (int)p.Top - R(70), (int)p.Width + R(60), (int)p.Height + R(90));
        }

        public int TopOnScreen()
        {
            return Top + _h - _bottomGap - _pillH - R(40);
        }

        private void ComputeTargets()
        {
            int n = _items.Count;
            float start = (_w - BaseTotal()) / 2f;
            float cx = start;
            float sigma = (_baseSz + _gap) * 0.95f;
            bool mag = _hover && !_dragging && !_menuOpen;
            float total = 0;
            for (int i = 0; i < n; i++)
            {
                DockItem it = _items[i];
                it.BaseC = cx + _baseSz / 2f;
                cx += _baseSz + _gap;
                if (DivAfter(i)) cx += _div;
                float sc = 1f;
                if (mag)
                {
                    float d = _mx - it.BaseC;
                    sc = 1f + (MaxScale - 1f) * (float)Math.Exp(-(d * d) / (2f * sigma * sigma));
                }
                it.TScale = sc;
                total += _baseSz * sc;
            }
            total += (n - 1) * _gap + Dividers() * _div;
            float x = (_w - total) / 2f;
            for (int i = 0; i < n; i++)
            {
                DockItem it = _items[i];
                float wd = _baseSz * it.TScale;
                it.TX = x + wd / 2f;
                x += wd + _gap;
                if (DivAfter(i)) x += _div;
            }
        }

        private bool Animate()
        {
            bool changed = false;
            for (int i = 0; i < _items.Count; i++)
            {
                DockItem it = _items[i];
                float ds = it.TScale - it.Scale;
                if (Math.Abs(ds) > 0.002f) { it.Scale += ds * 0.35f; changed = true; }
                else if (it.Scale != it.TScale) { it.Scale = it.TScale; changed = true; }
                float dx = it.TX - it.X;
                if (Math.Abs(dx) > 0.2f) { it.X += dx * 0.35f; changed = true; }
                else if (it.X != it.TX) { it.X = it.TX; changed = true; }
                if (it.BounceAt >= 0) changed = true;
            }
            return changed;
        }

        private RectangleF PillRect()
        {
            DockItem a = _items[0];
            DockItem b = _items[_items.Count - 1];
            float left = a.X - _baseSz * a.Scale / 2f - _in;
            float right = b.X + _baseSz * b.Scale / 2f + _in;
            float bottom = _h - _bottomGap;
            return new RectangleF(left, bottom - _pillH, right - left, _pillH);
        }

        private float BounceLift(DockItem it)
        {
            if (it.BounceAt < 0) return 0;
            double t = (_clock.ElapsedMilliseconds - it.BounceAt) / 700.0;
            if (t >= 1) { it.BounceAt = -1; return 0; }
            return (float)(Math.Abs(Math.Sin(t * Math.PI * 2.5)) * (1 - t) * R(26));
        }

        private RectangleF IconRect(DockItem it)
        {
            float size = _baseSz * it.Scale;
            float bottom = _h - _bottomGap - _in;
            return new RectangleF(it.X - size / 2f, bottom - size - BounceLift(it), size, size);
        }

        private int HitItem(Point p)
        {
            if (_slide > 0.2f) return -1;
            for (int i = 0; i < _items.Count; i++)
            {
                RectangleF r = IconRect(_items[i]);
                if (p.X >= r.Left - _gap / 2f && p.X <= r.Right + _gap / 2f && p.Y >= r.Top && p.Y <= _h) return i;
            }
            return -1;
        }

        // ---------- 帧循环 ----------

        private void Tick()
        {
            if (!IsHandleCreated || !Visible) return;
            UpdateAutoHide();
            UpdateHover();
            ComputeTargets();
            bool moved = Animate();
            if (moved || _dirty)
            {
                _dirty = false;
                Draw();
            }
        }

        private bool Overlaps()
        {
            RectangleF pill = PillRect();
            Rectangle r = new Rectangle(Left + (int)pill.Left, Top + (int)pill.Top - R(30), (int)pill.Width, (int)pill.Height + R(30) + _bottomGap);
            for (int i = 0; i < _wins.Count; i++)
                if (!_wins[i].Min && _wins[i].Rect.IntersectsWith(r)) return true;
            return false;
        }

        // 窗口把程序坞挡住时自动滑下去，鼠标碰到屏幕底边再滑出来；系统任务栏弹出时程序坞自动抬高
        private void UpdateAutoHide()
        {
            Rectangle screen = Screen.PrimaryScreen.Bounds;
            Point c = Control.MousePosition;
            int lift = 0;
            Rectangle tray;
            if (Native.TrayRect(out tray))
            {
                int vis = screen.Bottom - tray.Top;
                if (vis > R(8)) lift = vis;
            }
            if (lift != _lift)
            {
                _lift = lift;
                SetBounds(Left, _baseTop - _lift, _w, _h);
                _dirty = true;
            }

            bool keep = !Settings.AutoHideDock || _launch != null || _menuOpen || _dragging || _downIdx >= 0 || _hover;
            if (!keep)
            {
                RectangleF pill = PillRect();
                int zoneTop = Top + (int)pill.Top - R(70);
                Rectangle zone = new Rectangle(Left + (int)pill.Left - R(60), zoneTop, (int)pill.Width + R(120), screen.Bottom - zoneTop);
                bool atEdge = c.Y >= screen.Bottom - 2;
                bool onTray = lift > 0 && c.Y >= screen.Bottom - lift;
                if (atEdge || onTray || (_slide < 0.5f && zone.Contains(c))) keep = true;
                else if (!Overlaps()) keep = true;
            }
            long now = _clock.ElapsedMilliseconds;
            if (keep) _hideSince = 0;
            else if (_hideSince == 0) _hideSince = now;
            float target = (!keep && now - _hideSince > 450) ? 1f : 0f;
            float d = target - _slide;
            if (Math.Abs(d) > 0.004f)
            {
                _slide += d * (target > _slide ? 0.22f : 0.3f);
                _dirty = true;
            }
            else if (_slide != target)
            {
                _slide = target;
                _dirty = true;
            }
        }

        private void UpdateHover()
        {
            if (_slide > 0.05f)
            {
                _hover = false;
                if (_hoverIdx != -1) { _hoverIdx = -1; _dirty = true; }
                return;
            }
            if (_dragging) return;
            Point c = Control.MousePosition;
            Point p = PointToClient(c);
            RectangleF pill = PillRect();
            Rectangle zone = new Rectangle((int)pill.Left - R(20), (int)pill.Top - R(40), (int)pill.Width + R(40), _h);
            if (!_hover)
            {
                if (!_menuOpen && pill.Contains(p))
                {
                    Native.POINT pt = new Native.POINT();
                    pt.X = c.X;
                    pt.Y = c.Y;
                    if (Native.WindowFromPoint(pt) == Handle) _hover = true;
                }
            }
            else if (!zone.Contains(p) || _menuOpen)
            {
                _hover = false;
            }
            _mx = p.X;
            int idx = _hover ? HitItem(p) : -1;
            if (idx != _hoverIdx) { _hoverIdx = idx; _dirty = true; }
        }

        private void Draw()
        {
            if (!IsHandleCreated || _w <= 0 || _h <= 0) return;
            if (_slide >= 0.995f)
            {
                if (_hiddenDrawn) return;
                _hiddenDrawn = true;
            }
            else
            {
                _hiddenDrawn = false;
            }
            if (_frame == null || _frame.Width != _w || _frame.Height != _h)
            {
                if (_frame != null) _frame.Dispose();
                _frame = new Bitmap(_w, _h, PixelFormat.Format32bppPArgb);
            }
            using (Graphics g = Graphics.FromImage(_frame))
            {
                PaintDock(g);
            }
            Native.SetLayeredBitmap(Handle, _frame, new Point(Left, Top));
        }

        private void PaintDock(Graphics g)
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.TranslateTransform(0, _slide * (_pillH + _bottomGap + R(16)));

            RectangleF pill = PillRect();
            float rad = R(22);
            for (int i = 6; i >= 1; i--)
                Gfx.Fill(g, Color.FromArgb(9, 0, 0, 0), new RectangleF(pill.X - i * 1.5f, pill.Y + i * 1.4f, pill.Width + i * 3f, pill.Height + i * 2f), rad + i);
            Gfx.Fill(g, Color.FromArgb(158, 22, 27, 40), pill, rad);
            using (GraphicsPath gp = Gfx.Round(pill.X, pill.Y, pill.Width, pill.Height, rad))
            using (LinearGradientBrush lb = new LinearGradientBrush(pill, Color.FromArgb(52, 255, 255, 255), Color.FromArgb(4, 255, 255, 255), 90f))
                g.FillPath(lb, gp);
            Gfx.Stroke(g, Color.FromArgb(78, 255, 255, 255), new RectangleF(pill.X + 0.5f, pill.Y + 0.5f, pill.Width - 1, pill.Height - 1), rad, 1f);

            for (int i = 0; i + 1 < _items.Count; i++)
            {
                if (!DivAfter(i)) continue;
                float mid = (IconRect(_items[i]).Right + IconRect(_items[i + 1]).Left) / 2f;
                using (Pen pen = new Pen(Color.FromArgb(70, 255, 255, 255), Math.Max(1f, _s)))
                    g.DrawLine(pen, mid, pill.Top + _in, mid, pill.Bottom - _in);
            }

            for (int i = 0; i < _items.Count; i++)
            {
                if (_dragging && i == _downIdx) continue;
                DrawItem(g, _items[i], IconRect(_items[i]), 1f);
                if (_items[i].App != null) DrawDot(g, _items[i], pill);
            }

            if (_dragging && _downIdx >= 0 && _downIdx < _items.Count)
            {
                float size = _baseSz * 1.15f;
                RectangleF r = new RectangleF(_dragX - size / 2f, _dragY - size / 2f, size, size);
                DrawItem(g, _items[_downIdx], r, _dragRemove ? 0.55f : 0.92f);
                if (_dragRemove) DrawLabel(g, "松开移出程序坞", _dragX, r.Top - R(6), true);
            }
            else if (_hoverIdx >= 0 && _hoverIdx < _items.Count && !_menuOpen)
            {
                DockItem it = _items[_hoverIdx];
                RectangleF r = IconRect(it);
                DrawLabel(g, it.Label ?? "", r.Left + r.Width / 2f, r.Top - R(8), false);
            }
        }

        // 运行中的程序在图标下方亮一个小点；当前窗口是蓝点，最小化的变暗
        private void DrawDot(Graphics g, DockItem it, RectangleF pill)
        {
            float d = Math.Max(4f, 4.6f * _s);
            Color c = it.App.Active ? Color.FromArgb(255, 84, 172, 255) : Color.FromArgb(it.App.AllMin ? 110 : 225, 255, 255, 255);
            using (SolidBrush b = new SolidBrush(c))
                g.FillEllipse(b, it.X - d / 2f, pill.Bottom - _in / 2f - d / 2f, d, d);
        }

        private void DrawItem(Graphics g, DockItem it, RectangleF r, float alpha)
        {
            if (it.IsGrid)
            {
                using (GraphicsPath p = Gfx.Round(r.X, r.Y, r.Width, r.Height, r.Width * 0.24f))
                using (LinearGradientBrush lb = new LinearGradientBrush(r, Color.FromArgb((int)(255 * alpha), 104, 124, 255), Color.FromArgb((int)(255 * alpha), 58, 66, 196), 90f))
                    g.FillPath(lb, p);
                float d = r.Width * 0.14f;
                float gap = r.Width * 0.09f;
                float ox = r.X + (r.Width - (d * 3 + gap * 2)) / 2f;
                float oy = r.Y + (r.Height - (d * 3 + gap * 2)) / 2f;
                using (SolidBrush br = new SolidBrush(Color.FromArgb((int)(240 * alpha), 255, 255, 255)))
                    for (int y = 0; y < 3; y++)
                        for (int x = 0; x < 3; x++)
                            g.FillEllipse(br, ox + x * (d + gap), oy + y * (d + gap), d, d);
            }
            else if (it.Icon != null)
            {
                if (alpha >= 0.99f) g.DrawImage(it.Icon, r);
                else Gfx.DrawAlpha(g, it.Icon, r, alpha);
            }
            else
            {
                Gfx.Fill(g, Color.FromArgb((int)(180 * alpha), 120, 128, 144), r, r.Width * 0.2f);
            }
        }

        private void DrawLabel(Graphics g, string text, float cx, float bottom, bool danger)
        {
            SizeF sz = g.MeasureString(text, _labelFont);
            float w = sz.Width + R(22);
            float h = sz.Height + R(8);
            float x = Math.Max(R(4), Math.Min(_w - w - R(4), cx - w / 2f));
            float y = Math.Max(R(2), bottom - h);
            RectangleF box = new RectangleF(x, y, w, h);
            Gfx.Fill(g, danger ? Color.FromArgb(230, 200, 52, 52) : Color.FromArgb(222, 24, 28, 40), box, h / 2.4f);
            Gfx.Stroke(g, Color.FromArgb(60, 255, 255, 255), box, h / 2.4f, 1f);
            using (SolidBrush br = new SolidBrush(Color.White))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(text, _labelFont, br, box, sf);
            }
        }

        // ---------- 鼠标 ----------

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _downIdx = HitItem(e.Location);
                _down = e.Location;
                _dragging = false;
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _downIdx > 0 && _downIdx <= _pins.Count)
            {
                if (!_dragging && Math.Abs(e.X - _down.X) + Math.Abs(e.Y - _down.Y) > R(8))
                {
                    _dragging = true;
                    _hover = false;
                    _hoverIdx = -1;
                }
                if (_dragging)
                {
                    _dragX = e.X;
                    _dragY = e.Y;
                    _dragRemove = e.Y < PillRect().Top - R(70);
                    if (!_dragRemove)
                    {
                        int target = _downIdx;
                        float best = float.MaxValue;
                        for (int j = 1; j <= _pins.Count; j++)
                        {
                            float d = Math.Abs(e.X - _items[j].BaseC);
                            if (d < best) { best = d; target = j; }
                        }
                        if (target != _downIdx)
                        {
                            DockItem item = _items[_downIdx];
                            _items.RemoveAt(_downIdx);
                            _items.Insert(target, item);
                            AppEntry pe = _pins[_downIdx - 1];
                            _pins.RemoveAt(_downIdx - 1);
                            _pins.Insert(target - 1, pe);
                            _downIdx = target;
                        }
                    }
                    _dirty = true;
                }
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                int idx = _downIdx;
                bool wasDragging = _dragging;
                bool remove = _dragRemove;
                _downIdx = -1;
                _dragging = false;
                _dragRemove = false;
                _dirty = true;
                if (wasDragging)
                {
                    if (remove && idx > 0 && idx <= _pins.Count)
                    {
                        _pins.RemoveAt(idx - 1);
                        SavePins();
                        ForceRebuild();
                    }
                    else
                    {
                        SavePins();
                        ForceRebuild();
                    }
                }
                else if (idx >= 0 && idx < _items.Count)
                {
                    DockItem it = _items[idx];
                    if (it.IsGrid) ToggleLaunchpad();
                    else if (it.App != null && it.App.Wins.Count > 0) ActivateApp(it.App);
                    else if (it.Entry != null)
                    {
                        it.BounceAt = _clock.ElapsedMilliseconds;
                        Catalog.Open(it.Entry);
                    }
                }
            }
            else if (e.Button == MouseButtons.Right)
            {
                ShowMenu(e.Location);
            }
            base.OnMouseUp(e);
        }

        protected override void OnDragEnter(DragEventArgs e)
        {
            e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null) return;
            bool added = false;
            for (int i = 0; i < files.Length; i++)
            {
                if (!File.Exists(files[i]) && !Directory.Exists(files[i])) continue;
                if (IsPinned(files[i])) continue;
                _pins.Add(Catalog.MakeEntry(files[i]));
                added = true;
            }
            if (added)
            {
                SavePins();
                ForceRebuild();
            }
        }

        private void ShowMenu(Point where)
        {
            int idx = HitItem(where);
            ContextMenuStrip m = new ContextMenuStrip();
            m.Font = new Font("Microsoft YaHei UI", 9f);
            if (idx > 0)
            {
                AppEntry entry = _items[idx].Entry;
                RunApp app = _items[idx].App;
                if (app != null && app.Wins.Count > 0)
                {
                    if (app.Wins.Count > 1)
                    {
                        for (int k = 0; k < app.Wins.Count && k < 12; k++)
                        {
                            RunWin rw = app.Wins[k];
                            string t = rw.Title.Length > 42 ? rw.Title.Substring(0, 42) + "…" : rw.Title;
                            m.Items.Add(t.Replace("&", "&&"), null, delegate { Native.Activate(rw.H); _lastFg = rw.H; });
                        }
                    }
                    else
                    {
                        m.Items.Add("切换到窗口", null, delegate { ActivateApp(app); });
                    }
                    m.Items.Add("关闭窗口", null, delegate
                    {
                        for (int k = 0; k < app.Wins.Count; k++) Native.CloseWindow(app.Wins[k].H);
                    });
                    m.Items.Add(new ToolStripSeparator());
                }
                else if (entry != null)
                {
                    m.Items.Add("打开", null, delegate { Catalog.Open(entry); });
                }
                if (entry != null)
                {
                    m.Items.Add("打开所在位置", null, delegate { Catalog.Reveal(entry.Path); });
                    m.Items.Add("从程序坞移出", null, delegate { Unpin(entry.Path); });
                }
                else if (app != null && app.Exe != null)
                {
                    string exe = app.Exe;
                    m.Items.Add("固定到程序坞", null, delegate { Pin(Catalog.MakeEntry(exe)); });
                }
                m.Items.Add(new ToolStripSeparator());
            }
            m.Items.Add("添加程序或文件…", null, delegate { AddByDialog(false); });
            m.Items.Add("添加文件夹…", null, delegate { AddByDialog(true); });
            m.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem icons = new ToolStripMenuItem("隐藏桌面图标");
            icons.Checked = _iconsHidden;
            icons.Click += delegate { _iconsHidden = !_iconsHidden; Native.SetDesktopIconsVisible(!_iconsHidden); };
            m.Items.Add(icons);
            ToolStripMenuItem bar = new ToolStripMenuItem("自动隐藏任务栏");
            bar.Checked = _taskbarHidden;
            bar.Click += delegate { _taskbarHidden = !_taskbarHidden; Native.SetTaskbarAutoHide(_taskbarHidden); PlaceDockSoon(); };
            m.Items.Add(bar);
            ToolStripMenuItem hide = new ToolStripMenuItem("窗口挡住时自动隐藏程序坞");
            hide.Checked = Settings.AutoHideDock;
            hide.Click += delegate { Settings.AutoHideDock = !Settings.AutoHideDock; Settings.Save(); };
            m.Items.Add(hide);
            ToolStripMenuItem start = new ToolStripMenuItem("全部软件里包含开始菜单程序");
            start.Checked = Settings.StartMenu;
            start.Click += delegate { Settings.StartMenu = !Settings.StartMenu; Settings.Save(); RebuildWatchers(); ReloadAll(); };
            m.Items.Add(start);
            m.Items.Add("刷新", null, delegate { ReloadAll(); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("退出程序坞", null, delegate { Close(); });
            _menuOpen = true;
            _hover = false;
            m.Closed += delegate { _menuOpen = false; _dirty = true; };
            m.Show(this, where);
        }

        private void AddByDialog(bool folder)
        {
            string path = null;
            if (folder)
            {
                using (FolderBrowserDialog dlg = new FolderBrowserDialog())
                {
                    if (dlg.ShowDialog() == DialogResult.OK) path = dlg.SelectedPath;
                }
            }
            else
            {
                using (OpenFileDialog dlg = new OpenFileDialog())
                {
                    dlg.DereferenceLinks = false;
                    dlg.Filter = "程序和快捷方式|*.lnk;*.exe;*.url;*.bat|所有文件|*.*";
                    if (dlg.ShowDialog() == DialogResult.OK) path = dlg.FileName;
                }
            }
            if (!string.IsNullOrEmpty(path)) Pin(Catalog.MakeEntry(path));
        }

        private void ToggleLaunchpad()
        {
            if (_launch != null && !_launch.IsDisposed)
            {
                _launch.Close();
                _launch = null;
                return;
            }
            _launch = new LaunchpadForm(this, Catalog.Scan());
            _launch.FormClosed += delegate { _launch = null; };
            _launch.Show(this);
        }

        // ---------- 自检截图：DeskDock.exe --shot <目录> ----------

        private void StartShot()
        {
            int step = 0;
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 1300;
            t.Tick += delegate
            {
                try
                {
                    switch (step)
                    {
                        case 0:
                            SaveShot("0_full.png", Screen.PrimaryScreen.Bounds);
                            Cursor.Position = new Point(Screen.PrimaryScreen.Bounds.Width / 2, Screen.PrimaryScreen.Bounds.Bottom - 1);
                            break;
                        case 1:
                            SaveShot("1_dock.png", new Rectangle(0, Screen.PrimaryScreen.Bounds.Bottom - R(300), Screen.PrimaryScreen.Bounds.Width, R(300)));
                            if (_items.Count > 4)
                                Cursor.Position = PointToScreen(new Point((int)_items[4].BaseC, _h - _bottomGap - _in - _baseSz / 2));
                            break;
                        case 2:
                            SaveShot("2_dock_hover.png", new Rectangle(0, Screen.PrimaryScreen.Bounds.Bottom - R(300), Screen.PrimaryScreen.Bounds.Width, R(300)));
                            Cursor.Position = new Point(8, 8);
                            ToggleLaunchpad();
                            break;
                        case 3:
                            SaveShot("3_pad_apps.png", Screen.PrimaryScreen.Bounds);
                            t.Stop();
                            Close();
                            break;
                    }
                }
                catch (Exception ex)
                {
                    File.WriteAllText(Path.Combine(ShotDir, "shot_error.txt"), ex.ToString());
                    t.Stop();
                    Close();
                }
                step++;
            };
            t.Start();
        }

        private void SaveShot(string name, Rectangle r)
        {
            Directory.CreateDirectory(ShotDir);
            using (Bitmap b = new Bitmap(r.Width, r.Height))
            {
                using (Graphics g = Graphics.FromImage(b))
                    g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                b.Save(Path.Combine(ShotDir, name), ImageFormat.Png);
            }
        }
    }

    // ===================== 全部软件 =====================

    internal sealed class LaunchpadForm : Form
    {
        public static int LastCat = Kind.App;

        private readonly DockForm _dock;
        private readonly string _orderFile;
        private readonly List<AppEntry> _order = new List<AppEntry>();
        private readonly List<AppEntry> _view = new List<AppEntry>();
        private readonly TextBox _search = new TextBox();
        private readonly System.Windows.Forms.Timer _anim = new System.Windows.Forms.Timer();
        private readonly float _s;
        private readonly int[] _rowKinds = { Kind.All, Kind.New, -1, Kind.App, Kind.Folder, Kind.Doc, Kind.Image, Kind.Other };
        private readonly Rectangle[] _rowRects = new Rectangle[8];
        private readonly Font _fName, _fSmall, _fRow, _fTitle, _fBadge;
        private readonly StringFormat _nameFormat = new StringFormat(StringFormatFlags.LineLimit);

        private Bitmap _bg;
        private Color _avg = Color.FromArgb(40, 60, 80);
        private Rectangle _rClose, _rSide, _rSearch, _rView;
        private int _cat;
        private int _cols = 1, _tileW = 100, _tileH = 100, _iconSz, _iconLoad;
        private float _scroll, _scrollT;
        private int _content;
        private int _hover = -1;
        private int _hoverRow = -1;
        private bool _hoverClose;
        private int _downIdx = -1;
        private int _overIdx = -1;
        private bool _moved;
        private Point _down;
        private Point _cur;

        private int R(float v) { return (int)Math.Round(v * _s); }

        public LaunchpadForm(DockForm dock, List<AppEntry> all)
        {
            _dock = dock;
            _s = Native.Scale();
            _orderFile = Path.Combine(Native.DataDir, "order.txt");
            _cat = LastCat;
            _iconSz = R(58);
            _iconLoad = R(72);
            _fName = new Font("Microsoft YaHei UI", 13f * _s, FontStyle.Regular, GraphicsUnit.Pixel);
            _fSmall = new Font("Microsoft YaHei UI", 12f * _s, FontStyle.Regular, GraphicsUnit.Pixel);
            _fRow = new Font("Microsoft YaHei UI", 14f * _s, FontStyle.Regular, GraphicsUnit.Pixel);
            _fTitle = new Font("Microsoft YaHei UI", 20f * _s, FontStyle.Bold, GraphicsUnit.Pixel);
            _fBadge = new Font("Microsoft YaHei UI", 10f * _s, FontStyle.Bold, GraphicsUnit.Pixel);
            LoadOrder(all);
            _nameFormat.Alignment = StringAlignment.Center;
            _nameFormat.LineAlignment = StringAlignment.Near;
            _nameFormat.Trimming = StringTrimming.EllipsisCharacter;

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            BackColor = Color.FromArgb(24, 28, 38);

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int bottomLimit = Math.Min(wa.Bottom, dock.TopOnScreen()) - R(10);
            int w = Math.Min(R(1240), wa.Width - R(60));
            int h = Math.Min(R(780), bottomLimit - wa.Top - R(24));
            w = Math.Max(w, Math.Min(R(720), wa.Width - R(20)));
            h = Math.Max(h, Math.Min(R(420), wa.Height - R(20)));
            Size = new Size(w, h);
            Left = wa.Left + (wa.Width - w) / 2;
            Top = wa.Top + Math.Max(R(12), (bottomLimit - wa.Top - h) / 2);

            CaptureBackdrop();

            _search.Font = new Font("Microsoft YaHei UI", 15f * _s, FontStyle.Regular, GraphicsUnit.Pixel);
            _search.BorderStyle = BorderStyle.None;
            _search.BackColor = SearchColor();
            _search.ForeColor = Color.White;
            _search.TextChanged += delegate { _scroll = 0; _scrollT = 0; LayoutTiles(); Invalidate(); };
            _search.HandleCreated += delegate { Native.SendMessage(_search.Handle, 0x1501, (IntPtr)1, "搜索应用、文件夹和文档"); };
            Controls.Add(_search);

            Geometry();
            LayoutTiles();

            _anim.Interval = 15;
            _anim.Tick += delegate { AnimTick(); };
            _anim.Start();
        }

        private Color SearchColor()
        {
            return Color.FromArgb(Math.Min(255, _avg.R / 4 + 52), Math.Min(255, _avg.G / 4 + 58), Math.Min(255, _avg.B / 4 + 70));
        }

        private void CaptureBackdrop()
        {
            try
            {
                using (Bitmap shot = new Bitmap(Width, Height))
                {
                    using (Graphics g = Graphics.FromImage(shot))
                        g.CopyFromScreen(Left, Top, 0, 0, shot.Size);
                    _bg = Gfx.Blur(shot, out _avg);
                }
            }
            catch
            {
                _bg = null;
            }
        }

        private void Geometry()
        {
            int W = ClientSize.Width;
            int H = ClientSize.Height;
            _rClose = new Rectangle(W - R(54), R(20), R(34), R(34));
            _rSide = new Rectangle(R(16), R(72), R(176), H - R(72) - R(16));
            int cx = R(212);
            _rSearch = new Rectangle(cx, R(20), _rClose.Left - R(16) - cx, R(40));
            _rView = new Rectangle(cx, R(80), W - cx - R(14), H - R(80) - R(52));
            int y = _rSide.Y + R(12);
            for (int i = 0; i < _rowKinds.Length; i++)
            {
                if (_rowKinds[i] < 0) { y += R(14); _rowRects[i] = Rectangle.Empty; continue; }
                _rowRects[i] = new Rectangle(_rSide.X + R(10), y, _rSide.Width - R(20), R(38));
                y += R(42);
            }
            int tbH = _search.Font.Height;
            _search.SetBounds(_rSearch.X + R(46), _rSearch.Y + (_rSearch.Height - tbH) / 2, _rSearch.Width - R(46) - R(20), tbH);
        }

        public void SetCategory(int kind)
        {
            _cat = kind;
            LastCat = kind;
            _search.Text = "";
            _scroll = 0;
            _scrollT = 0;
            LayoutTiles();
            Invalidate();
        }

        public void Reload(List<AppEntry> all)
        {
            _order.Clear();
            LoadOrder(all);
            LayoutTiles();
            Invalidate();
        }

        // ---------- 数据 ----------

        private void LoadOrder(List<AppEntry> all)
        {
            Dictionary<string, AppEntry> map = new Dictionary<string, AppEntry>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < all.Count; i++) map[all[i].Path] = all[i];
            if (File.Exists(_orderFile))
            {
                string[] lines = File.ReadAllLines(_orderFile);
                for (int i = 0; i < lines.Length; i++)
                {
                    AppEntry found;
                    if (map.TryGetValue(lines[i].Trim(), out found))
                    {
                        _order.Add(found);
                        map.Remove(found.Path);
                    }
                }
            }
            List<AppEntry> rest = new List<AppEntry>(map.Values);
            rest.Sort(delegate(AppEntry a, AppEntry b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
            _order.AddRange(rest);
        }

        private void SaveOrder()
        {
            List<string> lines = new List<string>();
            for (int i = 0; i < _order.Count; i++) lines.Add(_order[i].Path);
            File.WriteAllLines(_orderFile, lines.ToArray());
        }

        private string Query { get { return _search.Text.Trim(); } }

        private bool CanReorder { get { return Query.Length == 0 && _cat != Kind.New; } }

        private int Count(int kind)
        {
            if (kind == Kind.All) return _order.Count;
            int n = 0;
            for (int i = 0; i < _order.Count; i++)
            {
                if (kind == Kind.New ? _order[i].IsNew : _order[i].Kind == kind) n++;
            }
            return n;
        }

        private void LayoutTiles()
        {
            _view.Clear();
            string q = Query;
            if (q.Length > 0)
            {
                for (int i = 0; i < _order.Count; i++)
                    if (_order[i].Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) _view.Add(_order[i]);
            }
            else if (_cat == Kind.All)
            {
                _view.AddRange(_order);
            }
            else if (_cat == Kind.New)
            {
                for (int i = 0; i < _order.Count; i++) if (_order[i].IsNew) _view.Add(_order[i]);
                _view.Sort(delegate(AppEntry a, AppEntry b) { return b.Created.CompareTo(a.Created); });
            }
            else
            {
                for (int i = 0; i < _order.Count; i++) if (_order[i].Kind == _cat) _view.Add(_order[i]);
            }
            _cols = Math.Max(1, _rView.Width / R(118));
            _tileW = _rView.Width / _cols;
            _tileH = R(120);
            int rows = (_view.Count + _cols - 1) / _cols;
            _content = rows * _tileH;
            ClampScroll();
            _hover = -1;
        }

        private void ClampScroll()
        {
            float max = Math.Max(0, _content - _rView.Height);
            if (_scrollT > max) _scrollT = max;
            if (_scrollT < 0) _scrollT = 0;
            if (_scroll > max) _scroll = max;
            if (_scroll < 0) _scroll = 0;
        }

        private Rectangle TileRect(int i)
        {
            int c = i % _cols;
            int r = i / _cols;
            return new Rectangle(_rView.X + c * _tileW, _rView.Y + r * _tileH - (int)_scroll, _tileW, _tileH);
        }

        private int HitTile(Point p)
        {
            if (!_rView.Contains(p)) return -1;
            int c = (p.X - _rView.X) / _tileW;
            int r = (p.Y - _rView.Y + (int)_scroll) / _tileH;
            if (c < 0 || c >= _cols || r < 0) return -1;
            int idx = r * _cols + c;
            return idx < _view.Count ? idx : -1;
        }

        private int HitRow(Point p)
        {
            for (int i = 0; i < _rowRects.Length; i++)
                if (_rowKinds[i] >= 0 && _rowRects[i].Contains(p)) return i;
            return -1;
        }

        // ---------- 动画 ----------

        private void AnimTick()
        {
            bool inv = false;
            float d = _scrollT - _scroll;
            if (Math.Abs(d) > 0.5f) { _scroll += d * 0.28f; inv = true; }
            else if (_scroll != _scrollT) { _scroll = _scrollT; inv = true; }
            if (inv) Invalidate();
        }

        // ---------- 绘制 ----------

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.Round(this);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            _search.Focus();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _anim.Stop();
            if (_bg != null) _bg.Dispose();
            base.OnFormClosed(e);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            int W = ClientSize.Width;
            int H = ClientSize.Height;

            // 背景：模糊的桌面 + 取自壁纸的主色
            if (_bg != null) g.DrawImage(_bg, 0, 0, W, H);
            else g.Clear(Color.FromArgb(40, 48, 62));
            Color tint = Color.FromArgb(16 + _avg.R / 6, 20 + _avg.G / 6, 30 + _avg.B / 6);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(198, tint)))
                g.FillRectangle(b, 0, 0, W, H);
            using (LinearGradientBrush lb = new LinearGradientBrush(new Rectangle(0, 0, W, H / 2), Color.FromArgb(34, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                g.FillRectangle(lb, 0, 0, W, H / 2);

            // 标题与侧栏
            TextRenderer.DrawText(g, "DeskDock", _fTitle, new Rectangle(R(24), R(18), R(170), R(40)), Color.White, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            Gfx.Fill(g, Color.FromArgb(34, 255, 255, 255), _rSide, R(16));
            string q = Query;
            for (int i = 0; i < _rowKinds.Length; i++)
            {
                if (_rowKinds[i] < 0)
                {
                    Rectangle prev = _rowRects[i - 1];
                    using (Pen pen = new Pen(Color.FromArgb(50, 255, 255, 255), 1f))
                        g.DrawLine(pen, prev.Left + R(8), prev.Bottom + R(9), prev.Right - R(8), prev.Bottom + R(9));
                    continue;
                }
                Rectangle rr = _rowRects[i];
                int kind = _rowKinds[i];
                bool sel = q.Length == 0 && kind == _cat;
                if (sel) Gfx.Fill(g, Color.FromArgb(225, 10, 132, 255), rr, R(11));
                else if (i == _hoverRow) Gfx.Fill(g, Color.FromArgb(36, 255, 255, 255), rr, R(11));
                using (SolidBrush dot = new SolidBrush(sel ? Color.White : Kind.Dots[kind]))
                    g.FillEllipse(dot, rr.X + R(14), rr.Y + (rr.Height - R(9)) / 2, R(9), R(9));
                TextRenderer.DrawText(g, Kind.Names[kind], _fRow, new Rectangle(rr.X + R(34), rr.Y, rr.Width - R(80), rr.Height), Color.White, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, Count(kind).ToString(), _fSmall, new Rectangle(rr.Right - R(48), rr.Y, R(38), rr.Height), sel ? Color.FromArgb(235, 255, 255, 255) : Color.FromArgb(160, 255, 255, 255), TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }

            // 搜索框
            Gfx.Fill(g, SearchColor(), _rSearch, _rSearch.Height / 2f);
            float mx = _rSearch.X + R(20);
            float my = _rSearch.Y + _rSearch.Height / 2f - R(2);
            using (Pen pen = new Pen(Color.FromArgb(190, 255, 255, 255), Math.Max(1.5f, 1.6f * _s)))
            {
                g.DrawEllipse(pen, mx - R(7), my - R(7), R(13), R(13));
                g.DrawLine(pen, mx + R(4), my + R(5), mx + R(9), my + R(10));
            }

            // 关闭按钮
            Gfx.Fill(g, _hoverClose ? Color.FromArgb(235, 232, 76, 76) : Color.FromArgb(58, 255, 255, 255), _rClose, _rClose.Width / 2f);
            using (Pen pen = new Pen(Color.White, Math.Max(1.5f, 1.6f * _s)))
            {
                int c = R(6);
                int cxm = _rClose.X + _rClose.Width / 2;
                int cym = _rClose.Y + _rClose.Height / 2;
                g.DrawLine(pen, cxm - c, cym - c, cxm + c, cym + c);
                g.DrawLine(pen, cxm + c, cym - c, cxm - c, cym + c);
            }

            // 图标网格
            GraphicsState state = g.Save();
            g.SetClip(_rView);
            if (_view.Count == 0)
            {
                TextRenderer.DrawText(g, q.Length > 0 ? "没有匹配的项目" : "这个分类里还没有内容", _fRow, _rView, Color.FromArgb(170, 255, 255, 255), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            else
            {
                int firstRow = Math.Max(0, (int)_scroll / _tileH);
                int lastRow = ((int)_scroll + _rView.Height) / _tileH;
                int first = firstRow * _cols;
                int last = Math.Min(_view.Count - 1, (lastRow + 1) * _cols - 1);
                bool dragging = _downIdx >= 0 && _moved;
                for (int i = first; i <= last; i++)
                {
                    AppEntry entry = _view[i];
                    Rectangle r = TileRect(i);
                    bool isDragSource = dragging && i == _downIdx;
                    if (!isDragSource && (i == _hover && !dragging || i == _downIdx && !dragging))
                        Gfx.Fill(g, Color.FromArgb(i == _downIdx ? 56 : 34, 255, 255, 255), new RectangleF(r.X + R(4), r.Y + R(3), r.Width - R(8), r.Height - R(6)), R(14));
                    Bitmap icon = Native.CachedIcon(entry.Path, _iconLoad);
                    Rectangle ir = new Rectangle(r.X + (r.Width - _iconSz) / 2, r.Y + R(12), _iconSz, _iconSz);
                    if (icon != null)
                    {
                        if (isDragSource) Gfx.DrawAlpha(g, icon, ir, 0.3f);
                        else g.DrawImage(icon, ir);
                    }
                    else Gfx.Fill(g, Color.FromArgb(90, 255, 255, 255), ir, R(12));
                    if (entry.IsNew && !isDragSource)
                    {
                        Rectangle br = new Rectangle(ir.Right - R(6), ir.Y - R(4), R(22), R(16));
                        Gfx.Fill(g, Color.FromArgb(255, 255, 149, 0), br, br.Height / 2f);
                        TextRenderer.DrawText(g, "新", _fBadge, br, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                    }
                    Rectangle tr = new Rectangle(r.X + R(8), ir.Bottom + R(8), r.Width - R(16), _fName.Height * 2 + R(2));
                    using (SolidBrush nb = new SolidBrush(isDragSource ? Color.FromArgb(120, 255, 255, 255) : Color.White))
                        g.DrawString(entry.Name, _fName, nb, tr, _nameFormat);
                }
                if (dragging && _overIdx >= 0 && _overIdx != _downIdx && _overIdx < _view.Count)
                {
                    Rectangle r = TileRect(_overIdx);
                    int x = _downIdx > _overIdx ? r.X + R(2) : r.Right - R(2);
                    Gfx.Fill(g, Color.FromArgb(240, 10, 132, 255), new RectangleF(x - R(2), r.Y + R(8), R(4), r.Height - R(16)), R(2));
                }
            }
            g.Restore(state);

            // 滚动条
            if (_content > _rView.Height)
            {
                float ratio = _rView.Height / (float)_content;
                int thumbH = Math.Max(R(30), (int)(_rView.Height * ratio));
                float maxScroll = _content - _rView.Height;
                int thumbY = _rView.Y + (int)((_rView.Height - thumbH) * (_scroll / maxScroll));
                Gfx.Fill(g, Color.FromArgb(120, 255, 255, 255), new RectangleF(W - R(9), thumbY, R(4), thumbH), R(2));
            }

            // 页脚
            string left;
            if (q.Length > 0) left = "搜索结果 " + _view.Count + " 项";
            else left = Kind.Names[_cat] + " · " + _view.Count + " 项";
            TextRenderer.DrawText(g, left, _fSmall, new Rectangle(_rView.X, H - R(42), R(260), R(28)), Color.FromArgb(190, 255, 255, 255), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "点击打开 · 拖动排序 · 拖到程序坞固定 · 右键更多", _fSmall, new Rectangle(_rView.X + R(220), H - R(42), _rView.Width - R(220), R(28)), Color.FromArgb(150, 255, 255, 255), TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            // 拖动时跟随鼠标的图标
            if (_downIdx >= 0 && _moved && _downIdx < _view.Count)
            {
                Bitmap icon = Native.CachedIcon(_view[_downIdx].Path, _iconLoad);
                if (icon != null)
                {
                    int sz = R(64);
                    Gfx.DrawAlpha(g, icon, new RectangleF(_cur.X - sz / 2f, _cur.Y - sz / 2f, sz, sz), 0.9f);
                }
            }

            Gfx.Stroke(g, Color.FromArgb(54, 255, 255, 255), new RectangleF(0.5f, 0.5f, W - 1, H - 1), R(8), 1f);
        }

        // ---------- 交互 ----------

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            _scrollT -= e.Delta * R(110) / 120f;
            ClampScroll();
            base.OnMouseWheel(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            _cur = e.Location;
            if (e.Button == MouseButtons.Left)
            {
                if (_rClose.Contains(e.Location)) { Close(); return; }
                int row = HitRow(e.Location);
                if (row >= 0)
                {
                    SetCategory(_rowKinds[row]);
                    return;
                }
                int hit = HitTile(e.Location);
                if (hit >= 0)
                {
                    _downIdx = hit;
                    _down = e.Location;
                    _moved = false;
                    _overIdx = -1;
                    Invalidate();
                }
            }
            else if (e.Button == MouseButtons.Right)
            {
                int hit = HitTile(e.Location);
                if (hit >= 0) ShowTileMenu(_view[hit], e.Location);
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            _cur = e.Location;
            if (_downIdx >= 0 && e.Button == MouseButtons.Left)
            {
                if (!_moved && Math.Abs(e.X - _down.X) + Math.Abs(e.Y - _down.Y) > R(7)) _moved = true;
                if (_moved)
                {
                    _overIdx = CanReorder ? HitTile(e.Location) : -1;
                    if (_rView.Contains(new Point(e.X, Math.Min(Math.Max(e.Y, _rView.Top), _rView.Bottom - 1))))
                    {
                        if (e.Y > _rView.Bottom - R(30)) { _scrollT += R(26); ClampScroll(); }
                        else if (e.Y < _rView.Top + R(30)) { _scrollT -= R(26); ClampScroll(); }
                    }
                    Invalidate();
                }
            }
            else
            {
                int hit = HitTile(e.Location);
                int row = HitRow(e.Location);
                bool close = _rClose.Contains(e.Location);
                if (hit != _hover || row != _hoverRow || close != _hoverClose)
                {
                    _hover = hit;
                    _hoverRow = row;
                    _hoverClose = close;
                    Cursor = (hit >= 0 || row >= 0 || close) ? Cursors.Hand : Cursors.Default;
                    Invalidate();
                }
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _downIdx >= 0)
            {
                int from = _downIdx;
                bool moved = _moved;
                _downIdx = -1;
                _moved = false;
                if (from < _view.Count)
                {
                    AppEntry item = _view[from];
                    if (!moved)
                    {
                        Catalog.Open(item);
                        Close();
                        return;
                    }
                    if (_dock.DropZone().Contains(Control.MousePosition))
                    {
                        _dock.Pin(item);
                    }
                    else if (_overIdx >= 0 && _overIdx != from && _overIdx < _view.Count && CanReorder)
                    {
                        MoveEntry(item, _view[_overIdx]);
                    }
                }
                _overIdx = -1;
                LayoutTiles();
                Invalidate();
            }
            base.OnMouseUp(e);
        }

        private void MoveEntry(AppEntry item, AppEntry target)
        {
            int from = _order.IndexOf(item);
            int to = _order.IndexOf(target);
            if (from < 0 || to < 0 || from == to) return;
            _order.RemoveAt(from);
            _order.Insert(to, item);
            SaveOrder();
        }

        private void ShowTileMenu(AppEntry entry, Point where)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = new Font("Microsoft YaHei UI", 9f);
            menu.Items.Add("打开", null, delegate { Catalog.Open(entry); Close(); });
            if (_dock.IsPinned(entry.Path)) menu.Items.Add("从程序坞移出", null, delegate { _dock.Unpin(entry.Path); });
            else menu.Items.Add("固定到底部程序坞", null, delegate { _dock.Pin(entry); });
            menu.Items.Add("打开所在位置", null, delegate { Catalog.Reveal(entry.Path); });
            menu.Show(this, where);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                if (Query.Length > 0) _search.Text = "";
                else Close();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Enter && _view.Count > 0)
            {
                Catalog.Open(_view[0]);
                Close();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.PageDown) { _scrollT += _rView.Height * 0.8f; ClampScroll(); e.Handled = true; }
            else if (e.KeyCode == Keys.PageUp) { _scrollT -= _rView.Height * 0.8f; ClampScroll(); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (!_search.Focused && !char.IsControl(e.KeyChar))
            {
                _search.Focus();
                _search.Text += e.KeyChar;
                _search.SelectionStart = _search.Text.Length;
                e.Handled = true;
            }
            base.OnKeyPress(e);
        }
    }

    // ===================== 扫描与分类 =====================

    internal static class Catalog
    {
        public static string StartMenuDir(bool common)
        {
            return Path.Combine(Environment.GetFolderPath(common ? Environment.SpecialFolder.CommonStartMenu : Environment.SpecialFolder.StartMenu), "Programs");
        }

        public static List<AppEntry> Scan()
        {
            List<AppEntry> list = new List<AppEntry>();
            HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AddDesktop(list, paths, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), false);
            AddDesktop(list, paths, Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), false);
            AddDesktop(list, paths, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), true);
            if (Settings.StartMenu)
            {
                HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < list.Count; i++) names.Add(list[i].Name);
                AddStartMenu(list, paths, names, StartMenuDir(true));
                AddStartMenu(list, paths, names, StartMenuDir(false));
            }
            list.Sort(delegate(AppEntry a, AppEntry b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
            return list;
        }

        private static void AddDesktop(List<AppEntry> list, HashSet<string> paths, string root, bool programsOnly)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
            string[] entries;
            try { entries = Directory.GetFileSystemEntries(root); }
            catch { return; }
            for (int i = 0; i < entries.Length; i++)
            {
                string path = entries[i];
                string name = Path.GetFileName(path);
                if (name.StartsWith(".")) continue;
                if (string.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                FileAttributes attr;
                try { attr = File.GetAttributes(path); }
                catch { continue; }
                if ((attr & FileAttributes.Hidden) != 0) continue;
                bool folder = (attr & FileAttributes.Directory) != 0;
                if (programsOnly)
                {
                    string ext = Path.GetExtension(name).ToLowerInvariant();
                    if (folder || ext != ".lnk" && ext != ".exe" && ext != ".msi") continue;
                }
                if (!paths.Add(path)) continue;
                list.Add(MakeEntry(path));
            }
        }

        private static readonly string[] Junk = { "uninstall", "卸载", "readme", "help", "帮助", "license", "说明", "manual", "website", "官网", "release notes" };

        private static void AddStartMenu(List<AppEntry> list, HashSet<string> paths, HashSet<string> names, string root)
        {
            if (!Directory.Exists(root)) return;
            string[] files;
            string[] dirs;
            try { files = Directory.GetFiles(root, "*.lnk"); }
            catch { files = new string[0]; }
            for (int i = 0; i < files.Length; i++)
            {
                string name = Path.GetFileNameWithoutExtension(files[i]);
                bool junk = false;
                for (int j = 0; j < Junk.Length; j++)
                    if (name.IndexOf(Junk[j], StringComparison.OrdinalIgnoreCase) >= 0) { junk = true; break; }
                if (junk || names.Contains(name)) continue;
                AppEntry e = MakeEntry(files[i]);
                if (e.Kind != Kind.App) continue;
                if (!paths.Add(files[i])) continue;
                names.Add(name);
                list.Add(e);
            }
            try { dirs = Directory.GetDirectories(root); }
            catch { dirs = new string[0]; }
            for (int i = 0; i < dirs.Length; i++) AddStartMenu(list, paths, names, dirs[i]);
        }

        public static AppEntry MakeEntry(string path)
        {
            bool folder = Directory.Exists(path);
            string name = Path.GetFileName(path);
            if (string.IsNullOrEmpty(name)) name = path;
            string ext = Path.GetExtension(name).ToLowerInvariant();
            AppEntry e = new AppEntry();
            e.Path = path;
            e.IsFolder = folder;
            e.Kind = Classify(path, folder);
            bool strip = !folder && (ext == ".lnk" || ext == ".url" || ext == ".exe" || ext == ".msi");
            e.Name = strip ? Path.GetFileNameWithoutExtension(name) : name;
            try { e.Created = folder ? Directory.GetCreationTime(path) : File.GetCreationTime(path); }
            catch { e.Created = DateTime.MinValue; }
            return e;
        }

        private static int Classify(string path, bool folder)
        {
            if (folder) return Kind.Folder;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".lnk")
            {
                string target = Native.ShortcutTarget(path);
                if (!string.IsNullOrEmpty(target))
                {
                    if (Directory.Exists(target)) return Kind.Folder;
                    int k = ByExtension(Path.GetExtension(target).ToLowerInvariant());
                    if (k == Kind.Doc || k == Kind.Image) return k;
                }
                return Kind.App;
            }
            return ByExtension(ext);
        }

        private static int ByExtension(string ext)
        {
            switch (ext)
            {
                case ".exe": case ".msi": case ".url": case ".appref-ms": case ".lnk":
                    return Kind.App;
                case ".txt": case ".md": case ".doc": case ".docx": case ".pdf": case ".xls": case ".xlsx":
                case ".ppt": case ".pptx": case ".csv": case ".rtf": case ".odt": case ".epub": case ".log":
                    return Kind.Doc;
                case ".png": case ".jpg": case ".jpeg": case ".gif": case ".bmp": case ".webp": case ".svg":
                case ".ico": case ".tif": case ".tiff": case ".heic":
                    return Kind.Image;
                default:
                    return Kind.Other;
            }
        }

        public static void Open(AppEntry entry)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = entry.Path;
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "无法打开");
            }
        }

        public static void Reveal(string path)
        {
            try { Process.Start("explorer.exe", "/select,\"" + path + "\""); }
            catch { }
        }
    }
}
