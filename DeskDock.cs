using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DeskDock
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            try
            {
                Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new DockForm());
            }
            catch (Exception ex)
            {
                string log = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskDock", "error.log");
                File.WriteAllText(log, ex.ToString());
            }
        }
    }

    internal sealed class AppEntry
    {
        public string Name;
        public string Path;
        public bool IsFolder;
    }

    internal static class Wallpaper
    {
        private static Bitmap _bmp;

        public static Bitmap Picture
        {
            get
            {
                if (_bmp != null) return _bmp;
                string path = Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop", "Wallpaper", "") as string;
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
                }
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                try
                {
                    using (FileStream fs = File.OpenRead(path))
                    using (Image src = Image.FromStream(fs))
                    {
                        _bmp = new Bitmap(src);
                    }
                }
                catch { }
                return _bmp;
            }
        }

        public static void DrawCover(Graphics g, Rectangle dest)
        {
            Bitmap bmp = Picture;
            if (bmp == null)
            {
                g.Clear(Color.FromArgb(36, 48, 64));
                return;
            }
            float scale = Math.Max(dest.Width / (float)bmp.Width, dest.Height / (float)bmp.Height);
            int w = Math.Max(1, (int)(bmp.Width * scale));
            int h = Math.Max(1, (int)(bmp.Height * scale));
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(bmp, new Rectangle(dest.X + (dest.Width - w) / 2, dest.Y + (dest.Height - h) / 2, w, h));
        }
    }

    internal sealed class IconButton : Control
    {
        public Image Icon;
        public bool Grid;
        public bool Selected;

        public IconButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            BackColor = Color.FromArgb(32, 36, 46);
            Size = new Size(52, 52);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            if (Grid)
            {
                int s = 6;
                int gap = 4;
                int ox = (Width - (s * 3 + gap * 2)) / 2;
                int oy = (Height - (s * 3 + gap * 2)) / 2;
                using (SolidBrush br = new SolidBrush(Color.FromArgb(220, 226, 234)))
                {
                    for (int y = 0; y < 3; y++)
                        for (int x = 0; x < 3; x++)
                            e.Graphics.FillEllipse(br, ox + x * (s + gap), oy + y * (s + gap), s, s);
                }
            }
            else if (Icon != null)
            {
                if (Selected)
                {
                    using (SolidBrush hi = new SolidBrush(Color.FromArgb(90, 255, 255, 255)))
                        e.Graphics.FillEllipse(hi, 2, 2, Width - 4, Height - 4);
                }
                int inset = 6;
                Rectangle box = new Rectangle(inset, inset, Width - inset * 2, Height - inset * 2);
                e.Graphics.SetClip(box);
                e.Graphics.DrawImage(Icon, box);
            }
        }
    }

    internal static class Native
    {
        public const int SW_HIDE = 0;
        public const int SW_SHOW = 5;
        public const uint SHGFI_ICON = 0x100;
        public const uint SHGFI_LARGEICON = 0x0;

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

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll")]
        public static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

        [DllImport("shell32.dll")]
        public static extern IntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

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

        [StructLayout(LayoutKind.Sequential)]
        public struct AccentPolicy
        {
            public int AccentState;
            public int AccentFlags;
            public int GradientColor;
            public int AnimationId;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct WindowCompositionAttributeData
        {
            public int Attribute;
            public IntPtr Data;
            public int SizeOfData;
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

        public static Bitmap LoadIcon(string path, int size)
        {
            IntPtr hIcon = ExtractPlainIcon(path, size);
            if (hIcon == IntPtr.Zero) return null;
            try
            {
                using (Icon icon = Icon.FromHandle(hIcon))
                using (Bitmap raw = icon.ToBitmap())
                {
                    Bitmap bmp = new Bitmap(size, size);
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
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
                if (string.IsNullOrEmpty(iconFile)) iconFile = target;
                if (string.IsNullOrEmpty(iconFile)) iconFile = path;
            }
            if (!string.IsNullOrEmpty(iconFile) && !iconFile.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                IntPtr large;
                IntPtr small;
                uint packed = (uint)(size & 0xFFFF) | ((uint)(size & 0xFFFF) << 16);
                int hr = SHDefExtractIcon(iconFile, iconIndex, 0, out large, out small, packed);
                if (small != IntPtr.Zero && small != large) DestroyIcon(small);
                if (hr == 0 && large != IntPtr.Zero) return large;
                if (large != IntPtr.Zero) DestroyIcon(large);
            }
            SHFILEINFO info = new SHFILEINFO();
            string query = iconFile;
            if (string.IsNullOrEmpty(query) || !File.Exists(query) && !Directory.Exists(query)) query = path;
            IntPtr result = SHGetFileInfo(query, 0, ref info, (uint)Marshal.SizeOf(info), SHGFI_ICON | SHGFI_LARGEICON);
            if (result == IntPtr.Zero) return IntPtr.Zero;
            return info.hIcon;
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

        public static void EnableBackdrop(IntPtr hwnd)
        {
            try
            {
                int backdrop = 3;
                DwmSetWindowAttribute(hwnd, 38, ref backdrop, 4);
                int dark = 1;
                DwmSetWindowAttribute(hwnd, 20, ref dark, 4);
                AccentPolicy accent = new AccentPolicy();
                accent.AccentState = 2;
                accent.GradientColor = unchecked((int)0x33000000);
                int size = Marshal.SizeOf(accent);
                IntPtr ptr = Marshal.AllocHGlobal(size);
                Marshal.StructureToPtr(accent, ptr, false);
                WindowCompositionAttributeData data = new WindowCompositionAttributeData();
                data.Attribute = 19;
                data.Data = ptr;
                data.SizeOfData = size;
                SetWindowCompositionAttribute(hwnd, ref data);
                Marshal.FreeHGlobal(ptr);
            }
            catch { }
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

        public static void Round(Form form, int radius)
        {
            int pref = 2;
            DwmSetWindowAttribute(form.Handle, 33, ref pref, 4);
        }
    }

    internal sealed class DockForm : Form
    {
        private readonly string _dir;
        private readonly string _pinFile;
        private readonly List<AppEntry> _pins = new List<AppEntry>();
        private readonly Panel _row = new Panel();
        private readonly List<FileSystemWatcher> _watchers = new List<FileSystemWatcher>();
        private LaunchpadForm _pad;

        public DockForm()
        {
            _dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskDock");
            _pinFile = Path.Combine(_dir, "pins.txt");
            Directory.CreateDirectory(_dir);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(32, 36, 46);
            Font = new Font("Microsoft YaHei UI", 9f);
            AutoSize = false;
            _row.BackColor = Color.FromArgb(32, 36, 46);
            _row.Margin = new Padding(0);
            _row.Padding = new Padding(0);
            Controls.Add(_row);
            LoadPins();
            Build();
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("显示桌面图标", null, delegate { Native.SetDesktopIconsVisible(true); });
            menu.Items.Add("隐藏桌面图标", null, delegate { Native.SetDesktopIconsVisible(false); });
            menu.Items.Add("隐藏任务栏", null, delegate { Native.SetTaskbarAutoHide(true); PlaceDockSoon(); });
            menu.Items.Add("显示任务栏", null, delegate { Native.SetTaskbarAutoHide(false); PlaceDockSoon(); });
            menu.Items.Add("刷新", null, delegate { LoadPins(); Build(); PlaceDock(); if (_pad != null && !_pad.IsDisposed) _pad.Reload(Catalog.Scan()); });
            WatchDesktop();
            menu.Items.Add("退出程序坞", null, delegate { Close(); });
            ContextMenuStrip = menu;
            _row.ContextMenuStrip = menu;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.Round(this, Height / 2);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Color.FromArgb(32, 36, 46));
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Native.SetDesktopIconsVisible(false);
            Native.SetTaskbarAutoHide(true);
            PlaceDockSoon();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            Native.SetDesktopIconsVisible(true);
            Native.SetTaskbarAutoHide(false);
            base.OnFormClosed(e);
        }

        private void PlaceDockSoon()
        {
            Timer timer = new Timer();
            timer.Interval = 250;
            timer.Tick += delegate { timer.Stop(); timer.Dispose(); PlaceDock(); };
            timer.Start();
        }

        private void WatchDesktop()
        {
            WatchOne(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            WatchOne(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory));
            WatchOne(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
        }

        private void WatchOne(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return;
            FileSystemWatcher watcher = new FileSystemWatcher(path);
            watcher.IncludeSubdirectories = false;
            watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName;
            FileSystemEventHandler onChange = delegate
            {
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (_pad != null && !_pad.IsDisposed) _pad.Reload(Catalog.Scan());
                    });
                }
                catch { }
            };
            watcher.Created += onChange;
            watcher.Deleted += onChange;
            watcher.Renamed += delegate(object sender, RenamedEventArgs e) { onChange(sender, e); };
            watcher.EnableRaisingEvents = true;
            _watchers.Add(watcher);
        }

        private void PlaceDock()
        {
            Rectangle screen = Screen.PrimaryScreen.Bounds;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int maxW = wa.Width - 48;
            if (Width > maxW && maxW > 80)
            {
                int count = Math.Max(1, _row.Controls.Count);
                int icon = Math.Max(36, (maxW - 28) / count - 8);
                for (int i = 0; i < _row.Controls.Count; i++)
                {
                    _row.Controls[i].Size = new Size(icon, icon);
                }
                LayoutRow();
            }
            int left = wa.Left + (wa.Width - Width) / 2;
            if (left < screen.Left + 16) left = screen.Left + 16;
            if (left + Width > screen.Right - 16) left = screen.Right - 16 - Width;
            int taskbar = screen.Bottom - wa.Bottom;
            if (taskbar < 0) taskbar = 0;
            int margin = taskbar < 8 ? 12 : 16;
            int top = screen.Bottom - taskbar - Height - margin;
            if (top + Height > screen.Bottom - 8) top = screen.Bottom - Height - 8;
            if (top < screen.Top + 8) top = screen.Top + 8;
            Bounds = new Rectangle(left, top, Width, Height);
            Native.Round(this, Height / 2);
        }

        private void LayoutRow()
        {
            int count = Math.Max(1, _row.Controls.Count);
            int icon = _row.Controls.Count > 0 ? _row.Controls[0].Height : 48;
            int gap = 18;
            int padX = 22;
            int padY = 12;
            int rowW = count * icon + (count - 1) * gap;
            int w = padX * 2 + rowW;
            int h = padY * 2 + icon;
            ClientSize = new Size(w, h);
            _row.SetBounds(padX, padY, rowW, icon);
            int x = 0;
            for (int i = 0; i < _row.Controls.Count; i++)
            {
                Control c = _row.Controls[i];
                c.SetBounds(x, 0, icon, icon);
                x += icon + gap;
            }
        }

        private void LoadPins()
        {
            _pins.Clear();
            List<AppEntry> all = Catalog.Scan();
            if (File.Exists(_pinFile))
            {
                string[] lines = File.ReadAllLines(_pinFile);
                for (int i = 0; i < lines.Length; i++)
                {
                    string path = lines[i].Trim();
                    if (path.Length == 0 || !File.Exists(path) && !Directory.Exists(path)) continue;
                    AppEntry found = null;
                    for (int j = 0; j < all.Count; j++)
                    {
                        if (string.Equals(all[j].Path, path, StringComparison.OrdinalIgnoreCase)) { found = all[j]; break; }
                    }
                    if (found == null)
                    {
                        found = new AppEntry();
                        found.Path = path;
                        found.Name = Path.GetFileNameWithoutExtension(path);
                        found.IsFolder = Directory.Exists(path);
                    }
                    _pins.Add(found);
                }
                return;
            }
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
            _row.Controls.Clear();
            IconButton grid = MakeButton("全部软件", null, true);
            grid.Click += delegate { TogglePad(); };
            _row.Controls.Add(grid);
            for (int i = 0; i < _pins.Count; i++)
            {
                AppEntry entry = _pins[i];
                IconButton b = MakeButton(entry.Name, Native.LoadIcon(entry.Path, 40), false);
                b.Size = new Size(52, 52);
                b.Tag = entry;
                Point down = Point.Empty;
                bool moved = false;
                b.MouseDown += delegate(object sender, MouseEventArgs e)
                {
                    down = e.Location;
                    moved = false;
                    for (int n = 0; n < _row.Controls.Count; n++)
                    {
                        IconButton ib = _row.Controls[n] as IconButton;
                        if (ib != null) ib.Selected = ib == b;
                        if (ib != null) ib.Invalidate();
                    }
                };
                b.MouseMove += delegate(object sender, MouseEventArgs e)
                {
                    if (e.Button != MouseButtons.Left) return;
                    if (Math.Abs(e.X - down.X) + Math.Abs(e.Y - down.Y) > 8) moved = true;
                };
                b.MouseUp += delegate(object sender, MouseEventArgs e)
                {
                    if (!moved || e.Button != MouseButtons.Left) return;
                    Point screen = ((Control)sender).PointToScreen(e.Location);
                    for (int k = 0; k < _row.Controls.Count; k++)
                    {
                        Control c = _row.Controls[k];
                        if (c.Tag == null) continue;
                        if (!c.RectangleToScreen(c.ClientRectangle).Contains(screen)) continue;
                        int from = _pins.IndexOf(entry);
                        int to = _pins.IndexOf((AppEntry)c.Tag);
                        if (from >= 0 && to >= 0 && from != to)
                        {
                            AppEntry item = _pins[from];
                            _pins.RemoveAt(from);
                            _pins.Insert(to, item);
                            SavePins();
                            Build();
                            PlaceDock();
                        }
                        break;
                    }
                };
                b.MouseDoubleClick += delegate { Catalog.Open(entry); };
                ContextMenuStrip m = new ContextMenuStrip();
                m.Items.Add("从底部程序坞移出", null, delegate
                {
                    _pins.Remove(entry);
                    SavePins();
                    Build();
                    PlaceDock();
                });
                b.ContextMenuStrip = m;
                _row.Controls.Add(b);
            }
            LayoutRow();
        }

        private IconButton MakeButton(string tip, Image image, bool grid)
        {
            IconButton b = new IconButton();
            b.Grid = grid;
            b.Icon = image;
            ToolTip tt = new ToolTip();
            tt.SetToolTip(b, tip);
            return b;
        }

        private void TogglePad()
        {
            if (_pad != null && !_pad.IsDisposed)
            {
                _pad.Close();
                _pad = null;
                return;
            }
            _pad = new LaunchpadForm(Catalog.Scan(), Pin);
            _pad.FormClosed += delegate { _pad = null; };
            _pad.Show(this);
        }

        private void Pin(AppEntry entry)
        {
            for (int i = 0; i < _pins.Count; i++)
            {
                if (string.Equals(_pins[i].Path, entry.Path, StringComparison.OrdinalIgnoreCase)) return;
            }
            _pins.Add(entry);
            SavePins();
            Build();
            PlaceDock();
        }
    }

    internal sealed class Tile
    {
        public AppEntry Entry;
        public Rectangle Bounds;
        public Image Icon;
    }

    internal sealed class LaunchpadForm : Form
    {
        private readonly Action<AppEntry> _pin;
        private readonly TextBox _search = new TextBox();
        private readonly List<AppEntry> _order = new List<AppEntry>();
        private readonly List<Tile> _tiles = new List<Tile>();
        private readonly Dictionary<string, Image> _icons = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);
        private readonly string _orderFile;
        private int _scroll;
        private int _contentHeight;
        private int _selected = -1;
        private int _dragFrom = -1;
        private int _dragOver = -1;
        private Point _down;
        private bool _moved;

        private int ViewTop { get { return 76; } }
        private int ViewHeight { get { return Math.Max(80, ClientSize.Height - ViewTop - 40); } }

        public LaunchpadForm(List<AppEntry> all, Action<AppEntry> pin)
        {
            _pin = pin;
            _orderFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskDock", "order.txt");
            LoadOrder(all);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(32, 36, 46);
            Font = new Font("Microsoft YaHei UI", 9f);
            KeyPreview = true;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int w = Math.Min(1100, wa.Width - 64);
            int h = Math.Min(760, wa.Height - 100);
            if (w < 640) w = Math.Min(640, wa.Width - 24);
            if (h < 480) h = Math.Min(480, wa.Height - 24);
            Size = new Size(w, h);
            Left = wa.Left + (wa.Width - Width) / 2;
            Top = wa.Top + Math.Max(12, (wa.Height - Height) / 2 - 36);

            _search.Font = new Font("Microsoft YaHei UI", 12f);
            _search.BorderStyle = BorderStyle.None;
            _search.BackColor = Color.FromArgb(46, 52, 64);
            _search.ForeColor = Color.White;
            _search.TextChanged += delegate { _scroll = 0; LayoutTiles(); Invalidate(); };
            _search.MouseWheel += delegate(object sender, MouseEventArgs e) { ScrollBy(-e.Delta); };
            Controls.Add(_search);

            Button close = new Button();
            close.Text = "关闭";
            close.SetBounds(Width - 96, 22, 64, 34);
            close.FlatStyle = FlatStyle.Flat;
            close.FlatAppearance.BorderSize = 0;
            close.ForeColor = Color.White;
            close.BackColor = Color.FromArgb(46, 52, 64);
            close.Click += delegate { Close(); };
            Controls.Add(close);
            _search.SetBounds(28, 22, Width - 140, 32);
            LayoutTiles();
        }

        public void Reload(List<AppEntry> all)
        {
            _order.Clear();
            LoadOrder(all);
            _scroll = 0;
            LayoutTiles();
            Invalidate();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.Round(this, 28);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Color.FromArgb(32, 36, 46));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SetClip(new Rectangle(8, ViewTop, ClientSize.Width - 16, ViewHeight));
            TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;
            for (int i = 0; i < _tiles.Count; i++)
            {
                Tile tile = _tiles[i];
                if (tile.Bounds.Bottom < ViewTop || tile.Bounds.Top > ViewTop + ViewHeight) continue;
                if (i == _selected || i == _dragOver)
                {
                    using (SolidBrush hi = new SolidBrush(Color.FromArgb(70, 255, 255, 255)))
                        e.Graphics.FillEllipse(hi, tile.Bounds.X + 18, tile.Bounds.Y + 4, tile.Bounds.Width - 36, 52);
                }
                if (tile.Icon != null)
                {
                    int ix = tile.Bounds.X + (tile.Bounds.Width - tile.Icon.Width) / 2;
                    e.Graphics.DrawImage(tile.Icon, ix, tile.Bounds.Y + 8);
                }
                Rectangle text = new Rectangle(tile.Bounds.X + 2, tile.Bounds.Y + 58, tile.Bounds.Width - 4, 22);
                TextRenderer.DrawText(e.Graphics, tile.Entry.Name, Font, text, Color.White, flags);
            }
            e.Graphics.ResetClip();
            TextRenderer.DrawText(e.Graphics, "单击选中后拖动换位置，双击打开。右键固定到底部，右键底部图标可移出。", Font, new Rectangle(16, ClientSize.Height - 28, ClientSize.Width - 32, 22), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
            int maxScroll = Math.Max(0, _contentHeight - ViewHeight);
            if (maxScroll > 0)
            {
                int thumbH = Math.Max(28, ViewHeight * ViewHeight / Math.Max(ViewHeight, _contentHeight));
                int thumbY = ViewTop + (maxScroll == 0 ? 0 : _scroll * (ViewHeight - thumbH) / maxScroll);
                using (SolidBrush bar = new SolidBrush(Color.FromArgb(170, 255, 255, 255)))
                    e.Graphics.FillRectangle(bar, ClientSize.Width - 10, thumbY, 4, thumbH);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            ScrollBy(-e.Delta);
            base.OnMouseWheel(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            int hit = Hit(e.Location);
            if (e.Button == MouseButtons.Left && hit >= 0)
            {
                _dragFrom = hit;
                _down = e.Location;
                _moved = false;
            }
            else if (e.Button == MouseButtons.Right && hit >= 0)
            {
                AppEntry entry = _tiles[hit].Entry;
                ContextMenuStrip menu = new ContextMenuStrip();
                menu.Items.Add("固定到底部程序坞", null, delegate { _pin(entry); });
                menu.Show(this, e.Location);
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragFrom >= 0 && e.Button == MouseButtons.Left)
            {
                if (Math.Abs(e.X - _down.X) + Math.Abs(e.Y - _down.Y) > 6) _moved = true;
                if (_moved)
                {
                    int over = Hit(e.Location);
                    if (over != _dragOver)
                    {
                        _dragOver = over;
                        Invalidate();
                    }
                    if (e.Y > ClientSize.Height - 36) ScrollBy(24);
                    else if (e.Y < ViewTop + 8) ScrollBy(-24);
                }
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _dragFrom >= 0)
            {
                if (_moved && _dragOver >= 0 && _dragOver != _dragFrom && _search.Text.Trim().Length == 0)
                {
                    AppEntry item = _order[_dragFrom];
                    _order.RemoveAt(_dragFrom);
                    int insert = _dragOver;
                    if (insert > _dragFrom) insert--;
                    if (insert < 0) insert = 0;
                    if (insert > _order.Count) insert = _order.Count;
                    _order.Insert(insert, item);
                    SaveOrder();
                }
                else if (!_moved)
                {
                    _selected = _dragFrom;
                }
            }
            _dragFrom = -1;
            _dragOver = -1;
            _moved = false;
            LayoutTiles();
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            int hit = Hit(e.Location);
            if (e.Button == MouseButtons.Left && hit >= 0)
            {
                Catalog.Open(_tiles[hit].Entry);
                Close();
                return;
            }
            base.OnMouseDoubleClick(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) Close();
            base.OnKeyDown(e);
        }

        private void ScrollBy(int delta)
        {
            int maxScroll = Math.Max(0, _contentHeight - ViewHeight);
            int next = _scroll + delta;
            if (next < 0) next = 0;
            if (next > maxScroll) next = maxScroll;
            if (next == _scroll) return;
            _scroll = next;
            LayoutTiles();
            Invalidate();
        }

        private int Hit(Point p)
        {
            for (int i = 0; i < _tiles.Count; i++)
            {
                if (_tiles[i].Bounds.Contains(p)) return i;
            }
            return -1;
        }

        private List<AppEntry> VisibleEntries()
        {
            string q = _search.Text.Trim();
            List<AppEntry> list = new List<AppEntry>();
            for (int i = 0; i < _order.Count; i++)
            {
                if (q.Length == 0 || _order[i].Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                    list.Add(_order[i]);
            }
            return list;
        }

        private void LayoutTiles()
        {
            List<AppEntry> view = VisibleEntries();
            int cols = Math.Max(4, (ClientSize.Width - 24) / 118);
            int tileW = Math.Max(90, (ClientSize.Width - 24) / cols);
            int tileH = 86;
            _tiles.Clear();
            for (int i = 0; i < view.Count; i++)
            {
                Tile tile = new Tile();
                tile.Entry = view[i];
                Image icon;
                if (!_icons.TryGetValue(view[i].Path, out icon))
                {
                    icon = Native.LoadIcon(view[i].Path, 48);
                    _icons[view[i].Path] = icon;
                }
                tile.Icon = icon;
                int c = i % cols;
                int r = i / cols;
                tile.Bounds = new Rectangle(12 + c * tileW, ViewTop + r * tileH - _scroll, tileW, tileH);
                _tiles.Add(tile);
            }
            int rows = view.Count == 0 ? 0 : (view.Count + cols - 1) / cols;
            _contentHeight = rows * tileH;
        }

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
    }

    internal static class Catalog
    {
        public static List<AppEntry> Scan()
        {
            List<AppEntry> list = new List<AppEntry>();
            AddDesktop(list, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), false);
            AddDesktop(list, Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), false);
            string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            AddDesktop(list, downloads, true);
            list.Sort(delegate(AppEntry a, AppEntry b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
            return list;
        }

        private static void AddDesktop(List<AppEntry> list, string root, bool programsOnly)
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
                if (programsOnly && folder) continue;
                if (programsOnly && !name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    continue;
                bool seen = false;
                for (int j = 0; j < list.Count; j++)
                {
                    if (string.Equals(list[j].Path, path, StringComparison.OrdinalIgnoreCase)) { seen = true; break; }
                }
                if (seen) continue;
                AppEntry item = new AppEntry();
                item.Path = path;
                item.IsFolder = folder;
                item.Name = folder || name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".url", StringComparison.OrdinalIgnoreCase)
                    ? Path.GetFileNameWithoutExtension(name) : name;
                list.Add(item);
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
    }
}
