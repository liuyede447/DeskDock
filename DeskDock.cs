using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Net.NetworkInformation;
using System.Management;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DeskDock
{
    internal static class Program
    {
        public static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static readonly StringBuilder Trace = new StringBuilder();

        public static void Mark(string what)
        {
            Trace.AppendLine(Clock.ElapsedMilliseconds.ToString().PadLeft(6) + " ms  " + what);
        }

        public static void Flush()
        {
            try { File.WriteAllText(Path.Combine(Native.DataDir, "startup.log"), Trace.ToString()); }
            catch { }
        }

        [STAThread]
        private static void Main(string[] args)
        {
            try { Mark("Main entered, process age " + (int)(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds + " ms"); }
            catch { }
            if (args.Length >= 1 && args[0] == "--restore-taskbar")
            {
                Native.TaskbarRestore();
                return;
            }
            if (args.Length >= 1 && (args[0] == "--autostart-on" || args[0] == "--autostart-off"))
            {
                Native.AutoStartSet(Application.ExecutablePath, args[0] == "--autostart-on");
                return;
            }
            bool shot = args.Length >= 2 && args[0] == "--shot";
            bool created;
            Mutex single = new Mutex(true, "Local\\DeskDock_single_instance", out created);
            if (!created && !shot) return;
            AppDomain.CurrentDomain.ProcessExit += delegate { if (!shot) Native.TaskbarRestore(); };
            try
            {
                if (!shot) Native.TaskbarRestore();          // 启动时先还原一次，万一上次是被强行结束的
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
                Native.TaskbarRestore();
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
        public const int Sys = 7;

        public static readonly string[] Names = { "全部", "最近新增", "程序", "文件夹", "文档", "图片", "其他", "系统" };

        public static readonly Color[] Dots = {
            Color.FromArgb(200, 208, 220), Color.FromArgb(255, 159, 10), Color.FromArgb(10, 132, 255),
            Color.FromArgb(255, 204, 0), Color.FromArgb(48, 209, 88), Color.FromArgb(191, 90, 242), Color.FromArgb(142, 150, 164), Color.FromArgb(255, 69, 58)
        };
    }

    internal sealed class AppEntry
    {
        public string Name;
        public string Path;
        public bool IsFolder;
        public int Kind;
        public DateTime Created;
        public string Keys;        // 搜索别名（系统项）
        public string Cmd, Args;   // 系统项要执行的命令
        public string Glyph;       // 图标字体里的字符
        public Color Tint;
        public string Confirm;     // 需要确认时的提示

        public bool IsSys { get { return Path != null && Path.StartsWith("sys:"); } }

        public bool IsNew
        {
            get { return Created > DateTime.Now.AddDays(-3) && Created <= DateTime.Now.AddMinutes(5); }
        }
    }

    internal static class Settings
    {
        public static bool StartMenu;
        public static int DockMode = 1;
        public static bool ShowStatus = true;
        public static int Hotkey = 0;
        public static bool ClockOn = true;
        public static int ClockPos = 0;
        public static bool Clock24 = true;
        public static bool TaskbarOnDemand = true;

        private static string FilePath { get { return System.IO.Path.Combine(Native.DataDir, "settings.txt"); } }

        public static void Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                string[] lines = File.ReadAllLines(FilePath);
                for (int i = 0; i < lines.Length; i++)
                {
                    int eq = lines[i].IndexOf('=');
                    if (eq <= 0) continue;
                    string k = lines[i].Substring(0, eq).Trim();
                    string v = lines[i].Substring(eq + 1).Trim();
                    int n;
                    switch (k)
                    {
                        case "startmenu": StartMenu = v == "1"; break;
                        case "dockmode": if (int.TryParse(v, out n) && n >= 0 && n <= 2) DockMode = n; break;
                        case "status": ShowStatus = v == "1"; break;
                        case "hotkey": if (int.TryParse(v, out n) && n >= 0 && n < 7) Hotkey = n; break;
                        case "clock": ClockOn = v == "1"; break;
                        case "clockpos": if (int.TryParse(v, out n) && n >= 0 && n <= 4) ClockPos = n; break;
                        case "clock24": Clock24 = v == "1"; break;
                        case "taskbar": TaskbarOnDemand = v == "1"; break;
                    }
                }
            }
            catch { }
        }

        public static void Save()
        {
            try
            {
                File.WriteAllLines(FilePath, new string[] {
                    "startmenu=" + (StartMenu ? "1" : "0"),
                    "dockmode=" + DockMode,
                    "status=" + (ShowStatus ? "1" : "0"),
                    "hotkey=" + Hotkey,
                    "clock=" + (ClockOn ? "1" : "0"),
                    "clockpos=" + ClockPos,
                    "clock24=" + (Clock24 ? "1" : "0"),
                    "taskbar=" + (TaskbarOnDemand ? "1" : "0")
                });
            }
            catch { }
        }
    }

    // 一点无伤大雅的幽默
    internal static class Fun
    {
        private static readonly Random Rng = new Random();
        private static readonly string[] Quips = {
            "再给我点 token 吧", "能让 AI 干的活，就别自己加班", "今天的 Bug 明天再修", "摸鱼也是生产力的一部分",
            "Ctrl+C、Ctrl+V，人类最伟大的发明", "咖啡续上了吗？AI 比你先上班", "先收藏，以后一定看（不会看）", "这个功能我下个版本一定做"
        };

        public static string Placeholder()
        {
            return "搜索应用、文件夹和文档 · " + Quips[Rng.Next(Quips.Length)];
        }

        public static string EmptySearch()
        {
            string[] a = { "没找到。它可能去摸鱼了。", "查无此项。要不要问问 AI？", "这个名字我没见过，是不是被你藏起来了？" };
            return a[Rng.Next(a.Length)];
        }

        public static string EmptyCategory()
        {
            string[] a = { "这里空空如也，像月底的 token 余额。", "暂时没有内容，先去摸会儿鱼。" };
            return a[Rng.Next(a.Length)];
        }

        public static string Greeting()
        {
            int h = DateTime.Now.Hour;
            if (h < 6) return "还不睡？AI 都替你困了";
            if (h < 11) return "早上好，token 还够烧吗";
            if (h < 14) return "该吃饭了，AI 不用，你得吃";
            if (h < 18) return "下午好，摸鱼与效率并存";
            if (h < 23) return "晚上好，Bug 明天再修";
            return "夜深了，Bug 不会跑，先睡吧";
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

    // 主音量：读取、调节、静音
    internal static class Audio
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IntPtr p);
            [PreserveSig] int UnregisterControlChangeNotify(IntPtr p);
            [PreserveSig] int GetChannelCount(out uint count);
            [PreserveSig] int SetMasterVolumeLevel(float level, ref Guid ctx);
            [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid ctx);
            [PreserveSig] int GetMasterVolumeLevel(out float level);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
            [PreserveSig] int SetChannelVolumeLevel(uint ch, float level, ref Guid ctx);
            [PreserveSig] int SetChannelVolumeLevelScalar(uint ch, float level, ref Guid ctx);
            [PreserveSig] int GetChannelVolumeLevel(uint ch, out float level);
            [PreserveSig] int GetChannelVolumeLevelScalar(uint ch, out float level);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }

        private static IAudioEndpointVolume _ep;

        private static IAudioEndpointVolume Endpoint()
        {
            if (_ep != null) return _ep;
            try
            {
                IMMDeviceEnumerator en = (IMMDeviceEnumerator)new MMDeviceEnumerator();
                IMMDevice dev;
                if (en.GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null) return null;
                Guid iid = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
                object o;
                if (dev.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) return null;
                _ep = (IAudioEndpointVolume)o;
                return _ep;
            }
            catch
            {
                return null;
            }
        }

        public static bool Get(out float volume, out bool muted)
        {
            volume = 0;
            muted = false;
            IAudioEndpointVolume ep = Endpoint();
            if (ep == null) return false;
            try
            {
                if (ep.GetMasterVolumeLevelScalar(out volume) != 0) { _ep = null; return false; }
                ep.GetMute(out muted);
                return true;
            }
            catch
            {
                _ep = null;
                return false;
            }
        }

        public static void Set(float volume)
        {
            IAudioEndpointVolume ep = Endpoint();
            if (ep == null) return;
            try
            {
                Guid ctx = Guid.Empty;
                ep.SetMasterVolumeLevelScalar(Math.Max(0f, Math.Min(1f, volume)), ref ctx);
                bool m;
                ep.GetMute(out m);
                if (m && volume > 0) ep.SetMute(false, ref ctx);
            }
            catch { _ep = null; }
        }

        public static void ToggleMute()
        {
            IAudioEndpointVolume ep = Endpoint();
            if (ep == null) return;
            try
            {
                Guid ctx = Guid.Empty;
                bool m;
                ep.GetMute(out m);
                ep.SetMute(!m, ref ctx);
            }
            catch { _ep = null; }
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

        // 资源管理器的任务栏和桌面都已经建好了（登录时启动得比它还早，就得等）
        public static bool ShellReady()
        {
            return FindWindow("Shell_TrayWnd", null) != IntPtr.Zero && DesktopListView() != IntPtr.Zero;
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

        [DllImport("user32.dll")] private static extern void SwitchToThisWindow(IntPtr h, bool alt);
        [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr h);

        public static void Activate(IntPtr h)
        {
            if (IsIconic(h))
            {
                PostMessage(h, 0x0112, (IntPtr)0xF120, IntPtr.Zero);   // WM_SYSCOMMAND / SC_RESTORE
                ShowWindow(h, 9);
            }
            else if (!IsWindowVisible(h)) ShowWindow(h, 5);
            uint pid;
            uint target = GetWindowThreadProcessId(h, out pid);
            uint me = GetCurrentThreadId();
            uint fgT = GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            bool a1 = target != me && AttachThreadInput(me, target, true);
            bool a2 = fgT != me && fgT != target && AttachThreadInput(me, fgT, true);
            keybd_event(0x12, 0, 0, UIntPtr.Zero);      // 按一下 Alt，绕开前台锁
            keybd_event(0x12, 0, 2, UIntPtr.Zero);
            SwitchToThisWindow(h, true);
            SetForegroundWindow(h);
            BringWindowToTop(h);
            if (GetForegroundWindow() != h)
            {
                SetWindowPos(h, (IntPtr)(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0040);    // 临时置顶
                SetWindowPos(h, (IntPtr)(-2), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0040);    // 再取消置顶
                SetForegroundWindow(h);
            }
            if (a2) AttachThreadInput(me, fgT, false);
            if (a1) AttachThreadInput(me, target, false);
        }

        public static void Minimize(IntPtr h) { ShowWindow(h, 6); }

        public static void CloseWindow(IntPtr h) { PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); }

        [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("imm32.dll")] private static extern IntPtr ImmGetDefaultIMEWnd(IntPtr h);
        [DllImport("user32.dll")] private static extern IntPtr GetKeyboardLayout(uint tid);

        // 模拟组合键，例如 Win+A、Win+N
        public static void KeyChord(params byte[] keys)
        {
            for (int i = 0; i < keys.Length; i++) keybd_event(keys[i], 0, 0, UIntPtr.Zero);
            for (int i = keys.Length - 1; i >= 0; i--) keybd_event(keys[i], 0, 2, UIntPtr.Zero);
        }

        // 输入法状态：1 中文，0 英文，-1 未知
        public static int ImeMode(IntPtr hwnd)
        {
            try
            {
                if (hwnd == IntPtr.Zero) return -1;
                // 当前键盘布局不是中文（例如切到了英语键盘），直接显示英文
                uint pid;
                uint tid = GetWindowThreadProcessId(hwnd, out pid);
                if (tid != 0)
                {
                    long hkl = GetKeyboardLayout(tid).ToInt64();
                    if (hkl != 0 && (hkl & 0x3FF) != 0x04) return 0;
                }
                IntPtr ime = ImmGetDefaultIMEWnd(hwnd);
                if (ime == IntPtr.Zero) return -1;
                IntPtr res;
                if (SendMessageTimeout(ime, 0x283, (IntPtr)1, IntPtr.Zero, 2, 80, out res) == IntPtr.Zero) return -1;
                return (res.ToInt64() & 1) != 0 ? 1 : 0;
            }
            catch { return -1; }
        }

        public static bool ImeToggle(IntPtr hwnd)
        {
            try
            {
                if (hwnd == IntPtr.Zero) return false;
                IntPtr ime = ImmGetDefaultIMEWnd(hwnd);
                if (ime == IntPtr.Zero) return false;
                IntPtr res;
                if (SendMessageTimeout(ime, 0x283, (IntPtr)1, IntPtr.Zero, 2, 120, out res) == IntPtr.Zero) return false;
                IntPtr r2;
                return SendMessageTimeout(ime, 0x283, (IntPtr)2, (IntPtr)(res.ToInt64() ^ 1), 2, 120, out r2) != IntPtr.Zero;
            }
            catch { return false; }
        }

        private static bool _appBar;

        // 把屏幕底部一条留给程序坞，最大化的窗口就不会再盖住它
        public static void AppBarSet(IntPtr hwnd, Rectangle screen, int height)
        {
            try
            {
                APPBARDATA abd = new APPBARDATA();
                abd.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
                abd.hWnd = hwnd;
                if (!_appBar)
                {
                    abd.uCallbackMessage = 0x0400 + 77;
                    SHAppBarMessage(0, ref abd);
                    _appBar = true;
                }
                abd.uEdge = 3;
                abd.left = screen.Left;
                abd.right = screen.Right;
                abd.bottom = screen.Bottom;
                abd.top = screen.Bottom - height;
                SHAppBarMessage(2, ref abd);
                abd.top = abd.bottom - height;
                SHAppBarMessage(3, ref abd);
            }
            catch { }
        }

        public static void AppBarRemove(IntPtr hwnd)
        {
            if (!_appBar) return;
            try
            {
                APPBARDATA abd = new APPBARDATA();
                abd.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
                abd.hWnd = hwnd;
                SHAppBarMessage(1, ref abd);
            }
            catch { }
            _appBar = false;
        }

        // ---- 商店类应用（设置、计算器等）：按 AppUserModelID 取系统里登记的图标 ----
        [DllImport("shell32.dll")] private static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid riid, out IPropertyStore ps);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHParseDisplayName(string name, IntPtr bc, out IntPtr pidl, uint attrs, out uint outAttrs);
        [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW")] private static extern IntPtr SHGetFileInfoPidl(IntPtr pidl, uint attr, ref SHFILEINFO psfi, uint cb, uint flags);
        [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PROPVARIANT pv);

        [StructLayout(LayoutKind.Sequential)]
        private struct PROPERTYKEY { public Guid fmtid; public uint pid; }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROPVARIANT { public ushort vt; public ushort r1; public ushort r2; public ushort r3; public IntPtr p; public IntPtr p2; }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int GetAt(uint index, out PROPERTYKEY key);
            [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
            [PreserveSig] int SetValue(ref PROPERTYKEY key, ref PROPVARIANT value);
            [PreserveSig] int Commit();
        }

        public static string WindowAumid(IntPtr hwnd)
        {
            try
            {
                Guid iid = new Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");
                IPropertyStore ps;
                if (SHGetPropertyStoreForWindow(hwnd, ref iid, out ps) != 0 || ps == null) return null;
                PROPERTYKEY key = new PROPERTYKEY();
                key.fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");
                key.pid = 5;
                PROPVARIANT pv;
                if (ps.GetValue(ref key, out pv) != 0) return null;
                string r = null;
                if (pv.vt == 31 && pv.p != IntPtr.Zero) r = Marshal.PtrToStringUni(pv.p);
                PropVariantClear(ref pv);
                return r;
            }
            catch
            {
                return null;
            }
        }

        public static Bitmap AppsFolderIcon(string aumid, int size)
        {
            IntPtr pidl = IntPtr.Zero;
            try
            {
                uint at;
                if (SHParseDisplayName("shell:AppsFolder\\" + aumid, IntPtr.Zero, out pidl, 0, out at) != 0 || pidl == IntPtr.Zero) return null;
                SHFILEINFO info = new SHFILEINFO();
                IntPtr r = SHGetFileInfoPidl(pidl, 0, ref info, (uint)Marshal.SizeOf(info), SHGFI_SYSICONINDEX | 0x8);
                if (r == IntPtr.Zero) return null;
                Guid iid = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");
                IImageList list;
                if (SHGetImageList(4, ref iid, out list) != 0 || list == null) return null;
                IntPtr h = IntPtr.Zero;
                list.GetIcon(info.iIcon, 1, ref h);
                if (h == IntPtr.Zero) return null;
                try
                {
                    using (Icon icon = Icon.FromHandle(h))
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
                finally
                {
                    DestroyIcon(h);
                }
            }
            catch
            {
                return null;
            }
            finally
            {
                if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl);
            }
        }

        // ---- 开机自启 ----
        public static string StartupLnk
        {
            get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "DeskDock.lnk"); }
        }

        // 开机自启用“登录时运行”的计划任务：登录那一刻就启动，不用排在资源管理器逐个执行的自启队列后面
        private const string TaskName = "DeskDock";

        private static int Schtasks(string args, out string output)
        {
            output = "";
            try
            {
                System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo("schtasks.exe", args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi))
                {
                    p.ErrorDataReceived += delegate { };
                    p.BeginErrorReadLine();
                    output = p.StandardOutput.ReadToEnd();
                    if (!p.WaitForExit(8000)) { try { p.Kill(); } catch { } return -1; }
                    return p.ExitCode;
                }
            }
            catch { return -1; }
        }

        public static bool AutoStartOn(string exe)
        {
            try
            {
                string xml;
                if (Schtasks("/query /tn \"" + TaskName + "\" /xml", out xml) == 0)
                    return xml.IndexOf(System.IO.Path.GetFileName(exe), StringComparison.OrdinalIgnoreCase) >= 0;
                if (!File.Exists(StartupLnk)) return false;
                return string.Equals(ShortcutTarget(StartupLnk), exe, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        private static bool TaskCreate(string exe)
        {
            string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "deskdock-task.xml");
            try
            {
                string user = System.Security.SecurityElement.Escape(System.Security.Principal.WindowsIdentity.GetCurrent().Name);
                string xml =
                    "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                    "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">" +
                    "<Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + user + "</UserId></LogonTrigger></Triggers>" +
                    "<Principals><Principal id=\"Author\"><UserId>" + user + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>" +
                    "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>" +
                    "<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowHardTerminate>true</AllowHardTerminate><StartWhenAvailable>true</StartWhenAvailable>" +
                    "<ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>4</Priority><Enabled>true</Enabled></Settings>" +
                    "<Actions Context=\"Author\"><Exec><Command>" + System.Security.SecurityElement.Escape(exe) + "</Command>" +
                    "<WorkingDirectory>" + System.Security.SecurityElement.Escape(System.IO.Path.GetDirectoryName(exe)) + "</WorkingDirectory></Exec></Actions></Task>";
                File.WriteAllText(tmp, xml, Encoding.Unicode);
                string o;
                return Schtasks("/create /tn \"" + TaskName + "\" /xml \"" + tmp + "\" /f", out o) == 0;
            }
            catch { return false; }
            finally { try { File.Delete(tmp); } catch { } }
        }

        public static void AutoStartSet(string exe, bool on)
        {
            try
            {
                if (!on)
                {
                    string o;
                    Schtasks("/delete /tn \"" + TaskName + "\" /f", out o);
                    if (File.Exists(StartupLnk)) File.Delete(StartupLnk);
                    return;
                }
                if (TaskCreate(exe))
                {
                    if (File.Exists(StartupLnk)) File.Delete(StartupLnk);     // 两种都留着会重复启动
                    return;
                }
                object link = new ShellLink();
                try
                {
                    ((IShellLinkW)link).SetPath(exe);
                    ((IShellLinkW)link).SetWorkingDirectory(System.IO.Path.GetDirectoryName(exe));
                    ((IShellLinkW)link).SetDescription("DeskDock");
                    ((IPersistFile)link).Save(StartupLnk, true);
                }
                finally { Marshal.ReleaseComObject(link); }
            }
            catch { }
        }

        private const string SerializeKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize";

        // Windows 默认把自启程序推迟约 10 秒；把这个值设成 0 就不再推迟
        public static bool StartupDelayRemoved()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(SerializeKey))
                {
                    if (k == null) return false;
                    object v = k.GetValue("StartupDelayInMSec");
                    return v is int && (int)v == 0;
                }
            }
            catch { return false; }
        }

        public static void SetStartupDelayRemoved(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(SerializeKey))
                {
                    if (on) k.SetValue("StartupDelayInMSec", 0, RegistryValueKind.DWord);
                    else k.DeleteValue("StartupDelayInMSec", false);
                }
            }
            catch { }
        }

        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

        // 先沉到最底，再把桌面（Progman）压到它后面：于是它在壁纸之上、所有应用窗口之下
        public static void SendToDesktopLevel(IntPtr hwnd)
        {
            const uint flags = 0x0001 | 0x0002 | 0x0010;   // NOSIZE | NOMOVE | NOACTIVATE
            SetWindowPos(hwnd, (IntPtr)1, 0, 0, 0, 0, flags);
            IntPtr progman = FindWindow("Progman", null);
            if (progman != IntPtr.Zero) SetWindowPos(progman, hwnd, 0, 0, 0, 0, flags);
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct DWM_THUMBNAIL_PROPERTIES
        {
            public int dwFlags;
            public RECT rcDestination;
            public RECT rcSource;
            public byte opacity;
            [MarshalAs(UnmanagedType.Bool)] public bool fVisible;
            [MarshalAs(UnmanagedType.Bool)] public bool fSourceClientAreaOnly;
        }

        [DllImport("dwmapi.dll")] private static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);
        [DllImport("dwmapi.dll")] private static extern int DwmUnregisterThumbnail(IntPtr thumb);
        [DllImport("dwmapi.dll")] private static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref DWM_THUMBNAIL_PROPERTIES props);
        [DllImport("dwmapi.dll")] private static extern int DwmQueryThumbnailSourceSize(IntPtr thumb, out SIZE size);

        // 在 dest 窗口的 area 区域里，等比例画出 src 窗口的实时缩略图
        public static IntPtr ThumbShow(IntPtr dest, IntPtr src, Rectangle area)
        {
            IntPtr th;
            if (DwmRegisterThumbnail(dest, src, out th) != 0 || th == IntPtr.Zero) return IntPtr.Zero;
            SIZE sz;
            if (DwmQueryThumbnailSourceSize(th, out sz) != 0 || sz.cx <= 0 || sz.cy <= 0) { DwmUnregisterThumbnail(th); return IntPtr.Zero; }
            double k = Math.Min(area.Width / (double)sz.cx, area.Height / (double)sz.cy);
            int w = Math.Max(1, (int)(sz.cx * k)), h = Math.Max(1, (int)(sz.cy * k));
            int x = area.X + (area.Width - w) / 2, y = area.Y + (area.Height - h) / 2;
            DWM_THUMBNAIL_PROPERTIES pr = new DWM_THUMBNAIL_PROPERTIES();
            pr.dwFlags = 1 | 4 | 8;
            pr.rcDestination = new RECT();
            pr.rcDestination.Left = x; pr.rcDestination.Top = y; pr.rcDestination.Right = x + w; pr.rcDestination.Bottom = y + h;
            pr.opacity = 255;
            pr.fVisible = true;
            DwmUpdateThumbnailProperties(th, ref pr);
            return th;
        }

        public static void ThumbHide(IntPtr th)
        {
            if (th != IntPtr.Zero) DwmUnregisterThumbnail(th);
        }

        // 只把（自动隐藏状态的）任务栏窗口放出来，不改成固定显示：给 Win+B 一个能落脚的地方
        public static void TrayShowCollapsed()
        {
            IntPtr tw = FindWindow("Shell_TrayWnd", null);
            if (tw != IntPtr.Zero) ShowWindow(tw, 8);   // SW_SHOWNA
        }

        // 把系统任务栏整个藏起来 / 按需请出来。呼出时临时改成“固定显示”（Windows 认的正规方式），收回时改回自动隐藏并隐藏窗口
        public static void TaskbarVisible(bool show)
        {
            IntPtr tw = FindWindow("Shell_TrayWnd", null);
            IntPtr sw = FindWindow("Shell_SecondaryTrayWnd", null);
            if (show)
            {
                SetTaskbarAutoHide(false);
                if (tw != IntPtr.Zero) ShowWindow(tw, SW_SHOW);
                if (sw != IntPtr.Zero) ShowWindow(sw, SW_SHOW);
                return;
            }
            SetTaskbarAutoHide(true);
            if (tw != IntPtr.Zero) ShowWindow(tw, SW_HIDE);
            if (sw != IntPtr.Zero) ShowWindow(sw, SW_HIDE);
        }

        public static bool OverflowOpen()
        {
            IntPtr h = FindWindow("TopLevelWindowForOverflowXamlIsland", null);
            if (h == IntPtr.Zero) h = FindWindow("NotifyIconOverflowWindow", null);
            return h != IntPtr.Zero && IsWindowVisible(h);
        }

        private static IntPtr OverflowHandle()
        {
            IntPtr h = FindWindow("TopLevelWindowForOverflowXamlIsland", null);
            if (h == IntPtr.Zero) h = FindWindow("NotifyIconOverflowWindow", null);
            return h;
        }

        public static bool OverflowRect(out Rectangle r)
        {
            r = Rectangle.Empty;
            IntPtr h = OverflowHandle();
            RECT rc;
            if (h == IntPtr.Zero || !IsWindowVisible(h) || !GetWindowRect(h, out rc)) return false;
            r = Rectangle.FromLTRB(rc.Left, rc.Top, rc.Right, rc.Bottom);
            return true;
        }

        public static void MoveOverflow(int x, int y)
        {
            IntPtr h = OverflowHandle();
            if (h != IntPtr.Zero) SetWindowPos(h, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010);   // NOSIZE | NOZORDER | NOACTIVATE
        }

        public static string ForegroundClass()
        {
            StringBuilder sb = new StringBuilder(128);
            GetClassName(GetForegroundWindow(), sb, 128);
            return sb.ToString();
        }

        public static bool TaskbarIsVisible()
        {
            IntPtr tw = FindWindow("Shell_TrayWnd", null);
            return tw != IntPtr.Zero && IsWindowVisible(tw);
        }

        public static void TaskbarRestore()
        {
            try
            {
                IntPtr tw = FindWindow("Shell_TrayWnd", null);
                IntPtr sw = FindWindow("Shell_SecondaryTrayWnd", null);
                if (tw != IntPtr.Zero) ShowWindow(tw, SW_SHOW);
                if (sw != IntPtr.Zero) ShowWindow(sw, SW_SHOW);
                SetTaskbarAutoHide(false);
            }
            catch { }
        }

        public static bool TrayRect(out Rectangle r)
        {
            r = Rectangle.Empty;
            IntPtr tw = FindWindow("Shell_TrayWnd", null);
            if (tw == IntPtr.Zero || !IsWindowVisible(tw)) return false;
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

        [StructLayout(LayoutKind.Sequential)]
        private struct ICONINFO
        {
            public bool fIcon;
            public int xHotspot, yHotspot;
            public IntPtr hbmMask, hbmColor;
        }

        [DllImport("user32.dll")] private static extern bool GetIconInfo(IntPtr hIcon, out ICONINFO info);
        [DllImport("user32.dll")] private static extern IntPtr CreateIconIndirect(ref ICONINFO info);
        // 带透明度和热点的光标，拖拽到别的程序时用
        public static Cursor MakeCursor(Bitmap bmp, int hx, int hy)
        {
            IntPtr hIcon = bmp.GetHicon();
            try
            {
                ICONINFO ii;
                if (!GetIconInfo(hIcon, out ii)) return Cursors.Default;
                ii.fIcon = false;
                ii.xHotspot = hx;
                ii.yHotspot = hy;
                IntPtr h = CreateIconIndirect(ref ii);
                if (ii.hbmMask != IntPtr.Zero) DeleteObject(ii.hbmMask);
                if (ii.hbmColor != IntPtr.Zero) DeleteObject(ii.hbmColor);
                return h == IntPtr.Zero ? Cursors.Default : new Cursor(h);
            }
            finally { DestroyIcon(hIcon); }
        }

        public static Bitmap CachedIcon(string path, int size)
        {
            string key = size + "|" + path;
            Bitmap bmp;
            if (IconCache.TryGetValue(key, out bmp)) return bmp;
            if (path.StartsWith("sys:"))
            {
                bmp = Catalog.SysIcon(path, size);
                IconCache[key] = bmp;
                return bmp;
            }
            string disk = DiskIconFile(path, size);
            bmp = LoadDiskIcon(disk, size);
            if (bmp == null)
            {
                try { bmp = LoadIcon(path, size); }
                catch { bmp = null; }
                if (bmp != null) SaveDiskIcon(disk, bmp);
            }
            IconCache[key] = bmp;
            return bmp;
        }

        // 图标缓存到磁盘：开机自启时不用再向系统逐个提取，几毫秒就能读完
        private static string DiskIconFile(string path, int size)
        {
            DateTime t;
            try { t = File.GetLastWriteTimeUtc(path); }
            catch { t = DateTime.MinValue; }
            long extra = 0;
            if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                // 快捷方式本身不变，但它指向的程序/图标文件换了图标（程序更新、换了新图标）时，缓存也要跟着失效
                try
                {
                    string iconFile; int iconIndex; string target;
                    if (TryReadShortcut(path, out iconFile, out iconIndex, out target))
                    {
                        string src = !string.IsNullOrEmpty(iconFile) ? iconFile : target;
                        if (!string.IsNullOrEmpty(src))
                        {
                            src = Environment.ExpandEnvironmentVariables(src);
                            if (File.Exists(src)) extra = File.GetLastWriteTimeUtc(src).Ticks;
                        }
                    }
                }
                catch { }
            }
            using (MD5 md5 = MD5.Create())
            {
                byte[] h = md5.ComputeHash(Encoding.UTF8.GetBytes(path.ToLowerInvariant() + "|" + size + "|" + t.Ticks + "|" + extra));
                return System.IO.Path.Combine(DataDir, "iconcache", BitConverter.ToString(h).Replace("-", "") + ".png");
            }
        }

        private static Bitmap LoadDiskIcon(string file, int size)
        {
            try
            {
                if (!File.Exists(file)) return null;
                if (File.GetLastWriteTimeUtc(file) < DateTime.UtcNow.AddDays(-14)) return null;
                using (FileStream fs = File.OpenRead(file))
                using (Image img = Image.FromStream(fs))
                {
                    Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.Transparent);
                        g.DrawImage(img, new Rectangle(0, 0, size, size));
                    }
                    return bmp;
                }
            }
            catch { return null; }
        }

        private static void SaveDiskIcon(string file, Bitmap bmp)
        {
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file));
                bmp.Save(file, ImageFormat.Png);
            }
            catch { }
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

        private static IntPtr ExtractFrom(string file, int index, int size)
        {
            if (string.IsNullOrEmpty(file)) return IntPtr.Zero;
            try
            {
                if (file.IndexOf('\\') < 0 && file.IndexOf('/') < 0) file = System.IO.Path.Combine(Environment.SystemDirectory, file);
                if (!File.Exists(file)) return IntPtr.Zero;
                IntPtr large;
                IntPtr small;
                uint packed = (uint)(size & 0xFFFF) | ((uint)(size & 0xFFFF) << 16);
                int hr = SHDefExtractIcon(file, index, 0, out large, out small, packed);
                if (small != IntPtr.Zero && small != large) DestroyIcon(small);
                if (hr == 0 && large != IntPtr.Zero) return large;
                if (large != IntPtr.Zero) DestroyIcon(large);
            }
            catch { }
            return IntPtr.Zero;
        }

        private static IntPtr ExtractPlainIcon(string path, int size)
        {
            IntPtr h;
            if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                string iconFile;
                int iconIndex;
                string target;
                if (TryReadShortcut(path, out iconFile, out iconIndex, out target))
                {
                    // 快捷方式自己指定的图标优先，文件没有扩展名也照样取（例如安装包里的 ProductIcon）
                    if (!string.IsNullOrEmpty(iconFile))
                    {
                        h = ExtractFrom(Environment.ExpandEnvironmentVariables(iconFile), iconIndex, size);
                        if (h != IntPtr.Zero) return h;
                    }
                    h = ExtractFrom(target, 0, size);
                    if (h != IntPtr.Zero) return h;
                }
            }
            else
            {
                h = ExtractFrom(path, 0, size);
                if (h != IntPtr.Zero) return h;
            }
            IntPtr jumbo = JumboIcon(path);
            if (jumbo != IntPtr.Zero) return jumbo;
            SHFILEINFO info = new SHFILEINFO();
            IntPtr result = SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf(info), SHGFI_ICON | SHGFI_LARGEICON);
            if (result == IntPtr.Zero) return IntPtr.Zero;
            return info.hIcon;
        }

        // 只认程序文件里真正的图标，取不到就返回 null（不用系统的空白文档图标顶替）
        private static readonly Dictionary<string, Bitmap> ExeCache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);

        public static Bitmap CachedExeIcon(string exe, int size)
        {
            string key = size + "|" + exe;
            Bitmap bmp;
            if (ExeCache.TryGetValue(key, out bmp)) return bmp;
            bmp = null;
            IntPtr h = ExtractFrom(exe, 0, size);
            if (h != IntPtr.Zero)
            {
                try
                {
                    using (Icon icon = Icon.FromHandle(h))
                    using (Bitmap raw = icon.ToBitmap())
                    {
                        bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
                        using (Graphics g = Graphics.FromImage(bmp))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.DrawImage(raw, new Rectangle(0, 0, size, size));
                        }
                    }
                }
                catch { bmp = null; }
                finally { DestroyIcon(h); }
            }
            ExeCache[key] = bmp;
            return bmp;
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

    // ===================== 桌面时钟（圆润字体） =====================

    internal sealed class ClockForm : Form
    {
        private readonly System.Windows.Forms.Timer _t = new System.Windows.Forms.Timer();
        private readonly float _s;
        private Bitmap _bmp;
        private int _w, _h;
        private string _digitsFont, _textFont;
        private int _lastKey = -1;
        private int _lowered;

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x80 | 0x20 | 0x08000000;   // LAYERED | TOOLWINDOW | TRANSPARENT(点击穿透) | NOACTIVATE
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        public ClockForm()
        {
            _s = Native.Scale();
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            _digitsFont = PickFont(new string[] { "Arial Rounded MT Bold", "Segoe UI Variable Display", "Microsoft YaHei UI" });
            _textFont = PickFont(new string[] { "幼圆", "Microsoft YaHei UI" });
            _w = (int)(660 * _s);
            _h = (int)(236 * _s);
            _t.Interval = 250;
            _t.Tick += delegate { Tick(); };
        }

        private static string PickFont(string[] names)
        {
            using (System.Drawing.Text.InstalledFontCollection fc = new System.Drawing.Text.InstalledFontCollection())
            {
                for (int i = 0; i < names.Length; i++)
                    for (int j = 0; j < fc.Families.Length; j++)
                        if (fc.Families[j].Name == names[i]) return names[i];
            }
            return "Microsoft YaHei UI";
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Reposition();
            _t.Start();
            Draw(true);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _t.Stop();
            if (_bmp != null) _bmp.Dispose();
            base.OnFormClosed(e);
        }

        // 位置：0 左上 1 右上 2 左下 3 右下 4 顶部居中
        public void Reposition()
        {
            Rectangle b = Screen.PrimaryScreen.Bounds;
            int mx = (int)(b.Width * 0.04), my = (int)(b.Height * 0.04);
            int x, y;
            switch (Settings.ClockPos)
            {
                case 1: x = b.Right - mx - _w; y = b.Top + my; break;
                case 2: x = b.Left + mx; y = b.Bottom - _h - (int)(b.Height * 0.17); break;
                case 3: x = b.Right - mx - _w; y = b.Bottom - _h - (int)(b.Height * 0.17); break;
                case 4: x = b.Left + (b.Width - _w) / 2; y = b.Top + my; break;
                default: x = b.Left + mx; y = b.Top + my; break;
            }
            SetBounds(x, y, _w, _h);
            _lastKey = -1;
            Draw(true);
        }

        public void Apply()
        {
            if (!Settings.ClockOn) { if (Visible) Hide(); return; }
            if (!Visible) { Show(); }
            Reposition();
        }

        private void Tick()
        {
            if (!Visible) return;
            Draw(false);
            if (_lowered++ % 20 == 0) Native.SendToDesktopLevel(Handle);   // 每 5 秒确认一次层级
        }

        private static GraphicsPath TextPath(string text, string font, FontStyle style, float emPx, PointF at)
        {
            GraphicsPath p = new GraphicsPath();
            using (FontFamily ff = new FontFamily(font))
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
                p.AddString(text, ff, (int)style, emPx, at, sf);
            return p;
        }

        private void Draw(bool force)
        {
            if (!IsHandleCreated) return;
            DateTime now = DateTime.Now;
            int colonPhase = (now.Millisecond / 250) % 4;   // 冒号一呼一吸
            int key = now.Hour * 100000 + now.Minute * 1000 + colonPhase * 10 + (Settings.Clock24 ? 1 : 0);
            if (!force && key == _lastKey) return;
            _lastKey = key;
            if (_bmp == null || _bmp.Width != _w || _bmp.Height != _h)
            {
                if (_bmp != null) _bmp.Dispose();
                _bmp = new Bitmap(_w, _h, PixelFormat.Format32bppPArgb);
            }
            using (Graphics g = Graphics.FromImage(_bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                Paint(g, now, colonPhase);
            }
            Native.SetLayeredBitmap(Handle, _bmp, new Point(Left, Top));
        }

        private void Paint(Graphics g, DateTime now, int colonPhase)
        {
            float s = _s, em = 106 * s;
            int hour = Settings.Clock24 ? now.Hour : (now.Hour % 12 == 0 ? 12 : now.Hour % 12);
            string hh = Settings.Clock24 ? now.Hour.ToString("00") : hour.ToString();
            string mm = now.Minute.ToString("00");
            float pad = 22 * s;
            // 以 "88" 的宽度为基准排版，数字变化时冒号不乱跳
            float pairW, colonW;
            using (GraphicsPath m1 = TextPath("88", _digitsFont, FontStyle.Regular, em, PointF.Empty))
            using (GraphicsPath m2 = TextPath(":", _digitsFont, FontStyle.Regular, em, PointF.Empty))
            {
                pairW = m1.GetBounds().Right;
                colonW = Math.Max(m2.GetBounds().Right, em * 0.22f);
            }
            float y0 = pad * 0.4f;
            float hhW;
            using (GraphicsPath mh = TextPath(hh, _digitsFont, FontStyle.Regular, em, PointF.Empty)) hhW = mh.GetBounds().Right;
            float x = pad;
            if (!Settings.Clock24 && hh.Length == 1) x += (pairW - hhW) * 0.5f;
            float colonX = pad + pairW + em * 0.06f;
            float mmX = colonX + colonW + em * 0.06f;
            float colonAlpha = colonPhase < 2 ? 1f : 0.35f;

            Color glow = Color.FromArgb(110, 130, 255);
            DrawGlyphs(g, hh, x, y0, em, 1f, glow, s);
            DrawGlyphs(g, ":", colonX, y0 - em * 0.03f, em, colonAlpha, glow, s);
            DrawGlyphs(g, mm, mmX, y0, em, 1f, glow, s);

            // 日期 + 太阳/月亮
            float dy = y0 + em * 1.16f;
            string[] wk = { "星期日", "星期一", "星期二", "星期三", "星期四", "星期五", "星期六" };
            string date = now.Month + "月" + now.Day + "日  " + wk[(int)now.DayOfWeek];
            float iconS = 26 * s;
            DrawSunMoon(g, pad + iconS * 0.6f, dy + 20 * s, iconS, now.Hour >= 6 && now.Hour < 18);
            using (GraphicsPath dp = TextPath(date, _textFont, FontStyle.Bold, 30 * s, new PointF(pad + iconS * 1.6f, dy)))
            {
                using (Pen halo = new Pen(Color.FromArgb(34, 110, 130, 255), 7 * s) { LineJoin = LineJoin.Round })
                    g.DrawPath(halo, dp);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(250, 248, 250, 255)))
                    g.FillPath(b, dp);
            }
        }

        // 数字：柔和光晕 + 渐变填充 + 圆角描边，看起来像一块糖
        private void DrawGlyphs(Graphics g, string text, float x, float y, float em, float alpha, Color glow, float s)
        {
            using (GraphicsPath p = TextPath(text, _digitsFont, FontStyle.Regular, em, new PointF(x, y)))
            {
                RectangleF bb = p.GetBounds();
                float[] w = { 24 * s, 15 * s, 8 * s };
                int[] a = { 9, 16, 26 };
                for (int i = 0; i < 3; i++)
                    using (Pen pen = new Pen(Color.FromArgb((int)(a[i] * alpha), glow), w[i]) { LineJoin = LineJoin.Round })
                        g.DrawPath(pen, p);
                using (Pen shadow = new Pen(Color.FromArgb((int)(60 * alpha), 20, 24, 90), 3 * s) { LineJoin = LineJoin.Round })
                {
                    GraphicsState st = g.Save();
                    g.TranslateTransform(0, 4 * s);
                    g.DrawPath(shadow, p);
                    g.Restore(st);
                }
                if (bb.Width < 1 || bb.Height < 1) return;
                using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(bb.X, bb.Y - 2, bb.Width, bb.Height + 4), Color.FromArgb((int)(255 * alpha), 255, 255, 255), Color.FromArgb((int)(255 * alpha), 190, 202, 255), 90f))
                    g.FillPath(lb, p);
                using (Pen edge = new Pen(Color.FromArgb((int)(120 * alpha), 255, 255, 255), Math.Max(1f, 1.6f * s)) { LineJoin = LineJoin.Round })
                    g.DrawPath(edge, p);
            }
        }

        private static void DrawSunMoon(Graphics g, float cx, float cy, float size, bool day)
        {
            float r = size * 0.32f;
            if (day)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 255, 214, 120)))
                    g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
                using (Pen pen = new Pen(Color.FromArgb(230, 255, 214, 120), size * 0.09f))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    for (int i = 0; i < 8; i++)
                    {
                        double a = i * Math.PI / 4;
                        g.DrawLine(pen, cx + (float)Math.Cos(a) * r * 1.5f, cy + (float)Math.Sin(a) * r * 1.5f, cx + (float)Math.Cos(a) * r * 2.0f, cy + (float)Math.Sin(a) * r * 2.0f);
                    }
                }
            }
            else
            {
                using (GraphicsPath p = new GraphicsPath())
                {
                    p.AddEllipse(cx - r * 1.2f, cy - r * 1.2f, r * 2.4f, r * 2.4f);
                    using (GraphicsPath cut = new GraphicsPath())
                    {
                        cut.AddEllipse(cx - r * 0.2f, cy - r * 1.5f, r * 2.2f, r * 2.2f);
                        using (Region reg = new Region(p))
                        {
                            reg.Exclude(cut);
                            using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 214, 222, 255)))
                                g.FillRegion(b, reg);
                        }
                    }
                }
            }
        }
    }

    // ===================== 深色右键菜单 =====================

    internal sealed class DarkColors : ProfessionalColorTable
    {
        private static readonly Color Bg = Color.FromArgb(30, 34, 50);
        public DarkColors() { UseSystemColors = false; }
        public override Color ToolStripDropDownBackground { get { return Bg; } }
        public override Color ImageMarginGradientBegin { get { return Bg; } }
        public override Color ImageMarginGradientMiddle { get { return Bg; } }
        public override Color ImageMarginGradientEnd { get { return Bg; } }
        public override Color MenuBorder { get { return Color.FromArgb(74, 80, 110); } }
        public override Color MenuItemBorder { get { return Color.FromArgb(0, 0, 0, 0); } }
        public override Color MenuItemSelected { get { return Color.FromArgb(60, 70, 128); } }
        public override Color MenuItemSelectedGradientBegin { get { return Color.FromArgb(60, 70, 128); } }
        public override Color MenuItemSelectedGradientEnd { get { return Color.FromArgb(60, 70, 128); } }
        public override Color SeparatorDark { get { return Color.FromArgb(70, 76, 104); } }
        public override Color SeparatorLight { get { return Bg; } }
        public override Color CheckBackground { get { return Color.FromArgb(74, 90, 200); } }
        public override Color CheckSelectedBackground { get { return Color.FromArgb(74, 90, 200); } }
        public override Color CheckPressedBackground { get { return Color.FromArgb(74, 90, 200); } }
    }

    internal sealed class DarkRenderer : ToolStripProfessionalRenderer
    {
        public DarkRenderer() : base(new DarkColors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Color.FromArgb(238, 242, 255) : Color.FromArgb(128, 136, 168);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Color.FromArgb(220, 226, 255);
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Rectangle r = e.ImageRectangle;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(74, 90, 200)))
                g.FillRectangle(b, r);
            using (Pen pen = new Pen(Color.White, 2f))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, new PointF[] {
                    new PointF(r.X + r.Width * 0.26f, r.Y + r.Height * 0.54f),
                    new PointF(r.X + r.Width * 0.44f, r.Y + r.Height * 0.72f),
                    new PointF(r.X + r.Width * 0.76f, r.Y + r.Height * 0.30f) });
            }
        }
    }

    // ===================== 窗口预览（悬停在程序坞图标上弹出） =====================

    internal sealed class PreviewForm : Form
    {
        private readonly DockForm _dock;
        private readonly List<RunWin> _wins;
        private readonly Bitmap _icon;
        private readonly float _s;
        private readonly List<IntPtr> _thumbs = new List<IntPtr>();
        private readonly List<Rectangle> _cards = new List<Rectangle>();
        private readonly Font _fTitle, _fSmall;
        private int _cols, _cw, _ch, _th, _pad, _gap, _margin, _tbar;
        private int _hot = -1;
        private bool _hotX;

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80 | 0x08000000;   // TOOLWINDOW | NOACTIVATE
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        public PreviewForm(DockForm dock, List<RunWin> wins, Bitmap icon)
        {
            _dock = dock;
            _wins = wins.Count > 8 ? wins.GetRange(0, 8) : wins;
            _icon = icon;
            _s = Native.Scale();
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            TopMost = true;
            BackColor = Color.FromArgb(24, 28, 44);
            _fTitle = new Font("Microsoft YaHei UI", 13f * _s, FontStyle.Regular, GraphicsUnit.Pixel);
            _fSmall = new Font("Microsoft YaHei UI", 12f * _s, FontStyle.Regular, GraphicsUnit.Pixel);
            _pad = (int)(8 * _s); _gap = (int)(10 * _s); _margin = (int)(12 * _s);
            _cw = (int)(236 * _s); _th = (int)(140 * _s); _tbar = (int)(30 * _s);
            _ch = _pad + _th + _tbar + _pad / 2;
            _cols = Math.Min(_wins.Count, 4);
            int rows = (_wins.Count + _cols - 1) / _cols;
            Size = new Size(_margin * 2 + _cols * _cw + (_cols - 1) * _gap, _margin * 2 + rows * _ch + (rows - 1) * _gap);
            for (int i = 0; i < _wins.Count; i++)
                _cards.Add(new Rectangle(_margin + (i % _cols) * (_cw + _gap), _margin + (i / _cols) * (_ch + _gap), _cw, _ch));
        }

        // 把预览放到 anchorX 正上方、底边在 bottom
        public void PlaceAt(int anchorX, int bottom)
        {
            Rectangle sc = Screen.PrimaryScreen.Bounds;
            int x = Math.Max(sc.Left + 8, Math.Min(sc.Right - Width - 8, anchorX - Width / 2));
            int y = Math.Max(sc.Top + 8, bottom - Height);
            Location = new Point(x, y);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.Round(this);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            for (int i = 0; i < _wins.Count; i++)
            {
                if (_wins[i].Min) continue;
                Rectangle c = _cards[i];
                IntPtr th = Native.ThumbShow(Handle, _wins[i].H, new Rectangle(c.X + _pad, c.Y + _pad, c.Width - _pad * 2, _th));
                if (th != IntPtr.Zero) _thumbs.Add(th);
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            for (int i = 0; i < _thumbs.Count; i++) Native.ThumbHide(_thumbs[i]);
            _thumbs.Clear();
            base.OnFormClosed(e);
        }

        private Rectangle XRect(Rectangle c)
        {
            int sz = (int)(20 * _s);
            return new Rectangle(c.Right - _pad - sz, c.Y + _pad + _th + (_tbar - sz) / 2, sz, sz);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            for (int i = 0; i < _wins.Count; i++)
            {
                Rectangle c = _cards[i];
                bool hot = i == _hot;
                Gfx.Fill(g, hot ? Color.FromArgb(70, 82, 150) : Color.FromArgb(40, 46, 70), c, 10 * _s);
                if (hot) Gfx.Stroke(g, Color.FromArgb(120, 150, 255), new RectangleF(c.X + 0.5f, c.Y + 0.5f, c.Width - 1, c.Height - 1), 10 * _s, 1.4f);
                Rectangle ta = new Rectangle(c.X + _pad, c.Y + _pad, c.Width - _pad * 2, _th);
                if (_wins[i].Min)
                {
                    Gfx.Fill(g, Color.FromArgb(28, 32, 52), ta, 6 * _s);
                    if (_icon != null)
                    {
                        int isz = (int)(56 * _s);
                        g.DrawImage(_icon, ta.X + (ta.Width - isz) / 2, ta.Y + (ta.Height - isz) / 2 - (int)(8 * _s), isz, isz);
                    }
                    TextRenderer.DrawText(g, "已最小化", _fSmall, new Rectangle(ta.X, ta.Bottom - (int)(28 * _s), ta.Width, (int)(22 * _s)), Color.FromArgb(170, 180, 220), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
                Rectangle xr = XRect(c);
                Rectangle tr = new Rectangle(c.X + _pad + 2, c.Y + _pad + _th, c.Width - _pad * 2 - xr.Width - 6, _tbar);
                TextRenderer.DrawText(g, _wins[i].Title, _fTitle, tr, Color.FromArgb(240, 244, 255), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                if (hot)
                {
                    Gfx.Fill(g, _hotX ? Color.FromArgb(235, 232, 76, 76) : Color.FromArgb(60, 255, 255, 255), xr, xr.Width / 2f);
                    using (Pen pen = new Pen(Color.White, Math.Max(1.4f, 1.5f * _s)))
                    {
                        int q = (int)(4.5 * _s), cx = xr.X + xr.Width / 2, cy = xr.Y + xr.Height / 2;
                        g.DrawLine(pen, cx - q, cy - q, cx + q, cy + q);
                        g.DrawLine(pen, cx + q, cy - q, cx - q, cy + q);
                    }
                }
            }
            Gfx.Stroke(g, Color.FromArgb(90, 255, 255, 255), new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 8 * _s, 1f);
        }

        private int CardAt(Point p)
        {
            for (int i = 0; i < _cards.Count; i++) if (_cards[i].Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = CardAt(e.Location);
            bool x = h >= 0 && XRect(_cards[h]).Contains(e.Location);
            if (h != _hot || x != _hotX)
            {
                _hot = h; _hotX = x;
                Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hot != -1) { _hot = -1; _hotX = false; Invalidate(); }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            int h = CardAt(e.Location);
            if (h >= 0 && e.Button == MouseButtons.Left)
            {
                RunWin w = _wins[h];
                if (XRect(_cards[h]).Contains(e.Location)) _dock.PreviewClose(w);
                else _dock.PreviewActivate(w);
            }
            else if (h >= 0 && e.Button == MouseButtons.Middle)
            {
                _dock.PreviewClose(_wins[h]);
            }
            base.OnMouseUp(e);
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
        public bool IsStatus;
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
        private bool _firstFrame = true;
        private PreviewForm _pv;
        private bool _tbShown;
        private bool _ovfOpen, _ovfSeen, _ovfTb;
        private int _ovfMoves;
        private long _ovfSince;
        private IntPtr _ovfPrev;
        private long _tbLeave, _gridClick;
        private const int TbHotId = 0x0DD2;
        private string _pvKey, _pvSig;
        private long _pvSince, _pvLeave;
        private readonly Dictionary<uint, string> _cmd = new Dictionary<uint, string>();
        private DateTime _cmdAt = DateTime.MinValue;
        private Font _fCount;
        private ClockForm _desk;

        private struct Seg { public int Id; public float X; public float W; }
        private const int HotId = 0x0DD1;
        private readonly System.Windows.Forms.Timer _statusTimer = new System.Windows.Forms.Timer();
        private readonly Font _fS1, _fS2, _fS3;
        private NotifyIcon _notify;
        private string _timeText = "", _dateText = "";
        private bool _hasBattery, _charging, _muted, _imeCn;
        private int _batPct = -1;
        private int _net;
        private float _vol = -1f;
        private int _statusW;
        private bool _summoned;
        private bool _forceHide;
        private long _summonTime;
        private int _hotIdx = -1;
        private readonly Dictionary<long, Bitmap> _hostIcons = new Dictionary<long, Bitmap>();
        private static readonly string[] HotNames = { "Ctrl+Alt+`", "Ctrl+Alt+Q", "Ctrl+Alt+G", "Ctrl+Alt+E", "Alt+Shift+D", "Ctrl+Alt+Home", "Ctrl+Shift+Space" };
        private static readonly uint[] HotMods = { 3, 3, 3, 3, 5, 3, 6 };
        private static readonly uint[] HotKeys = { 0xC0, 0x51, 0x47, 0x45, 0x44, 0x24, 0x20 };

        private int R(float v) { return (int)Math.Round(v * _s); }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x80 | 0x08000000; // WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE（点击程序坞不抢走当前窗口的焦点）
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        public DockForm()
        {
            Program.Mark("DockForm ctor begin");
            _s = Native.Scale();
            Catalog.SelfOpen = delegate { Summon(); };
            _baseSz = R(46);
            _in = R(11);
            _gap = R(8);
            _div = R(16);
            _pillH = _baseSz + _in * 2;
            _bottomGap = R(14);
            _iconPx = (int)(_baseSz * MaxScale * 1.1f);
            _labelFont = new Font("Microsoft YaHei UI", 13f * _s, FontStyle.Regular, GraphicsUnit.Pixel);
            _fS1 = new Font("Microsoft YaHei UI", 17f * _s, FontStyle.Bold, GraphicsUnit.Pixel);
            _fS2 = new Font("Microsoft YaHei UI", 13f * _s, FontStyle.Regular, GraphicsUnit.Pixel);
            _fS3 = new Font("Microsoft YaHei UI", 11f * _s, FontStyle.Regular, GraphicsUnit.Pixel);
            _fCount = new Font("Microsoft YaHei UI", 11f * _s, FontStyle.Bold, GraphicsUnit.Pixel);
            _pinFile = Path.Combine(Native.DataDir, "pins.txt");
            Directory.CreateDirectory(Native.DataDir);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            AllowDrop = true;
            RefreshStatus(false);
            Program.Mark("ctor: status read");
            LoadPins();
            Program.Mark("ctor: pins loaded");
            Build();
            Program.Mark("ctor: dock built");
            _tick.Interval = 15;
            _tick.Tick += delegate { Tick(); };
            _reload.Interval = 700;
            _reload.Tick += delegate { _reload.Stop(); ReloadAll(); };
            _runTimer.Interval = 700;
            _runTimer.Tick += delegate { RefreshRunning(false); };
            _statusTimer.Interval = 1000;
            _statusTimer.Tick += delegate { RefreshStatus(true); };
            RebuildWatchers();
            SystemEvents.DisplaySettingsChanged += delegate { PlaceDockSoon(); };
            Program.Mark("DockForm ctor end");
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            InitHot();
            Native.RegisterHotKey(Handle, TbHotId, 0x3, (uint)Keys.B);   // Ctrl+Alt+B：呼出 / 收起系统任务栏
        }

        private bool RegisterHot(int idx)
        {
            Native.UnregisterHotKey(Handle, HotId);
            if (Native.RegisterHotKey(Handle, HotId, HotMods[idx], HotKeys[idx]))
            {
                _hotIdx = idx;
                return true;
            }
            _hotIdx = -1;
            return false;
        }

        // 先试设置里选的组合键，被占用就依次往后找第一个能用的
        private void InitHot()
        {
            if (RegisterHot(Settings.Hotkey)) return;
            for (int k = 0; k < HotNames.Length; k++)
                if (k != Settings.Hotkey && RegisterHot(k)) return;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == HotId)
            {
                ToggleSummon();
                return;
            }
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == TbHotId)
            {
                ToggleTaskbar();
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Program.Mark("OnShown begin");
            if (ShotDir == null)       // 自检截图是第二个实例，不能动系统的桌面图标和任务栏
            {
                Native.SetDesktopIconsVisible(false);
                Native.SetTaskbarAutoHide(true);
                ApplyTaskbarMode();
            }
            Program.Mark("desktop icons hidden, taskbar autohide set");
            PlaceDock();
            Program.Mark("dock placed");
            PlaceDockSoon();
            RefreshRunning(true);
            Program.Mark("running windows matched");
            _runTimer.Start();
            _statusTimer.Start();
            _tick.Start();
            MakeTray();
            ApplyMode();
            _desk = new ClockForm();
            if (Settings.ClockOn) _desk.Apply();
            Program.Mark("tray + mode applied");
            WaitShellThenHide();

            if (ShotDir != null) StartShot();
        }

        // 登录时启动可能比资源管理器还早，隐藏桌面图标/任务栏的那一步会落空；等它们出现后补做，并多补几次
        private void WaitShellThenHide()
        {
            if (ShotDir != null || Native.ShellReady()) return;
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 400;
            int ticks = 0, readyAt = -1;
            t.Tick += delegate
            {
                ticks++;
                if (Native.ShellReady())
                {
                    if (readyAt < 0)
                    {
                        readyAt = ticks;
                        Program.Mark("shell appeared, hiding again");
                        ApplyMode();                                            // 程序坞占位（AppBar）也得等任务栏出现才注册得上
                        if (Settings.ClockOn && _desk != null) _desk.Apply();   // 桌面时钟要挂到桌面窗口后面
                    }
                    Native.SetDesktopIconsVisible(false);
                    Native.SetTaskbarAutoHide(true);
                    ApplyTaskbarMode();
                    PlaceDock();
                    if (ticks >= readyAt + 6) { t.Stop(); t.Dispose(); }
                }
                else if (ticks > 300) { t.Stop(); t.Dispose(); }
            };
            t.Start();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _tick.Stop();
            _runTimer.Stop();
            _statusTimer.Stop();
            if (ShotDir == null) Native.TaskbarRestore();
            ClosePreview();
            if (_desk != null) _desk.Close();
            Native.UnregisterHotKey(Handle, HotId);
            Native.UnregisterHotKey(Handle, TbHotId);
            Native.AppBarRemove(Handle);
            if (_notify != null) { _notify.Visible = false; _notify.Dispose(); }
            if (ShotDir == null)
            {
                Native.SetDesktopIconsVisible(true);
                Native.SetTaskbarAutoHide(false);
            }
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
                if (count >= 3) { t.Stop(); t.Dispose(); ApplyMode(); }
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
                    if (Catalog.IsDeadShortcut(path)) continue;
                    _pins.Add(Catalog.MakeEntry(path, false));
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
            grid.Label = "全部软件（双击：呼出系统任务栏）";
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
                it.Icon = ExtraIcon(a);
                _items.Add(it);
            }
            if (Settings.ShowStatus)
            {
                DockItem st = new DockItem();
                st.IsStatus = true;
                st.Label = "";
                _items.Add(st);
            }
        }

        private Bitmap ExtraIcon(RunApp a)
        {
            if (a.Exe == null) return HostIcon(a.Wins[0].H);
            Bitmap b = Native.CachedExeIcon(a.Exe, _iconPx);
            if (b == null) b = HostIcon(a.Wins[0].H);
            if (b == null) b = Native.CachedIcon(a.Exe, _iconPx);
            return b;
        }

        private Bitmap HostIcon(IntPtr h)
        {
            long k = h.ToInt64();
            Bitmap b;
            if (_hostIcons.TryGetValue(k, out b)) return b;
            if (_hostIcons.Count > 60) _hostIcons.Clear();
            string aumid = Native.WindowAumid(h);
            b = aumid != null ? Native.AppsFolderIcon(aumid, _iconPx) : null;
            if (b == null) b = Native.WindowIcon(h, _iconPx);
            _hostIcons[k] = b;
            return b;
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

        private static bool IsSharedDir(string dir)
        {
            if (string.IsNullOrEmpty(dir) || dir.Length < 12) return true;
            Environment.SpecialFolder[] sf = {
                Environment.SpecialFolder.Windows, Environment.SpecialFolder.System, Environment.SpecialFolder.ProgramFiles,
                Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.DesktopDirectory,
                Environment.SpecialFolder.CommonDesktopDirectory, Environment.SpecialFolder.UserProfile
            };
            for (int i = 0; i < sf.Length; i++)
            {
                string f = Environment.GetFolderPath(sf[i]);
                if (!string.IsNullOrEmpty(f) && string.Equals(dir.TrimEnd('\\'), f.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return true;
            }
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!string.IsNullOrEmpty(win) && dir.StartsWith(win, StringComparison.OrdinalIgnoreCase)) return true;
            return string.Equals(Path.GetFileName(dir.TrimEnd('\\')), "Downloads", StringComparison.OrdinalIgnoreCase);
        }

        // 第一轮只认“同一个程序文件 / 同名”；第二轮才放宽：同目录的程序、命令行里带着目标所在目录的进程（启动器 + 脚本类软件）
        private RunApp MatchPin(AppEntry e, List<RunApp> apps, HashSet<RunApp> used, bool loose)
        {
            string exe = PinExe(e);
            if (!loose)
            {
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
            string dir = null;
            if (!string.IsNullOrEmpty(exe)) { try { dir = Path.GetDirectoryName(exe); } catch { } }
            if (dir != null && !IsSharedDir(dir))
            {
                for (int i = 0; i < apps.Count; i++)
                {
                    if (used.Contains(apps[i]) || apps[i].Exe == null) continue;
                    string d2 = null;
                    try { d2 = Path.GetDirectoryName(apps[i].Exe); } catch { }
                    if (d2 != null && string.Equals(d2, dir, StringComparison.OrdinalIgnoreCase)) return apps[i];
                }
                for (int i = 0; i < apps.Count; i++)
                {
                    if (used.Contains(apps[i])) continue;
                    List<RunWin> hit = new List<RunWin>(), rest = new List<RunWin>();
                    for (int k = 0; k < apps[i].Wins.Count; k++)
                    {
                        string c;
                        if (_cmd.TryGetValue(apps[i].Wins[k].Pid, out c) && c != null && c.IndexOf(dir + "\\", StringComparison.OrdinalIgnoreCase) >= 0) hit.Add(apps[i].Wins[k]);
                        else rest.Add(apps[i].Wins[k]);
                    }
                    if (hit.Count == 0) continue;
                    if (rest.Count == 0) return apps[i];
                    // 同一个 exe 下只有一部分窗口属于这个图标：拆开，其余的作为单独的运行项
                    RunApp mine = SplitApp(apps[i], hit, apps[i].Key + "#" + e.Path);
                    apps[i] = SplitApp(apps[i], rest, apps[i].Key + "#rest");
                    return mine;
                }
            }
            if (e.Name.Length >= 3)
            {
                for (int i = 0; i < apps.Count; i++)
                {
                    if (used.Contains(apps[i]) || apps[i].Exe != null) continue;   // 只对商店类（没有 exe 的宿主窗口）按标题找
                    for (int k = 0; k < apps[i].Wins.Count; k++)
                        if (apps[i].Wins[k].Title.IndexOf(e.Name, StringComparison.OrdinalIgnoreCase) >= 0) return apps[i];
                }
            }
            return null;
        }

        private RunApp SplitApp(RunApp src, List<RunWin> wins, string key)
        {
            RunApp a = new RunApp();
            a.Key = key;
            a.Exe = src.Exe;
            a.Label = src.Label;
            a.Wins.AddRange(wins);
            a.AllMin = true;
            for (int i = 0; i < wins.Count; i++)
            {
                if (!wins[i].Min) a.AllMin = false;
                if (wins[i].H == _lastFg) a.Active = true;
            }
            return a;
        }

        // 读取所有进程的命令行（WMI），只在出现新进程且有图标没对上号时才查，最多每 3 秒一次
        private void EnsureCmdLines(List<RunWin> wins)
        {
            bool miss = false;
            for (int i = 0; i < wins.Count; i++) if (!_cmd.ContainsKey(wins[i].Pid)) { miss = true; break; }
            if (!miss || (DateTime.Now - _cmdAt).TotalSeconds < 3) return;
            _cmdAt = DateTime.Now;
            try
            {
                _cmd.Clear();
                using (ManagementObjectSearcher q = new ManagementObjectSearcher("SELECT ProcessId, CommandLine FROM Win32_Process"))
                using (ManagementObjectCollection col = q.Get())
                {
                    foreach (ManagementBaseObject o in col)
                    {
                        object pid = o["ProcessId"];
                        if (pid != null) _cmd[Convert.ToUInt32(pid)] = o["CommandLine"] as string;
                    }
                }
            }
            catch { }
            for (int i = 0; i < wins.Count; i++) if (!_cmd.ContainsKey(wins[i].Pid)) _cmd[wins[i].Pid] = null;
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
            bool unmatched = false;
            for (int i = 0; i < _pins.Count; i++)
            {
                RunApp m = MatchPin(_pins[i], apps, used, false);
                if (m != null) used.Add(m); else unmatched = true;
                pinApps.Add(m);
            }
            if (unmatched && apps.Count > 0)
            {
                EnsureCmdLines(wins);
                for (int i = 0; i < _pins.Count; i++)
                {
                    if (pinApps[i] != null) continue;
                    RunApp m = MatchPin(_pins[i], apps, used, true);
                    if (m != null) { used.Add(m); pinApps[i] = m; }
                }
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

        public void PreviewActivate(RunWin w)
        {
            ClosePreview();
            Native.Activate(w.H);
            _lastFg = w.H;
            AfterAction();
        }

        public void PreviewClose(RunWin w)
        {
            ClosePreview();
            Native.CloseWindow(w.H);
        }

        private void ClosePreview()
        {
            if (_pv != null)
            {
                PreviewForm f = _pv;
                _pv = null;
                try { f.Close(); f.Dispose(); } catch { }
            }
            _pvLeave = 0;
            _dirty = true;
        }

        private void ShowPreview(DockItem it, RunApp app)
        {
            ClosePreview();
            List<RunWin> list = new List<RunWin>(app.Wins);
            if (list.Count == 0) return;
            _pv = new PreviewForm(this, list, it.Icon);
            RectangleF r = IconRect(it);
            _pv.PlaceAt(Left + (int)(r.Left + r.Width / 2f), Top + (int)r.Top - R(14));
            _pv.Show();
            _pvKey = app.Key;
            _pvSig = PreviewSig(app);
            Program.Mark("preview shown: " + app.Key);
            Program.Flush();
        }

        // 窗口集合和最小化状态的签名，只有它变了预览才需要重建
        private static string PreviewSig(RunApp app)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < app.Wins.Count; i++) sb.Append(app.Wins[i].H.ToInt64()).Append(app.Wins[i].Min ? 'm' : 'n').Append(',');
            return sb.ToString();
        }

        // 鼠标停在带窗口的图标上就弹出预览；移开（也没进预览）就收起
        private void UpdatePreview()
        {
            long now = _clock.ElapsedMilliseconds;
            DockItem it = (_hoverIdx > 0 && _hoverIdx < _items.Count && !_dragging && !_menuOpen) ? _items[_hoverIdx] : null;
            RunApp app = (it != null && !it.IsStatus) ? it.App : null;
            if (app != null && app.Wins.Count > 0)
            {
                _pvLeave = 0;
                if (_pv != null)
                {
                    if (_pvKey != app.Key) ShowPreview(it, app);                 // 换到了另一个程序：立刻切换
                    else if (_pvSig != PreviewSig(app)) ShowPreview(it, app);     // 同一个程序但窗口变了：重建
                    return;
                }
                if (_pvKey != app.Key) { _pvKey = app.Key; _pvSince = now; }
                else if (now - _pvSince > 420) ShowPreview(it, app);
                return;
            }
            if (_pv == null) { _pvKey = null; return; }
            Point c = Control.MousePosition;
            Rectangle b = _pv.Bounds;
            b.Height += R(40);     // 预览和图标之间的空隙也算“还在里面”
            if (b.Contains(c)) { _pvLeave = 0; return; }
            if (_pvLeave == 0) _pvLeave = now;
            else if (now - _pvLeave > 260) { ClosePreview(); _pvKey = null; }
        }

        private void NewWindow(AppEntry entry, RunApp app)
        {
            string exe = (app != null && app.Exe != null) ? app.Exe : (entry != null ? PinExe(entry) : null);
            string name = string.IsNullOrEmpty(exe) ? "" : Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();
            try
            {
                if (name == "chrome" || name == "msedge" || name == "brave" || name == "vivaldi" || name == "opera") { Process.Start(exe, "--new-window"); return; }
                if (name == "firefox") { Process.Start(exe, "-new-window"); return; }
                if (name == "code" || name == "cursor") { Process.Start(exe, "-n"); return; }
                if (name == "explorer") { Process.Start("explorer.exe"); return; }
            }
            catch { }
            if (entry != null) Catalog.Open(entry);
            else if (exe != null) Catalog.Open(Catalog.MakeEntry(exe));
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

        private float ItemW(DockItem it)
        {
            return it.IsStatus ? _statusW : _baseSz * it.Scale;
        }

        private bool DivAfter(int i)
        {
            int n = _items.Count;
            if (i < 0 || i >= n - 1) return false;
            if (i == 0) return true;
            if (_items[i + 1].IsStatus) return true;
            return _pins.Count > 0 && i == _pins.Count && _items[i + 1].IsExtra;
        }

        private int Dividers()
        {
            int c = 0;
            for (int i = 0; i < _items.Count - 1; i++)
                if (DivAfter(i)) c++;
            return c;
        }

        private int BaseTotal()
        {
            int n = _items.Count;
            int total = 0;
            for (int i = 0; i < n; i++) total += _items[i].IsStatus ? _statusW : _baseSz;
            return total + (n - 1) * _gap + Dividers() * _div;
        }

        private int _nomBase, _nomIn, _nomGap, _nomDiv;

        // 图标太多放不下时，整体等比缩小（图标、间距、内边距一起），并给放大效果预留余量
        private void FitSizes(int screenW)
        {
            if (_nomBase == 0) { _nomBase = _baseSz; _nomIn = _in; _nomGap = _gap; _nomDiv = _div; }
            int avail = screenW - R(16);
            float f = 1f;
            for (; f >= 0.45f; f -= 0.02f)
            {
                _baseSz = Math.Max(R(20), (int)(_nomBase * f));
                _in = Math.Max(R(5), (int)(_nomIn * f));
                _gap = Math.Max(R(3), (int)(_nomGap * f));
                _div = Math.Max(R(8), (int)(_nomDiv * f));
                int slack = (int)(_baseSz * (MaxScale - 1f) * 2.4f);
                if (BaseTotal() + _in * 2 + slack <= avail) break;
            }
            _pillH = _baseSz + _in * 2;
        }

        private void PlaceDock()
        {
            Rectangle screen = Screen.PrimaryScreen.Bounds;
            FitSizes(screen.Width);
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
            float cx = (_w - BaseTotal()) / 2f;
            float sigma = (_baseSz + _gap) * 0.95f;
            bool mag = _hover && !_dragging && !_menuOpen;
            float total = 0;
            for (int i = 0; i < n; i++)
            {
                DockItem it = _items[i];
                float bw = it.IsStatus ? _statusW : _baseSz;
                it.BaseC = cx + bw / 2f;
                cx += bw + _gap;
                if (DivAfter(i)) cx += _div;
                float sc = 1f;
                if (mag && !it.IsStatus)
                {
                    float d = _mx - it.BaseC;
                    sc = 1f + (MaxScale - 1f) * (float)Math.Exp(-(d * d) / (2f * sigma * sigma));
                }
                it.TScale = sc;
                total += bw * sc;
            }
            total += (n - 1) * _gap + Dividers() * _div;
            float x = (_w - total) / 2f;
            for (int i = 0; i < n; i++)
            {
                DockItem it = _items[i];
                float wd = (it.IsStatus ? _statusW : _baseSz) * it.TScale;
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
            float left = a.X - ItemW(a) / 2f - _in;
            float right = b.X + ItemW(b) / 2f + _in;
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
            float bottom = _h - _bottomGap - _in;
            if (it.IsStatus) return new RectangleF(it.X - _statusW / 2f, bottom - _baseSz, _statusW, _baseSz);
            float size = _baseSz * it.Scale;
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
            UpdatePreview();
            WatchTaskbar();
            WatchOverflow();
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

        // 显示方式：0 始终显示，1 窗口挡住时自动隐藏，2 完全隐藏（快捷键、托盘图标、底部小条呼出）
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

            long now = _clock.ElapsedMilliseconds;
            int mode = Settings.DockMode;
            RectangleF pill = PillRect();
            int zoneTop = Top + (int)pill.Top - R(70);
            Rectangle zone = new Rectangle(Left + (int)pill.Left - R(60), zoneTop, (int)pill.Width + R(120), screen.Bottom - zoneTop);
            bool interacting = _launch != null || _menuOpen || _dragging || _downIdx >= 0 || _pv != null;
            bool inZone = _slide < 0.5f && zone.Contains(c);

            if (_summoned)
            {
                if (inZone || interacting) _summonTime = now;
                else if (now - _summonTime > 2500) _summoned = false;
            }

            if (_forceHide && c.Y >= screen.Bottom - 2) _forceHide = false;
            bool keep;
            if (mode == 0)
            {
                keep = true;
            }
            else if (mode == 2)
            {
                keep = _summoned || interacting;
            }
            else
            {
                keep = _summoned || interacting || _hover;
                if (!keep)
                {
                    bool atEdge = c.Y >= screen.Bottom - 2;
                    bool onTray = lift > 0 && c.Y >= screen.Bottom - lift;
                    if (atEdge || onTray || inZone) keep = true;
                    else if (!Overlaps()) keep = true;
                }
            }
            if (_forceHide && !interacting) keep = false;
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

        private void ApplyTaskbarMode()
        {
            _tbShown = false;
            _tbLeave = 0;
            if (Settings.TaskbarOnDemand) Native.TaskbarVisible(false);
            else { Native.TaskbarVisible(true); Native.SetTaskbarAutoHide(true); }   // 系统模式：恢复成普通的自动隐藏（会弹出）
            PlaceDockSoon();
        }

        // 快捷键 Ctrl+Alt+B 或双击九宫格：把系统任务栏请出来（时钟、托盘图标、网络等都在里面），再按一次或移开鼠标就收回
        private void ToggleTaskbar()
        {
            if (!Settings.TaskbarOnDemand) return;
            _tbShown = !_tbShown;
            _tbLeave = 0;
            Native.TaskbarVisible(_tbShown);
            PlaceDockSoon();
        }

        private void WatchTaskbar()
        {
            // 按需模式下没人叫它时，Explorer 一把它显示出来（鼠标碰底边、程序闪烁提醒等）就立刻压回去
            if (Settings.TaskbarOnDemand && !_tbShown)
            {
                if (_ovfOpen) return;      // 正在打开/显示隐藏图标面板，任务栏得先留着
                if (Native.TaskbarIsVisible()) Native.TaskbarVisible(false);
                return;
            }
            if (!_tbShown) return;
            if (Native.OverflowOpen()) { _tbLeave = 0; return; }     // 隐藏图标面板开着的时候，不要把任务栏收回去
            Rectangle tray;
            if (!Native.TrayRect(out tray)) return;
            Point c = Control.MousePosition;
            Rectangle zone = new Rectangle(tray.Left, tray.Top - R(80), tray.Width, tray.Height + R(80));
            if (zone.Contains(c) || Control.MouseButtons != MouseButtons.None) { _tbLeave = 0; return; }
            long now = _clock.ElapsedMilliseconds;
            if (_tbLeave == 0) _tbLeave = now;
            else if (now - _tbLeave > 4000)
            {
                _tbShown = false;
                _tbLeave = 0;
                Native.TaskbarVisible(false);
                PlaceDockSoon();
            }
        }

        // 直接打开系统托盘里“显示隐藏的图标”那个面板：Win+B 把焦点放到托盘，再按 Enter 展开；任务栏不用出来
        private void OpenTrayOverflow()
        {
            if (Native.OverflowOpen()) { Native.KeyChord(0x1B); return; }
            _ovfPrev = _lastFg;
            _ovfOpen = true;
            _ovfSeen = false;
            _ovfSince = _clock.ElapsedMilliseconds;
            // 按需模式下任务栏窗口被整个藏起来了，Win+B 找不到托盘，按键会漏给别的程序（比如 Game Bar）。先把它放出来
            _ovfTb = Settings.TaskbarOnDemand && !_tbShown && !Native.TaskbarIsVisible();
            if (_ovfTb) Native.TrayShowCollapsed();
            System.Windows.Forms.Timer t0 = new System.Windows.Forms.Timer();
            t0.Interval = _ovfTb ? 150 : 1;
            t0.Tick += delegate
            {
                t0.Stop(); t0.Dispose();
                Program.Mark("overflow: fg before Win+B = " + Native.ForegroundClass() + " trayShown=" + _ovfTb);
                Native.KeyChord(0x5B, 0x42);
                System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
                t.Interval = 320;
                t.Tick += delegate
                {
                    t.Stop(); t.Dispose();
                Program.Mark("overflow: fg before Enter = " + Native.ForegroundClass());
                Native.KeyChord(0x0D);
                System.Windows.Forms.Timer t2 = new System.Windows.Forms.Timer();
                t2.Interval = 500;
                t2.Tick += delegate { t2.Stop(); t2.Dispose(); Program.Mark("overflow: after Enter fg=" + Native.ForegroundClass() + " open=" + Native.OverflowOpen()); Program.Flush(); };
                t2.Start();
                };
                t.Start();
            };
            t0.Start();
        }

        // 面板关掉后，把焦点还给原来的窗口（否则焦点会留在看不见的任务栏上）
        private void WatchOverflow()
        {
            if (!_ovfOpen) return;
            if (Native.OverflowOpen())
            {
                if (!_ovfSeen) { _ovfSeen = true; _ovfMoves = 0; }
                if (_ovfMoves < 12) { _ovfMoves++; PlaceOverflow(); }      // 面板刚出来的前几帧，连续把它挪到位（系统可能会把它弹回原处）
                return;
            }
            if (!_ovfSeen && _clock.ElapsedMilliseconds - _ovfSince < 1800) return;
            _ovfOpen = false;
            _ovfSeen = false;
            Program.Mark("overflow closed: fg=" + Native.ForegroundClass() + " prev=" + _ovfPrev);
            if (_ovfPrev != IntPtr.Zero && Native.ForegroundClass() == "Shell_TrayWnd") Native.Activate(_ovfPrev);
            if (_ovfTb) { _ovfTb = false; if (Settings.TaskbarOnDemand && !_tbShown) Native.TaskbarVisible(false); }
            Program.Flush();
        }

        // 把系统的“隐藏图标”面板放到程序坞里“^”按钮的正上方，不要压在程序坞上
        private void PlaceOverflow()
        {
            Rectangle fr;
            if (!Native.OverflowRect(out fr)) return;
            DockItem st = StatusItem();
            if (st == null) return;
            List<Seg> segs = Segs(IconRect(st).Left);
            float cx = fr.Left + fr.Width / 2f;
            for (int i = 0; i < segs.Count; i++)
                if (segs[i].Id == 5) cx = Left + segs[i].X + segs[i].W / 2f;
            Rectangle scr = Screen.PrimaryScreen.Bounds;
            int x = (int)Math.Max(scr.Left + 8, Math.Min(scr.Right - fr.Width - 8, cx - fr.Width / 2f));
            int y = Top + (int)PillRect().Top - R(12) - fr.Height;
            if (y < scr.Top + 8) y = scr.Top + 8;
            if (x != fr.Left || y != fr.Top) Native.MoveOverflow(x, y);
        }

        private void GridClick()
        {
            long now = _clock.ElapsedMilliseconds;
            if (_gridClick != 0 && now - _gridClick <= SystemInformation.DoubleClickTime + 120)
            {
                _gridClick = 0;
                if (_launch != null && !_launch.IsDisposed) { _launch.Close(); _launch = null; }
                if (Settings.TaskbarOnDemand) ToggleTaskbar();
                else Native.KeyChord(0x5B);            // 系统模式下双击九宫格：打开开始菜单
                return;
            }
            _gridClick = now;
            ToggleLaunchpad();
        }

        private void Summon()
        {
            _forceHide = false;
            _summoned = true;
            _summonTime = _clock.ElapsedMilliseconds;
            _hideSince = 0;
            _dirty = true;
        }

        // 快捷键和托盘图标：程序坞在眼前就收起，不在就呼出（始终显示模式下不动）
        private void ToggleSummon()
        {
            if (Settings.DockMode == 0) return;
            if (_slide < 0.5f)
            {
                _summoned = false;
                _forceHide = true;
                _hideSince = _clock.ElapsedMilliseconds - 1000;
            }
            else
            {
                Summon();
            }
        }

        // 完全隐藏时，点完一个图标就收回去
        private void AfterAction()
        {
            if (Settings.DockMode == 2)
            {
                _summoned = false;
                _hideSince = _clock.ElapsedMilliseconds - 1000;
            }
        }

        private void SetMode(int mode)
        {
            Settings.DockMode = mode;
            Settings.Save();
            ApplyMode();
            if (mode == 2) Summon();
        }

        private void ApplyMode()
        {
            if (!IsHandleCreated) return;
            if (Settings.DockMode == 0) Native.AppBarSet(Handle, Screen.PrimaryScreen.Bounds, _pillH + _bottomGap + R(14));
            else Native.AppBarRemove(Handle);
            if (Settings.DockMode != 2) _summoned = false;
            _hiddenDrawn = false;
            _dirty = true;
        }

        private RectangleF HandleRect()
        {
            float w = R(120);
            float h = R(9);
            return new RectangleF((_w - w) / 2f, _h - R(14), w, h);
        }

        private void MakeTray()
        {
            try
            {
                _notify = new NotifyIcon();
                _notify.Icon = MakeTrayIcon();
                _notify.Text = "DeskDock · " + Fun.Greeting();
                _notify.MouseUp += delegate(object sender, MouseEventArgs e)
                {
                    if (e.Button == MouseButtons.Left) ToggleSummon();
                    else if (e.Button == MouseButtons.Right) ShowTrayMenu();
                };
                _notify.Visible = true;
            }
            catch { }
        }

        private Icon MakeTrayIcon()
        {
            using (Bitmap b = new Bitmap(32, 32, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    using (GraphicsPath p = Gfx.Round(1, 1, 30, 30, 8))
                    using (LinearGradientBrush lb = new LinearGradientBrush(new Rectangle(0, 0, 32, 32), Color.FromArgb(104, 124, 255), Color.FromArgb(58, 66, 196), 90f))
                        g.FillPath(lb, p);
                    using (SolidBrush w = new SolidBrush(Color.White))
                        for (int y = 0; y < 3; y++)
                            for (int x = 0; x < 3; x++)
                                g.FillEllipse(w, 7 + x * 7, 7 + y * 7, 4, 4);
                }
                IntPtr h = b.GetHicon();
                Icon ic = (Icon)Icon.FromHandle(h).Clone();
                Native.DestroyIcon(h);
                return ic;
            }
        }

        private void ShowTrayMenu()
        {
            ContextMenuStrip m = BuildMenu(-1);
            _menuOpen = true;
            m.Closed += delegate { _menuOpen = false; _dirty = true; };
            Native.Activate(Handle);
            m.Show(Control.MousePosition);
        }

        // ---------- 状态区：输入法、网络、音量、电池、时间 ----------

        private int SegW(int id)
        {
            switch (id)
            {
                case 0: return R(32);
                case 1: return R(30);
                case 2: return R(30);
                case 3: return R(76);
                case 5: return R(26);
                case 6: return R(28);
                default: return R(70);
            }
        }

        private int[] SegIds()
        {
            return _hasBattery ? new int[] { 5, 0, 1, 2, 3, 4, 6 } : new int[] { 5, 0, 1, 2, 4, 6 };
        }

        private void UpdateStatusMetrics()
        {
            int[] ids = SegIds();
            int w = R(8);
            for (int i = 0; i < ids.Length; i++) w += SegW(ids[i]) + (i > 0 ? R(4) : 0);
            _statusW = w;
        }

        private List<Seg> Segs(float left)
        {
            List<Seg> list = new List<Seg>();
            int[] ids = SegIds();
            float x = left + R(4);
            for (int i = 0; i < ids.Length; i++)
            {
                Seg sg = new Seg();
                sg.Id = ids[i];
                sg.X = x;
                sg.W = SegW(ids[i]);
                list.Add(sg);
                x += sg.W + R(4);
            }
            return list;
        }

        private DockItem StatusItem()
        {
            if (_items.Count > 0 && _items[_items.Count - 1].IsStatus) return _items[_items.Count - 1];
            return null;
        }

        private int SegAt(float x)
        {
            DockItem st = StatusItem();
            if (st == null) return -1;
            List<Seg> segs = Segs(IconRect(st).Left);
            for (int i = 0; i < segs.Count; i++)
                if (x >= segs[i].X - R(2) && x <= segs[i].X + segs[i].W + R(2)) return segs[i].Id;
            return -1;
        }

        private void RefreshStatus(bool live)
        {
            bool ch = false;
            bool structure = false;
            DateTime now = DateTime.Now;
            string t = now.ToString("H:mm");
            string d = now.ToString("M/d");
            if (t != _timeText || d != _dateText) { _timeText = t; _dateText = d; ch = true; }
            try
            {
                PowerStatus ps = SystemInformation.PowerStatus;
                bool has = (ps.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0 && ps.BatteryLifePercent <= 1.0f;
                int pct = has ? (int)Math.Round(ps.BatteryLifePercent * 100f) : -1;
                bool chg = ps.PowerLineStatus == PowerLineStatus.Online;
                if (has != _hasBattery) { _hasBattery = has; structure = true; }
                if (pct != _batPct || chg != _charging) { _batPct = pct; _charging = chg; ch = true; }
            }
            catch { }
            try
            {
                int net = 0;
                bool wifi = false;
                bool wired = false;
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface n = nics[i];
                    if (n.OperationalStatus != OperationalStatus.Up) continue;
                    if (n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) wifi = true;
                    else if (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet)
                    {
                        string nm = (n.Name + " " + n.Description).ToLowerInvariant();
                        if (nm.IndexOf("vethernet") < 0 && nm.IndexOf("virtual") < 0 && nm.IndexOf("tap") < 0 && nm.IndexOf("wintun") < 0
                            && nm.IndexOf("meta") < 0 && nm.IndexOf("clash") < 0 && nm.IndexOf("vpn") < 0 && nm.IndexOf("tailscale") < 0 && nm.IndexOf("hyper-v") < 0)
                            wired = true;
                    }
                }
                net = wifi ? 1 : (wired ? 2 : 0);
                if (net != _net) { _net = net; ch = true; }
            }
            catch { }
            float v;
            bool mu;
            if (Audio.Get(out v, out mu))
            {
                if (Math.Abs(v - _vol) > 0.004f || mu != _muted) { _vol = v; _muted = mu; ch = true; }
            }
            int ime = Native.ImeMode(_lastFg);
            if (ime >= 0 && (ime == 1) != _imeCn) { _imeCn = ime == 1; ch = true; }

            if (structure)
            {
                UpdateStatusMetrics();
                if (live) PlaceDock();
            }
            else if (!live && _statusW == 0)
            {
                UpdateStatusMetrics();
            }
            else if (ch)
            {
                _dirty = true;
            }
        }

        private string StatusLabel(int id)
        {
            switch (id)
            {
                case 0: return "输入法：" + (_imeCn ? "中文" : "英文") + "（点击切换）";
                case 1: return _net == 1 ? "Wi-Fi 已连接（点击打开快速设置）" : (_net == 2 ? "有线网络已连接" : "未连接网络");
                case 2: return "音量 " + (_muted ? "静音" : (int)Math.Round(_vol * 100f) + "%") + "（滚轮调节）";
                case 3: return "电池 " + _batPct + "%" + (_charging ? "，已接通电源" : "");
                case 4: return DateTime.Now.ToString("yyyy年M月d日 dddd") + "（点击打开通知和日历）";
                case 5: return "显示隐藏的图标（后台程序）";
                case 6: return "显示桌面（再点一次还原）";
            }
            return "";
        }

        private void StatusClick(int id)
        {
            switch (id)
            {
                case 0:
                    if (!Native.ImeToggle(_lastFg)) Native.KeyChord(0x5B, 0x20);
                    RefreshStatus(true);
                    break;
                case 1:
                case 2:
                case 3:
                    Native.KeyChord(0x5B, 0x41);
                    break;
                case 4:
                    Native.KeyChord(0x5B, 0x4E);
                    break;
                case 5:
                    OpenTrayOverflow();
                    break;
                case 6:
                    Native.KeyChord(0x5B, 0x44);
                    break;
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int idx = HitItem(e.Location);
            if (idx >= 0 && _items[idx].IsStatus && SegAt(e.X) == 2)
            {
                float v = Math.Max(0f, Math.Min(1f, (_vol < 0 ? 0.5f : _vol) + (e.Delta > 0 ? 0.05f : -0.05f)));
                Audio.Set(v);
                RefreshStatus(true);
            }
            base.OnMouseWheel(e);
        }

        private void DrawText(Graphics g, string text, Font font, RectangleF rect, Color color, StringAlignment align)
        {
            using (SolidBrush br = new SolidBrush(color))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = align;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(text, font, br, rect, sf);
            }
        }

        private void DrawStatus(Graphics g, RectangleF r, int hot)
        {
            List<Seg> segs = Segs(r.Left);
            Color ink = Color.FromArgb(238, 255, 255, 255);
            using (Pen pen = new Pen(ink, Math.Max(1.6f, 1.7f * _s)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                for (int k = 0; k < segs.Count; k++)
                {
                    Seg sg = segs[k];
                    RectangleF sr = new RectangleF(sg.X, r.Y, sg.W, r.Height);
                    float cx = sr.X + sr.Width / 2f;
                    float cy = sr.Y + sr.Height / 2f;
                    if (sg.Id == hot) Gfx.Fill(g, Color.FromArgb(40, 255, 255, 255), new RectangleF(sr.X, sr.Y + R(2), sr.Width, sr.Height - R(4)), R(11));
                    switch (sg.Id)
                    {
                        case 0:
                            DrawText(g, _imeCn ? "中" : "英", _fS1, sr, ink, StringAlignment.Center);
                            break;
                        case 1:
                            DrawWifi(g, pen.Width, cx, cy);
                            break;
                        case 2:
                            DrawVolume(g, pen, cx, cy);
                            break;
                        case 3:
                            DrawBattery(g, pen.Width, sr);
                            break;
                        case 5:
                            g.DrawLines(pen, new PointF[] { new PointF(cx - R(7), cy + R(3)), new PointF(cx, cy - R(4)), new PointF(cx + R(7), cy + R(3)) });
                            break;
                        case 6:
                            g.DrawRectangle(pen, cx - R(9), cy - R(8), R(18), R(12));
                            g.DrawLine(pen, cx - R(5), cy + R(8), cx + R(5), cy + R(8));
                            break;
                        default:
                            DrawText(g, _timeText, _fS1, new RectangleF(sr.X, cy - R(22), sr.Width, R(21)), ink, StringAlignment.Center);
                            DrawText(g, _dateText, _fS3, new RectangleF(sr.X, cy - R(1), sr.Width, R(16)), Color.FromArgb(190, 255, 255, 255), StringAlignment.Center);
                            break;
                    }
                }
            }
        }

        private void DrawWifi(Graphics g, float width, float cx, float cy)
        {
            Color c = _net == 0 ? Color.FromArgb(130, 255, 255, 255) : Color.FromArgb(238, 255, 255, 255);
            using (Pen p = new Pen(c, width))
            using (SolidBrush b = new SolidBrush(c))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                if (_net == 2)
                {
                    g.DrawRectangle(p, cx - R(9), cy - R(9), R(18), R(12));
                    g.DrawLine(p, cx, cy + R(3), cx, cy + R(8));
                    g.DrawLine(p, cx - R(5), cy + R(8), cx + R(5), cy + R(8));
                    return;
                }
                float by = cy + R(8);
                float[] rad = { R(6), R(11), R(16) };
                for (int i = 0; i < rad.Length; i++)
                    g.DrawArc(p, cx - rad[i], by - rad[i], rad[i] * 2, rad[i] * 2, 225, 90);
                g.FillEllipse(b, cx - R(2), by - R(2), R(4), R(4));
                if (_net == 0) g.DrawLine(p, cx - R(11), cy - R(11), cx + R(11), cy + R(9));
            }
        }

        private void DrawVolume(Graphics g, Pen pen, float cx, float cy)
        {
            float x0 = cx - R(11);
            PointF[] sp = {
                new PointF(x0, cy - R(4)), new PointF(x0 + R(5), cy - R(4)), new PointF(x0 + R(11), cy - R(9)),
                new PointF(x0 + R(11), cy + R(9)), new PointF(x0 + R(5), cy + R(4)), new PointF(x0, cy + R(4))
            };
            g.DrawPolygon(pen, sp);
            if (_muted || _vol == 0f)
            {
                g.DrawLine(pen, x0 + R(15), cy - R(5), x0 + R(23), cy + R(5));
                g.DrawLine(pen, x0 + R(23), cy - R(5), x0 + R(15), cy + R(5));
            }
            else
            {
                g.DrawArc(pen, x0 + R(6), cy - R(5), R(10), R(10), -60, 120);
                if (_vol > 0.45f) g.DrawArc(pen, x0 + R(2), cy - R(9), R(18), R(18), -60, 120);
            }
        }

        private void DrawBattery(Graphics g, float width, RectangleF sr)
        {
            Color ink = Color.FromArgb(238, 255, 255, 255);
            float bw = R(24);
            float bh = R(12);
            float bx = sr.X + R(5);
            float by = sr.Y + (sr.Height - bh) / 2f;
            Gfx.Stroke(g, ink, new RectangleF(bx, by, bw, bh), R(3), width);
            Gfx.Fill(g, ink, new RectangleF(bx + bw + R(1.5f), by + R(3.5f), R(2.5f), bh - R(7)), R(1));
            int pct = Math.Max(0, Math.Min(100, _batPct));
            Color fc = _charging ? Color.FromArgb(255, 70, 210, 110) : (pct <= 20 ? Color.FromArgb(255, 255, 92, 92) : ink);
            float fw = (bw - R(4)) * pct / 100f;
            Gfx.Fill(g, fc, new RectangleF(bx + R(2), by + R(2), Math.Max(R(2), fw), bh - R(4)), R(1.5f));
            float tx = bx + bw + R(7);
            DrawText(g, pct + "%", _fS2, new RectangleF(tx, sr.Y, sr.Right - tx, sr.Height), ink, StringAlignment.Near);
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
            if (_firstFrame)
            {
                _firstFrame = false;
                Program.Mark("first frame on screen");
                Program.Flush();
            }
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
                if (_items[i].IsStatus)
                {
                    DrawStatus(g, IconRect(_items[i]), _hoverIdx == i ? SegAt(_mx) : -1);
                    continue;
                }
                DrawItem(g, _items[i], IconRect(_items[i]), 1f);
                if (_items[i].App != null) DrawDot(g, _items[i], pill);
                if (_items[i].App != null && _items[i].App.Wins.Count > 1) DrawCount(g, IconRect(_items[i]), _items[i].App.Wins.Count);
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
                if (it.IsStatus)
                {
                    int seg = SegAt(_mx);
                    if (seg >= 0) DrawLabel(g, StatusLabel(seg), Math.Max(r.Left + R(60), Math.Min(r.Right - R(60), _mx)), r.Top - R(10), false);
                }
                else if (_pv == null)
                {
                    DrawLabel(g, it.Label ?? "", r.Left + r.Width / 2f, r.Top - R(8), false);
                }
            }

            g.ResetTransform();
            if (Settings.DockMode == 2 && _slide > 0.5f)
            {
                RectangleF hr = HandleRect();
                Gfx.Fill(g, Color.FromArgb(170, 24, 28, 40), hr, hr.Height / 2f);
                Gfx.Stroke(g, Color.FromArgb(150, 255, 255, 255), new RectangleF(hr.X + 0.5f, hr.Y + 0.5f, hr.Width - 1, hr.Height - 1), hr.Height / 2f, 1f);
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

        private void DrawCount(Graphics g, RectangleF r, int n)
        {
            float d = Math.Max(15f, 17f * _s);
            float x = r.Right - d * 0.7f, y = r.Top - d * 0.25f;
            Gfx.Fill(g, Color.FromArgb(240, 10, 132, 255), new RectangleF(x, y, d, d), d / 2f);
            Gfx.Stroke(g, Color.FromArgb(220, 255, 255, 255), new RectangleF(x + 0.5f, y + 0.5f, d - 1, d - 1), d / 2f, 1.2f);
            using (SolidBrush b = new SolidBrush(Color.White))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                g.DrawString(n > 9 ? "9+" : n.ToString(), _fCount, b, new RectangleF(x, y, d, d), sf);
            }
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
            if (e.Button == MouseButtons.Left && _slide > 0.5f)
            {
                if (Settings.DockMode == 2 && HandleRect().Contains(e.Location)) Summon();
                base.OnMouseUp(e);
                return;
            }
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
                    if (it.IsGrid) GridClick();
                    else if (it.IsStatus) StatusClick(SegAt(e.X));
                    else if (it.App != null && it.App.Wins.Count > 0) ActivateApp(it.App);
                    else if (it.Entry != null)
                    {
                        ClosePreview();
                        RefreshRunning(true);     // 启动前再对一次号，别把已经开着的程序又开一份
                        RunApp live = null;
                        for (int q = 0; q < _items.Count; q++)
                            if (_items[q].Entry != null && string.Equals(_items[q].Entry.Path, it.Entry.Path, StringComparison.OrdinalIgnoreCase)) { live = _items[q].App; break; }
                        if (live != null && live.Wins.Count > 0) ActivateApp(live);
                        else
                        {
                            it.BounceAt = _clock.ElapsedMilliseconds;
                            Catalog.Open(it.Entry);
                        }
                    }
                    AfterAction();
                }
            }
            else if (e.Button == MouseButtons.Middle)
            {
                int mi = HitItem(e.Location);
                if (mi > 0 && mi < _items.Count && !_items[mi].IsStatus) NewWindow(_items[mi].Entry, _items[mi].App);
            }
            else if (e.Button == MouseButtons.Right)
            {
                ClosePreview();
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
            ContextMenuStrip m = BuildMenu(HitItem(where));
            _menuOpen = true;
            _hover = false;
            m.Closed += delegate { _menuOpen = false; _dirty = true; };
            m.Show(this, where);
        }

        private void OpenSetting(string uri)
        {
            try { Process.Start(uri); }
            catch { }
        }

        private ContextMenuStrip BuildMenu(int idx)
        {
            ContextMenuStrip m = new ContextMenuStrip();
            m.Font = new Font("Microsoft YaHei UI", 9.5f);
            m.Renderer = new DarkRenderer();
            if (idx > 0 && idx < _items.Count && _items[idx].IsStatus)
            {
                m.Items.Add(_muted ? "取消静音" : "静音", null, delegate { Audio.ToggleMute(); RefreshStatus(true); });
                m.Items.Add("声音设置", null, delegate { OpenSetting("ms-settings:sound"); });
                m.Items.Add("网络设置", null, delegate { OpenSetting("ms-settings:network"); });
                m.Items.Add("日期和时间设置", null, delegate { OpenSetting("ms-settings:dateandtime"); });
                m.Items.Add("切换输入法（Win+空格）", null, delegate { Native.KeyChord(0x5B, 0x20); });
                m.Items.Add(new ToolStripSeparator());
            }
            else if (idx > 0 && idx < _items.Count)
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
                    m.Items.Add("新建窗口", null, delegate { NewWindow(entry, app); });
                    m.Items.Add(app.Wins.Count > 1 ? "关闭全部 " + app.Wins.Count + " 个窗口" : "关闭窗口", null, delegate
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

            ToolStripMenuItem settingsMenu = new ToolStripMenuItem("设置");
            ToolStripMenuItem modeMenu = new ToolStripMenuItem("程序坞显示方式");
            string[] names = { "始终显示（预留屏幕底部）", "自动隐藏（窗口挡住时）", "完全隐藏（手动呼出）" };
            for (int k = 0; k < names.Length; k++)
            {
                int mode = k;
                ToolStripMenuItem mi = new ToolStripMenuItem(names[k]);
                mi.Checked = Settings.DockMode == k;
                mi.Click += delegate { SetMode(mode); };
                modeMenu.DropDownItems.Add(mi);
            }
            settingsMenu.DropDownItems.Add(modeMenu);

            ToolStripMenuItem hotMenu = new ToolStripMenuItem("呼出/收起快捷键：" + (_hotIdx >= 0 ? HotNames[_hotIdx] : "未设置"));
            for (int k = 0; k < HotNames.Length; k++)
            {
                int hk = k;
                ToolStripMenuItem hi = new ToolStripMenuItem(HotNames[k]);
                hi.Checked = _hotIdx == k;
                hi.Click += delegate
                {
                    int old = _hotIdx;
                    if (RegisterHot(hk)) { Settings.Hotkey = hk; Settings.Save(); }
                    else
                    {
                        if (old >= 0) RegisterHot(old);
                        MessageBox.Show(HotNames[hk] + " 已被其他程序占用，请换一个。", "快捷键");
                    }
                };
                hotMenu.DropDownItems.Add(hi);
            }
            hotMenu.DropDownItems.Add(new ToolStripSeparator());
            ToolStripMenuItem hotHint = new ToolStripMenuItem("也可以点系统托盘里的 DeskDock 图标，或底部小条");
            hotHint.Enabled = false;
            hotMenu.DropDownItems.Add(hotHint);
            settingsMenu.DropDownItems.Add(hotMenu);

            ToolStripMenuItem status = new ToolStripMenuItem("显示状态区（时间、网络、音量、电池、输入法）");
            status.Checked = Settings.ShowStatus;
            status.Click += delegate { Settings.ShowStatus = !Settings.ShowStatus; Settings.Save(); ForceRebuild(); };
            settingsMenu.DropDownItems.Add(status);

            string exePath = Application.ExecutablePath;
            ToolStripMenuItem auto = new ToolStripMenuItem("开机自动启动");
            auto.Checked = Native.AutoStartOn(exePath);
            auto.Click += delegate { Native.AutoStartSet(exePath, !Native.AutoStartOn(exePath)); };
            settingsMenu.DropDownItems.Add(auto);
            ToolStripMenuItem delay = new ToolStripMenuItem("去掉系统对自启程序的延迟（影响所有自启项）");
            delay.Checked = Native.StartupDelayRemoved();
            delay.Click += delegate { Native.SetStartupDelayRemoved(!Native.StartupDelayRemoved()); };
            settingsMenu.DropDownItems.Add(delay);

            ToolStripMenuItem clockMenu = new ToolStripMenuItem("桌面时钟");
            ToolStripMenuItem cOn = new ToolStripMenuItem("显示");
            cOn.Checked = Settings.ClockOn;
            cOn.Click += delegate { Settings.ClockOn = !Settings.ClockOn; Settings.Save(); if (_desk != null) _desk.Apply(); };
            clockMenu.DropDownItems.Add(cOn);
            ToolStripMenuItem c24 = new ToolStripMenuItem("24 小时制");
            c24.Checked = Settings.Clock24;
            c24.Click += delegate { Settings.Clock24 = !Settings.Clock24; Settings.Save(); if (_desk != null) _desk.Apply(); };
            clockMenu.DropDownItems.Add(c24);
            clockMenu.DropDownItems.Add(new ToolStripSeparator());
            string[] cposNames = { "左上角", "右上角", "左下角", "右下角", "顶部居中" };
            for (int k = 0; k < cposNames.Length; k++)
            {
                int pos = k;
                ToolStripMenuItem pi = new ToolStripMenuItem("位置：" + cposNames[k]);
                pi.Checked = Settings.ClockPos == k;
                pi.Click += delegate { Settings.ClockPos = pos; Settings.Save(); if (_desk != null) _desk.Apply(); };
                clockMenu.DropDownItems.Add(pi);
            }
            settingsMenu.DropDownItems.Add(clockMenu);

            ToolStripMenuItem icons = new ToolStripMenuItem("隐藏桌面图标");
            icons.Checked = _iconsHidden;
            icons.Click += delegate { _iconsHidden = !_iconsHidden; Native.SetDesktopIconsVisible(!_iconsHidden); };
            settingsMenu.DropDownItems.Add(icons);
            ToolStripMenuItem bar = new ToolStripMenuItem("系统任务栏：完全隐藏，按需呼出");
            bar.Checked = Settings.TaskbarOnDemand;
            bar.Click += delegate { Settings.TaskbarOnDemand = !Settings.TaskbarOnDemand; Settings.Save(); ApplyTaskbarMode(); };
            settingsMenu.DropDownItems.Add(bar);
            ToolStripMenuItem barNow = new ToolStripMenuItem(_tbShown ? "收起系统任务栏（Ctrl+Alt+B）" : "呼出系统任务栏（Ctrl+Alt+B，或双击九宫格）");
            barNow.Enabled = Settings.TaskbarOnDemand;
            barNow.Click += delegate { ToggleTaskbar(); };
            settingsMenu.DropDownItems.Add(barNow);
            ToolStripMenuItem start = new ToolStripMenuItem("全部软件里包含开始菜单程序");
            start.Checked = Settings.StartMenu;
            start.Click += delegate { Settings.StartMenu = !Settings.StartMenu; Settings.Save(); RebuildWatchers(); ReloadAll(); };
            settingsMenu.DropDownItems.Add(start);
            m.Items.Add(settingsMenu);
            m.Items.Add("刷新", null, delegate { ReloadAll(); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("退出程序坞", null, delegate { Close(); });
            return m;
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
                using (System.Windows.Forms.OpenFileDialog dlg = new System.Windows.Forms.OpenFileDialog())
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
                            if (_launch != null) _launch.SetCategory(Kind.Sys);
                            break;
                        case 4:
                            SaveShot("4_pad_sys.png", Screen.PrimaryScreen.Bounds);
                            if (_launch != null) _launch.SetSearch("关机");
                            break;
                        case 5:
                            SaveShot("5_search_shutdown.png", Screen.PrimaryScreen.Bounds);
                            if (_launch != null) _launch.SetSearch("设置");
                            break;
                        case 6:
                            SaveShot("6_search_settings.png", Screen.PrimaryScreen.Bounds);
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
        private readonly int[] _rowKinds = { Kind.All, Kind.New, -1, Kind.App, Kind.Folder, Kind.Doc, Kind.Image, Kind.Other, Kind.Sys };
        private readonly Rectangle[] _rowRects = new Rectangle[9];
        private readonly Font _fName, _fSmall, _fRow, _fTitle, _fBadge;
        private readonly StringFormat _nameFormat = new StringFormat(StringFormatFlags.LineLimit);

        private List<AppEntry> _startList;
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
            _search.HandleCreated += delegate { Native.SendMessage(_search.Handle, 0x1501, (IntPtr)1, Fun.Placeholder()); };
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

        public void SetSearch(string text)
        {
            _search.Text = text;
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

        private bool CanReorder { get { return Query.Length == 0 && _cat != Kind.New && _cat != Kind.Sys; } }

        private int Count(int kind)
        {
            if (kind == Kind.All) return _order.Count;
            if (kind == Kind.Sys) return Catalog.SysEntries().Count;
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
                HashSet<string> have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < _order.Count; i++)
                {
                    have.Add(_order[i].Name);
                    if (_order[i].Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) _view.Add(_order[i]);
                }
                if (_startList == null)
                {
                    try { _startList = Catalog.ScanStartMenu(); }
                    catch { _startList = new List<AppEntry>(); }
                }
                for (int i = 0; i < _startList.Count; i++)
                    if (!have.Contains(_startList[i].Name) && _startList[i].Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) _view.Add(_startList[i]);
                List<AppEntry> sys = Catalog.SysEntries();
                for (int i = 0; i < sys.Count; i++)
                {
                    if (have.Contains(sys[i].Name)) continue;
                    bool dup = false;
                    for (int j = 0; j < _startList.Count && !dup; j++) dup = string.Equals(_startList[j].Name, sys[i].Name, StringComparison.OrdinalIgnoreCase);
                    if (!dup && Catalog.SysMatch(sys[i], q)) _view.Add(sys[i]);
                }
            }
            else if (_cat == Kind.Sys)
            {
                _view.AddRange(Catalog.SysEntries());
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

        private bool _menuUp;

        // 点到面板外面（别的窗口 / 桌面）时自动关闭；右键菜单打开期间不算
        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 140;
            t.Tick += delegate
            {
                t.Stop(); t.Dispose();
                if (IsDisposed || _menuUp) return;
                if (Form.ActiveForm == this || ContainsFocus) return;
                if (Control.MouseButtons != MouseButtons.None) return;
                Close();
            };
            t.Start();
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
                TextRenderer.DrawText(g, q.Length > 0 ? Fun.EmptySearch() : Fun.EmptyCategory(), _fRow, _rView, Color.FromArgb(170, 255, 255, 255), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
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
            TextRenderer.DrawText(g, (_cat == Kind.Sys && q.Length == 0) ? "点击执行 · 关机重启会先确认" : "点击打开 · 拖动排序 · 拖到程序坞固定 · 拖到聊天窗口发送 · 右键更多", _fSmall, new Rectangle(_rView.X + R(220), H - R(42), _rView.Width - R(220), R(28)), Color.FromArgb(150, 255, 255, 255), TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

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
                else if (!_rSide.Contains(e.Location) && !_rSearch.Contains(e.Location))
                {
                    Close();       // 点空白处关闭
                    return;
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
                if (_moved && !ClientRectangle.Contains(e.Location) && _downIdx < _view.Count && !_view[_downIdx].IsSys)
                {
                    ExternalDrag(_view[_downIdx]);
                    return;
                }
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
                        RunEntry(item);
                        return;
                    }
                    if (_dock.DropZone().Contains(Control.MousePosition))
                    {
                        if (!item.IsSys) _dock.Pin(item);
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

        private void RunEntry(AppEntry item)
        {
            if (item.IsSys && !string.IsNullOrEmpty(item.Confirm))
            {
                _menuUp = true;
                DialogResult r = MessageBox.Show(this, item.Confirm, "DeskDock", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                _menuUp = false;
                if (r != DialogResult.Yes) return;
            }
            Catalog.Open(item);
            Close();
        }

        // ---------- 拖出到别的程序（聊天框、资源管理器……） ----------

        private Cursor _curCopy, _curNo;
        private bool _extDrag;

        private Cursor DragCursor(Bitmap icon, bool ok)
        {
            int sz = R(48);
            using (Bitmap b = new Bitmap(sz + R(14), sz + R(14), PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    if (icon != null) Gfx.DrawAlpha(g, icon, new RectangleF(0, 0, sz, sz), ok ? 0.95f : 0.45f);
                    if (ok)
                    {
                        float c = R(10);
                        Gfx.Fill(g, Color.FromArgb(255, 48, 209, 88), new RectangleF(sz - c + R(4), sz - c + R(4), c * 2, c * 2), c);
                        using (Pen pen = new Pen(Color.White, Math.Max(2f, 2f * _s)))
                        {
                            float cx = sz + R(4), cy = sz + R(4);
                            g.DrawLine(pen, cx - R(5), cy, cx + R(5), cy);
                            g.DrawLine(pen, cx, cy - R(5), cx, cy + R(5));
                        }
                    }
                }
                return Native.MakeCursor(b, sz / 2, sz / 2);
            }
        }

        private void ExternalDrag(AppEntry item)
        {
            if (!File.Exists(item.Path) && !Directory.Exists(item.Path)) return;
            _downIdx = -1;
            _moved = false;
            _overIdx = -1;
            Bitmap icon = Native.CachedIcon(item.Path, _iconLoad);
            _curCopy = DragCursor(icon, true);
            _curNo = DragCursor(icon, false);
            DataObject data = new DataObject();
            data.SetData(DataFormats.FileDrop, new string[] { item.Path });
            Capture = false;
            _extDrag = true;
            _menuUp = true;
            Hide();        // 让出屏幕，露出底下的聊天窗口等
            DragDropEffects fx;
            try { fx = DoDragDrop(data, DragDropEffects.Copy); }
            catch { fx = DragDropEffects.None; }
            _extDrag = false;
            _menuUp = false;
            _curCopy = null;
            _curNo = null;
            if (IsDisposed) return;
            if (_dock.DropZone().Contains(Control.MousePosition))
            {
                _dock.Pin(item);
                Close();
                return;
            }
            if (fx != DragDropEffects.None) { Close(); return; }
            // 没放到任何地方（或被取消）：把面板请回来
            Show();
            Activate();
            LayoutTiles();
            Invalidate();
        }

        protected override void OnGiveFeedback(GiveFeedbackEventArgs e)
        {
            if (_extDrag && _curCopy != null)
            {
                e.UseDefaultCursors = false;
                Cursor.Current = e.Effect == DragDropEffects.None ? _curNo : _curCopy;
                return;
            }
            base.OnGiveFeedback(e);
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
            menu.Items.Add(entry.IsSys ? "执行" : "打开", null, delegate { RunEntry(entry); });
            if (entry.IsSys) { }
            else if (_dock.IsPinned(entry.Path)) menu.Items.Add("从程序坞移出", null, delegate { _dock.Unpin(entry.Path); });
            else menu.Items.Add("固定到底部程序坞", null, delegate { _dock.Pin(entry); });
            if (!entry.IsSys) menu.Items.Add("打开所在位置", null, delegate { Catalog.Reveal(entry.Path); });
            _menuUp = true;
            menu.Closed += delegate { _menuUp = false; };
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
                RunEntry(_view[0]);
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
            string self = Application.ExecutablePath;
            if (File.Exists(self) && paths.Add(self))
            {
                AppEntry me = MakeEntry(self);
                me.Created = DateTime.MinValue;
                list.Add(me);
            }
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

        // 搜索时用：开始菜单里的全部程序
        public static List<AppEntry> ScanStartMenu()
        {
            List<AppEntry> list = new List<AppEntry>();
            HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AddStartMenu(list, paths, names, StartMenuDir(true));
            AddStartMenu(list, paths, names, StartMenuDir(false));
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
                if (IsDeadShortcut(path)) continue;
                if (!paths.Add(path)) continue;
                list.Add(MakeEntry(path));
            }
        }

        // 程序已经卸载、只剩下一个指向不存在文件的快捷方式
        public static bool IsDeadShortcut(string path)
        {
            if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return false;
            try
            {
                string t = Native.ShortcutTarget(path);
                if (string.IsNullOrEmpty(t)) return false;
                t = Environment.ExpandEnvironmentVariables(t);
                return !File.Exists(t) && !Directory.Exists(t);
            }
            catch { return false; }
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
                if (IsDeadShortcut(files[i])) continue;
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

        public static AppEntry MakeEntry(string path, bool classify = true)
        {
            bool folder = Directory.Exists(path);
            string name = Path.GetFileName(path);
            if (string.IsNullOrEmpty(name)) name = path;
            string ext = Path.GetExtension(name).ToLowerInvariant();
            AppEntry e = new AppEntry();
            e.Path = path;
            e.IsFolder = folder;
            e.Kind = classify ? Classify(path, folder) : Kind.Other;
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

        public static Action SelfOpen;

        // ---------- 系统命令与 Windows 自带工具 ----------

        [DllImport("user32.dll")] private static extern bool LockWorkStation();
        [DllImport("powrprof.dll")] private static extern bool SetSuspendState(bool hibernate, bool force, bool disableWakeEvent);

        private static List<AppEntry> _sys;
        private static string _glyphFont;

        public static List<AppEntry> SysEntries()
        {
            if (_sys != null) return _sys;
            List<AppEntry> l = new List<AppEntry>();
            Color red = Color.FromArgb(255, 69, 58), orange = Color.FromArgb(255, 149, 0), blue = Color.FromArgb(10, 132, 255);
            Color teal = Color.FromArgb(48, 176, 199), slate = Color.FromArgb(110, 122, 142), green = Color.FromArgb(48, 209, 88), purple = Color.FromArgb(175, 82, 222);
            // 电源
            Sys(l, "shutdown", "关机", "shutdown poweroff power off 关闭电脑 guanji gj", "\uE7E8", red, "shutdown.exe", "/s /t 0", "确定要关机吗？\n未保存的内容会丢失。");
            Sys(l, "restart", "重启", "restart reboot 重新启动 chongqi cq", "\uE72C", orange, "shutdown.exe", "/r /t 0", "确定要重启电脑吗？\n未保存的内容会丢失。");
            Sys(l, "sleep", "睡眠", "sleep suspend 待机 shuimian sm", "\uE708", purple, "@sleep", null, null);
            Sys(l, "hibernate", "休眠", "hibernate 休眠 xiumian xm", "\uE823", purple, "shutdown.exe", "/h", null);
            Sys(l, "lock", "锁屏", "lock 锁定 锁定电脑 suoping sp", "\uE72E", blue, "@lock", null, null);
            Sys(l, "signout", "注销", "logoff logout signout sign out 退出登录 切换用户 zhuxiao zx", "\uF3B1", orange, "shutdown.exe", "/l", "确定要注销当前账户吗？\n未保存的内容会丢失。");
            // 设置页
            Sys(l, "settings", "Windows 设置", "settings 设置 shezhi sz", "\uE713", blue, "ms-settings:", null, null);
            Sys(l, "wifi", "WLAN 与网络设置", "wifi wlan network 无线 网络 wangluo wl", "\uE701", blue, "ms-settings:network-wifi", null, null);
            Sys(l, "bluetooth", "蓝牙和设备", "bluetooth 蓝牙 lanya ly 设备", "\uE702", blue, "ms-settings:bluetooth", null, null);
            Sys(l, "display", "显示设置", "display 屏幕 分辨率 亮度 缩放 xianshi xs", "\uE7F4", blue, "ms-settings:display", null, null);
            Sys(l, "sound", "声音设置", "sound audio volume 音量 声音 shengyin sy", "\uE767", blue, "ms-settings:sound", null, null);
            Sys(l, "personalize", "个性化", "personalization theme 主题 壁纸 背景 gexinghua gxh", "\uE771", blue, "ms-settings:personalization", null, null);
            Sys(l, "apps", "已安装的应用", "apps features 卸载 应用 程序 yingyong yy", "\uE71D", blue, "ms-settings:appsfeatures", null, null);
            Sys(l, "defaultapps", "默认应用", "default apps 默认 打开方式 morenyingyong", "\uE8A1", blue, "ms-settings:defaultapps", null, null);
            Sys(l, "startupapps", "开机启动应用", "startup 启动项 自启 kaiji 开机", "\uE7E8", blue, "ms-settings:startupapps", null, null);
            Sys(l, "storage", "存储空间", "storage disk space 磁盘空间 清理 cunchu cc", "\uE8B7", blue, "ms-settings:storagesense", null, null);
            Sys(l, "power", "电源和电池", "power battery 电池 电源 休眠时间 dianyuan dy", "\uEBA0", green, "ms-settings:powersleep", null, null);
            Sys(l, "update", "Windows 更新", "windows update 更新 gengxin gx", "\uE895", green, "ms-settings:windowsupdate", null, null);
            Sys(l, "privacy", "隐私和安全性", "privacy security 隐私 安全 yinsi ys", "\uEA18", slate, "ms-settings:privacy", null, null);
            Sys(l, "datetime", "日期和时间", "date time 时间 日期 时区 shijian sj", "\uE775", blue, "ms-settings:dateandtime", null, null);
            Sys(l, "about", "关于本机", "about system info 配置 版本 guanyu gy", "\uE946", slate, "ms-settings:about", null, null);
            Sys(l, "notify", "通知设置", "notifications 通知 tongzhi tz", "\uE7E7", blue, "ms-settings:notifications", null, null);
            // 工具
            Sys(l, "taskmgr", "任务管理器", "task manager taskmgr 进程 结束任务 renwuguanliqi rwglq", "\uE9D9", teal, "taskmgr", null, null);
            Sys(l, "control", "控制面板", "control panel 控制面板 kongzhimianban kzmb", "\uE9E9", slate, "control", null, null);
            Sys(l, "devmgmt", "设备管理器", "device manager devmgmt 驱动 shebeiguanliqi sbglq", "\uE772", slate, "devmgmt.msc", null, null);
            Sys(l, "diskmgmt", "磁盘管理", "disk management diskmgmt 分区 cipanguanli cpgl", "\uEDA2", slate, "diskmgmt.msc", null, null);
            Sys(l, "services", "服务", "services.msc 服务 fuwu fw", "\uE9F3", slate, "services.msc", null, null);
            Sys(l, "eventvwr", "事件查看器", "event viewer eventvwr 日志 shijianchakanqi", "\uE81C", slate, "eventvwr.msc", null, null);
            Sys(l, "compmgmt", "计算机管理", "computer management compmgmt jisuanjiguanli", "\uE7F8", slate, "compmgmt.msc", null, null);
            Sys(l, "regedit", "注册表编辑器", "registry regedit 注册表 zhuceibiao zcb", "\uE8A5", slate, "regedit", null, null);
            Sys(l, "msinfo", "系统信息", "msinfo32 system information 硬件 xitongxinxi", "\uE946", slate, "msinfo32", null, null);
            Sys(l, "resmon", "资源监视器", "resource monitor resmon 性能 cpu 内存 ziyuan", "\uE9D9", teal, "resmon", null, null);
            Sys(l, "cmd", "命令提示符", "cmd command prompt 命令行 mingling", "\uE756", slate, "cmd.exe", null, null);
            Sys(l, "powershell", "PowerShell", "powershell ps 终端 terminal", "\uE756", slate, "powershell.exe", null, null);
            Sys(l, "ncpa", "网络连接", "network connections ncpa 网卡 适配器 wangluolianjie", "\uE839", teal, "ncpa.cpl", null, null);
            Sys(l, "appwiz", "程序和功能", "programs and features appwiz 卸载程序 chengxuhegongneng", "\uE71D", slate, "appwiz.cpl", null, null);
            Sys(l, "envvars", "环境变量", "environment variables path 环境变量 huanjingbianliang hjbl", "\uE713", slate, "rundll32.exe", "sysdm.cpl,EditEnvironmentVariables", null);
            Sys(l, "firewall", "Windows 防火墙", "firewall 防火墙 fanghuoqiang fhq", "\uE83D", orange, "firewall.cpl", null, null);
            Sys(l, "cleanmgr", "磁盘清理", "disk cleanup cleanmgr 清理垃圾 laji qingli", "\uE74D", teal, "cleanmgr", null, null);
            Sys(l, "snip", "截图", "snipping screenshot screenclip 截屏 jietu jt", "\uE722", teal, "ms-screenclip:", null, null);
            Sys(l, "recycle", "回收站", "recycle bin 回收站 huishouzhan hsz", "\uE74D", slate, "explorer.exe", "shell:RecycleBinFolder", null);
            Sys(l, "thispc", "此电脑", "this pc computer my computer 我的电脑 cidiannao cdn", "\uE7F8", slate, "explorer.exe", "shell:MyComputerFolder", null);
            _sys = l;
            return l;
        }

        private static void Sys(List<AppEntry> l, string id, string name, string keys, string glyph, Color tint, string cmd, string args, string confirm)
        {
            AppEntry e = new AppEntry();
            e.Path = "sys:" + id;
            e.Name = name;
            e.Keys = keys;
            e.Glyph = glyph;
            e.Tint = tint;
            e.Cmd = cmd;
            e.Args = args;
            e.Confirm = confirm;
            e.Kind = Kind.Sys;
            e.Created = DateTime.MinValue;
            l.Add(e);
        }

        public static bool SysMatch(AppEntry e, string q)
        {
            if (e.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return e.Keys != null && e.Keys.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static Bitmap SysIcon(string path, int size)
        {
            AppEntry e = null;
            List<AppEntry> l = SysEntries();
            for (int i = 0; i < l.Count; i++) if (l[i].Path == path) { e = l[i]; break; }
            if (e == null) return null;
            if (_glyphFont == null)
            {
                _glyphFont = "Segoe MDL2 Assets";
                try
                {
                    using (System.Drawing.Text.InstalledFontCollection fc = new System.Drawing.Text.InstalledFontCollection())
                        foreach (FontFamily f in fc.Families) if (f.Name == "Segoe Fluent Icons") { _glyphFont = f.Name; break; }
                }
                catch { }
            }
            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                RectangleF r = new RectangleF(size * 0.04f, size * 0.04f, size * 0.92f, size * 0.92f);
                Color top = Color.FromArgb(Math.Min(255, e.Tint.R + 46), Math.Min(255, e.Tint.G + 46), Math.Min(255, e.Tint.B + 46));
                Color bot = Color.FromArgb(Math.Max(0, e.Tint.R - 36), Math.Max(0, e.Tint.G - 36), Math.Max(0, e.Tint.B - 36));
                using (GraphicsPath gp = Gfx.Round(r.X, r.Y, r.Width, r.Height, size * 0.23f))
                using (LinearGradientBrush lb = new LinearGradientBrush(r, top, bot, 90f))
                    g.FillPath(lb, gp);
                using (Font f = new Font(_glyphFont, size * 0.46f, FontStyle.Regular, GraphicsUnit.Pixel))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString(e.Glyph, f, Brushes.White, new RectangleF(0, size * 0.02f, size, size), sf);
                }
            }
            return bmp;
        }

        public static void Open(AppEntry entry)
        {
            if (string.Equals(entry.Path, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase))
            {
                if (SelfOpen != null) SelfOpen();
                return;
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                if (entry.IsSys)
                {
                    if (entry.Cmd == "@lock") { LockWorkStation(); return; }
                    if (entry.Cmd == "@sleep") { SetSuspendState(false, true, false); return; }
                    psi.FileName = entry.Cmd;
                    if (!string.IsNullOrEmpty(entry.Args)) psi.Arguments = entry.Args;
                    if (entry.Cmd == "shutdown.exe") { psi.CreateNoWindow = true; psi.WindowStyle = ProcessWindowStyle.Hidden; }
                }
                else psi.FileName = entry.Path;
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
