using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Beacon.Drive;

/// <summary>
/// BETA. Esc pressed twice within <see cref="WindowMs"/> stops Beacon Drive, whichever window has
/// focus. Installed only while a command runs. While it is installed, Esc presses typed by the
/// user are kept from the app being driven (so a first Esc can't close one of its dialogs);
/// Esc sent by software, Beacon Drive's own "key" action included, passes through untouched.
/// </summary>
internal sealed class DriveStopHook : IDisposable
{
    const int WH_KEYBOARD_LL = 13, WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, VK_ESCAPE = 0x1B;
    const uint LLKHF_INJECTED = 0x10;
    const long WindowMs = 700;

    [StructLayout(LayoutKind.Sequential)]
    struct KbdLlHookStruct { public uint VkCode, ScanCode, Flags, Time; public IntPtr ExtraInfo; }

    delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int idHook, HookProc fn, IntPtr hMod, uint threadId);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")]
    static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr GetModuleHandle(string? name);

    readonly HookProc _proc;
    readonly Action _stop;
    readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    long _lastEsc = -10_000;
    IntPtr _hook;

    /// <summary>Install on the UI thread (the hook needs its message loop).</summary>
    public DriveStopHook(Action stop)
    {
        _stop = stop;
        _proc = OnKey;
        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero) Debug.WriteLine($"Beacon Drive: Esc-Esc hook refused ({Marshal.GetLastWin32Error()}); use the Stop button.");
    }

    public bool Installed => _hook != IntPtr.Zero;

    IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            try
            {
                var info = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
                if (info.VkCode == VK_ESCAPE && (info.Flags & LLKHF_INJECTED) == 0)
                {
                    if ((int)wParam == WM_KEYDOWN)
                    {
                        var now = _clock.ElapsedMilliseconds;
                        if (now - _lastEsc <= WindowMs) _dispatcher.BeginInvoke(_stop);
                        _lastEsc = now;
                    }
                    if ((int)wParam is WM_KEYDOWN or WM_KEYUP) return 1;   // reserved for stopping
                }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Debug.WriteLine("Beacon Drive hook: " + e.Message);
            }
        }
        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook == IntPtr.Zero) return;
        UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }
}
