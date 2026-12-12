using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace JiuguiPet;

internal static class NativeMethods
{
    public const int WS_EX_LAYERED = 0x00080000;
    public const int WS_EX_TRANSPARENT = 0x00000020;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_TOPMOST = 0x00000008;
    public const int WS_EX_NOACTIVATE = 0x08000000;

    public const int GWL_EXSTYLE = -20;
    public const int ULW_ALPHA = 0x02;
    public const byte AC_SRC_OVER = 0x00;
    public const byte AC_SRC_ALPHA = 0x01;

    public const int SW_SHOWNOACTIVATE = 4;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_FRAMECHANGED = 0x0020;
    public static readonly IntPtr HWND_TOPMOST = new(-1);

    public const uint SND_ASYNC = 0x0001;
    public const uint SND_NODEFAULT = 0x0002;
    public const uint SND_MEMORY = 0x0004;

    private const uint BI_RGB = 0;
    private const uint DIB_RGB_COLORS = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
        public BITMAPINFOHEADER bmiHeader;
    }

    [DllImport("winmm.dll", SetLastError = true)]
    public static extern bool PlaySound(IntPtr pszSound, IntPtr hmod, uint fdwSound);

    [DllImport("winmm.dll")]
    public static extern uint timeBeginPeriod(uint uPeriod);

    [DllImport("winmm.dll")]
    public static extern uint timeEndPeriod(uint uPeriod);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateDIBSection(
        IntPtr hdc, ref BITMAPINFO pbmi, uint usage, out IntPtr ppvBits, IntPtr hSection, uint offset);

    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    private const int DWMWA_CLOAKED = 14;

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
        public POINT(int x, int y) { X = x; Y = y; }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SIZE
    {
        public int CX;
        public int CY;
        public SIZE(int cx, int cy) { CX = cx; CY = cy; }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct BLENDFUNCTION
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public int Width => Right - Left;
        public int Height => Bottom - Top;
        public Rectangle ToRectangle() => Rectangle.FromLTRB(Left, Top, Right, Bottom);
    }

    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UpdateLayeredWindow(
        IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
        IntPtr hdcSrc, ref POINT pptSrc, uint crKey, ref BLENDFUNCTION pblend, uint dwFlags);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UpdateLayeredWindow(
        IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, IntPtr psize,
        IntPtr hdcSrc, IntPtr pptSrc, uint crKey, IntPtr pblend, uint dwFlags);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("gdi32.dll", SetLastError = true)]
    public static extern IntPtr CreateCompatibleDC(IntPtr hDC);

    [DllImport("gdi32.dll", SetLastError = true)]
    public static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    public static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

    [DllImport("gdi32.dll", SetLastError = true)]
    public static extern bool DeleteObject(IntPtr hObject);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    public static long GetExStyle(IntPtr hWnd) => GetWindowLongPtr64(hWnd, GWL_EXSTYLE).ToInt64();
    public static void SetExStyle(IntPtr hWnd, long style) => SetWindowLongPtr64(hWnd, GWL_EXSTYLE, new IntPtr(style));

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    public static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool IsZoomed(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

    private static readonly uint CurrentPid = (uint)Environment.ProcessId;
    private static readonly HashSet<string> ShellClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
        "Windows.UI.Core.CoreWindow", "DV2ControlHost", "MultitaskingViewFrame"
    };

    public static string GetClassName(IntPtr hWnd)
    {
        var sb = new StringBuilder(128);
        return GetClassNameW(hWnd, sb, sb.Capacity) > 0 ? sb.ToString() : string.Empty;
    }

    public static bool IsWindowCloaked(IntPtr hWnd)
    {
        return DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0;
    }

    public static bool TryGetVisibleWindowBounds(IntPtr hWnd, out Rectangle rect)
    {
        rect = Rectangle.Empty;
        if (DwmGetWindowAttribute(hWnd, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT dwmRect, Marshal.SizeOf<RECT>()) == 0
            && dwmRect.Width > 0 && dwmRect.Height > 0)
        {
            rect = dwmRect.ToRectangle();
            return true;
        }
        if (GetWindowRect(hWnd, out RECT raw) && raw.Width > 0 && raw.Height > 0)
        {
            rect = raw.ToRectangle();
            return true;
        }
        return false;
    }

    public static bool IsForegroundFullscreen()
    {
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero) return false;
        GetWindowThreadProcessId(fg, out uint pid);
        if (pid == CurrentPid) return false;
        if (!IsWindowVisible(fg) || IsIconic(fg)) return false;

        string cls = GetClassName(fg);
        if (ShellClasses.Contains(cls)) return false;

        if (!GetWindowRect(fg, out RECT r)) return false;
        Rectangle wRect = r.ToRectangle();
        if (wRect.Width <= 0 || wRect.Height <= 0) return false;

        Screen scr = Screen.FromHandle(fg);
        Rectangle b = scr.Bounds;
        return wRect.Left <= b.Left + 2
            && wRect.Top <= b.Top + 2
            && wRect.Right >= b.Right - 2
            && wRect.Bottom >= b.Bottom - 2;
    }

    /// <summary>
    /// Find the topmost regular non-maximized desktop window whose top edge lies close to
    /// the pet's feet when dropped, so she can perch and patrol along that window's titlebar.
    /// </summary>
    public static bool TryFindPerchWindow(int petCenterX, int petBottomY, int toleranceY, out IntPtr foundHwnd, out Rectangle foundBounds)
    {
        IntPtr best = IntPtr.Zero;
        Rectangle bestRect = Rectangle.Empty;

        EnumWindows((hWnd, _) =>
        {
            if (!IsWindowVisible(hWnd) || IsIconic(hWnd) || IsZoomed(hWnd)) return true;
            GetWindowThreadProcessId(hWnd, out uint pid);
            if (pid == CurrentPid) return true;
            if (IsWindowCloaked(hWnd)) return true;

            long ex = GetExStyle(hWnd);
            if ((ex & WS_EX_TOOLWINDOW) != 0) return true;
            if (ShellClasses.Contains(GetClassName(hWnd))) return true;

            if (!TryGetVisibleWindowBounds(hWnd, out Rectangle r)) return true;
            if (r.Width < 180 || r.Height < 100) return true;

            // Only perch if top edge has room above it on its monitor
            Screen scr = Screen.FromRectangle(r);
            if (r.Top < scr.WorkingArea.Top + 60) return true;

            if (petCenterX >= r.Left + 24 && petCenterX <= r.Right - 24
                && Math.Abs(petBottomY - r.Top) <= toleranceY)
            {
                best = hWnd;
                bestRect = r;
                return false; // Stop at first (topmost Z-order) match
            }
            return true;
        }, IntPtr.Zero);

        foundHwnd = best;
        foundBounds = bestRect;
        return best != IntPtr.Zero;
    }

    /// <summary>
    /// Persistent 32-bit premultiplied BGRA DIBSection surface for UpdateLayeredWindow.
    /// Eliminates per-frame GetHbitmap() / DeleteObject() allocations for 120Hz+ drag smoothness.
    /// </summary>
    internal sealed class LayeredSurface : IDisposable
    {
        public int Width { get; }
        public int Height { get; }
        public Bitmap CanvasBitmap { get; }
        private readonly IntPtr _memDc;
        private readonly IntPtr _hDib;
        private readonly IntPtr _oldObj;
        private bool _disposed;

        public LayeredSurface(int width, int height)
        {
            Width = width;
            Height = height;

            IntPtr screenDc = GetDC(IntPtr.Zero);
            try
            {
                _memDc = CreateCompatibleDC(screenDc);
                var bmi = new BITMAPINFO
                {
                    bmiHeader = new BITMAPINFOHEADER
                    {
                        biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                        biWidth = width,
                        biHeight = -height, // Top-down DIB matches GDI+ Bitmap row order
                        biPlanes = 1,
                        biBitCount = 32,
                        biCompression = BI_RGB
                    }
                };
                _hDib = CreateDIBSection(screenDc, ref bmi, DIB_RGB_COLORS, out IntPtr bitsPtr, IntPtr.Zero, 0);
                if (_hDib == IntPtr.Zero || bitsPtr == IntPtr.Zero)
                    throw new InvalidOperationException("CreateDIBSection failed.");

                _oldObj = SelectObject(_memDc, _hDib);
                CanvasBitmap = new Bitmap(width, height, width * 4, System.Drawing.Imaging.PixelFormat.Format32bppPArgb, bitsPtr);
            }
            finally
            {
                if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        public void Present(IntPtr hwnd, Point screenPos, byte opacity)
        {
            if (_disposed) return;
            IntPtr screenDc = GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero) return;
            try
            {
                var size = new SIZE(Width, Height);
                var ptSrc = new POINT(0, 0);
                var ptDst = new POINT(screenPos.X, screenPos.Y);
                var blend = new BLENDFUNCTION
                {
                    BlendOp = AC_SRC_OVER,
                    BlendFlags = 0,
                    SourceConstantAlpha = opacity,
                    AlphaFormat = AC_SRC_ALPHA
                };
                UpdateLayeredWindow(hwnd, screenDc, ref ptDst, ref size, _memDc, ref ptSrc, 0, ref blend, ULW_ALPHA);
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        public void MoveOnly(IntPtr hwnd, Point screenPos)
        {
            if (_disposed) return;
            var ptDst = new POINT(screenPos.X, screenPos.Y);
            UpdateLayeredWindow(hwnd, IntPtr.Zero, ref ptDst, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero, 0);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            CanvasBitmap.Dispose();
            if (_oldObj != IntPtr.Zero) SelectObject(_memDc, _oldObj);
            if (_hDib != IntPtr.Zero) DeleteObject(_hDib);
            if (_memDc != IntPtr.Zero) DeleteDC(_memDc);
        }
    }
}
