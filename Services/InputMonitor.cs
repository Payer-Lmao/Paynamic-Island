using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace Paynamic.Services;

/// <summary>
/// Mendeteksi Ctrl+C / Ctrl+V / Ctrl+X, PrintScreen, dan Win+Shift+S.
/// Hook berjalan di thread sendiri supaya UI yang sibuk tidak pernah membuat input sistem lag.
/// Mouse sengaja tidak di-hook: hook mouse global dilewati setiap gerakan kursor (sampai 1000 kali per detik)
/// dan bisa membuat kursor tersendat. Klik dihitung RobotService lewat GetAsyncKeyState.
/// PRIVASI: hanya kombinasi tombol di atas yang dikenali. Isi ketikan TIDAK dibaca atau disimpan.
/// </summary>
internal sealed class InputMonitor : IDisposable
{
    public event Action? CopyPressed, PastePressed, ScreenshotPressed;

    readonly Dispatcher _ui;
    Thread? _thread;
    Dispatcher? _hookDispatcher;
    nint _kb;
    HookProc? _kbProc;
    bool _ctrl, _shift, _win, _alt;
    long _lastCopy, _lastPaste, _lastShot;

    public InputMonitor(Dispatcher ui) { _ui = ui; }

    public void Start()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "Paynamic.Input" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    void Run()
    {
        try
        {
            _hookDispatcher = Dispatcher.CurrentDispatcher;
            _kbProc = KeyboardProc;
            var mod = Native.GetModuleHandle(Process.GetCurrentProcess().MainModule?.ModuleName);
            _kb = Native.SetWindowsHookEx(13, _kbProc, mod, 0);   // WH_KEYBOARD_LL
            Dispatcher.Run();
        }
        catch (Exception ex) { Log.Write(ex); }
        finally
        {
            if (_kb != 0) Native.UnhookWindowsHookEx(_kb);
        }
    }

    void Post(Action? a)
    {
        if (a == null) return;
        _ui.InvokeAsync(() => a());
    }

    nint KeyboardProc(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0)
        {
            int msg = (int)wParam;
            int vk = Marshal.ReadInt32(lParam);
            bool down = msg == 0x100 || msg == 0x104;
            bool up = msg == 0x101 || msg == 0x105;

            if (down || up)
            {
                bool state = down;
                switch (vk)
                {
                    case 0x11: case 0xA2: case 0xA3: _ctrl = state; break;
                    case 0x10: case 0xA0: case 0xA1: _shift = state; break;
                    case 0x5B: case 0x5C: _win = state; break;
                    case 0x12: case 0xA4: case 0xA5: _alt = state; break;
                }
            }

            if (down)
            {
                long now = Environment.TickCount64;
                if (_ctrl && !_alt)
                {
                    if ((vk == 0x43 || vk == 0x58) && now - _lastCopy > 350) { _lastCopy = now; Post(CopyPressed); }
                    else if (vk == 0x56 && now - _lastPaste > 350) { _lastPaste = now; Post(PastePressed); }
                }
                bool shot = vk == 0x2C || (vk == 0x53 && _win && _shift);
                if (shot && now - _lastShot > 600) { _lastShot = now; Post(ScreenshotPressed); }
            }
        }
        return Native.CallNextHookEx(_kb, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        try { _hookDispatcher?.BeginInvokeShutdown(DispatcherPriority.Normal); } catch { }
    }
}
