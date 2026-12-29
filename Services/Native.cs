using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Paynamic.Services;

internal delegate nint HookProc(int nCode, nint wParam, nint lParam);

internal static class Native
{
    const int GWL_EXSTYLE = -20;
    public const long WS_EX_TOOLWINDOW = 0x00000080L;
    public const long WS_EX_NOACTIVATE = 0x08000000L;
    public const long WS_EX_TRANSPARENT = 0x00000020L;

    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOACTIVATE = 0x0010;
    public static readonly nint HWND_TOPMOST = new(-1);

    public const uint MOD_ALT = 0x0001, MOD_CONTROL = 0x0002, MOD_NOREPEAT = 0x4000;
    public const uint VK_SPACE = 0x20;
    public const int WM_HOTKEY = 0x0312;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    static extern nint GetWindowLongPtr(nint hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    static extern nint SetWindowLongPtr(nint hWnd, int nIndex, nint dwNewLong);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DestroyIcon(nint hIcon);

    [DllImport("shell32.dll")]
    static extern int SHQueryUserNotificationState(out int state);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnregisterHotKey(nint hWnd, int id);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern nint SetWindowsHookEx(int idHook, HookProc lpfn, nint hMod, uint dwThreadId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnhookWindowsHookEx(nint hhk);

    [DllImport("user32.dll")]
    public static extern nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    public static extern nint GetModuleHandle(string? lpModuleName);

    [StructLayout(LayoutKind.Sequential)]
    struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X; public int Y; }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    public static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetForegroundWindow(nint hWnd);

    [DllImport("gdi32.dll")]
    public static extern bool DeleteObject(nint hObject);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool AddClipboardFormatListener(nint hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool RemoveClipboardFormatListener(nint hwnd);

    public const int WM_CLIPBOARDUPDATE = 0x031D;
    public const uint VK_T = 0x54, VK_S = 0x53, VK_B = 0x42;
    public const int WM_NCHITTEST = 0x0084, HTTRANSPARENT = -1;

    [DllImport("user32.dll")]
    public static extern short GetAsyncKeyState(int vKey);

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetWindowRect(nint hWnd, out RECT r);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetWindowText(nint hWnd, StringBuilder text, int max);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(nint hWnd, StringBuilder text, int max);

    /// <summary>Judul dan nama proses jendela depan (dipakai penjaga fokus, tidak disimpan).</summary>
    public static (string Title, string Process) ForegroundInfo()
    {
        try
        {
            nint h = GetForegroundWindow();
            if (h == 0) return ("", "");
            var sb = new StringBuilder(300);
            GetWindowText(h, sb, sb.Capacity);
            GetWindowThreadProcessId(h, out uint pid);
            using var p = System.Diagnostics.Process.GetProcessById((int)pid);
            return (sb.ToString(), p.ProcessName);
        }
        catch { return ("", ""); }
    }

    /// <summary>Biarkan klik menembus jendela (dipakai saat kursor ada di area bayangan, bukan di pulaunya).</summary>
    public static void SetClickThrough(nint hwnd, bool on)
    {
        long ex = (long)GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        long want = on ? ex | WS_EX_TRANSPARENT : ex & ~WS_EX_TRANSPARENT;
        if (want != ex) SetWindowLongPtr(hwnd, GWL_EXSTYLE, (nint)want);
    }

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(nint hWnd, out uint pid);

    [DllImport("user32.dll")]
    static extern nint GetKeyboardLayout(uint threadId);

    /// <summary>Kode bahasa keyboard aktif di jendela depan, mis. "ID" atau "EN".</summary>
    public static string CurrentLayout()
    {
        try
        {
            uint t = GetWindowThreadProcessId(GetForegroundWindow(), out _);
            int lang = (int)((long)GetKeyboardLayout(t) & 0xFFFF);
            return new System.Globalization.CultureInfo(lang).TwoLetterISOLanguageName.ToUpperInvariant();
        }
        catch { return ""; }
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int attrValue, int attrSize);

    /// <summary>Sembunyikan dari Alt-Tab dan jangan pernah mencuri fokus.</summary>
    public static void MakeOverlay(nint hwnd)
    {
        long ex = (long)GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, (nint)(ex | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE));
    }

    /// <summary>true = jendela tidak bisa diaktifkan (mode normal). false = boleh menerima fokus keyboard (mode Tanya AI).</summary>
    public static void SetNoActivate(nint hwnd, bool noActivate)
    {
        long ex = (long)GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        ex = noActivate ? (ex | WS_EX_NOACTIVATE) : (ex & ~WS_EX_NOACTIVATE);
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, (nint)ex);
    }

    public static void KeepOnTop(nint hwnd) =>
        SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

    public static void MoveTo(nint hwnd, int x, int y) =>
        SetWindowPos(hwnd, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);

    /// <summary>
    /// True jika jendela depan benar-benar menutupi seluruh layar tempat pulau berada (game, video F11, presentasi).
    /// Layar penuh di monitor lain tidak menyembunyikan pulau.
    /// </summary>
    public static bool IsFullscreenOn(System.Drawing.Rectangle screen, nint self)
    {
        try
        {
            nint h = GetForegroundWindow();
            if (h == 0 || h == self) return false;
            var cls = new StringBuilder(64);
            GetClassName(h, cls, cls.Capacity);
            if (cls.ToString() is "WorkerW" or "Progman" or "Shell_TrayWnd" or "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow" or "MultitaskingViewFrame") return false;
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == (uint)Environment.ProcessId) return false;
            if (!GetWindowRect(h, out var r)) return false;
            if (r.Left <= screen.Left && r.Top <= screen.Top && r.Right >= screen.Right && r.Bottom >= screen.Bottom) return true;
            // game eksklusif bisa melaporkan ukuran lain; tanyakan ke Windows
            return SHQueryUserNotificationState(out int s) == 0 && s == 3;
        }
        catch { return false; }
    }

    /// <summary>Berapa milidetik sejak input terakhir (keyboard atau mouse) di seluruh sistem. Tanpa hook.</summary>
    public static uint IdleMs()
    {
        var li = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
        if (!GetLastInputInfo(ref li)) return uint.MaxValue;
        return unchecked((uint)System.Environment.TickCount - li.dwTime);
    }

    public static void DarkTitleBar(nint hwnd)
    {
        try { int on = 1; DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int)); } catch { }
    }
}
