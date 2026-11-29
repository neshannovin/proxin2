using System.Runtime.InteropServices;

namespace FlowProxy.App.Services;

/// <summary>
/// Enforces single-instance execution via a named mutex and signals the running window to focus.
/// </summary>
public sealed class SingleInstanceService : IDisposable
{
    private const string MutexName = @"Local\FlowProxyStudio_SingleInstance_Mutex";
    private const int HwndBroadcast = 0xffff;

    /// <summary>Custom Win32 message ID used to bring the existing window to foreground.</summary>
    public static readonly int WmShowMe = RegisterWindowMessage("WM_FLOWPROXY_SHOWME");

    private Mutex? _mutex;
    private bool _ownsMutex;

    /// <summary>Attempts to acquire the single-instance mutex; returns false if another instance is active.</summary>
    public bool TryAcquire()
    {
        _mutex = new Mutex(initiallyOwned: true, MutexName, out _ownsMutex);
        return _ownsMutex;
    }

    /// <summary>Broadcasts the focus message to the running instance.</summary>
    public static void NotifyExistingInstance()
    {
        PostMessage((IntPtr)HwndBroadcast, WmShowMe, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>Releases the mutex if owned.</summary>
    public void Dispose()
    {
        if (_ownsMutex && _mutex is not null)
        {
            _mutex.ReleaseMutex();
        }
        _mutex?.Dispose();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegisterWindowMessage(string lpString);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
}
