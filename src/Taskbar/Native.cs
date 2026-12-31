using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TaskbarPlayer
{
    static class Native
    {
        public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
        public delegate bool MonitorEnumProc(IntPtr hMon, IntPtr hdc, ref RectI rect, IntPtr data);

        [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int cbSize; public RectI rcMonitor; public RectI rcWork; public uint dwFlags; }
        [StructLayout(LayoutKind.Sequential)] public struct WINDOWPOS { public IntPtr hwnd, hwndInsertAfter; public int x, y, cx, cy; public uint flags; }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential)] struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }
        [StructLayout(LayoutKind.Sequential)] struct BITMAPINFO { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant; public uint biColors; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RectI r);
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
        [DllImport("user32.dll")] public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern IntPtr GetTopWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        public delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW")] public static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        public const int WH_CBT = 5, HCBT_ACTIVATE = 5;
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int cb);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int cb);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr bc, [MarshalAs(UnmanagedType.LPStruct)] Guid iid, out IShellItem item);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr bc, [MarshalAs(UnmanagedType.LPStruct)] Guid iid, out IShellItemImageFactory item);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern uint ExtractIconEx(string file, int index, out IntPtr large, IntPtr small, uint count);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        [DllImport("gdi32.dll", EntryPoint = "GetObjectW")] static extern int GetObject(IntPtr h, int cb, out BITMAP bm);
        [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc, IntPtr hbm, uint start, uint lines, byte[] bits, ref BITMAPINFO bi, uint usage);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder path, ref int size);

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr bc, ref Guid bhid, ref Guid iid, out IntPtr v);
            void GetParent(out IShellItem i);
            void GetDisplayName(uint sigdn, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(SIZE size, uint flags, out IntPtr hbm);
        }

        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool AddClipboardFormatListener(IntPtr h);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool RemoveClipboardFormatListener(IntPtr h);

        public const int GWL_EXSTYLE = -20, WM_WINDOWPOSCHANGING = 0x46, WM_CLIPBOARDUPDATE = 0x031D;
        public const long WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10, SWP_ASYNC = 0x4000, SWP_NOOWNERZORDER = 0x200;
        public static readonly IntPtr TOPMOST = new IntPtr(-1);

        public static string ClassOf(IntPtr h)
        {
            var sb = new StringBuilder(128); GetClassName(h, sb, sb.Capacity); return sb.ToString();
        }

        public static uint PidOf(IntPtr h) { uint pid; GetWindowThreadProcessId(h, out pid); return pid; }

        public static bool IsCloaked(IntPtr h)
        {
            int v; return DwmGetWindowAttribute(h, 14, out v, 4) == 0 && v != 0;
        }

        /// <summary>Display name of an installed app, or null.</summary>
        public static string AppName(string aumid)
        {
            try
            {
                IShellItem item; string name;
                SHCreateItemFromParsingName("shell:AppsFolder\\" + aumid, IntPtr.Zero, typeof(IShellItem).GUID, out item);
                try { item.GetDisplayName(0, out name); } finally { Marshal.ReleaseComObject(item); }
                return name;
            }
            catch { return null; }
        }

        /// <summary>Frozen 64 px app icon with alpha kept, from AppsFolder AUMID or running exe's main module; never throws.</summary>
        public static BitmapSource AppIcon(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            try
            {
                BitmapSource bmp = ShellIcon("shell:AppsFolder\\" + id, 64);
                if (bmp != null) return bmp;
                if (MediaService.BrowserOf(id) != null) return ShellIcon("shell:AppsFolder\\" + MediaService.BrowserOf(id), 64);
                if (id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    string exe = File.Exists(id) ? id : RunningExePath(Path.GetFileNameWithoutExtension(id));
                    if (!string.IsNullOrEmpty(exe))
                    {
                        bmp = ShellIcon(exe, 64);
                        if (bmp != null) return bmp;
                        return ExeIcon(exe);
                    }
                }
            }
            catch { }
            return null;
        }

        static BitmapSource ShellIcon(string path, int px)
        {
            IShellItemImageFactory factory = null;
            IntPtr hbm = IntPtr.Zero;
            try
            {
                if (SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out factory) != 0 || factory == null) return null;
                if (factory.GetImage(new SIZE { cx = px, cy = px }, 0x04, out hbm) != 0 || hbm == IntPtr.Zero) return null; // SIIGBF_ICONONLY
                return BitmapFromHBitmap(hbm);
            }
            catch { return null; }
            finally
            {
                if (hbm != IntPtr.Zero) DeleteObject(hbm);
                if (factory != null) Marshal.ReleaseComObject(factory);
            }
        }

        // CreateBitmapSourceFromHBitmap strips alpha to Bgr32, so read the 32-bit DIB bits directly
        static BitmapSource BitmapFromHBitmap(IntPtr hbm)
        {
            BITMAP bm;
            if (GetObject(hbm, Marshal.SizeOf(typeof(BITMAP)), out bm) == 0 || bm.bmWidth <= 0 || bm.bmHeight <= 0) return null;
            int w = bm.bmWidth, h = bm.bmHeight, stride = w * 4;
            var bi = new BITMAPINFO { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32, biCompression = 0 };
            byte[] px = new byte[stride * h];
            IntPtr dc = GetDC(IntPtr.Zero);
            try { if (GetDIBits(dc, hbm, 0, (uint)h, px, ref bi, 0) == 0) return null; }
            finally { ReleaseDC(IntPtr.Zero, dc); }
            bool anyAlpha = false, premul = true;
            for (int i = 0; i < px.Length; i += 4)
            {
                byte a = px[i + 3];
                if (a != 0) anyAlpha = true;
                if (px[i] > a || px[i + 1] > a || px[i + 2] > a) premul = false;
            }
            PixelFormat fmt = !anyAlpha ? PixelFormats.Bgr32 : (premul ? PixelFormats.Pbgra32 : PixelFormats.Bgra32);
            BitmapSource src = BitmapSource.Create(w, h, 96, 96, fmt, null, px, stride);
            src.Freeze();
            return src;
        }

        static BitmapSource ExeIcon(string exe)
        {
            IntPtr hIcon = IntPtr.Zero;
            try
            {
                if (ExtractIconEx(exe, 0, out hIcon, IntPtr.Zero, 1) == 0 || hIcon == IntPtr.Zero) return null;
                BitmapSource src = Imaging.CreateBitmapSourceFromHIcon(hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                return src;
            }
            catch { return null; }
            finally { if (hIcon != IntPtr.Zero) DestroyIcon(hIcon); }
        }

        static string RunningExePath(string procName)
        {
            if (string.IsNullOrEmpty(procName)) return null;
            Process[] list = null;
            try
            {
                list = Process.GetProcessesByName(procName);
                foreach (Process p in list)
                {
                    IntPtr h = OpenProcess(0x1000, false, p.Id);        // PROCESS_QUERY_LIMITED_INFORMATION works without VM_READ
                    if (h != IntPtr.Zero)
                    {
                        try
                        {
                            var sb = new StringBuilder(1024); int len = sb.Capacity;
                            if (QueryFullProcessImageName(h, 0, sb, ref len) && len > 0) return sb.ToString();
                        }
                        finally { CloseHandle(h); }
                    }
                    try { return p.MainModule.FileName; }
                    catch { }
                }
            }
            catch { }
            finally
            {
                if (list != null) foreach (Process p in list) p.Dispose();
            }
            return null;
        }
    }
}
